namespace Telemetry.Api.Metricas;

public record ResumenDto(
    double CostoUsd,
    double CostoReportadoUsd,
    int Sesiones,
    int Prompts,
    int Llamadas,
    long TokensEntrada,
    long TokensSalida,
    long TokensRazonamiento,
    long CacheLectura,
    long CacheEscritura,
    double PorcentajeCache, // parte de la entrada servida desde caché (0 a 1)
    int BusquedasWeb,
    int UsosHerramientas,
    int CambiosRegistrados,
    int LineasAgregadas,
    int LineasEliminadas,
    int DiasActivos);

public record DiaProyectoDto(
    DateOnly Dia,
    int ProyectoId,
    double CostoUsd,
    int Llamadas,
    long TokensSalida,
    long TokensEntradaTotal,
    int Prompts,
    long TokensEntrada,
    long CacheLectura,
    long CacheEscritura);

/// <summary>Actividad por día de la semana (0 = domingo) y hora local.</summary>
public record ActividadDto(int DiaSemana, int Hora, int Prompts, int Respuestas);

public record ModeloDto(string Modelo, int Llamadas, double CostoUsd, long TokensSalida, long TokensEntradaTotal);

public record ConteoDto(string Nombre, int Total);

public record ArchivoDto(int ProyectoId, string Archivo, int Ediciones);

public record SesionDto(
    string Id,
    int ProyectoId,
    string? Titulo,
    DateTime Inicio,
    DateTime Fin,
    string? Rama,
    string? Entrada,
    int Prompts,
    int Llamadas,
    double CostoUsd,
    double? CostoReportadoUsd,
    int? LineasAgregadas,
    int? LineasEliminadas);

public record CambiosDiaDto(DateOnly Dia, int ProyectoId, int Cambios);

public record ProyectoDto(
    int Id,
    string Clave,
    string Nombre,
    string? Ruta,
    int Sesiones,
    double CostoUsd,
    DateTime? UltimaActividad);
