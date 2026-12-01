using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Telemetry.Api.Agentica;
using Telemetry.Api.Data;
using Telemetry.Api.Ingesta;
using Telemetry.Api.Metricas;

namespace Telemetry.Api.Controllers;

/// <summary>Uso de la estructura agéntica: herramientas, skills, MCP, subagentes, hooks y lo que entra al contexto.</summary>
[ApiController]
[Route("api/agentica")]
public class AgenticaController(TelemetriaContext db) : ControllerBase
{
    private const int Cpt = InventarioAgentico.CaracteresPorToken;
    private const int MaxSesiones = 100;

    /// <summary>Categorías que no aportan texto al contexto (se muestran aparte).</summary>
    private static readonly string[] SinTexto =
        [CategoriasContexto.Compactacion, CategoriasContexto.Comando, CategoriasContexto.SkillDescubierta];

    [HttpGet("resumen")]
    public async Task<ResumenAgenticoDto> Resumen([FromQuery] FiltroMetricas f, CancellationToken ct)
    {
        // Herramientas por categoría y detalle (servidor MCP, skill, tipo de subagente o nombre de la herramienta)
        var herr = await db.Herramientas.Filtrar(f)
            .GroupBy(h => new { h.Categoria, Nombre = h.Detalle ?? h.Herramienta })
            .Select(g => new
            {
                g.Key.Categoria,
                g.Key.Nombre,
                Usos = g.Count(),
                Errores = g.Count(x => x.Error),
                Caracteres = g.Sum(x => (long)x.CaracteresResultado),
            })
            .ToListAsync(ct);

        var categorias = herr.GroupBy(h => h.Categoria)
            .Select(g => new CategoriaHerramientaDto(g.Key, g.Sum(x => x.Usos), g.Sum(x => x.Errores), g.Sum(x => x.Caracteres) / Cpt))
            .OrderByDescending(c => c.Usos)
            .ToList();

        var detalle = herr
            .Select(h => new DetalleHerramientaDto(h.Categoria, h.Nombre, h.Usos, h.Errores,
                h.Usos == 0 ? 0 : h.Caracteres / h.Usos / Cpt, h.Caracteres / Cpt))
            .OrderByDescending(d => d.Usos)
            .ToList();

        // Contexto: eventos (CLAUDE.md, reglas, listas, hooks…) + resultados de herramientas + mensajes del usuario
        var totalSesiones = await db.Sesiones.Filtrar(f).CountAsync(ct);
        var eventos = await db.EventosContexto.Filtrar(f)
            .GroupBy(e => e.Categoria)
            .Select(g => new
            {
                Categoria = g.Key,
                Eventos = g.Count(),
                Caracteres = g.Sum(x => (long)x.Caracteres),
                Sesiones = g.Select(x => x.SesionId).Distinct().Count(),
            })
            .ToListAsync(ct);

        var sesionesConHerramientas = await db.Herramientas.Filtrar(f).Select(h => h.SesionId).Distinct().CountAsync(ct);
        var prompts = await db.Prompts.Filtrar(f)
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Caracteres = g.Sum(x => (long)x.Caracteres), Sesiones = g.Select(x => x.SesionId).Distinct().Count() })
            .FirstOrDefaultAsync(ct);

        long PorSesion(long tokens) => totalSesiones == 0 ? 0 : tokens / totalSesiones;

        var contexto = eventos
            .Where(e => !SinTexto.Contains(e.Categoria))
            .Select(e => new CategoriaContextoDto(e.Categoria, e.Eventos, e.Sesiones, e.Caracteres / Cpt, PorSesion(e.Caracteres / Cpt)))
            .ToList();
        var tokensResultados = herr.Sum(h => h.Caracteres) / Cpt;
        contexto.Add(new CategoriaContextoDto("Resultados de herramientas", herr.Sum(h => h.Usos), sesionesConHerramientas,
            tokensResultados, PorSesion(tokensResultados)));
        if (prompts is not null)
        {
            var tokensPrompts = prompts.Caracteres / Cpt;
            contexto.Add(new CategoriaContextoDto("Mensajes del usuario", prompts.Total, prompts.Sesiones, tokensPrompts, PorSesion(tokensPrompts)));
        }
        contexto = contexto.OrderByDescending(c => c.Tokens).ToList();

        var hooks = await ConteoPorNombreAsync(f, CategoriasContexto.Hook, ct);
        var comandos = await ConteoPorNombreAsync(f, CategoriasContexto.Comando, ct);

        // Contexto por sesión (las más recientes del periodo)
        var sesiones = await db.Sesiones.Filtrar(f).AsNoTracking()
            .OrderByDescending(s => s.Inicio)
            .Take(MaxSesiones)
            .Select(s => new { s.Id, s.ProyectoId, s.Titulo, s.Inicio })
            .ToListAsync(ct);
        var ids = sesiones.Select(s => s.Id).ToList();

        var llamadas = (await db.Llamadas
                .Where(l => ids.Contains(l.SesionId) && !l.EsSubagente)
                .Select(l => new { l.SesionId, l.Fecha, Total = l.TokensEntrada + l.CacheLectura + l.CacheEscritura5m + l.CacheEscritura1h })
                .ToListAsync(ct))
            .GroupBy(l => l.SesionId)
            .ToDictionary(g => g.Key, g => (Total: g.Count(), Inicial: g.MinBy(x => x.Fecha)!.Total, Maximo: g.Max(x => x.Total)));

        var compactaciones = await db.EventosContexto
            .Where(e => ids.Contains(e.SesionId) && e.Categoria == CategoriasContexto.Compactacion)
            .GroupBy(e => e.SesionId)
            .Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

        var usosPorSesion = await db.Herramientas
            .Where(h => ids.Contains(h.SesionId))
            .GroupBy(h => h.SesionId)
            .Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

        var sesionesDto = sesiones.Select(s =>
        {
            var tiene = llamadas.TryGetValue(s.Id, out var l);
            return new SesionContextoDto(s.Id, s.ProyectoId, s.Titulo, s.Inicio,
                tiene ? l.Total : 0, tiene ? l.Inicial : 0, tiene ? l.Maximo : 0,
                compactaciones.GetValueOrDefault(s.Id), usosPorSesion.GetValueOrDefault(s.Id));
        }).ToList();

        // Totales
        var compactacion = eventos.FirstOrDefault(e => e.Categoria == CategoriasContexto.Compactacion);
        var conLlamadas = sesionesDto.Where(s => s.Llamadas > 0).ToList();
        var totales = new TotalesAgenticosDto(
            Sesiones: totalSesiones,
            UsosHerramientas: herr.Sum(h => h.Usos),
            Errores: herr.Sum(h => h.Errores),
            InvocacionesSkill: categorias.FirstOrDefault(c => c.Categoria == CategoriasHerramienta.Skill)?.Usos ?? 0,
            InvocacionesSubagente: categorias.FirstOrDefault(c => c.Categoria == CategoriasHerramienta.Subagente)?.Usos ?? 0,
            UsosMcp: categorias.FirstOrDefault(c => c.Categoria == CategoriasHerramienta.Mcp)?.Usos ?? 0,
            Compactaciones: compactacion?.Eventos ?? 0,
            ContextoInicialPromedio: conLlamadas.Count == 0 ? 0 : (long)conLlamadas.Average(s => s.ContextoInicial),
            TokensAntesDeCompactarPromedio: compactacion is null || compactacion.Eventos == 0 ? 0 : compactacion.Caracteres / compactacion.Eventos);

        // Series diarias: herramientas por categoría y lo que entró al contexto por categoría
        var herramientasDiarias = (await db.Herramientas.Filtrar(f)
                .GroupBy(h => new { h.Dia, h.Categoria })
                .Select(g => new { g.Key.Dia, g.Key.Categoria, Usos = g.Count(), Errores = g.Count(x => x.Error), Caracteres = g.Sum(x => (long)x.CaracteresResultado) })
                .ToListAsync(ct))
            .Select(x => new HerramientaDiaDto(x.Dia, x.Categoria, x.Usos, x.Errores, x.Caracteres / Cpt))
            .OrderBy(x => x.Dia)
            .ToList();

        var eventosDiarios = await db.EventosContexto.Filtrar(f)
            .Where(e => !SinTexto.Contains(e.Categoria))
            .GroupBy(e => new { e.Dia, e.Categoria })
            .Select(g => new { g.Key.Dia, g.Key.Categoria, Caracteres = g.Sum(x => (long)x.Caracteres) })
            .ToListAsync(ct);
        var promptsDiarios = await db.Prompts.Filtrar(f)
            .GroupBy(p => p.Dia)
            .Select(g => new { Dia = g.Key, Caracteres = g.Sum(x => (long)x.Caracteres) })
            .ToListAsync(ct);

        var contextoDiario = eventosDiarios.Select(e => new ContextoDiaDto(e.Dia, e.Categoria, e.Caracteres / Cpt))
            .Concat(herramientasDiarias.GroupBy(h => h.Dia).Select(g => new ContextoDiaDto(g.Key, "Resultados de herramientas", g.Sum(x => x.Tokens))))
            .Concat(promptsDiarios.Select(p => new ContextoDiaDto(p.Dia, "Mensajes del usuario", p.Caracteres / Cpt)))
            .Where(x => x.Tokens > 0)
            .OrderBy(x => x.Dia)
            .ToList();

        return new ResumenAgenticoDto(totales, categorias, detalle, contexto, hooks, comandos, sesionesDto, herramientasDiarias, contextoDiario);
    }

    /// <summary>
    /// Lo que existe en la estructura de IA del proyecto (CLAUDE.md, reglas, skills, subagentes, comandos, hooks,
    /// MCP, memoria) cruzado con cuántas veces se usó o cargó en el periodo.
    /// </summary>
    [HttpGet("inventario")]
    public async Task<ActionResult<List<ElementoUsoDto>>> Inventario([FromQuery] FiltroMetricas f, CancellationToken ct)
    {
        if (f.ProyectoId is not { } id) return BadRequest(new { mensaje = "Elige un proyecto para ver su inventario." });
        var p = await db.Proyectos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound();
        if (p.Ruta is null || !Directory.Exists(p.Ruta)) return new List<ElementoUsoDto>();

        var elementos = InventarioAgentico.Leer(p.Ruta, p.Clave);

        var herr = await db.Herramientas.Filtrar(f)
            .Where(h => h.Categoria == CategoriasHerramienta.Skill || h.Categoria == CategoriasHerramienta.Subagente
                || h.Categoria == CategoriasHerramienta.Mcp || (h.Herramienta == "Read" && h.Archivo != null))
            .Select(h => new { h.Categoria, h.Detalle, h.Herramienta, h.Archivo, h.Fecha })
            .ToListAsync(ct);
        var eventos = await db.EventosContexto.Filtrar(f)
            .Select(e => new { e.Categoria, e.Nombre, e.Fecha })
            .ToListAsync(ct);

        static bool Igual(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        (int Usos, DateTime? Ultimo) Uso(ElementoInventario e)
        {
            IEnumerable<DateTime> fechas = e.Tipo switch
            {
                TiposInventario.Skill =>
                    herr.Where(h => h.Categoria == CategoriasHerramienta.Skill && Igual(h.Detalle, e.Nombre)).Select(h => h.Fecha)
                        .Concat(eventos.Where(x => x.Categoria == CategoriasContexto.Comando && Igual(x.Nombre, "/" + e.Nombre)).Select(x => x.Fecha)),
                TiposInventario.Subagente =>
                    herr.Where(h => h.Categoria == CategoriasHerramienta.Subagente && Igual(h.Detalle, e.Nombre)).Select(h => h.Fecha),
                TiposInventario.Mcp =>
                    herr.Where(h => h.Categoria == CategoriasHerramienta.Mcp && Igual(h.Detalle, e.Nombre)).Select(h => h.Fecha),
                TiposInventario.Comando =>
                    eventos.Where(x => x.Categoria == CategoriasContexto.Comando && Igual(x.Nombre, e.Nombre)).Select(x => x.Fecha),
                TiposInventario.Hook when e.Evento is { } ev =>
                    eventos.Where(x => x.Categoria == CategoriasContexto.Hook
                            && (Igual(x.Nombre, ev) || x.Nombre.StartsWith(ev + ":", StringComparison.OrdinalIgnoreCase)))
                        .Select(x => x.Fecha),
                // CLAUDE.md, reglas y memoria: cargas en el contexto + lecturas con Read
                _ => eventos.Where(x => Igual(x.Nombre, e.Ruta)).Select(x => x.Fecha)
                    .Concat(herr.Where(h => h.Herramienta == "Read" && (Igual(h.Archivo, e.Ruta) || Igual(h.Archivo, e.RutaVisible))).Select(h => h.Fecha)),
            };
            var lista = fechas.ToList();
            return (lista.Count, lista.Count == 0 ? null : lista.Max());
        }

        var resultado = elementos.Select(e =>
        {
            var (usos, ultimo) = Uso(e);
            return new ElementoUsoDto(e.Tipo, e.Nombre, e.RutaVisible, e.Tokens, e.SiempreCargado, e.Descripcion, e.Evento, usos, ultimo);
        }).ToList();

        // Servidores MCP usados en el proyecto pero declarados fuera de él (extensión del IDE, configuración global).
        var declarados = elementos.Where(e => e.Tipo == TiposInventario.Mcp).Select(e => e.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
        resultado.AddRange(herr.Where(h => h.Categoria == CategoriasHerramienta.Mcp && h.Detalle is not null && !declarados.Contains(h.Detalle))
            .GroupBy(h => h.Detalle!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ElementoUsoDto(TiposInventario.Mcp, g.Key, "(global o del IDE)", 0, false, null, null, g.Count(), g.Max(h => h.Fecha))));

        return resultado.OrderBy(e => e.Tipo).ThenByDescending(e => e.Usos).ThenBy(e => e.Nombre).ToList();
    }

    private async Task<List<ConteoTokensDto>> ConteoPorNombreAsync(FiltroMetricas f, string categoria, CancellationToken ct)
    {
        var filas = await db.EventosContexto.Filtrar(f)
            .Where(e => e.Categoria == categoria)
            .GroupBy(e => e.Nombre)
            .Select(g => new { Nombre = g.Key, Total = g.Count(), Caracteres = g.Sum(x => (long)x.Caracteres) })
            .ToListAsync(ct);
        return filas.Select(x => new ConteoTokensDto(x.Nombre, x.Total, x.Caracteres / Cpt)).OrderByDescending(x => x.Total).ToList();
    }
}
