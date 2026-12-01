using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Telemetry.Api.Data;
using Telemetry.Api.Metricas;

namespace Telemetry.Api.Controllers;

[ApiController]
[Route("api/proyectos")]
public class ProyectosController(TelemetriaContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<ProyectoDto>> Listar(CancellationToken ct)
    {
        var proyectos = await db.Proyectos.AsNoTracking().ToListAsync(ct);

        // Pocas sesiones por proyecto: se agrupan en memoria (evita Max sobre fechas en SQLite).
        var sesiones = (await db.Sesiones.Select(s => new { s.ProyectoId, s.Fin }).ToListAsync(ct))
            .GroupBy(s => s.ProyectoId)
            .ToDictionary(g => g.Key, g => (Total: g.Count(), Ultima: g.Max(s => s.Fin)));

        var costos = await db.Llamadas
            .GroupBy(l => l.ProyectoId)
            .Select(g => new { Id = g.Key, Costo = g.Sum(x => x.CostoUsd) })
            .ToDictionaryAsync(x => x.Id, x => x.Costo, ct);

        return proyectos
            .Select(p =>
            {
                var tiene = sesiones.TryGetValue(p.Id, out var s);
                return new ProyectoDto(p.Id, p.Clave, p.Nombre, p.Ruta,
                    tiene ? s.Total : 0, costos.GetValueOrDefault(p.Id), tiene ? s.Ultima : null);
            })
            .OrderByDescending(p => p.UltimaActividad)
            .ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProyectoDto>> Obtener(int id, CancellationToken ct)
    {
        var p = await db.Proyectos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return NotFound();

        var fines = await db.Sesiones.Where(s => s.ProyectoId == id).Select(s => s.Fin).ToListAsync(ct);
        var costo = await db.Llamadas.Where(l => l.ProyectoId == id).SumAsync(l => l.CostoUsd, ct);
        return new ProyectoDto(p.Id, p.Clave, p.Nombre, p.Ruta, fines.Count, costo, fines.Count == 0 ? null : fines.Max());
    }
}
