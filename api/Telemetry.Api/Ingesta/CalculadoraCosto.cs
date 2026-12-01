using Microsoft.Extensions.Options;
using Telemetry.Api.Data;

namespace Telemetry.Api.Ingesta;

public class CalculadoraCosto(IOptions<OpcionesIngesta> opciones)
{
    private readonly OpcionesIngesta _op = opciones.Value;

    /// <summary>Precio del modelo: coincidencia exacta o la clave más larga que sea prefijo del id.</summary>
    public PrecioModelo? Buscar(string modelo)
    {
        if (_op.Precios.TryGetValue(modelo, out var exacto)) return exacto;
        return _op.Precios
            .Where(p => modelo.StartsWith(p.Key, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Key.Length)
            .Select(p => p.Value)
            .FirstOrDefault();
    }

    /// <summary>Costo en USD de una llamada; null si el modelo no tiene precio configurado.</summary>
    public double? Calcular(LlamadaModelo l)
    {
        var p = Buscar(l.Modelo);
        if (p is null) return null;

        // Los tokens de razonamiento ya vienen dentro de output_tokens: no se suman aparte.
        var costo = (l.TokensEntrada * p.Entrada
                   + l.TokensSalida * p.Salida
                   + l.CacheLectura * p.CacheLectura
                   + l.CacheEscritura5m * p.CacheEscritura5m
                   + l.CacheEscritura1h * p.CacheEscritura1h) / 1_000_000d;

        if (l.ModoRapido) costo *= _op.MultiplicadorModoRapido;
        return costo + l.BusquedasWeb * _op.CostoBusquedaWebUsd;
    }
}
