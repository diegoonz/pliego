using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pliego.Sistema;

/// <summary>Todo el P/Invoke (llamadas a la API de Windows) en un solo sitio.</summary>
internal static class Native
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr ventana, int indice);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr ventana, int indice, IntPtr valor);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr ventana, int id, uint modificadores, uint tecla);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr ventana, int id);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr ventana);

    [StructLayout(LayoutKind.Sequential)]
    private struct Punto { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Punto punto);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct InfoArchivo
    {
        public IntPtr Icono;
        public int Indice;
        public uint Atributos;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Nombre;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Tipo;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string ruta, uint atributos, ref InfoArchivo info, uint tamano, uint opciones);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icono);

    /// <summary>Una ventana "de herramientas" no sale en Alt+Tab.</summary>
    public static void OcultarDeAltTab(Window ventana)
    {
        var h = new WindowInteropHelper(ventana).Handle;
        var estilo = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(h, GWL_EXSTYLE, new IntPtr(estilo | WS_EX_TOOLWINDOW));
    }

    /// <summary>Posición del ratón en píxeles de pantalla, aunque no esté sobre nuestras ventanas.</summary>
    public static Point Raton() => GetCursorPos(out var p) ? new Point(p.X, p.Y) : default;

    private static readonly Dictionary<string, ImageSource?> Iconos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Icono que usa Windows para esa extensión, o el de carpeta (no necesita que exista).</summary>
    public static ImageSource? IconoDe(string nombre, bool carpeta = false)
    {
        var extension = carpeta ? "<carpeta>" : Path.GetExtension(nombre);
        if (Iconos.TryGetValue(extension, out var guardado)) return guardado;

        const uint SHGFI_ICON = 0x100, SHGFI_USEFILEATTRIBUTES = 0x10, FILE_ATTRIBUTE_NORMAL = 0x80, FILE_ATTRIBUTE_DIRECTORY = 0x10;
        var info = new InfoArchivo();
        SHGetFileInfo(carpeta ? "carpeta" : "x" + extension, carpeta ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL, ref info,
                      (uint)Marshal.SizeOf<InfoArchivo>(), SHGFI_ICON | SHGFI_USEFILEATTRIBUTES);
        ImageSource? imagen = null;
        if (info.Icono != IntPtr.Zero)
        {
            imagen = Imaging.CreateBitmapSourceFromHIcon(info.Icono, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            imagen.Freeze();
            DestroyIcon(info.Icono);
        }
        return Iconos[extension] = imagen;
    }
}
