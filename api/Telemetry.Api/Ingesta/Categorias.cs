namespace Telemetry.Api.Ingesta;

/// <summary>Categorías de UsoHerramienta.Categoria.</summary>
public static class CategoriasHerramienta
{
    public const string Lectura = "Lectura y búsqueda";
    public const string Edicion = "Edición";
    public const string Terminal = "Terminal";
    public const string Mcp = "MCP";
    public const string Skill = "Skill";
    public const string Subagente = "Subagente";
    public const string Web = "Web";
    public const string BusquedaHerramientas = "Búsqueda de herramientas";
    public const string Interaccion = "Interacción";
    public const string Otras = "Otras";
}

/// <summary>Categorías de EventoContexto.Categoria (lo que entra al contexto sin ser una herramienta).</summary>
public static class CategoriasContexto
{
    public const string PromptSistema = "Prompt del sistema";
    public const string Instrucciones = "CLAUDE.md (inicio)";
    public const string ClaudeMdAnidado = "CLAUDE.md de subcarpeta";
    public const string Reglas = "Reglas por ruta";
    public const string Memoria = "Memoria";
    public const string ArchivoAdjunto = "Archivo adjunto";
    public const string ListaSkills = "Lista de skills";
    public const string SkillDescubierta = "Skill descubierta";
    /// <summary>SKILL.md que entra al contexto al invocar la skill.</summary>
    public const string ContenidoSkill = "Contenido de skills";
    public const string ListaAgentes = "Lista de subagentes";
    public const string InstruccionesMcp = "Instrucciones MCP";
    public const string HerramientasDiferidas = "Herramientas diferidas";
    public const string Hook = "Hook";
    public const string Comando = "Comando";
    /// <summary>En esta categoría Caracteres guarda los tokens que había antes de compactar.</summary>
    public const string Compactacion = "Compactación";

    /// <summary>Reglas (.claude/rules) y memoria (~/.claude/projects/*/memory) tienen su propia categoría.</summary>
    public static string DeArchivo(string ruta, string porDefecto)
    {
        var n = Rutas.Normalizar(ruta);
        if (n.Contains("/.claude/rules/", StringComparison.OrdinalIgnoreCase)) return Reglas;
        if (n.Contains("/.claude/projects/", StringComparison.OrdinalIgnoreCase) && n.Contains("/memory/", StringComparison.OrdinalIgnoreCase)) return Memoria;
        return porDefecto;
    }
}
