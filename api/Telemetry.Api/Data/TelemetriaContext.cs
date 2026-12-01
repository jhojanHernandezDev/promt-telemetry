using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Telemetry.Api.Data;

public class TelemetriaContext(DbContextOptions<TelemetriaContext> options) : DbContext(options)
{
    public DbSet<Proyecto> Proyectos => Set<Proyecto>();
    public DbSet<Sesion> Sesiones => Set<Sesion>();
    public DbSet<LlamadaModelo> Llamadas => Set<LlamadaModelo>();
    public DbSet<UsoHerramienta> Herramientas => Set<UsoHerramienta>();
    public DbSet<Prompt> Prompts => Set<Prompt>();
    public DbSet<CambioRegistrado> Cambios => Set<CambioRegistrado>();
    public DbSet<EventoContexto> EventosContexto => Set<EventoContexto>();
    public DbSet<EstadoArchivo> EstadosArchivo => Set<EstadoArchivo>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Proyecto>(e =>
        {
            e.HasIndex(x => x.Clave).IsUnique();
        });

        b.Entity<Sesion>(e =>
        {
            e.HasIndex(x => new { x.ProyectoId, x.Dia });
        });

        b.Entity<LlamadaModelo>(e =>
        {
            e.HasIndex(x => new { x.ProyectoId, x.Dia });
            e.HasIndex(x => x.SesionId);
        });

        b.Entity<UsoHerramienta>(e =>
        {
            e.HasIndex(x => new { x.ProyectoId, x.Dia });
            e.HasIndex(x => x.SesionId);
            e.HasIndex(x => new { x.Categoria, x.Detalle });
        });

        b.Entity<EventoContexto>(e =>
        {
            e.HasIndex(x => new { x.ProyectoId, x.Dia });
            e.HasIndex(x => x.SesionId);
            e.HasIndex(x => x.Categoria);
        });

        b.Entity<Prompt>(e =>
        {
            e.HasIndex(x => new { x.ProyectoId, x.Dia });
            e.HasIndex(x => x.SesionId);
        });

        b.Entity<CambioRegistrado>(e =>
        {
            // El log se numera por línea: si se borra, los códigos se repiten; la fecha los distingue.
            e.HasIndex(x => new { x.ProyectoId, x.Codigo, x.Fecha }).IsUnique();
        });

        b.Entity<EstadoArchivo>(e =>
        {
            e.HasKey(x => x.Ruta);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        // Todas las fechas se guardan en UTC; SQLite no guarda el Kind, se restituye al leer.
        c.Properties<DateTime>().HaveConversion<FechaUtcConverter>();
    }

    private sealed class FechaUtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
