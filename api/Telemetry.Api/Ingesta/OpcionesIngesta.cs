namespace Telemetry.Api.Ingesta;

public class OpcionesIngesta
{
    public const string Seccion = "Ingesta";

    /// <summary>Carpeta de transcripts de Claude Code. Vacío = %USERPROFILE%\.claude\projects.</summary>
    public string? CarpetaTranscripts { get; set; }

    /// <summary>Cada cuántos minutos se importa en segundo plano. 0 = solo al iniciar y a pedido.</summary>
    public int IntervaloMinutos { get; set; } = 15;

    /// <summary>Zona horaria para agrupar por día (Windows o IANA). Vacío = la del equipo.</summary>
    public string? ZonaHoraria { get; set; }

    /// <summary>Precios en USD por millón de tokens, por id de modelo (coincidencia exacta o por prefijo).</summary>
    public Dictionary<string, PrecioModelo> Precios { get; set; } = new();

    /// <summary>Multiplicador del modo rápido (usage.speed = "fast").</summary>
    public double MultiplicadorModoRapido { get; set; } = 2;

    /// <summary>Costo de cada búsqueda web del servidor (USD 10 por 1.000).</summary>
    public double CostoBusquedaWebUsd { get; set; } = 0.01;

    public string ResolverCarpetaTranscripts() =>
        string.IsNullOrWhiteSpace(CarpetaTranscripts)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects")
            : Environment.ExpandEnvironmentVariables(CarpetaTranscripts);

    public TimeZoneInfo ResolverZona() =>
        string.IsNullOrWhiteSpace(ZonaHoraria) ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(ZonaHoraria);
}

public class PrecioModelo
{
    public double Entrada { get; set; }
    public double Salida { get; set; }
    public double CacheLectura { get; set; }
    public double CacheEscritura5m { get; set; }
    public double CacheEscritura1h { get; set; }
}
