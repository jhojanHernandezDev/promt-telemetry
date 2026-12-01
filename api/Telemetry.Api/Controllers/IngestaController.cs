using Microsoft.AspNetCore.Mvc;
using Telemetry.Api.Ingesta;

namespace Telemetry.Api.Controllers;

[ApiController]
[Route("api/ingesta")]
public class IngestaController(CoordinadorIngesta coordinador, IHostApplicationLifetime vida) : ControllerBase
{
    public record EstadoIngestaDto(bool EnCurso, ResultadoIngesta? Ultimo);

    [HttpGet]
    public EstadoIngestaDto Estado() => new(coordinador.EnCurso, coordinador.Ultimo);

    /// <summary>Importa ahora. Usa el token de la aplicación: cerrar la pestaña no corta la importación.</summary>
    [HttpPost]
    public async Task<ActionResult<ResultadoIngesta>> Ejecutar()
    {
        var r = await coordinador.EjecutarAsync(vida.ApplicationStopping);
        if (r is null) return Conflict(new { mensaje = "Ya hay una importación en curso." });
        return r;
    }
}
