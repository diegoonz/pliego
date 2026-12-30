using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Pliego.Nucleo;
using Pliego.Sistema;
using Pliego.ViewModels;

namespace Pliego.Vistas;

public partial class PanelWindow : Window
{
    private readonly Almacen _almacen;
    private readonly PanelViewModel _vm;
    private readonly ListaProgramas _programas;
    private Point? _pulsado;
    private bool _ocupado; // arrastrando o con un diálogo: no cerrar al perder el foco
    private bool _cerrando;

    public PanelWindow(Almacen almacen, Boveda boveda, ListaProgramas programas, bool enProgramas)
    {
        InitializeComponent();
        _almacen = almacen;
        _programas = programas;
        DataContext = _vm = new PanelViewModel(almacen, boveda);
        Recargar();

        BotonCerrar.Click += (_, _) => Close();
        BotonAbrir.Click += (_, _) => Abrir();
        BotonSacar.Click += (_, _) => SacarA();
        BotonBorrar.Click += (_, _) => Borrar();
        Cabecera.MouseLeftButtonDown += (_, _) => DragMove();

        Lista.SelectionChanged += (_, _) => ActivarBotones();
        Lista.MouseDoubleClick += (_, e) => { if (FilaBajo(e.OriginalSource) is not null) Abrir(); };
        Lista.PreviewMouseLeftButtonDown += (_, e) =>
        {
            var fila = FilaBajo(e.OriginalSource);
            _pulsado = fila is null ? null : e.GetPosition(this);
            // Pulsar sobre algo ya seleccionado no debe deshacer la selección múltiple antes de arrastrar
            if (fila is { IsSelected: true } && Lista.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None)
                e.Handled = true;
        };
        Lista.PreviewMouseMove += ArrastrarFuera;

        PestanaArchivos.Checked += (_, _) => Ver(programas: false);
        PestanaProgramas.Checked += (_, _) => Ver(programas: true);
        BotonAnadir.Click += (_, _) => PideAnadir?.Invoke();
        // Los botones y su clic derecho se atienden aquí, no uno a uno
        VistaProgramas.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler((_, e) => { if (AccesoDe(e.OriginalSource) is { } a) Lanzar(a.Programa); }));
        VistaProgramas.PreviewMouseRightButtonUp += (_, e) =>
        {
            if (AccesoDe(e.OriginalSource) is not { } a) return;
            e.Handled = true;
            MenuDe(a.Programa).IsOpen = true;
        };
        if (enProgramas) PestanaProgramas.IsChecked = true;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Delete && VistaArchivos.IsVisible) Borrar();
            else if (e.Key == Key.Enter && VistaArchivos.IsVisible && Lista.SelectedItem is not null && !BotonSacar.IsFocused && !BotonBorrar.IsFocused)
            {
                e.Handled = true;
                Abrir();
            }
        };

        DragOver += (_, e) =>
        {
            e.Handled = true;
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && !_ocupado ? DragDropEffects.Copy : DragDropEffects.None;
        };
        Drop += (_, e) =>
        {
            e.Handled = true;
            e.Effects = DragDropEffects.Copy;
            if (!_ocupado && e.Data.GetData(DataFormats.FileDrop) is string[] rutas)
                Dispatcher.BeginInvoke(() => ArchivosSoltados?.Invoke(rutas));
        };

        Deactivated += (_, _) => { if (!_ocupado && !_cerrando) Close(); };
        Loaded += (_, _) => { Entrada(); Activate(); Lista.Focus(); };
    }

    public event Action<string[]>? ArchivosSoltados;
    public event Action? PideAnadir;
    /// <summary>true al pasar a "Programas": se recuerda para la próxima vez.</summary>
    public event Action<bool>? PestanaCambiada;

    private void Ver(bool programas)
    {
        // Durante InitializeComponent los controles aún no existen
        if (VistaProgramas is null) return;
        VistaProgramas.Visibility = PieProgramas.Visibility = programas ? Visibility.Visible : Visibility.Collapsed;
        VistaArchivos.Visibility = PieArchivos.Visibility = programas ? Visibility.Collapsed : Visibility.Visible;
        if (programas) RecargarProgramas();
        PestanaCambiada?.Invoke(programas);
    }

    private void RecargarProgramas() => Bloques.ItemsSource = ProgramasViewModel.Bloques(_programas);

    private static AccesoViewModel? AccesoDe(object origen)
    {
        var actual = origen as DependencyObject;
        while (actual is not null and not Button)
            actual = actual is Visual ? VisualTreeHelper.GetParent(actual) : LogicalTreeHelper.GetParent(actual);
        return (actual as Button)?.DataContext as AccesoViewModel;
    }

    private void Lanzar(Programa programa) => Intentar("abrir", () =>
    {
        if (programa.EsApp) AppsWindows.Abrir(programa.IdApp);
        else AppsWindows.AbrirWeb(programa.Destino);
        Close();
    });

    private ContextMenu MenuDe(Programa programa)
    {
        var menu = new ContextMenu();
        var otro = programa.Bloque == ListaProgramas.Trabajo ? ListaProgramas.Ocio : ListaProgramas.Trabajo;
        void Opcion(string texto, Action accion)
        {
            var m = new MenuItem { Header = texto };
            m.Click += (_, _) => Intentar("cambiar la lista", () =>
            {
                accion();
                RecargarProgramas();
            });
            menu.Items.Add(m);
        }
        Opcion($"Pasar a «{otro}»", () => _programas.Mover(programa, otro));
        Opcion("Quitar de Pliego", () => _programas.Quitar(programa));
        return menu;
    }

    public void Recargar()
    {
        _vm.Recargar();
        ActivarBotones();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.OcultarDeAltTab(this);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _cerrando = true;
        base.OnClosing(e);
    }

    private void Entrada()
    {
        var rebote = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
        var crecer = new DoubleAnimation(0.9, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = rebote };
        // Al acabar se suelta la animación: así el panel queda a escala 1 exacta, sin transformación,
        // y WPF puede dibujar el texto alineado a los píxeles de la pantalla (nítido)
        crecer.Completed += (_, _) =>
        {
            Escala.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            Escala.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Raiz.RenderTransform = Transform.Identity;
        };
        Escala.BeginAnimation(ScaleTransform.ScaleXProperty, crecer);
        Escala.BeginAnimation(ScaleTransform.ScaleYProperty, crecer);
        Raiz.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    private void ActivarBotones()
    {
        BotonAbrir.IsEnabled = Lista.SelectedItems.Count == 1;
        BotonSacar.IsEnabled = BotonBorrar.IsEnabled = Lista.SelectedItems.Count > 0;
    }

    private List<Entrada> Seleccion() => [.. Lista.SelectedItems.Cast<ElementoViewModel>().Select(x => x.Entrada)];

    private ListBoxItem? FilaBajo(object origen)
    {
        var actual = origen as DependencyObject;
        while (actual is not null and not ListBoxItem)
            actual = actual is Visual ? VisualTreeHelper.GetParent(actual) : LogicalTreeHelper.GetParent(actual);
        return actual as ListBoxItem;
    }

    private void Abrir()
    {
        if (Lista.SelectedItems.Count != 1) return;
        var entrada = Seleccion()[0];
        Intentar("abrir", () =>
        {
            var ruta = _almacen.ParaAbrir(entrada);
            // Abrir un programa o un script lo ejecuta: mejor preguntar
            string[] ejecutables = [".exe", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".msi", ".scr", ".com", ".lnk", ".hta", ".jar", ".reg"];
            // Una carpeta se abre en el Explorador: no ejecuta nada
            if (!entrada.EsCarpeta && ejecutables.Contains(Path.GetExtension(ruta), StringComparer.OrdinalIgnoreCase) &&
                !Dialogo.Confirmar("¿Ejecutar?", $"«{entrada.Nombre}» puede ejecutar cosas en tu PC.", "Ejecutar")) return;
            Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
        });
    }

    private void SacarA()
    {
        var elegidos = Seleccion();
        if (elegidos.Count == 0) return;
        Intentar("sacar", () =>
        {
            var carpeta = new Microsoft.Win32.OpenFolderDialog { Title = "¿Dónde pongo la copia?" };
            if (carpeta.ShowDialog(this) != true) return;
            foreach (var e in elegidos) _almacen.SacarA(e, carpeta.FolderName);
        });
    }

    private void Borrar()
    {
        var elegidos = Seleccion();
        if (elegidos.Count == 0) return;
        var que = elegidos.Count == 1 ? $"«{elegidos[0].Nombre}»" : $"{elegidos.Count} archivos";
        Intentar("borrar", () =>
        {
            var aviso = elegidos.All(e => e.EsAcceso)
                ? $"Quito {que} del panel. La carpeta de verdad no se toca."
                : elegidos.Any(e => e.Cifrada)
                ? $"{que} irá a la papelera cifrado, con un nombre en clave. Si luego quitas el PIN, ya no se podrá recuperar."
                : $"{que} irá a la papelera.";
            if (!Dialogo.Confirmar("Borrar", aviso, "A la papelera")) return;
            foreach (var e in elegidos) _almacen.Borrar(e);
        });
        Recargar();
    }

    private void ArrastrarFuera(object sender, MouseEventArgs e)
    {
        if (_pulsado is not { } inicio || e.LeftButton != MouseButtonState.Pressed) return;
        var ahora = e.GetPosition(this);
        if (Math.Abs(ahora.X - inicio.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(ahora.Y - inicio.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pulsado = null;

        var elegidos = Seleccion();
        if (elegidos.Count == 0) return;
        Intentar("arrastrar", () =>
        {
            var rutas = elegidos.Select(_almacen.ParaArrastrar).ToArray();
            // Solo copia: el archivo sigue guardado hasta que lo borres
            DragDrop.DoDragDrop(Lista, new DataObject(DataFormats.FileDrop, rutas), DragDropEffects.Copy);
        });
    }

    private void Intentar(string verbo, Action accion)
    {
        _ocupado = true;
        try
        {
            accion();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException
                                  or Win32Exception or InvalidOperationException or OperationCanceledException)
        {
            Dialogo.Mensaje($"No se ha podido {verbo}", e.Message);
        }
        finally
        {
            _ocupado = false;
        }
    }
}
