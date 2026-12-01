using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telemetry.Api.Data;

namespace Telemetry.Api.Ingesta;

/// <summary>
/// Lee los transcripts .jsonl de Claude Code (~/.claude/projects/&lt;proyecto&gt;/**/*.jsonl).
/// Importa solo los bytes nuevos de cada archivo y usa ids estables del transcript, así que
/// repetir la importación no duplica filas.
/// </summary>
public class ImportadorClaudeCode(
    TelemetriaContext db,
    CalculadoraCosto calculadora,
    IOptions<OpcionesIngesta> opciones,
    ILogger<ImportadorClaudeCode> log)
{
    private readonly OpcionesIngesta _op = opciones.Value;

    public async Task ImportarAsync(ResultadoIngesta r, CancellationToken ct)
    {
        var raiz = _op.ResolverCarpetaTranscripts();
        if (!Directory.Exists(raiz))
        {
            r.Errores.Add($"No existe la carpeta de transcripts: {raiz}");
            return;
        }

        var zona = _op.ResolverZona();
        var proyectos = await db.Proyectos.AsNoTracking().ToDictionaryAsync(p => p.Clave, ct);

        foreach (var archivo in Directory.EnumerateFiles(raiz, "*.jsonl", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            var relativa = Path.GetRelativePath(raiz, archivo);
            var partes = relativa.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (partes.Length < 2) continue; // archivo suelto en la raíz: no pertenece a un proyecto

            try
            {
                await ImportarArchivoAsync(archivo, partes[0], zona, proyectos, r, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Error importando {Archivo}", archivo);
                r.Errores.Add($"{relativa}: {ex.Message}");
            }
            finally
            {
                // Libera memoria entre archivos y descarta cambios de un archivo que falló.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task ImportarArchivoAsync(
        string archivo, string clave, TimeZoneInfo zona,
        Dictionary<string, Proyecto> proyectos, ResultadoIngesta r, CancellationToken ct)
    {
        var estado = await db.EstadosArchivo.FirstOrDefaultAsync(e => e.Ruta == archivo, ct);
        long desde = estado?.Posicion ?? 0;

        byte[] bytes;
        await using (var fs = new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            // Si el archivo es más corto que lo leído, se reescribió: se relee completo (los ids evitan duplicados).
            if (fs.Length < desde) desde = 0;
            if (fs.Length == desde) return;
            fs.Seek(desde, SeekOrigin.Begin);
            bytes = new byte[fs.Length - desde];
            await fs.ReadExactlyAsync(bytes, ct);
        }

        // Solo líneas completas: la última puede estar a medio escribir por Claude Code.
        var fin = Array.LastIndexOf(bytes, (byte)'\n');
        if (fin < 0) return;

        var lote = new Lote(clave);
        var inicio = 0;
        for (var i = 0; i <= fin; i++)
        {
            if (bytes[i] != (byte)'\n') continue;
            if (i > inicio)
            {
                r.LineasLeidas++;
                try
                {
                    using var doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(bytes, inicio, i - inicio));
                    ProcesarLinea(doc.RootElement, lote, zona);
                }
                catch (JsonException)
                {
                    r.LineasInvalidas++;
                }
            }
            inicio = i + 1;
        }

        var proyecto = await ObtenerProyectoAsync(clave, lote.Cwd, proyectos, ct);
        await GuardarLoteAsync(lote, proyecto, archivo, zona, r, ct);

        if (estado is null)
            db.EstadosArchivo.Add(new EstadoArchivo { Ruta = archivo, Posicion = desde + fin + 1, ActualizadoEn = DateTime.UtcNow });
        else
        {
            estado.Posicion = desde + fin + 1;
            estado.ActualizadoEn = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        r.Archivos++;
    }

    // ---------- Lectura de líneas ----------

    private void ProcesarLinea(JsonElement root, Lote lote, TimeZoneInfo zona)
    {
        if (root.ValueKind != JsonValueKind.Object) return;
        var sesionId = Texto(root, "sessionId");
        if (sesionId is null) return;

        var s = lote.Sesion(sesionId);
        // La sesión puede moverse a subcarpetas (cd). La raíz exacta es el ancestro que coincide con la clave
        // de la carpeta del transcript; si ninguno coincide, la carpeta más alta vista.
        var cwd = Texto(root, "cwd");
        if (cwd is not null && !lote.RaizExacta)
        {
            if (Rutas.CarpetaSegunClave(cwd, lote.Clave) is { } exacta)
            {
                lote.Cwd = Rutas.RaizProyecto(exacta);
                lote.RaizExacta = true;
            }
            else
            {
                var raiz = Rutas.RaizProyecto(cwd);
                if (lote.Cwd is null || (Rutas.EstaDentro(lote.Cwd, raiz) && raiz.Length < lote.Cwd.Length)) lote.Cwd = raiz;
            }
        }

        DateTime? fecha = null;
        if (root.TryGetProperty("timestamp", out var ts) && ts.ValueKind == JsonValueKind.String && ts.TryGetDateTime(out var f))
        {
            fecha = f.ToUniversalTime();
            if (s.Inicio is null || fecha < s.Inicio) s.Inicio = fecha;
            if (s.Fin is null || fecha > s.Fin) s.Fin = fecha;
        }

        s.Rama = Texto(root, "gitBranch") ?? s.Rama;
        s.Version = Texto(root, "version") ?? s.Version;
        s.Entrada = Texto(root, "entrypoint") ?? s.Entrada;

        switch (Texto(root, "type"))
        {
            case "assistant":
                if (fecha is not null) ProcesarRespuesta(root, sesionId, fecha.Value, Dia(fecha.Value, zona), lote);
                break;

            case "user":
                ProcesarResultados(root, lote);
                if (fecha is not null) ProcesarPrompt(root, sesionId, fecha.Value, Dia(fecha.Value, zona), lote);
                break;

            case "attachment":
                if (fecha is not null) ProcesarAdjunto(root, sesionId, fecha.Value, Dia(fecha.Value, zona), lote);
                break;

            case "system":
                // Compactación: Caracteres guarda los tokens que había antes de compactar (preTokens).
                if (fecha is not null && Texto(root, "subtype") == "compact_boundary" && Texto(root, "uuid") is { } uuidSistema)
                {
                    var meta = root.TryGetProperty("compactMetadata", out var cm) && cm.ValueKind == JsonValueKind.Object ? cm : default;
                    var trigger = meta.ValueKind == JsonValueKind.Object ? Texto(meta, "trigger") : null;
                    var antes = meta.ValueKind == JsonValueKind.Object ? Numero(meta, "preTokens") : 0;
                    lote.Evento(uuidSistema, 0, sesionId, fecha.Value, Dia(fecha.Value, zona), CategoriasContexto.Compactacion,
                        trigger ?? "compactación", (int)Math.Min(antes, int.MaxValue));
                }
                break;

            case "ai-title":
                s.Titulo = Texto(root, "aiTitle") ?? s.Titulo;
                break;

            case "cost-state":
                // Acumulado del proceso de Claude Code; se guarda el mayor visto como referencia.
                if (root.TryGetProperty("totalCostUSD", out var c) && c.ValueKind == JsonValueKind.Number
                    && c.TryGetDouble(out var costo) && costo > (s.Costo ?? 0))
                {
                    s.Costo = costo;
                    s.LineasAgregadas = (int)Numero(root, "totalLinesAdded");
                    s.LineasEliminadas = (int)Numero(root, "totalLinesRemoved");
                }
                break;
        }
    }

    private static void ProcesarRespuesta(JsonElement root, string sesionId, DateTime fecha, DateOnly dia, Lote lote)
    {
        if (!root.TryGetProperty("message", out var m) || m.ValueKind != JsonValueKind.Object) return;
        var modelo = Texto(m, "model");
        var msgId = Texto(m, "id");
        if (modelo is null || msgId is null || modelo == "<synthetic>") return;

        // Un mismo mensaje llega en varias líneas (una por bloque) con el mismo usage: se cuenta una vez.
        var id = Texto(root, "requestId") is { } req ? $"{msgId}|{req}" : msgId;
        if (!lote.Llamadas.TryGetValue(id, out var llamada))
        {
            llamada = new LlamadaModelo
            {
                Id = id,
                SesionId = sesionId,
                Fecha = fecha,
                Dia = dia,
                Modelo = modelo,
                Esfuerzo = Texto(root, "effort"),
                EsSubagente = Booleano(root, "isSidechain"),
            };
            if (m.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object) LlenarUso(llamada, u);
            lote.Llamadas[id] = llamada;
        }

        if (!m.TryGetProperty("content", out var contenido) || contenido.ValueKind != JsonValueKind.Array) return;
        foreach (var b in contenido.EnumerateArray())
        {
            if (b.ValueKind != JsonValueKind.Object || Texto(b, "type") != "tool_use") continue;
            var toolId = Texto(b, "id");
            var nombre = Texto(b, "name");
            if (toolId is null || nombre is null) continue;

            var (categoria, detalle) = ClasificarHerramienta(nombre, b);
            lote.Herramientas[toolId] = new UsoHerramienta
            {
                Id = toolId,
                LlamadaId = id,
                SesionId = sesionId,
                Fecha = fecha,
                Dia = dia,
                Herramienta = nombre,
                Archivo = ArchivoDe(b), // absoluta; se hace relativa a la raíz del proyecto al guardar
                Categoria = categoria,
                Detalle = detalle,
            };
        }
    }

    private static void LlenarUso(LlamadaModelo l, JsonElement u)
    {
        l.TokensEntrada = Numero(u, "input_tokens");
        l.TokensSalida = Numero(u, "output_tokens");
        l.CacheLectura = Numero(u, "cache_read_input_tokens");

        var escritura = Numero(u, "cache_creation_input_tokens");
        long e5m = 0, e1h = 0;
        if (u.TryGetProperty("cache_creation", out var cc) && cc.ValueKind == JsonValueKind.Object)
        {
            e5m = Numero(cc, "ephemeral_5m_input_tokens");
            e1h = Numero(cc, "ephemeral_1h_input_tokens");
        }
        // Lo que no venga desglosado se cobra como escritura de 5 minutos (la tarifa por defecto).
        var resto = escritura - e5m - e1h;
        if (resto > 0) e5m += resto;
        l.CacheEscritura5m = e5m;
        l.CacheEscritura1h = e1h;

        if (u.TryGetProperty("output_tokens_details", out var od) && od.ValueKind == JsonValueKind.Object)
            l.TokensRazonamiento = Numero(od, "thinking_tokens");

        if (u.TryGetProperty("server_tool_use", out var st) && st.ValueKind == JsonValueKind.Object)
        {
            l.BusquedasWeb = (int)Numero(st, "web_search_requests");
            l.LecturasWeb = (int)Numero(st, "web_fetch_requests");
        }

        l.ModoRapido = Texto(u, "speed") == "fast";
    }

    private static void ProcesarPrompt(JsonElement root, string sesionId, DateTime fecha, DateOnly dia, Lote lote)
    {
        var uuid = Texto(root, "uuid");
        if (uuid is null || !root.TryGetProperty("message", out var m) || m.ValueKind != JsonValueKind.Object) return;
        if (!m.TryGetProperty("content", out var c)) return;

        // El contenido de una skill invocada entra como mensaje interno: "Base directory for this skill: …\skills\<nombre>".
        if (Booleano(root, "isMeta"))
        {
            const string marca = "Base directory for this skill:";
            var texto = c.ValueKind == JsonValueKind.String ? c.GetString() ?? ""
                : c.ValueKind == JsonValueKind.Array ? string.Concat(c.EnumerateArray().Select(b => b.ValueKind == JsonValueKind.Object ? Texto(b, "text") : null)) : "";
            if (texto.StartsWith(marca, StringComparison.Ordinal))
            {
                var primeraLinea = texto[marca.Length..].Split('\n', 2)[0].Trim();
                var skill = Path.GetFileName(Rutas.Normalizar(primeraLinea).Replace('/', Path.DirectorySeparatorChar));
                lote.Evento(uuid, 0, sesionId, fecha, dia, CategoriasContexto.ContenidoSkill, skill, texto.Length);
            }
        }

        // Mensajes internos o de subagentes no son prompts de la persona.
        if (Booleano(root, "isMeta") || Booleano(root, "isSidechain")) return;

        var caracteres = 0;
        var tieneTexto = false;
        string? comando = null;
        if (c.ValueKind == JsonValueKind.String)
        {
            var t = c.GetString() ?? "";
            tieneTexto = EsTextoHumano(t);
            caracteres = t.Length;
            comando = NombreComando(t);
        }
        else if (c.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in c.EnumerateArray())
            {
                if (b.ValueKind != JsonValueKind.Object) continue;
                var tipo = Texto(b, "type");
                if (tipo == "tool_result") return; // respuesta de herramienta, no la escribió la persona
                if (tipo == "text" && Texto(b, "text") is { } t && EsTextoHumano(t))
                {
                    tieneTexto = true;
                    caracteres += t.Length;
                    comando ??= NombreComando(t);
                }
            }
        }

        if (!tieneTexto) return;
        if (comando is not null) lote.Evento(uuid, 0, sesionId, fecha, dia, CategoriasContexto.Comando, comando, 0);
        lote.Prompts[uuid] = new Prompt { Id = uuid, SesionId = sesionId, Fecha = fecha, Dia = dia, Caracteres = caracteres };
    }

    /// <summary>"&lt;command-name&gt;/cierre&lt;/command-name&gt;…" → "/cierre".</summary>
    private static string? NombreComando(string t)
    {
        const string abre = "<command-name>", cierra = "</command-name>";
        var i = t.IndexOf(abre, StringComparison.Ordinal);
        if (i < 0) return null;
        var j = t.IndexOf(cierra, i, StringComparison.Ordinal);
        return j < 0 ? null : t[(i + abre.Length)..j].Trim();
    }

    /// <summary>Resultado de cada herramienta: si falló y cuánto metió al contexto.</summary>
    private static void ProcesarResultados(JsonElement root, Lote lote)
    {
        if (!root.TryGetProperty("message", out var m) || m.ValueKind != JsonValueKind.Object) return;
        if (!m.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Array) return;
        foreach (var b in c.EnumerateArray())
        {
            if (b.ValueKind != JsonValueKind.Object || Texto(b, "type") != "tool_result") continue;
            if (Texto(b, "tool_use_id") is not { } id) continue;
            var caracteres = b.TryGetProperty("content", out var contenido) ? Largo(contenido) : 0;
            lote.Resultados[id] = (Booleano(b, "is_error"), caracteres);
        }
    }

    /// <summary>Lo que entró al contexto sin ser una herramienta (adjuntos de Claude Code).</summary>
    private static void ProcesarAdjunto(JsonElement root, string sesionId, DateTime fecha, DateOnly dia, Lote lote)
    {
        if (Texto(root, "uuid") is not { } uuid) return;
        if (!root.TryGetProperty("attachment", out var a) || a.ValueKind != JsonValueKind.Object) return;

        void Ev(int i, string categoria, string nombre, int caracteres) =>
            lote.Evento(uuid, i, sesionId, fecha, dia, categoria, nombre, caracteres);

        switch (Texto(a, "type"))
        {
            case "instructions": // CLAUDE.md global, del proyecto y local, cargados al iniciar
                if (a.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
                {
                    var i = 0;
                    foreach (var f in files.EnumerateArray())
                    {
                        var ruta = Texto(f, "path") ?? "?";
                        Ev(i++, CategoriasContexto.DeArchivo(ruta, CategoriasContexto.Instrucciones), Rutas.Normalizar(ruta),
                            f.TryGetProperty("content", out var cf) ? Largo(cf) : 0);
                    }
                }
                break;

            case "nested_memory": // CLAUDE.md de subcarpetas y reglas por ruta, cargados al tocar esa carpeta
            {
                var ruta = Texto(a, "path") ?? "?";
                Ev(0, CategoriasContexto.DeArchivo(ruta, CategoriasContexto.ClaudeMdAnidado), Rutas.Normalizar(ruta),
                    a.TryGetProperty("content", out var cn) ? Largo(cn) : 0);
                break;
            }

            case "file": // archivo adjuntado con @ o releído tras compactar
            {
                var ruta = Texto(a, "filename") ?? "?";
                Ev(0, CategoriasContexto.DeArchivo(ruta, CategoriasContexto.ArchivoAdjunto), Rutas.Normalizar(ruta),
                    a.TryGetProperty("content", out var ca) ? Largo(ca) : 0);
                break;
            }

            case "skill_listing":
                Ev(0, CategoriasContexto.ListaSkills, "descripciones de skills", a.TryGetProperty("content", out var cs) ? Largo(cs) : 0);
                break;

            case "dynamic_skill": // skills de subcarpetas descubiertas al trabajar en ellas
                if (a.TryGetProperty("skillNames", out var nombres) && nombres.ValueKind == JsonValueKind.Array)
                {
                    var i = 0;
                    foreach (var n in nombres.EnumerateArray())
                        if (n.ValueKind == JsonValueKind.String) Ev(i++, CategoriasContexto.SkillDescubierta, n.GetString()!, 0);
                }
                break;

            case "agent_listing_delta":
                Ev(0, CategoriasContexto.ListaAgentes, "descripciones de subagentes", a.TryGetProperty("addedLines", out var al) ? Largo(al) : 0);
                break;

            case "mcp_instructions_delta":
                if (a.TryGetProperty("addedNames", out var servidores) && servidores.ValueKind == JsonValueKind.Array)
                {
                    var bloques = a.TryGetProperty("addedBlocks", out var ab) && ab.ValueKind == JsonValueKind.Array
                        ? ab.EnumerateArray().ToList() : new List<JsonElement>();
                    var i = 0;
                    foreach (var s in servidores.EnumerateArray())
                    {
                        Ev(i, CategoriasContexto.InstruccionesMcp, s.GetString() ?? "?", i < bloques.Count ? Largo(bloques[i]) : 0);
                        i++;
                    }
                }
                break;

            case "deferred_tools_delta":
                Ev(0, CategoriasContexto.HerramientasDiferidas, "nombres de herramientas diferidas",
                    a.TryGetProperty("addedNames", out var dn) ? Largo(dn) : 0);
                break;

            case "hook_success":
            case "hook_additional_context":
            case "hook_system_message":
                Ev(0, CategoriasContexto.Hook, Texto(a, "hookName") ?? Texto(a, "hookEvent") ?? "hook",
                    a.TryGetProperty("content", out var ch) ? Largo(ch) : 0);
                break;

            case "prompt_snapshot":
                Ev(0, CategoriasContexto.PromptSistema, "prompt del sistema", a.TryGetProperty("systemPrompt", out var sp) ? Largo(sp) : 0);
                break;
        }
    }

    /// <summary>Caracteres de texto de un valor JSON: cadenas, listas de bloques {text}/{content} u objetos.</summary>
    private static int Largo(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()?.Length ?? 0,
        JsonValueKind.Array => v.EnumerateArray().Sum(Largo),
        JsonValueKind.Object when v.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String => t.GetString()?.Length ?? 0,
        JsonValueKind.Object when v.TryGetProperty("content", out var c) => Largo(c),
        JsonValueKind.Object when v.TryGetProperty("file", out var f) => Largo(f),
        JsonValueKind.Object => v.GetRawText().Length,
        _ => 0,
    };

    /// <summary>Categoría de una herramienta y su detalle (servidor MCP, skill o tipo de subagente).</summary>
    private static (string Categoria, string? Detalle) ClasificarHerramienta(string nombre, JsonElement toolUse)
    {
        JsonElement input = toolUse.TryGetProperty("input", out var i) && i.ValueKind == JsonValueKind.Object ? i : default;
        string? Campo(string campo) => input.ValueKind == JsonValueKind.Object ? Texto(input, campo) : null;

        if (nombre.StartsWith("mcp__", StringComparison.Ordinal))
        {
            var resto = nombre["mcp__".Length..];
            var fin = resto.IndexOf("__", StringComparison.Ordinal);
            return (CategoriasHerramienta.Mcp, fin < 0 ? resto : resto[..fin]);
        }

        return nombre switch
        {
            // "HiringProyect:itm-contratacion" → "itm-contratacion" (la skill de un repo anidado lleva su prefijo)
            "Skill" => (CategoriasHerramienta.Skill, Campo("skill") is { } s ? s[(s.LastIndexOf(':') + 1)..] : null),
            "Agent" or "Task" => (CategoriasHerramienta.Subagente, Campo("subagent_type") ?? "general-purpose"),
            "Read" or "Grep" or "Glob" or "LS" => (CategoriasHerramienta.Lectura, null),
            "Edit" or "Write" or "MultiEdit" or "NotebookEdit" => (CategoriasHerramienta.Edicion, null),
            "Bash" or "PowerShell" or "BashOutput" or "KillShell" or "Monitor" => (CategoriasHerramienta.Terminal, null),
            "WebFetch" or "WebSearch" => (CategoriasHerramienta.Web, null),
            "ToolSearch" => (CategoriasHerramienta.BusquedaHerramientas, null),
            "AskUserQuestion" or "EnterPlanMode" or "ExitPlanMode" or "TodoWrite" => (CategoriasHerramienta.Interaccion, null),
            _ => (CategoriasHerramienta.Otras, null),
        };
    }

    private static bool EsTextoHumano(string t) =>
        t.Length > 0
        && !t.StartsWith("<local-command", StringComparison.Ordinal)
        && !t.StartsWith("[Request interrupted", StringComparison.Ordinal);

    private static string? ArchivoDe(JsonElement toolUse)
    {
        if (!toolUse.TryGetProperty("input", out var input) || input.ValueKind != JsonValueKind.Object) return null;
        var ruta = Texto(input, "file_path") ?? Texto(input, "notebook_path");
        return ruta is null ? null : Rutas.Normalizar(ruta);
    }

    // ---------- Guardado ----------

    private async Task<Proyecto> ObtenerProyectoAsync(string clave, string? raiz, Dictionary<string, Proyecto> proyectos, CancellationToken ct)
    {
        if (proyectos.TryGetValue(clave, out var existente))
        {
            // Se adopta la raíz nueva si no había o si es una carpeta superior a la guardada.
            var esSuperior = raiz is not null && existente.Ruta is not null
                && Rutas.EstaDentro(existente.Ruta, raiz) && raiz.Length < existente.Ruta.Length;
            if (raiz is not null && (existente.Ruta is null || esSuperior))
            {
                existente.Ruta = raiz;
                existente.Nombre = Rutas.NombreProyecto(raiz);
                db.Proyectos.Update(existente);
            }
            return existente;
        }

        var nuevo = new Proyecto { Clave = clave, Nombre = raiz is null ? clave : Rutas.NombreProyecto(raiz), Ruta = raiz };
        db.Proyectos.Add(nuevo);
        await db.SaveChangesAsync(ct); // necesita el Id para las demás filas
        db.Entry(nuevo).State = EntityState.Detached;
        proyectos[clave] = nuevo;
        return nuevo;
    }

    private async Task GuardarLoteAsync(Lote lote, Proyecto proyecto, string archivo, TimeZoneInfo zona, ResultadoIngesta r, CancellationToken ct)
    {
        // Sesiones: se crean o se amplían (un mismo id puede venir en varios archivos, p. ej. subagentes).
        var idsSesion = lote.Sesiones.Keys.ToList();
        var sesiones = await db.Sesiones.Where(s => idsSesion.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var respaldo = File.GetLastWriteTimeUtc(archivo);

        foreach (var (id, d) in lote.Sesiones)
        {
            if (!sesiones.TryGetValue(id, out var s))
            {
                var ini = d.Inicio ?? respaldo;
                s = new Sesion { Id = id, ProyectoId = proyecto.Id, Inicio = ini, Fin = d.Fin ?? ini };
                db.Sesiones.Add(s);
                r.SesionesNuevas++;
            }
            else
            {
                if (d.Inicio is { } i && i < s.Inicio) s.Inicio = i;
                if (d.Fin is { } f && f > s.Fin) s.Fin = f;
            }

            s.Dia = Dia(DateTime.SpecifyKind(s.Inicio, DateTimeKind.Utc), zona);
            s.Titulo = d.Titulo ?? s.Titulo;
            s.Rama = d.Rama ?? s.Rama;
            s.Version = d.Version ?? s.Version;
            s.Entrada = d.Entrada ?? s.Entrada;
            if (d.Costo is { } c && c > (s.CostoReportadoUsd ?? 0))
            {
                s.CostoReportadoUsd = c;
                s.LineasAgregadas = d.LineasAgregadas;
                s.LineasEliminadas = d.LineasEliminadas;
            }
        }

        // Llamadas al modelo
        var idsLlamada = lote.Llamadas.Keys.ToList();
        var llamadasExistentes = (await db.Llamadas.Where(l => idsLlamada.Contains(l.Id)).Select(l => l.Id).ToListAsync(ct)).ToHashSet();
        foreach (var l in lote.Llamadas.Values)
        {
            if (llamadasExistentes.Contains(l.Id)) continue;
            l.ProyectoId = proyecto.Id;
            var costo = calculadora.Calcular(l);
            if (costo is null) r.ModelosSinPrecio.Add(l.Modelo);
            l.CostoUsd = costo ?? 0;
            db.Llamadas.Add(l);
            r.LlamadasNuevas++;
        }

        // Herramientas
        var idsHerr = lote.Herramientas.Keys.ToList();
        var herrExistentes = (await db.Herramientas.Where(h => idsHerr.Contains(h.Id)).Select(h => h.Id).ToListAsync(ct)).ToHashSet();
        foreach (var h in lote.Herramientas.Values)
        {
            if (herrExistentes.Contains(h.Id)) continue;
            h.ProyectoId = proyecto.Id;
            if (h.Archivo is not null) h.Archivo = Rutas.RelativaAlProyecto(h.Archivo, proyecto.Ruta);
            if (lote.Resultados.TryGetValue(h.Id, out var res)) (h.Error, h.CaracteresResultado) = res;
            db.Herramientas.Add(h);
            r.HerramientasNuevas++;
        }

        // Resultados que llegaron en una importación posterior a la de su herramienta (la sesión seguía abierta).
        var idsPendientes = lote.Resultados.Keys.Where(id => !lote.Herramientas.ContainsKey(id)).ToList();
        if (idsPendientes.Count > 0)
        {
            foreach (var h in await db.Herramientas.Where(x => idsPendientes.Contains(x.Id)).ToListAsync(ct))
                (h.Error, h.CaracteresResultado) = lote.Resultados[h.Id];
        }

        // Eventos de contexto
        var idsEvento = lote.Eventos.Keys.ToList();
        var eventosExistentes = (await db.EventosContexto.Where(e => idsEvento.Contains(e.Id)).Select(e => e.Id).ToListAsync(ct)).ToHashSet();
        foreach (var e in lote.Eventos.Values)
        {
            if (eventosExistentes.Contains(e.Id)) continue;
            e.ProyectoId = proyecto.Id;
            db.EventosContexto.Add(e);
            r.EventosNuevos++;
        }

        // Prompts
        var idsPrompt = lote.Prompts.Keys.ToList();
        var promptsExistentes = (await db.Prompts.Where(p => idsPrompt.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        foreach (var p in lote.Prompts.Values)
        {
            if (promptsExistentes.Contains(p.Id)) continue;
            p.ProyectoId = proyecto.Id;
            db.Prompts.Add(p);
            r.PromptsNuevos++;
        }
    }

    // ---------- Utilidades ----------

    private static DateOnly Dia(DateTime utc, TimeZoneInfo zona) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zona));

    private static string? Texto(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static long Numero(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    private static bool Booleano(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.True;

    private sealed class Lote(string clave)
    {
        public readonly string Clave = clave;
        /// <summary>Raíz del proyecto (carpeta donde se abrió Claude Code).</summary>
        public string? Cwd;
        public bool RaizExacta;
        public readonly Dictionary<string, DatosSesion> Sesiones = new();
        public readonly Dictionary<string, LlamadaModelo> Llamadas = new();
        public readonly Dictionary<string, UsoHerramienta> Herramientas = new();
        public readonly Dictionary<string, Prompt> Prompts = new();
        public readonly Dictionary<string, EventoContexto> Eventos = new();
        /// <summary>tool_use_id → (falló, caracteres del resultado).</summary>
        public readonly Dictionary<string, (bool Error, int Caracteres)> Resultados = new();

        public void Evento(string uuid, int indice, string sesionId, DateTime fecha, DateOnly dia, string categoria, string nombre, int caracteres)
        {
            var id = $"{uuid}#{indice}";
            Eventos[id] = new EventoContexto
            {
                Id = id,
                SesionId = sesionId,
                Fecha = fecha,
                Dia = dia,
                Categoria = categoria,
                Nombre = nombre,
                Caracteres = caracteres,
            };
        }

        public DatosSesion Sesion(string id)
        {
            if (!Sesiones.TryGetValue(id, out var s)) Sesiones[id] = s = new DatosSesion();
            return s;
        }
    }

    private sealed class DatosSesion
    {
        public DateTime? Inicio, Fin;
        public string? Titulo, Rama, Version, Entrada;
        public double? Costo;
        public int? LineasAgregadas, LineasEliminadas;
    }
}
