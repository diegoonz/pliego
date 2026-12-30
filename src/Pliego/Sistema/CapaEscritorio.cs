using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Pliego.Sistema;

/// <summary>
/// "Pega" una ventana al escritorio, como si fuera parte del fondo de pantalla:
/// <list type="bullet">
/// <item>Normalmente vive justo encima del fondo y de los iconos, y por debajo de TODAS las ventanas:
///       cualquier programa que abras la tapa.</item>
/// <item>Cuando el escritorio pasa al frente (Win+D, «Mostrar escritorio»), Windows sube el escritorio por
///       encima de todo; entonces la ventana se pone delante un momento para seguir viéndose. En cuanto
///       activas otro programa, vuelve abajo.</item>
/// </list>
/// Cómo lo hace: (1) intercepta WM_WINDOWPOSCHANGING, el mensaje que Windows manda ANTES de mover la
/// ventana en el orden Z, y cambia «dónde ponerla»; (2) escucha con SetWinEventHook qué ventana pasa a
/// primer plano.
/// </summary>
internal sealed class CapaEscritorio : IDisposable
{
    private readonly Window _ventana;
    private readonly WinEventProc _alCambiarPrimerPlano; // guardado en un campo: si el GC lo recoge, Windows llamaría a la nada
    private readonly DispatcherTimer _revision = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly uint _miProceso = (uint)Environment.ProcessId;
    private IntPtr _hwnd;
    private HwndSource? _fuente;
    private IntPtr _gancho;
    private bool _alFrente;

    public CapaEscritorio(Window ventana)
    {
        _ventana = ventana;
        _alCambiarPrimerPlano = (_, _, _, _, _, _, _) => Revisar();
        _revision.Tick += (_, _) => Revisar(); // red de seguridad por si se pierde algún aviso
    }

    public bool Activa { get; private set; }

    public void Activar()
    {
        if (Activa) return;
        Activa = true;
        _ventana.Topmost = false;
        _hwnd = new WindowInteropHelper(_ventana).EnsureHandle();
        _fuente = HwndSource.FromHwnd(_hwnd);
        _fuente?.AddHook(Filtro);
        _gancho = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
                                  _alCambiarPrimerPlano, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        _revision.Start();
        _alFrente = EscritorioDelante();
        Hundir();
    }

    public void Desactivar()
    {
        if (!Activa) return;
        Activa = false;
        _revision.Stop();
        if (_gancho != IntPtr.Zero) UnhookWinEvent(_gancho);
        _gancho = IntPtr.Zero;
        _fuente?.RemoveHook(Filtro);
        _fuente = null;
        _alFrente = false;
        _ventana.Topmost = true; // vuelve al modo flotante de siempre
    }

    public void Dispose() => Desactivar();

    // ---------- decidir dónde va ----------

    private void Revisar()
    {
        if (!Activa) return;
        var delante = EscritorioDelante();
        if (delante == _alFrente) return; // sin cambios: no tocar el orden Z cada segundo
        _alFrente = delante;
        Hundir();
    }

    /// <summary>Recoloca la ventana en el orden Z según el estado actual.</summary>
    private void Hundir()
    {
        const uint Flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        if (_alFrente)
        {
            SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, Flags);
            return;
        }
        // Si estaba "siempre encima", hay que quitárselo primero
        if ((GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0)
            SetWindowPos(_hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, Flags);
        SetWindowPos(_hwnd, JustoEncimaDelFondo(), 0, 0, 0, 0, Flags);
    }

    /// <summary>
    /// La ventana debajo de la cual hay que colocarse para quedar justo encima del escritorio.
    /// Abajo del todo del orden Z están las ventanas del escritorio («Progman» y alguna «WorkerW» con
    /// el fondo y los iconos). Se sube desde el fondo saltándolas y se devuelve la primera que no lo es.
    /// </summary>
    private IntPtr JustoEncimaDelFondo()
    {
        // Se parte de Progman (que nunca es "siempre encima"): si se partiera de nuestra ventana mientras aún
        // es topmost, Windows devolvería la última de las ventanas topmost, no la del fondo
        var progman = FindWindow("Progman", null);
        var abajo = GetWindow(progman != IntPtr.Zero ? progman : _hwnd, GW_HWNDLAST);
        for (var h = abajo; h != IntPtr.Zero; h = GetWindow(h, GW_HWNDPREV))
        {
            if (h == _hwnd || EsEscritorio(h)) continue;
            return h;
        }
        return HWND_BOTTOM;
    }

