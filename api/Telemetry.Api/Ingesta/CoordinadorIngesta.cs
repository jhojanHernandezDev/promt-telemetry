namespace Telemetry.Api.Ingesta;

/// <summary>Garantiza una sola importación a la vez (la periódica y la manual comparten el candado).</summary>
public class CoordinadorIngesta(IServiceScopeFactory scopes)
{
    private readonly SemaphoreSlim _candado = new(1, 1);
    private volatile ResultadoIngesta? _ultimo;

    public ResultadoIngesta? Ultimo => _ultimo;
    public bool EnCurso => _candado.CurrentCount == 0;

    /// <summary>Ejecuta la importación; devuelve null si ya había una en curso.</summary>
    public async Task<ResultadoIngesta?> EjecutarAsync(CancellationToken ct)
    {
        if (!await _candado.WaitAsync(0, ct)) return null;
        try
        {
            var r = new ResultadoIngesta { Inicio = DateTime.UtcNow };
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ImportadorClaudeCode>().ImportarAsync(r, ct);
            await scope.ServiceProvider.GetRequiredService<ImportadorCambios>().ImportarAsync(r, ct);
            r.Fin = DateTime.UtcNow;
            _ultimo = r;
            return r;
        }
        finally
        {
            _candado.Release();
        }
    }
}
