using Telemetry.Api.Data;

namespace Telemetry.Api.Metricas;

/// <summary>Filtro común por query string: ?desde=2026-11-01&amp;hasta=2026-11-30&amp;proyectoId=3 (fechas inclusivas).</summary>
public class FiltroMetricas
{
    public DateOnly? Desde { get; set; }
    public DateOnly? Hasta { get; set; }
    public int? ProyectoId { get; set; }
}

public static class FiltroMetricasExtensiones
{
    public static IQueryable<T> Filtrar<T>(this IQueryable<T> q, FiltroMetricas f) where T : class, IRegistroDiario
    {
        if (f.Desde is { } desde) q = q.Where(x => x.Dia >= desde);
        if (f.Hasta is { } hasta) q = q.Where(x => x.Dia <= hasta);
        if (f.ProyectoId is { } id) q = q.Where(x => x.ProyectoId == id);
        return q;
    }
}
