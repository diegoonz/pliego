using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Pliego.Nucleo;

namespace Pliego.Vistas;

/// <summary>Todas las ventanas pequeñas comparten este marco redondeado.</summary>
public sealed class Dialogo : Window
{
    private readonly StackPanel _contenido = new();
    private readonly TextBlock _error;
    private readonly StackPanel _botones = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

    public Dialogo(string titulo)
    {
        Title = titulo;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 400;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Texto alineado a píxeles: más nítido con el escalado de Windows al 125-150 %
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _error = Texto("", "Error");
        _error.Visibility = Visibility.Collapsed;

        var cabecera = Texto(titulo, "Texto");
        cabecera.FontFamily = (FontFamily)Recurso("Titulos");
        cabecera.FontSize = 20;
        cabecera.Margin = new Thickness(0, 0, 0, 12);

        var todo = new StackPanel();
        todo.Children.Add(cabecera);
        todo.Children.Add(_contenido);
        todo.Children.Add(_error);
        _botones.Margin = new Thickness(0, 16, 0, 0);
        todo.Children.Add(_botones);

        var marco = new Border
        {
            Background = (Brush)Recurso("Fondo"),
            BorderBrush = (Brush)Recurso("Linea"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20),
            Child = todo
        };
        marco.MouseLeftButtonDown += (_, _) => DragMove();
        Content = marco;

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !CapturaEscape) Close(); };
        Loaded += (_, _) =>
        {
            Activate();
            MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        };
    }

    private bool CapturaEscape { get; set; }

    private static object Recurso(string clave) => Application.Current.FindResource(clave);

    private static TextBlock Texto(string texto, string color) => new()
    {
        Text = texto,
        Style = (Style)Recurso("TextoBase"),
        Foreground = (Brush)Recurso(color)
    };

    private TextBlock Parrafo(string texto)
    {
        var t = Texto(texto, "Suave");
        t.Margin = new Thickness(0, 0, 0, 12);
        _contenido.Children.Add(t);
        return t;
    }

    private T Anadir<T>(T control, string? etiqueta = null) where T : FrameworkElement
    {
        if (etiqueta is not null)
        {
            var t = Texto(etiqueta, "Suave");
            t.Margin = new Thickness(0, 4, 0, 4);
            _contenido.Children.Add(t);
        }
        control.Margin = new Thickness(0, 0, 0, 8);
        _contenido.Children.Add(control);
        return control;
    }

    private PasswordBox CampoPin(string etiqueta) =>
        Anadir(new PasswordBox { Style = (Style)Recurso("CajaPin") }, etiqueta);

    private Button Boton(string texto, Action accion, bool principal = false, bool cancelar = false)
    {
        var b = new Button
        {
            Content = texto,
            Style = (Style)Recurso(principal ? "BotonPrincipal" : "Boton"),
            Margin = new Thickness(8, 0, 0, 0),
            IsDefault = principal,
            IsCancel = cancelar
        };
        b.Click += (_, _) => accion();
        _botones.Children.Add(b);
        return b;
    }

    private void Fallo(string mensaje)
    {
        _error.Text = mensaje;
        _error.Visibility = Visibility.Visible;
    }

    // ================= diálogos concretos =================

    public static void Mensaje(string titulo, string texto)
    {
        var d = new Dialogo(titulo);
        d.Parrafo(texto);
        d.Boton("Entendido", d.Close, principal: true);
        d.ShowDialog();
    }

    public static bool Confirmar(string titulo, string texto, string aceptar)
    {
        var d = new Dialogo(titulo);
        d.Parrafo(texto);
        d.Boton("Cancelar", d.Close, cancelar: true);
        d.Boton(aceptar, () => d.DialogResult = true, principal: true);
        return d.ShowDialog() == true;
    }

    /// <summary>Pide el PIN hasta que sea correcto. false si se cancela.</summary>
    public static bool Desbloquear(Boveda boveda)
    {
        var recuperar = false;
        var d = new Dialogo("Carpeta bloqueada");
        d.Parrafo("Escribe tu PIN para que Pliego abra la carpeta.");
        var pin = d.CampoPin("PIN");

        d.Boton("He olvidado el PIN", () => { recuperar = true; d.Close(); });
        d.Boton("Abrir", () =>
        {
            switch (boveda.Abrir(pin.Password))
            {
                case ResultadoPin.Correcto:
                    d.DialogResult = true;
                    break;
                case ResultadoPin.Incorrecto:
                    d.Fallo(boveda.Espera > TimeSpan.Zero
                        ? $"PIN incorrecto. Espera {Math.Ceiling(boveda.Espera.TotalSeconds)} s antes de volver a probar."
                        : "PIN incorrecto.");
                    break;
                case ResultadoPin.EnEspera:
                    d.Fallo($"Demasiados fallos. Espera {Math.Ceiling(boveda.Espera.TotalSeconds)} s.");
                    break;
                case ResultadoPin.OtroEquipo:
                    d.Fallo("Este PIN se creó con otra cuenta o instalación de Windows. Usa la clave de recuperación.");
                    break;
            }
            pin.Clear();
            pin.Focus();
        }, principal: true);

        var abierto = d.ShowDialog() == true;
        return abierto || (recuperar && Recuperar(boveda));
    }

    private static bool Recuperar(Boveda boveda)
    {
        var d = new Dialogo("Recuperar con la clave");
        d.Parrafo("Escribe la clave de recuperación que guardaste al activar el PIN y elige un PIN nuevo.");
        var codigo = d.Anadir(new TextBox { Style = (Style)Recurso("Caja") }, "Clave de recuperación");
        var pin = d.CampoPin("PIN nuevo (de 6 a 12 números)");
        var otro = d.CampoPin("Repite el PIN nuevo");
        d.Boton("Cancelar", d.Close, cancelar: true);
        d.Boton("Recuperar", () =>
        {
            if (!Boveda.PinValido(pin.Password)) d.Fallo("El PIN son de 6 a 12 números.");
            else if (pin.Password != otro.Password) d.Fallo("Los dos PIN no coinciden.");
            else if (!boveda.Recuperar(codigo.Text, pin.Password)) d.Fallo("Esa clave de recuperación no es correcta.");
            else d.DialogResult = true;
        }, principal: true);
        return d.ShowDialog() == true;
    }

    /// <summary>PIN nuevo escrito dos veces, o null si se cancela.</summary>
    public static string? PinNuevo(string titulo, string explicacion)
    {
        var d = new Dialogo(titulo);
        d.Parrafo(explicacion);
        var pin = d.CampoPin("PIN (de 6 a 12 números)");
        var otro = d.CampoPin("Repite el PIN");
        d.Boton("Cancelar", d.Close, cancelar: true);
        d.Boton("Guardar PIN", () =>
        {
            if (!Boveda.PinValido(pin.Password)) d.Fallo("El PIN son de 6 a 12 números.");
            else if (pin.Password != otro.Password) d.Fallo("Los dos PIN no coinciden.");
            else d.DialogResult = true;
        }, principal: true);
        return d.ShowDialog() == true ? pin.Password : null;
    }

    public static void ClaveDeRecuperacion(string codigo)
    {
        var d = new Dialogo("Apunta esta clave");
        d.Parrafo("Si olvidas el PIN o reinstalas Windows, es la única forma de recuperar los archivos. No se vuelve a mostrar.");
        d.Anadir(new TextBox
        {
            Style = (Style)Recurso("Caja"),
            // Dos líneas de cuatro grupos (los saltos y guiones se ignoran al recuperar)
            Text = codigo[..19] + "\n" + codigo[20..],
            IsReadOnly = true,
            TextAlignment = TextAlignment.Center,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 17,
            Padding = new Thickness(0, 8, 0, 8)
        });
        var guardada = d.Anadir(new CheckBox { Content = "La he guardado fuera de este PC", Style = (Style)Recurso("Casilla") });
        d.Boton("Copiar", () =>
        {
            // En una sola línea: si no, al pegarla en la caja de recuperar se cortaría
            try { Clipboard.SetText(codigo); }
            catch (System.Runtime.InteropServices.ExternalException) { d.Fallo("El portapapeles está ocupado. Prueba otra vez."); }
        });
        var listo = d.Boton("Listo", d.Close, principal: true);
        listo.IsEnabled = false;
        guardada.Checked += (_, _) => listo.IsEnabled = true;
        guardada.Unchecked += (_, _) => listo.IsEnabled = false;
        // Solo se cierra tras marcar la casilla (ni con Alt+F4)
        d.CapturaEscape = true;
        d.Closing += (_, e) => e.Cancel = guardada.IsChecked != true;
        d.ShowDialog();
    }

    /// <summary>Captura una combinación de teclas. registrar() dice si Windows la acepta.</summary>
    public static Atajo? CambiarAtajo(Atajo actual, Func<Atajo, bool> registrar)
    {
        Atajo? elegido = null;
        var d = new Dialogo("Cambiar atajo");
        d.Parrafo("Pulsa la combinación nueva. Tiene que llevar Ctrl, Alt o Win.");
        var caja = d.Anadir(new TextBox
        {
            Style = (Style)Recurso("Caja"),
            Text = actual.ToString(),
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            FontSize = 18
        });
        d.CapturaEscape = true;
        caja.PreviewKeyDown += (_, e) =>
        {
            var tecla = e.Key == Key.System ? e.SystemKey : e.Key;
            if (tecla is Key.Tab or Key.Enter) return;
            e.Handled = true;
            if (tecla == Key.Escape) { d.Close(); return; }
            if (tecla is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;

            var mods = Keyboard.Modifiers;
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= ModifierKeys.Windows;
            if (!Atajo.EsValido(mods, tecla)) { elegido = null; d.Fallo("Añade Ctrl, Alt o Win."); return; }
            elegido = new Atajo(mods, tecla);
            caja.Text = elegido.ToString();
            d._error.Visibility = Visibility.Collapsed;
        };
        d.Boton("Cancelar", d.Close, cancelar: true);
        d.Boton("Usar este atajo", () =>
        {
            if (elegido is null) d.Close();
            else if (registrar(elegido)) d.DialogResult = true;
            else d.Fallo($"{elegido} ya lo usa otro programa. Prueba con otro.");
        }, principal: true);
        return d.ShowDialog() == true ? elegido : null;
    }

    /// <summary>Elegir una app instalada o escribir una web, y en qué bloque va.</summary>
    public static Programa? AnadirPrograma(IReadOnlyList<(string Nombre, string Id)> instaladas)
    {
        var d = new Dialogo("Añadir programa");
        var nombre = d.Anadir(new TextBox { Style = (Style)Recurso("Caja"), MaxLength = 40 }, "Busca una app, o pon el nombre de la web");
        var lista = d.Anadir(new ListBox
        {
            Height = 170,
            Background = Brushes.Transparent,
            BorderBrush = (Brush)Recurso("Linea"),
            Foreground = (Brush)Recurso("Texto"),
            ItemContainerStyle = (Style)Recurso("Fila"),
            DisplayMemberPath = "Nombre"
        });
        var web = d.Anadir(new TextBox { Style = (Style)Recurso("Caja") }, "…o dirección web (déjalo vacío para una app)");
        var trabajo = d.Anadir(new CheckBox { Content = "Es de trabajo", Style = (Style)Recurso("Casilla") });

        var apps = instaladas.Select(a => new { a.Nombre, a.Id }).ToList();
        void Filtrar() => lista.ItemsSource = apps.Where(a => a.Nombre.Contains(nombre.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        nombre.TextChanged += (_, _) => Filtrar();
        Filtrar();

        Programa? nuevo = null;
        d.Boton("Cancelar", d.Close, cancelar: true);
        d.Boton("Añadir", () =>
        {
            var bloque = trabajo.IsChecked == true ? ListaProgramas.Trabajo : ListaProgramas.Ocio;
            var direccion = web.Text.Trim();
            if (direccion.Length > 0)
            {
                if (!direccion.Contains("://")) direccion = "https://" + direccion;
                if (nombre.Text.Trim().Length == 0) d.Fallo("Ponle un nombre arriba.");
                else if (!Programa.DestinoValido(direccion)) d.Fallo("Esa dirección web no es válida.");
                else nuevo = new Programa(nombre.Text.Trim(), direccion, bloque);
            }
            else if (lista.SelectedItem is null) d.Fallo("Elige una app de la lista o escribe una web.");
            else
            {
                dynamic app = lista.SelectedItem;
                nuevo = new Programa((string)app.Nombre, Programa.PrefijoApp + (string)app.Id, bloque);
            }
            if (nuevo is not null) d.DialogResult = true;
        }, principal: true);
        return d.ShowDialog() == true ? nuevo : null;
    }

    public static Recordatorio? NuevoRecordatorio()
    {
        var d = new Dialogo("Nuevo recordatorio");
        var texto = d.Anadir(new TextBox { Style = (Style)Recurso("Caja"), MaxLength = 120 }, "¿Qué te recuerdo?");
        var momento = DateTime.Now.AddHours(1);
        var fecha = d.Anadir(new TextBox { Style = (Style)Recurso("Caja"), Text = momento.ToString("dd/MM/yyyy") }, "Día (dd/mm/aaaa)");
        var hora = d.Anadir(new TextBox { Style = (Style)Recurso("Caja"), Text = momento.ToString("HH:mm") }, "Hora (hh:mm)");
        var cadaDia = d.Anadir(new CheckBox { Content = "Repetir cada día", Style = (Style)Recurso("Casilla") });

        Recordatorio? nuevo = null;
        d.Boton("Cancelar", d.Close, cancelar: true);
        d.Boton("Guardar", () =>
        {
            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            if (string.IsNullOrWhiteSpace(texto.Text)) d.Fallo("Escribe qué quieres que te recuerde.");
            else if (!DateTime.TryParse($"{fecha.Text} {hora.Text}", es, out var cuando)) d.Fallo("No entiendo esa fecha u hora.");
            else if (cuando <= DateTime.Now && cadaDia.IsChecked != true) d.Fallo("Esa hora ya ha pasado.");
            else
            {
                nuevo = new Recordatorio { Texto = texto.Text.Trim(), Cuando = cuando, CadaDia = cadaDia.IsChecked == true };
                while (nuevo.CadaDia && nuevo.Cuando <= DateTime.Now) nuevo.Cuando = nuevo.Cuando.AddDays(1);
                d.DialogResult = true;
            }
        }, principal: true);
        return d.ShowDialog() == true ? nuevo : null;
    }
}
