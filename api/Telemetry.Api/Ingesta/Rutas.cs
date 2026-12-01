using System.Text.RegularExpressions;

namespace Telemetry.Api.Ingesta;

internal static partial class Rutas
{
    private const string Worktrees = "/.claude/worktrees/";

    [GeneratedRegex("^/([a-zA-Z])(/|$)")]
    private static partial Regex RutaMsys();

    /// <summary>
    /// Forma única de una ruta: barras "/", sin barra final, "/c/x" (bash) → "C:/x" y unidad en mayúscula.
    /// Así "c:\PROYECTOS\ITM", "C:/PROYECTOS/ITM" y "/c/PROYECTOS/ITM" son la misma.
    /// </summary>
    public static string Normalizar(string ruta)
    {
        var n = ruta.Trim().Replace('\\', '/');
        n = RutaMsys().Replace(n, m => $"{char.ToUpperInvariant(m.Groups[1].Value[0])}:/");
        if (n.Length >= 2 && n[1] == ':') n = char.ToUpperInvariant(n[0]) + n[1..];
        return n.Length > 3 ? n.TrimEnd('/') : n;
    }

    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NoAlfanumerico();

    /// <summary>
    /// Carpeta de inicio de la sesión: el ancestro del cwd cuyo nombre codificado es la clave de la carpeta de
    /// ~/.claude/projects (Claude Code cambia todo lo que no es letra o número por "-": c:\PROYECTOS\ITM → c--PROYECTOS-ITM).
    /// Null si ningún ancestro coincide.
    /// </summary>
    public static string? CarpetaSegunClave(string cwd, string clave)
    {
        var actual = Normalizar(cwd);
        while (actual.Length > 0)
        {
            if (NoAlfanumerico().Replace(actual, "-").Equals(clave, StringComparison.OrdinalIgnoreCase)) return actual;
            var i = actual.LastIndexOf('/');
            if (i <= 0) return null;
            actual = actual[..i];
        }
        return null;
    }

    /// <summary>Raíz del proyecto: si el cwd es un worktree de Claude, la carpeta del repo que lo contiene.</summary>
    public static string RaizProyecto(string cwd)
    {
        var n = Normalizar(cwd);
        var i = n.IndexOf(Worktrees, StringComparison.OrdinalIgnoreCase);
        return (i >= 0 ? n[..i] : n).Replace('/', Path.DirectorySeparatorChar);
    }

    public static string NombreProyecto(string cwd)
    {
        var n = Normalizar(cwd);
        var esWorktree = n.Contains(Worktrees, StringComparison.OrdinalIgnoreCase);
        var nombre = Path.GetFileName(Normalizar(RaizProyecto(cwd)));
        if (string.IsNullOrEmpty(nombre)) nombre = n;
        return esWorktree ? $"{nombre} · worktree" : nombre;
    }

    /// <summary>true si <paramref name="ruta"/> está dentro de <paramref name="carpeta"/> (o es ella).</summary>
    public static bool EstaDentro(string ruta, string carpeta)
    {
        var r = Normalizar(ruta);
        var c = Normalizar(carpeta);
        return r.Equals(c, StringComparison.OrdinalIgnoreCase)
            || r.StartsWith(c + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Ruta normalizada y relativa a la raíz del proyecto cuando está dentro de ella.</summary>
    public static string RelativaAlProyecto(string ruta, string? raiz)
    {
        var r = Normalizar(ruta);
        if (raiz is null) return r;
        var baseRuta = Normalizar(raiz) + "/";
        return r.StartsWith(baseRuta, StringComparison.OrdinalIgnoreCase) ? r[baseRuta.Length..] : r;
    }
}