    /// <summary>
    /// true si el escritorio está delante de verdad (Win+D o todo minimizado), no solo porque
    /// hayas hecho clic en un hueco del fondo con ventanas abiertas encima.
    /// </summary>
    private bool EscritorioDelante()
    {
        var primerPlano = GetForegroundWindow();
        if (primerPlano == IntPtr.Zero) return _alFrente;
        GetWindowThreadProcessId(primerPlano, out var proceso);
        if (proceso == _miProceso) return _alFrente; // has pulsado la mascota o su panel: no cambiar nada
        if (!EsEscritorio(primerPlano)) return false;

        // Con Win+D, Windows sube el escritorio por encima de los programas. Si encima de él queda
        // alguna ventana normal visible, es que solo has hecho clic en el fondo.
        for (var h = GetWindow(primerPlano, GW_HWNDPREV); h != IntPtr.Zero; h = GetWindow(h, GW_HWNDPREV))
            if (TapaElEscritorio(h)) return false;
        return true;
    }

    private bool TapaElEscritorio(IntPtr h)
    {
        if (!IsWindowVisible(h) || IsIconic(h) || EsEscritorio(h)) return false;
        var estilo = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
        if ((estilo & (WS_EX_TOPMOST | WS_EX_TOOLWINDOW)) != 0) return false; // barra de tareas, avisos…
        GetWindowThreadProcessId(h, out var proceso);
        if (proceso == _miProceso) return false;
        // Las apps de la Store suspendidas o de otro escritorio virtual están "ocultas" (cloaked)
        if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out var oculta, sizeof(int)) == 0 && oculta != 0) return false;
        return GetWindowRect(h, out var r) && r.Derecha - r.Izquierda > 1 && r.Abajo - r.Arriba > 1;
    }

    private static bool EsEscritorio(IntPtr h)
    {
        var clase = new StringBuilder(32);
        GetClassName(h, clase, clase.Capacity);
        var nombre = clase.ToString();
        return nombre is "Progman" or "WorkerW";
    }

    // ---------- el gancho de mensajes de la ventana ----------

    private IntPtr Filtro(IntPtr hwnd, int mensaje, IntPtr wParam, IntPtr lParam, ref bool atendido)
    {
        if (mensaje != WM_WINDOWPOSCHANGING || !Activa) return IntPtr.Zero;
        var pos = Marshal.PtrToStructure<PosVentana>(lParam);
        if ((pos.Flags & SWP_NOZORDER) != 0) return IntPtr.Zero; // solo se mueve o cambia de tamaño
        // Alguien (Windows al hacer clic, WPF al mostrarla…) quiere subirla: se cambia el destino
        var destino = _alFrente ? HWND_TOPMOST : JustoEncimaDelFondo();
        if (pos.InsertarDespuesDe == destino) return IntPtr.Zero;
        pos.InsertarDespuesDe = destino;
        Marshal.StructureToPtr(pos, lParam, false);
        return IntPtr.Zero;
    }

    // ---------- API de Windows ----------

    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    private const uint GW_HWNDLAST = 1, GW_HWNDPREV = 3;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x3, WINEVENT_OUTOFCONTEXT = 0x0, WINEVENT_SKIPOWNPROCESS = 0x2;
    private const int DWMWA_CLOAKED = 14;
    private static readonly IntPtr HWND_BOTTOM = new(1), HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);

    [StructLayout(LayoutKind.Sequential)]
    private struct PosVentana
    {
        public IntPtr Ventana, InsertarDespuesDe;
        public int X, Y, Ancho, Alto;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Izquierda, Arriba, Derecha, Abajo; }

    private delegate void WinEventProc(IntPtr gancho, uint evento, IntPtr ventana, int objeto, int hijo, uint hilo, uint tiempo);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr modulo, WinEventProc funcion, uint proceso, uint hilo, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr gancho);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr ventana, IntPtr despuesDe, int x, int y, int ancho, int alto, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr ventana, uint relacion);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? clase, string? titulo);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr ventana, out uint proceso);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr ventana);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr ventana);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr ventana, out Rect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr ventana, StringBuilder clase, int maximo);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr ventana, int indice);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr ventana, int atributo, out int valor, int tamano);
}
