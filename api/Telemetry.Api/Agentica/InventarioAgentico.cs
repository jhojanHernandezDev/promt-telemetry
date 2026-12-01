using System.Text.Json;
using Telemetry.Api.Ingesta;

namespace Telemetry.Api.Agentica;

/// <summary>Un elemento de la estructura de IA del proyecto (lo que existe en disco).</summary>
public record ElementoInventario(
    string Tipo,
    string Nombre,
    string Ruta, // absoluta normalizada (C:/…), para cruzar con el uso

    string RutaVisible,
    int Tokens,
    bool SiempreCargado,
    string? Descripcion,
    string? Evento); // hooks: evento al que están conectados en settings.json (SessionStart, PostToolUse…)

public static class TiposInventario
{
    public const string ClaudeMd = "CLAUDE.md";
    public const string Regla = "Regla por ruta";
    public const string Skill = "Skill";
    public const string Subagente = "Subagente";
    public const string Comando = "Comando";
    public const string Hook = "Hook";
    public const string Mcp = "Servidor MCP";
    public const string Memoria = "Memoria";
}

/// <summary>
/// Recorre la estructura de IA de un proyecto: CLAUDE.md (raíz, local, subcarpetas y global), .claude/ de la raíz y
/// de cada repo de primer nivel (agents, skills, rules, commands, hooks), .mcp.json y la memoria del proyecto.
/// Los tokens se estiman como caracteres / 4.
/// </summary>
public static class InventarioAgentico
{
    public const int CaracteresPorToken = 4;

