using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telemetry.Api.Data;

namespace Telemetry.Api.Ingesta;

/// <summary>
/// Lee &lt;proyecto&gt;/.claude/state/cambios.log, que escribe el hook PostToolUse:
/// "NM-001	2026-11-29 22:34:16	Write	c:/ruta/archivo" (hora local del equipo).
/// </summary>
public class ImportadorCambios(TelemetriaContext db, IOptions<OpcionesIngesta> opciones, ILogger<ImportadorCambios> log)
{
    public async Task ImportarAsync(ResultadoIngesta r, CancellationToken ct)
    {
        var zona = opciones.Value.ResolverZona();
        var proyectos = (await db.Proyectos.AsNoTracking().Where(p => p.Ruta != null).ToListAsync(ct))
            .GroupBy(p => p.Ruta!, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(p => p.Id).First()); // dos claves con la misma ruta: el log se cuenta una vez

        foreach (var p in proyectos)
        {
            ct.ThrowIfCancellationRequested();
            var ruta = Path.Combine(p.Ruta!, ".claude", "state", "cambios.log");
            if (!File.Exists(ruta)) continue;

            try
            {
                string contenido;
                await using (var fs = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                    contenido = await sr.ReadToEndAsync(ct);

                var existentes = (await db.Cambios.Where(c => c.ProyectoId == p.Id)
                        .Select(c => new { c.Codigo, c.Fecha }).ToListAsync(ct))
                    .Select(c => (c.Codigo, DateTime.SpecifyKind(c.Fecha, DateTimeKind.Utc)))
                    .ToHashSet();

                foreach (var linea in contenido.Split('\n'))
                {
                    var partes = linea.TrimEnd('\r').Split('\t');
                    if (partes.Length < 4) continue;
                    if (!DateTime.TryParseExact(partes[1], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out var local)) continue;

                    DateTime utc;
                    try { utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zona); }
                    catch (ArgumentException) { continue; } // hora inexistente por cambio de horario

                    if (!existentes.Add((partes[0], utc))) continue;
                    db.Cambios.Add(new CambioRegistrado
                    {
                        ProyectoId = p.Id,
                        Codigo = partes[0],
                        Fecha = utc,
                        Dia = DateOnly.FromDateTime(local),
                        Herramienta = partes[2],
                        Archivo = Rutas.RelativaAlProyecto(partes[3], p.Ruta),
                    });
                    r.CambiosNuevos++;
                }

                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Error importando {Archivo}", ruta);
                r.Errores.Add($"{ruta}: {ex.Message}");
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }
}
