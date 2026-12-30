using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Pliego.Sistema;

namespace Pliego.Vistas;

/// <summary>La ventana flotante: posición, ratón, soltar archivos, sueño y bocadillo.</summary>
public partial class MascotaWindow : Window
{
    private readonly DispatcherTimer _mirar = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly DispatcherTimer _salidaArrastre = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly DispatcherTimer _bocadillo = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Queue<string> _pendientes = new();
    private DateTime _ultimoUso = DateTime.Now;
    private Point? _pulsado;
    private int _turno;
    private readonly CapaEscritorio _capa;

    public MascotaWindow()
    {
        InitializeComponent();
        _capa = new CapaEscritorio(this);

        _mirar.Tick += (_, _) => Vigilar();
        _salidaArrastre.Tick += (_, _) => { _salidaArrastre.Stop(); Personaje.AbrirBoca(false); };
        _bocadillo.Tick += (_, _) => SiguienteAviso();
        BocadilloCuerpo.MouseLeftButtonUp += (_, _) => SiguienteAviso();

        Personaje.MouseEnter += (_, _) => Usada();
        Personaje.MouseLeftButtonDown += AlPulsar;
        Personaje.MouseMove += AlMover;
        Personaje.MouseLeftButtonUp += AlSoltarBoton;
        Personaje.MouseRightButtonUp += (_, e) => { e.Handled = true; Usada(); PideMenu?.Invoke(); };

        DragEnter += AlArrastrarEncima;
        DragOver += AlArrastrarEncima;
        DragLeave += (_, _) => _salidaArrastre.Start();
        Drop += AlDejarArchivos;
    }

    public event Action? Clic;
    public event Action? PideMenu;
    public event Action<Point>? Movida;
    public event Action<string[]>? ArchivosSoltados;

    public PliegoPersonaje Figura => Personaje;

    /// <summary>
    /// true: vive en el escritorio, por debajo de todas las ventanas (se ve al mostrar el escritorio).
    /// false: flota por encima de todo, como antes.
    /// </summary>
    public bool EnEscritorio
    {
        get => _capa.Activa;
        set
        {
            if (value) _capa.Activar();
            else _capa.Desactivar();
        }
    }
    public bool Presente { get; private set; }
    public TimeSpan DormirTras { get; set; } = TimeSpan.FromMinutes(3);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.OcultarDeAltTab(this);
    }

    public void PonerTamano(double ancho)
    {
        Width = ancho;
        Height = ancho * 290 / 240;
    }

    /// <summary>Coloca la ventana sin dejar que quede fuera de las pantallas.</summary>
    public void Colocar(double? x, double? y)
    {
        var zona = SystemParameters.WorkArea;
        var izq = SystemParameters.VirtualScreenLeft;
        var arriba = SystemParameters.VirtualScreenTop;
        Left = Math.Clamp(x ?? zona.Right - Width - 24, izq, izq + SystemParameters.VirtualScreenWidth - Width);
        // El aire de encima de la cabeza puede salirse por arriba
        Top = Math.Clamp(y ?? zona.Bottom - Height - 8, arriba - Height * 0.3, arriba + SystemParameters.VirtualScreenHeight - Height);
    }

    public void Mostrar()
    {
        if (Presente) return;
        Presente = true;
        var turno = ++_turno;
        Show();
        if (!EnEscritorio)
        {
            // Truco para que se ponga encima aunque otra ventana "siempre encima" se le haya adelantado
            Topmost = false;
            Topmost = true;
        }
        Personaje.Aparecer();
        Usada();
        _mirar.Start();
        Despues(430, () =>
        {
            if (turno != _turno) return;
            Personaje.Saludar();
            if (_pendientes.Count > 0) SiguienteAviso();
        });
    }

    public void Ocultar()
    {
        if (!Presente) return;
        Presente = false;
        var turno = ++_turno;
        _mirar.Stop();
        _bocadillo.Stop();
        Bocadillo.IsOpen = false;
        Personaje.Desaparecer(() => { if (turno == _turno) Hide(); });
    }

    /// <summary>Muestra un texto en el bocadillo (o lo guarda hasta que aparezca).</summary>
    public void Decir(string texto)
    {
        _pendientes.Enqueue(texto);
        if (!Presente || Bocadillo.IsOpen) return;
        SiguienteAviso();
    }

    private void SiguienteAviso()
    {
        _bocadillo.Stop();
        Bocadillo.IsOpen = false;
        if (!Presente || !_pendientes.TryDequeue(out var texto)) return;
        Usada();
        BocadilloTexto.Text = texto;
        Bocadillo.IsOpen = true;
        // Más texto, más rato
        _bocadillo.Interval = TimeSpan.FromSeconds(Math.Clamp(3 + texto.Length / 18.0, 4, 14));
        _bocadillo.Start();
    }

    public void Usada()
    {
        _ultimoUso = DateTime.Now;
        Personaje.Despertar();
    }

    private void Vigilar()
    {
        if (!Personaje.Dormido && DateTime.Now - _ultimoUso > DormirTras) Personaje.Dormir();
        if (Personaje.Dormido || PresentationSource.FromVisual(this) is null) return;

        var raton = Native.Raton();
        var cara = PointToScreen(new Point(Width / 2, Height * 0.55)); // los ojos de Umbra
        var escala = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Personaje.Mirar((raton.X - cara.X) / (300 * escala), (raton.Y - cara.Y) / (300 * escala));
    }

    // ---------- clic frente a arrastrar ----------

    private void AlPulsar(object sender, MouseButtonEventArgs e)
    {
        Usada();
        _pulsado = e.GetPosition(this);
        Personaje.CaptureMouse();
    }

    private void AlMover(object sender, MouseEventArgs e)
    {
        if (_pulsado is not { } inicio || e.LeftButton != MouseButtonState.Pressed) return;
        var ahora = e.GetPosition(this);
        if (Math.Abs(ahora.X - inicio.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(ahora.Y - inicio.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        // Se ha movido lo suficiente: es un arrastre, no un clic
        _pulsado = null;
        Personaje.ReleaseMouseCapture();
        Bocadillo.IsOpen = false;
        DragMove(); // no vuelve hasta que se suelta el botón
        Colocar(Left, Top);
        Usada();
        Movida?.Invoke(new Point(Left, Top));
    }

    private void AlSoltarBoton(object sender, MouseButtonEventArgs e)
    {
        var eraClic = _pulsado is not null;
        _pulsado = null;
        Personaje.ReleaseMouseCapture();
        if (eraClic) Clic?.Invoke();
    }

    // ---------- soltar archivos ----------

    private void AlArrastrarEncima(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _salidaArrastre.Stop();
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        // Siempre "Copiar": si se respondiera "Mover", el Explorador podría borrar el original por su cuenta
        e.Effects = DragDropEffects.Copy;
        Usada();
        Personaje.AbrirBoca(true);
    }

    private void AlDejarArchivos(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _salidaArrastre.Stop();
        e.Effects = DragDropEffects.Copy;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] rutas) return;
        // Se atiende después, para no dejar al Explorador esperando
        Dispatcher.BeginInvoke(() => ArchivosSoltados?.Invoke(rutas));
    }

    private static void Despues(int ms, Action accion)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); accion(); };
        t.Start();
    }
}