    private static readonly HashSet<string> Ignoradas = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "bin", "obj", "dist", ".git", ".angular", ".vs", ".vscode", "archivo", "logs",
    };

    public static List<ElementoInventario> Leer(string raiz, string clave)
    {
        var lista = new List<ElementoInventario>();
        var inicio = Rutas.Normalizar(raiz);
        var usuario = Rutas.Normalizar(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        string Visible(string ruta)
        {
            var n = Rutas.Normalizar(ruta);
            if (n.StartsWith(inicio + "/", StringComparison.OrdinalIgnoreCase)) return n[(inicio.Length + 1)..];
            if (n.StartsWith(usuario + "/", StringComparison.OrdinalIgnoreCase)) return "~/" + n[(usuario.Length + 1)..];
            return n;
        }

        void Agregar(string tipo, string nombre, string ruta, bool siempre, string? descripcion = null, string? evento = null, int? tokens = null) =>
            lista.Add(new ElementoInventario(tipo, nombre, Rutas.Normalizar(ruta), Visible(ruta),
                tokens ?? Tokens(ruta), siempre, descripcion, evento));

        // CLAUDE.md: global, raíz y local (siempre cargados) y de subcarpetas (al trabajar en ellas)
        var global = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "CLAUDE.md");
        if (File.Exists(global)) Agregar(TiposInventario.ClaudeMd, "CLAUDE.md global", global, true);
        foreach (var archivo in BuscarClaudeMd(raiz, 3))
        {
            var dir = Path.GetDirectoryName(archivo)!;
            var esRaiz = Rutas.Normalizar(dir).Equals(inicio, StringComparison.OrdinalIgnoreCase)
                || Rutas.Normalizar(dir).Equals(inicio + "/.claude", StringComparison.OrdinalIgnoreCase);
            Agregar(TiposInventario.ClaudeMd, Visible(archivo), archivo, esRaiz);
        }

        // .claude de la raíz y de cada carpeta de primer nivel (repos anidados)
        var carpetasClaude = new List<string> { Path.Combine(raiz, ".claude") };
        if (Directory.Exists(raiz))
        {
            carpetasClaude.AddRange(Directory.EnumerateDirectories(raiz)
                .Where(d => !Ignoradas.Contains(Path.GetFileName(d)) && !Path.GetFileName(d).StartsWith('.'))
                .Select(d => Path.Combine(d, ".claude")));
        }

        foreach (var c in carpetasClaude.Where(Directory.Exists))
        {
            foreach (var f in Archivos(Path.Combine(c, "agents"), "*.md"))
            {
                var (nombre, desc) = Frontmatter(f);
                Agregar(TiposInventario.Subagente, nombre ?? Path.GetFileNameWithoutExtension(f), f, false, desc);
            }

            var skills = Path.Combine(c, "skills");
            if (Directory.Exists(skills))
            {
                foreach (var d in Directory.EnumerateDirectories(skills))
                {
                    var skillMd = Path.Combine(d, "SKILL.md");
                    if (!File.Exists(skillMd)) continue;
                    var (nombre, desc) = Frontmatter(skillMd);
                    // Al invocarse carga SKILL.md; los demás archivos de la carpeta solo si la skill los pide.
                    Agregar(TiposInventario.Skill, nombre ?? Path.GetFileName(d), skillMd, false, desc);
                }
            }

            foreach (var f in Archivos(Path.Combine(c, "rules"), "*.md"))
                Agregar(TiposInventario.Regla, Path.GetFileNameWithoutExtension(f), f, false, Frontmatter(f).Descripcion);

            foreach (var f in Archivos(Path.Combine(c, "commands"), "*.md"))
                Agregar(TiposInventario.Comando, "/" + Path.GetFileNameWithoutExtension(f), f, false, Frontmatter(f).Descripcion);

            var eventosHook = EventosDeHooks(Path.Combine(c, "settings.json"));
            foreach (var f in Archivos(Path.Combine(c, "hooks"), "*"))
            {
                var archivo = Path.GetFileName(f);
                var evento = eventosHook.FirstOrDefault(e => e.Comando.Contains(archivo, StringComparison.OrdinalIgnoreCase)).Evento;
                Agregar(TiposInventario.Hook, archivo, f, false, null, evento ?? "(no conectado en settings.json)");
            }
        }

        // Servidores MCP del proyecto
        foreach (var mcp in new[] { Path.Combine(raiz, ".mcp.json") }.Concat(carpetasClaude.Select(c => Path.Combine(Path.GetDirectoryName(c)!, ".mcp.json"))).Distinct())
        {
            foreach (var servidor in ServidoresMcp(mcp))
                Agregar(TiposInventario.Mcp, servidor, mcp, false, tokens: 0);
        }

        // Memoria del proyecto (~/.claude/projects/<clave>/memory). MEMORY.md es el índice que se carga siempre.
        var memoria = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects", clave, "memory");
        foreach (var f in Archivos(memoria, "*.md"))
        {
            var esIndice = Path.GetFileName(f).Equals("MEMORY.md", StringComparison.OrdinalIgnoreCase);
            Agregar(TiposInventario.Memoria, Path.GetFileNameWithoutExtension(f), f, esIndice, Frontmatter(f).Descripcion);
        }

        return lista;
    }

    private static IEnumerable<string> Archivos(string carpeta, string patron) =>
        Directory.Exists(carpeta)
            ? Directory.EnumerateFiles(carpeta, patron).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            : Enumerable.Empty<string>();

    private static List<string> BuscarClaudeMd(string carpeta, int profundidad)
    {
        var encontrados = new List<string>();
        if (!Directory.Exists(carpeta)) return encontrados;
        foreach (var nombre in new[] { "CLAUDE.md", "CLAUDE.local.md" })
        {
            var f = Path.Combine(carpeta, nombre);
            if (File.Exists(f)) encontrados.Add(f);
        }
        var enClaude = Path.Combine(carpeta, ".claude", "CLAUDE.md");
        if (File.Exists(enClaude)) encontrados.Add(enClaude);
        if (profundidad <= 0) return encontrados;

        List<string> sub;
        try { sub = Directory.EnumerateDirectories(carpeta).ToList(); }
        catch (UnauthorizedAccessException) { return encontrados; }

        foreach (var d in sub)
        {
            var nombre = Path.GetFileName(d);
            if (Ignoradas.Contains(nombre) || nombre.StartsWith('.')) continue;
            encontrados.AddRange(BuscarClaudeMd(d, profundidad - 1));
        }
        return encontrados;
    }

    private static int Tokens(string ruta)
    {
        try { return File.Exists(ruta) ? File.ReadAllText(ruta).Length / CaracteresPorToken : 0; }
        catch (IOException) { return 0; }
    }

    /// <summary>name y description del frontmatter YAML (--- … ---), si existen.</summary>
    private static (string? Nombre, string? Descripcion) Frontmatter(string ruta)
    {
        try
        {
            var lineas = File.ReadLines(ruta).Take(40).ToList();
            if (lineas.Count == 0 || lineas[0].Trim() != "---") return (null, null);
            string? nombre = null, descripcion = null;
            foreach (var l in lineas.Skip(1))
            {
                if (l.Trim() == "---") break;
                if (l.StartsWith("name:", StringComparison.OrdinalIgnoreCase)) nombre = l[5..].Trim().Trim('"', '\'');
                else if (l.StartsWith("description:", StringComparison.OrdinalIgnoreCase)) descripcion = l[12..].Trim().Trim('"', '\'');
            }
            if (descripcion is { Length: > 200 }) descripcion = descripcion[..200] + "…";
            return (string.IsNullOrWhiteSpace(nombre) ? null : nombre, descripcion);
        }
        catch (IOException) { return (null, null); }
    }

    /// <summary>(evento, comando) de cada hook declarado en settings.json.</summary>
    private static List<(string Evento, string Comando)> EventosDeHooks(string settings)
    {
        var lista = new List<(string, string)>();
        if (!File.Exists(settings)) return lista;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(settings));
            if (!doc.RootElement.TryGetProperty("hooks", out var hooks) || hooks.ValueKind != JsonValueKind.Object) return lista;
            foreach (var evento in hooks.EnumerateObject())
            {
                if (evento.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var grupo in evento.Value.EnumerateArray())
                {
                    if (!grupo.TryGetProperty("hooks", out var hs) || hs.ValueKind != JsonValueKind.Array) continue;
                    foreach (var h in hs.EnumerateArray())
                        if (h.TryGetProperty("command", out var cmd) && cmd.ValueKind == JsonValueKind.String)
                            lista.Add((evento.Name, cmd.GetString()!));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return lista;
    }

    private static List<string> ServidoresMcp(string mcpJson)
    {
        if (!File.Exists(mcpJson)) return [];
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(mcpJson));
            return doc.RootElement.TryGetProperty("mcpServers", out var s) && s.ValueKind == JsonValueKind.Object
                ? s.EnumerateObject().Select(p => p.Name).ToList()
                : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException) { return []; }
    }
}
