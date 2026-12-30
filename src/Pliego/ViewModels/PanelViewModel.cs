using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using Pliego.Nucleo;
using Pliego.Sistema;

namespace Pliego.ViewModels;

public sealed record ElementoViewModel(Entrada Entrada, ImageSource? Icono)
{
    public string Nombre => Entrada.Nombre;
    public string Detalle => Entrada.EsAcceso
        ? $"Acceso (Git)  ·  {Entrada.Destino}"
        : (Entrada.EsCarpeta ? "Carpeta  ·  " : "") + $"{Tamano(Entrada.Tamano)}  ·  {Entrada.Fecha:dd/MM/yyyy HH:mm}";

    public static string Tamano(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.##} GB"
    };
}

/// <summary>Lo que enseña el panel. No conoce la ventana.</summary>
public sealed class PanelViewModel(Almacen almacen, Boveda boveda) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<ElementoViewModel> Elementos { get; } = [];
    public string Resumen { get; private set; } = "";
    public bool Vacio => Elementos.Count == 0;
    public bool HayPin => boveda.Existe;
    public string Nota => boveda.Existe
        ? "Cifrado. Lo que abras va en solo lectura."
        : "Sin cifrar: la carpeta solo está oculta.";

    public void Recargar()
    {
        Elementos.Clear();
        foreach (var e in almacen.Listar())
            Elementos.Add(new ElementoViewModel(e, Native.IconoDe(e.Nombre, e.EsCarpeta)));

        var total = Elementos.Sum(x => x.Entrada.Tamano);
        Resumen = Elementos.Count switch
        {
            0 => "Nada guardado",
            1 => $"1 guardado  ·  {ElementoViewModel.Tamano(total)}",
            var n => $"{n} guardados  ·  {ElementoViewModel.Tamano(total)}"
        };
        // Cadena vacía = "ha cambiado todo"
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    }
}
