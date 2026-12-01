namespace Telemetry.Api.Data;

/// <summary>Fila que se puede filtrar por proyecto y día (día en la zona horaria configurada).</summary>
public interface IRegistroDiario
{
    int ProyectoId { get; }
    DateOnly Dia { get; }
}

/// <summary>Proyecto de trabajo. En Claude Code corresponde a una carpeta de ~/.claude/projects.</summary>
public class Proyecto
{
    public int Id { get; set; }
    /// <summary>Nombre de la carpeta en ~/.claude/projects (p. ej. c--PROYECTOS-ITM).</summary>
    public string Clave { get; set; } = "";
    public string Nombre { get; set; } = "";
    /// <summary>Ruta real del proyecto (cwd de las sesiones), si se conoce.</summary>
    public string? Ruta { get; set; }
}

/// <summary>Una conversación de Claude Code.</summary>
public class Sesion : IRegistroDiario
{
    public string Id { get; set; } = "";
    public int ProyectoId { get; set; }
    public string? Titulo { get; set; }
    public DateTime Inicio { get; set; }
    public DateTime Fin { get; set; }
    public DateOnly Dia { get; set; }
    public string? Rama { get; set; }
    public string? Version { get; set; }
    /// <summary>cli, claude-vscode, sdk…</summary>
    public string? Entrada { get; set; }
    /// <summary>Costo que Claude Code guarda en cost-state (acumulado; puede faltar o venir en 0).</summary>
    public double? CostoReportadoUsd { get; set; }
    public int? LineasAgregadas { get; set; }
    public int? LineasEliminadas { get; set; }
}

/// <summary>Una respuesta del modelo (una llamada a la API), contada una sola vez.</summary>
public class LlamadaModelo : IRegistroDiario
{
    /// <summary>message.id + requestId: el mismo mensaje llega partido en varias líneas del transcript.</summary>
    public string Id { get; set; } = "";
    public string SesionId { get; set; } = "";
    public int ProyectoId { get; set; }
    public DateTime Fecha { get; set; }
    public DateOnly Dia { get; set; }
    public string Modelo { get; set; } = "";
    public string? Esfuerzo { get; set; }
    public bool EsSubagente { get; set; }
    public bool ModoRapido { get; set; }
    public long TokensEntrada { get; set; }
    public long TokensSalida { get; set; }
    public long TokensRazonamiento { get; set; }
    public long CacheLectura { get; set; }
    public long CacheEscritura5m { get; set; }
    public long CacheEscritura1h { get; set; }
    public int BusquedasWeb { get; set; }
    public int LecturasWeb { get; set; }
    public double CostoUsd { get; set; }
}

/// <summary>Un uso de herramienta (Edit, Bash, Read…) dentro de una respuesta.</summary>
public class UsoHerramienta : IRegistroDiario
{
    /// <summary>Id del bloque tool_use.</summary>
    public string Id { get; set; } = "";
    public string LlamadaId { get; set; } = "";
    public string SesionId { get; set; } = "";
    public int ProyectoId { get; set; }
    public DateTime Fecha { get; set; }
    public DateOnly Dia { get; set; }
    public string Herramienta { get; set; } = "";
    /// <summary>Archivo tocado (relativo al proyecto cuando se puede), si la herramienta lo indica.</summary>
    public string? Archivo { get; set; }
    /// <summary>Lectura y búsqueda, Edición, Terminal, MCP, Skill, Subagente, Web, Interacción, Otras.</summary>
    public string Categoria { get; set; } = "";
    /// <summary>Servidor MCP, nombre de la skill o tipo de subagente, según la categoría.</summary>
    public string? Detalle { get; set; }
    /// <summary>El resultado volvió con is_error.</summary>
    public bool Error { get; set; }
    /// <summary>Tamaño del resultado que la herramienta metió al contexto.</summary>
    public int CaracteresResultado { get; set; }
}

/// <summary>
/// Algo que entró al contexto sin ser una herramienta: CLAUDE.md, reglas o memoria anidada, listas de
/// skills/agentes, instrucciones MCP, salida de hooks, comandos, compactaciones, prompt del sistema.
/// </summary>
public class EventoContexto : IRegistroDiario
{
    /// <summary>uuid de la línea + "#" + índice (una línea puede cargar varios archivos).</summary>
    public string Id { get; set; } = "";
    public string SesionId { get; set; } = "";
    public int ProyectoId { get; set; }
    public DateTime Fecha { get; set; }
    public DateOnly Dia { get; set; }
    public string Categoria { get; set; } = "";
    /// <summary>Ruta del archivo, nombre del hook, de la skill o del comando.</summary>
    public string Nombre { get; set; } = "";
    public int Caracteres { get; set; }
}

/// <summary>Un mensaje escrito por la persona. No se guarda el texto, solo su largo.</summary>
public class Prompt : IRegistroDiario
{
    /// <summary>uuid de la línea del transcript.</summary>
    public string Id { get; set; } = "";
    public string SesionId { get; set; } = "";
    public int ProyectoId { get; set; }
    public DateTime Fecha { get; set; }
    public DateOnly Dia { get; set; }
    public int Caracteres { get; set; }
}

/// <summary>Fila de .claude/state/cambios.log (hook PostToolUse, números NM-XXX).</summary>
public class CambioRegistrado : IRegistroDiario
{
    public long Id { get; set; }
    public int ProyectoId { get; set; }
    public string Codigo { get; set; } = "";
    public DateTime Fecha { get; set; }
    public DateOnly Dia { get; set; }
    public string Herramienta { get; set; } = "";
    public string Archivo { get; set; } = "";
}

/// <summary>Hasta qué byte se leyó cada archivo, para importar solo lo nuevo.</summary>
public class EstadoArchivo
{
    public string Ruta { get; set; } = "";
    public long Posicion { get; set; }
    public DateTime ActualizadoEn { get; set; }
}
