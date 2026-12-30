using System.Windows.Media;
using Pliego.Nucleo;
using Pliego.Sistema;

namespace Pliego.ViewModels;

public sealed record AccesoViewModel(Programa Programa, ImageSource? Icono)
{
    public string Nombre => Programa.Nombre;
    public string Inicial => Programa.Nombre[..1].ToUpperInvariant();
}

public sealed record BloqueViewModel(string Titulo, IReadOnlyList<AccesoViewModel> Accesos)
{
    public bool Vacio => Accesos.Count == 0;
}

public static class ProgramasViewModel
{
    /// <summary>Los dos bloques, solo con lo que existe en este equipo.</summary>
    public static List<BloqueViewModel> Bloques(ListaProgramas lista)
    {
        var visibles = lista.Todos
            .Where(p => !p.EsApp || AppsWindows.Instalada(p.IdApp))
            .Select(p => new AccesoViewModel(p, p.EsApp ? AppsWindows.Icono(p.IdApp) : null))
            .ToList();

        // Un bloque escrito a mano que no conozcamos cae en el primero, para que no desaparezca
        string BloqueDe(AccesoViewModel a) =>
            ListaProgramas.Bloques.Contains(a.Programa.Bloque) ? a.Programa.Bloque : ListaProgramas.Ocio;

        return [.. ListaProgramas.Bloques.Select(b => new BloqueViewModel(b, [.. visibles.Where(a => BloqueDe(a) == b)]))];
    }
}
