namespace Telemetry.Api.Ingesta;

public class ResultadoIngesta
{
    public DateTime Inicio { get; set; }
    public DateTime Fin { get; set; }
    public int Archivos { get; set; }
    public int LineasLeidas { get; set; }
    public int LineasInvalidas { get; set; }
    public int SesionesNuevas { get; set; }
    public int LlamadasNuevas { get; set; }
    public int HerramientasNuevas { get; set; }
    public int PromptsNuevos { get; set; }
    public int CambiosNuevos { get; set; }
    public int EventosNuevos { get; set; }
    /// <summary>Modelos sin precio en appsettings: sus llamadas quedan con costo 0.</summary>
    public HashSet<string> ModelosSinPrecio { get; set; } = new();
    public List<string> Errores { get; set; } = new();
}
