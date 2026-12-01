using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telemetry.Api.Data;
using Telemetry.Api.Ingesta;
using Telemetry.Api.Metricas;

namespace Telemetry.Api.Controllers;

[ApiController]
[Route("api/metricas")]
public class MetricasController(TelemetriaContext db, IOptions<OpcionesIngesta> opciones) : ControllerBase
{
    private static readonly string[] HerramientasEdicion = ["Edit", "Write", "MultiEdit", "NotebookEdit"];

    /// <summary>Totales del periodo (todos los proyectos o uno).</summary>
    [HttpGet("resumen")]
    public async Task<ResumenDto> Resumen([FromQuery] FiltroMetricas f, CancellationToken ct)
    {
        var t = await db.Llamadas.Filtrar(f)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Llamadas = g.Count(),
                Costo = g.Sum(x => x.CostoUsd),
                Entrada = g.Sum(x => x.TokensEntrada),
                Salida = g.Sum(x => x.TokensSalida),
                Razonamiento = g.Sum(x => x.TokensRazonamiento),
                Lectura = g.Sum(x => x.CacheLectura),
                Escritura = g.Sum(x => x.CacheEscritura5m + x.CacheEscritura1h),
                Busquedas = g.Sum(x => x.BusquedasWeb),
            })
            .FirstOrDefaultAsync(ct);

        var s = await db.Sesiones.Filtrar(f)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Costo = g.Sum(x => x.CostoReportadoUsd ?? 0),
                Agregadas = g.Sum(x => x.LineasAgregadas ?? 0),
                Eliminadas = g.Sum(x => x.LineasEliminadas ?? 0),
            })
            .FirstOrDefaultAsync(ct);

        var prompts = await db.Prompts.Filtrar(f).CountAsync(ct);
        var herramientas = await db.Herramientas.Filtrar(f).CountAsync(ct);
        var cambios = await db.Cambios.Filtrar(f).CountAsync(ct);
        var dias = await db.Llamadas.Filtrar(f).Select(x => x.Dia).Distinct().CountAsync(ct);

        long entrada = t?.Entrada ?? 0, lectura = t?.Lectura ?? 0, escritura = t?.Escritura ?? 0;
        var entradaTotal = entrada + lectura + escritura;

        return new ResumenDto(
            CostoUsd: t?.Costo ?? 0,
            CostoReportadoUsd: s?.Costo ?? 0,
            Sesiones: s?.Total ?? 0,
            Prompts: prompts,
            Llamadas: t?.Llamadas ?? 0,
            TokensEntrada: entrada,
            TokensSalida: t?.Salida ?? 0,
            TokensRazonamiento: t?.Razonamiento ?? 0,
            CacheLectura: lectura,
            CacheEscritura: escritura,
            PorcentajeCache: entradaTotal == 0 ? 0 : (double)lectura / entradaTotal,
            BusquedasWeb: t?.Busquedas ?? 0,
            UsosHerramientas: herramientas,
            CambiosRegistrados: cambios,
            LineasAgregadas: s?.Agregadas ?? 0,
            LineasEliminadas: s?.Eliminadas ?? 0,
            DiasActivos: dias);
    }

    /// <summary>Costo, tokens y prompts por día y proyecto.</summary>
    [HttpGet("diario")]
    public async Task<List<DiaProyectoDto>> Diario([FromQuery] FiltroMetricas f, CancellationToken ct)
    {
        var llamadas = await db.Llamadas.Filtrar(f)
            .GroupBy(x => new { x.Dia, x.ProyectoId })
            .Select(g => new
            {
                g.Key.Dia,
                g.Key.ProyectoId,
                Costo = g.Sum(x => x.CostoUsd),
                Llamadas = g.Count(),
                Salida = g.Sum(x => x.TokensSalida),
                EntradaTotal = g.Sum(x => x.TokensEntrada + x.CacheLectura + x.CacheEscritura5m + x.CacheEscritura1h),
                Entrada = g.Sum(x => x.TokensEntrada),
                Lectura = g.Sum(x => x.CacheLectura),
                Escritura = g.Sum(x => x.CacheEscritura5m + x.CacheEscritura1h),
            })
            .ToListAsync(ct);

        var prompts = (await db.Prompts.Filtrar(f)
                .GroupBy(x => new { x.Dia, x.ProyectoId })
                .Select(g => new { g.Key.Dia, g.Key.ProyectoId, Total = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(x => (x.Dia, x.ProyectoId), x => x.Total);

        var resultado = llamadas
            .Select(l => new DiaProyectoDto(l.Dia, l.ProyectoId, l.Costo, l.Llamadas, l.Salida, l.EntradaTotal,
                prompts.GetValueOrDefault((l.Dia, l.ProyectoId)), l.Entrada, l.Lectura, l.Escritura))
            .ToList();

        // Días con prompts pero sin respuestas registradas (p. ej. sesión interrumpida).
        var conLlamadas = llamadas.Select(l => (l.Dia, l.ProyectoId)).ToHashSet();
        resultado.AddRange(prompts.Where(p => !conLlamadas.Contains(p.Key))
            .Select(p => new DiaProyectoDto(p.Key.Dia, p.Key.ProyectoId, 0, 0, 0, 0, p.Value, 0, 0, 0)));

        return resultado.OrderBy(d => d.Dia).ThenBy(d => d.ProyectoId).ToList();
    }

    /// <summary>Prompts y respuestas por día de la semana y hora local (mapa de calor).</summary>
    [HttpGet("actividad")]
    public async Task<List<ActividadDto>> Actividad([FromQuery] FiltroMetricas f, CancellationToken ct)
    {
        var zona = opciones.Value.ResolverZona();
        var prompts = await db.Prompts.Filtrar(f).Select(p => p.Fecha).ToListAsync(ct);
        var respuestas = await db.Llamadas.Filtrar(f).Select(l => l.Fecha).ToListAsync(ct);

        (int Dia, int Hora) Celda(DateTime utc)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zona);
            return ((int)local.DayOfWeek, local.Hour);
        }

        var conteoPrompts = prompts.GroupBy(Celda).ToDictionary(g => g.Key, g => g.Count());
        var conteoRespuestas = respuestas.GroupBy(Celda).ToDictionary(g => g.Key, g => g.Count());

        return conteoPrompts.Keys.Union(conteoRespuestas.Keys)
            .OrderBy(k => k.Dia).ThenBy(k => k.Hora)
            .Select(k => new ActividadDto(k.Dia, k.Hora, conteoPrompts.GetValueOrDefault(k), conteoRespuestas.GetValueOrDefault(k)))
            .ToList();
    }

    [HttpGet("modelos")]
    public async Task<List<ModeloDto>> Modelos([FromQuery] FiltroMetricas f, CancellationToken ct)
    {
        var filas = await db.Llamadas.Filtrar(f)
            .GroupBy(x => x.Modelo)
            .Select(g => new ModeloDto(
                g.Key,
                g.Count(),
                g.Sum(x => x.CostoUsd),
                g.Sum(x => x.TokensSalida),
                g.Sum(x => x.TokensEntrada + x.CacheLectura + x.CacheEscritura5m + x.CacheEscritura1h)))
            .ToListAsync(ct);
        return filas.OrderByDescending(m => m.CostoUsd).ToList();
    }

    /// <summary>Herramientas más usadas (Edit, Bash, Read…).</summary>
    [HttpGet("herramientas")]
    public async Task<List<ConteoDto>> Herramientas([FromQuery] FiltroMetricas f, [FromQuery] int top = 15, CancellationToken ct = default)
    {
        return await db.Herramientas.Filtrar(f)
            .GroupBy(x => x.Herramienta)
            .OrderByDescending(g => g.Count())
            .Take(Math.Clamp(top, 1, 100))
            .Select(g => new ConteoDto(g.Key, g.Count()))
            .ToListAsync(ct);
    }

    /// <summary>Archivos con más ediciones de la IA (Edit, Write, MultiEdit, NotebookEdit).</summary>
    [HttpGet("archivos")]
    public async Task<List<ArchivoDto>> Archivos([FromQuery] FiltroMetricas f, [FromQuery] int top = 15, CancellationToken ct = default)
    {
        return await db.Herramientas.Filtrar(f)
            .Where(x => x.Archivo != null && HerramientasEdicion.Contains(x.Herramienta))
            .GroupBy(x => new { x.ProyectoId, x.Archivo })
            .OrderByDescending(g => g.Count())
            .Take(Math.Clamp(top, 1, 100))
            .Select(g => new ArchivoDto(g.Key.ProyectoId, g.Key.Archivo!, g.Count()))
            .ToListAsync(ct);
    }

    /// <summary>Ediciones de la IA agrupadas por carpeta de primer nivel del proyecto (p. ej. back, front, docs).</summary>
    [HttpGet("carpetas")]
    public async Task<List<ConteoDto>> Carpetas([FromQuery] FiltroMetricas f, [FromQuery] int top = 12, CancellationToken ct = default)
    {
        var archivos = await db.Herramientas.Filtrar(f)
            .Where(x => x.Archivo != null && HerramientasEdicion.Contains(x.Herramienta))
            .Select(x => x.Archivo!)
            .ToListAsync(ct);

        return archivos
            .GroupBy(CarpetaPrincipal)
            .Select(g => new ConteoDto(g.Key, g.Count()))
            .OrderByDescending(c => c.Total)
            .Take(Math.Clamp(top, 1, 50))
            .ToList();
    }

    /// <summary>Primer segmento de una ruta relativa; las absolutas quedaron fuera del proyecto.</summary>
    private static string CarpetaPrincipal(string archivo)
    {
        if ((archivo.Length >= 2 && archivo[1] == ':') || archivo.StartsWith('/')) return "(fuera del proyecto)";
        var i = archivo.IndexOf('/');
        return i < 0 ? "(raíz)" : archivo[..i];
    }

    /// <summary>Sesiones más recientes con su costo y actividad.</summary>
    [HttpGet("sesiones")]
    public async Task<List<SesionDto>> Sesiones([FromQuery] FiltroMetricas f, [FromQuery] int top = 50, CancellationToken ct = default)
    {
        var sesiones = await db.Sesiones.Filtrar(f).AsNoTracking()
            .OrderByDescending(s => s.Inicio)
            .Take(Math.Clamp(top, 1, 500))
            .ToListAsync(ct);
        var ids = sesiones.Select(s => s.Id).ToList();

        var llamadas = await db.Llamadas.Where(l => ids.Contains(l.SesionId))
            .GroupBy(l => l.SesionId)
            .Select(g => new { Id = g.Key, Total = g.Count(), Costo = g.Sum(x => x.CostoUsd) })
            .ToDictionaryAsync(x => x.Id, ct);
        var prompts = await db.Prompts.Where(p => ids.Contains(p.SesionId))
            .GroupBy(p => p.SesionId)
            .Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

        return sesiones.Select(s =>
        {
            llamadas.TryGetValue(s.Id, out var l);
            return new SesionDto(s.Id, s.ProyectoId, s.Titulo, s.Inicio, s.Fin, s.Rama, s.Entrada,
                prompts.GetValueOrDefault(s.Id), l?.Total ?? 0, l?.Costo ?? 0,
                s.CostoReportadoUsd, s.LineasAgregadas, s.LineasEliminadas);
        }).ToList();
    }

    /// <summary>Cambios numerados por el hook PostToolUse (cambios.log), por día.</summary>
    [HttpGet("cambios")]
    public async Task<List<CambiosDiaDto>> Cambios([FromQuery] FiltroMetricas f, CancellationToken ct)
    {
        return await db.Cambios.Filtrar(f)
            .GroupBy(x => new { x.Dia, x.ProyectoId })
            .OrderBy(g => g.Key.Dia)
            .Select(g => new CambiosDiaDto(g.Key.Dia, g.Key.ProyectoId, g.Count()))
            .ToListAsync(ct);
    }
}
