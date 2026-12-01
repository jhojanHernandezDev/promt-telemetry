using Microsoft.Extensions.Options;

namespace Telemetry.Api.Ingesta;

/// <summary>Importa al iniciar y luego cada IntervaloMinutos.</summary>
public class IngestaPeriodica(CoordinadorIngesta coordinador, IOptions<OpcionesIngesta> opciones, ILogger<IngestaPeriodica> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield(); // no bloquear el arranque de la API
        await EjecutarAsync(ct);

        var minutos = opciones.Value.IntervaloMinutos;
        if (minutos <= 0) return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutos));
        while (await timer.WaitForNextTickAsync(ct))
            await EjecutarAsync(ct);
    }

    private async Task EjecutarAsync(CancellationToken ct)
    {
        try
        {
            var r = await coordinador.EjecutarAsync(ct);
            if (r is null) return;
            log.LogInformation(
                "Ingesta: {Archivos} archivos, {Llamadas} llamadas, {Prompts} prompts, {Herr} herramientas, {Cambios} cambios nuevos; {Errores} errores",
                r.Archivos, r.LlamadasNuevas, r.PromptsNuevos, r.HerramientasNuevas, r.CambiosNuevos, r.Errores.Count);
            if (r.ModelosSinPrecio.Count > 0)
                log.LogWarning("Modelos sin precio en appsettings (costo 0): {Modelos}", string.Join(", ", r.ModelosSinPrecio));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            log.LogError(ex, "Falló la ingesta periódica");
        }
    }
}
