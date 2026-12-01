using Microsoft.EntityFrameworkCore;
using Telemetry.Api.Data;
using Telemetry.Api.Ingesta;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.Configure<OpcionesIngesta>(builder.Configuration.GetSection(OpcionesIngesta.Seccion));
builder.Services.AddDbContext<TelemetriaContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Telemetria")));

builder.Services.AddSingleton<CalculadoraCosto>();
builder.Services.AddScoped<ImportadorClaudeCode>();
builder.Services.AddScoped<ImportadorCambios>();
builder.Services.AddSingleton<CoordinadorIngesta>();
builder.Services.AddHostedService<IngestaPeriodica>();

var app = builder.Build();

// Fase 1: el esquema se crea al iniciar. Si el modelo cambia, borrar telemetria.db (se reimporta todo)
// o pasar a migraciones de EF.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TelemetriaContext>();
    db.Database.EnsureCreated();
    // WAL: el tablero puede leer mientras la ingesta escribe.
    db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();

app.Run();
