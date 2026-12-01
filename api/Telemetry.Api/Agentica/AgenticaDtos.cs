namespace Telemetry.Api.Agentica;

// Tokens estimados = caracteres / 4 (InventarioAgentico.CaracteresPorToken).

public record CategoriaHerramientaDto(string Categoria, int Usos, int Errores, long Tokens);

public record DetalleHerramientaDto(string Categoria, string Nombre, int Usos, int Errores, long TokensPromedio, long TokensTotales);

public record CategoriaContextoDto(string Categoria, int Eventos, int Sesiones, long Tokens, long TokensPorSesion);

public record ConteoTokensDto(string Nombre, int Total, long Tokens);

/// <summary>Uso de una categoría de herramientas en un día.</summary>
public record HerramientaDiaDto(DateOnly Dia, string Categoria, int Usos, int Errores, long Tokens);

/// <summary>Tokens que una categoría de contexto metió en un día.</summary>
public record ContextoDiaDto(DateOnly Dia, string Categoria, long Tokens);

public record SesionContextoDto(
    string Id,
    int ProyectoId,
    string? Titulo,
    DateTime Inicio,
    int Llamadas,
    long ContextoInicial, // tokens de entrada de la primera respuesta (lo que Claude carga antes de trabajar)
    long ContextoMaximo,
    int Compactaciones,
    int UsosHerramientas);

public record TotalesAgenticosDto(
    int Sesiones,
    int UsosHerramientas,
    int Errores,
    int InvocacionesSkill,
    int InvocacionesSubagente,
    int UsosMcp,
    int Compactaciones,
    long ContextoInicialPromedio,
    long TokensAntesDeCompactarPromedio);

public record ResumenAgenticoDto(
    TotalesAgenticosDto Totales,
    List<CategoriaHerramientaDto> Categorias,
    List<DetalleHerramientaDto> Detalle,
    List<CategoriaContextoDto> Contexto,
    List<ConteoTokensDto> Hooks,
    List<ConteoTokensDto> Comandos,
    List<SesionContextoDto> Sesiones,
    List<HerramientaDiaDto> HerramientasDiarias,
    List<ContextoDiaDto> ContextoDiario);

public record ElementoUsoDto(
    string Tipo,
    string Nombre,
    string Ruta,
    int Tokens,
    bool SiempreCargado,
    string? Descripcion,
    string? Evento,
    int Usos,
    DateTime? UltimoUso);
