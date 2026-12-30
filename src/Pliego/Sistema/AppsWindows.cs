using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pliego.Sistema;

/// <summary>
/// La carpeta virtual "shell:AppsFolder" de Windows: la lista de apps del menú Inicio.
/// Sirve igual para programas normales y de la Microsoft Store.
/// </summary>
internal static class AppsWindows
{
    private const string Carpeta = @"shell:AppsFolder\";

    [StructLayout(LayoutKind.Sequential)]
    private struct Medida { public int Ancho, Alto; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(Medida medida, int opciones, out IntPtr mapa);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string ruta, IntPtr contexto, [In] ref Guid interfaz,
                                                          [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr objeto);

    private static IShellItemImageFactory? Buscar(string id)
    {
        var interfaz = typeof(IShellItemImageFactory).GUID;
        return SHCreateItemFromParsingName(Carpeta + id, IntPtr.Zero, ref interfaz, out var item) == 0 ? item : null;
    }

    public static bool Instalada(string id) => Buscar(id) is not null;

    public static ImageSource? Icono(string id)
    {
        if (Buscar(id) is not { } item) return null;
        const int MasGrandeVale = 0x1, SoloIcono = 0x4;
        if (item.GetImage(new Medida { Ancho = 64, Alto = 64 }, MasGrandeVale | SoloIcono, out var mapa) != 0) return null;
        try
        {
            var imagen = Imaging.CreateBitmapSourceFromHBitmap(mapa, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            imagen.Freeze();
            return imagen;
        }
        finally
        {
            DeleteObject(mapa);
        }
    }

    /// <summary>Todas las apps instaladas, ordenadas por nombre.</summary>
    public static List<(string Nombre, string Id)> Instaladas()
    {
        var lista = new List<(string Nombre, string Id)>();
        var tipo = Type.GetTypeFromProgID("Shell.Application");
        if (tipo is null) return lista;
        dynamic shell = Activator.CreateInstance(tipo)!;
        foreach (var app in shell.NameSpace("shell:AppsFolder").Items())
        {
            string nombre = app.Name, id = app.Path;
            if (!nombre.StartsWith("Desinstalar", StringComparison.OrdinalIgnoreCase) &&
                !nombre.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase) &&
                !id.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                lista.Add((nombre, id));
        }
        return [.. lista.OrderBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static void Abrir(string id) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Carpeta}{id}\""))?.Dispose();

    public static void AbrirWeb(string direccion) =>
        Process.Start(new ProcessStartInfo(direccion) { UseShellExecute = true })?.Dispose();
}
