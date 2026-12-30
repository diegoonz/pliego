using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Pliego.Nucleo;
using Pliego.Sistema;
using Pliego.Vistas;

namespace Pliego;

/// <summary>El coordinador: une la lógica (Nucleo), Windows (Sistema) y las ventanas (Vistas).</summary>
public partial class App : Application
{
    private string _datos = "";
    private Configuracion _config = new();
    private Boveda _boveda = null!;
    private Almacen _almacen = null!;
    private Avisos _avisos = null!;
    private ListaProgramas _programas = null!;
    private MascotaWindow _mascota = null!;
    private PanelWindow? _panel;
    private AtajoGlobal _atajoGlobal = null!;
    private Bandeja _bandeja = null!;
    private Atajo _atajo = null!;
    private Mutex? _unica;
    private EventWaitHandle? _llamada;

    private readonly SemaphoreSlim _cola = new(1);
    private int _trabajando;
    private bool _bloqueoPendiente;
    private bool _enDialogo;
    private DateTime _ultimoUsoClave = DateTime.Now;
    private DateTime _panelCerrado = DateTime.MinValue;

    private string RutaConfig => Path.Combine(_datos, "config.json");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var porDefecto = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "MascotaCarpeta");
        var i = Array.IndexOf(e.Args, "--datos");
        _datos = Path.GetFullPath(i >= 0 && i + 1 < e.Args.Length ? e.Args[i + 1] : porDefecto);

        if (YaAbierta())
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += AlFallar;

        var nueva = !Directory.Exists(_datos);
        Directory.CreateDirectory(_datos);
        if (nueva) File.SetAttributes(_datos, File.GetAttributes(_datos) | FileAttributes.Hidden);

        _config = Configuracion.Cargar(RutaConfig);
        _boveda = new Boveda(Path.Combine(_datos, "boveda.json"));
        _almacen = AbrirAlmacen();
        _avisos = new Avisos(_datos);
        _programas = ListaProgramas.Cargar(Path.Combine(_datos, "programas.json"));
        _almacen.LimpiarTemporales(); // por si la última vez se cerró de golpe
        _almacen.LimpiarParciales();

        _mascota = new MascotaWindow { DormirTras = TimeSpan.FromMinutes(_config.MinutosParaDormir) };
        _mascota.PonerTamano(_config.Tamano);
        _mascota.Colocar(_config.PosX, _config.PosY);
        _mascota.EnEscritorio = _config.ModoEscritorio;
        _mascota.Clic += AlternarPanel;
        _mascota.ArchivosSoltados += Guardar;
        _mascota.PideMenu += () =>
        {
            var menu = Menu();
            menu.PlacementTarget = _mascota;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        };
        _mascota.Movida += p =>
        {
            (_config.PosX, _config.PosY) = (p.X, p.Y);
            GuardarConfig();
            _panel?.Close();
        };

        _bandeja = new Bandeja(Menu, Alternar);
        _atajoGlobal = new AtajoGlobal();
        _atajoGlobal.Pulsado += Alternar;
        if (!Atajo.TryParse(_config.Atajo, out _atajo)) _config.Atajo = _atajo.ToString();
        if (!_atajoGlobal.Registrar(_atajo))
            _bandeja.Notificar($"{_atajo} ya lo usa otro programa. Cámbialo desde el menú de este icono.");
        else if (nueva && !_config.ModoEscritorio)
            _bandeja.Notificar($"Pulsa {_atajo} para que aparezca.");
        GuardarConfig();

        var reloj = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        reloj.Tick += (_, _) => CadaPoco();
        reloj.Start();

        SystemEvents.SessionSwitch += AlCambiarSesion;
        ActualizarCandado();
        // En modo escritorio está siempre puesta, como parte del fondo
        if (_config.ModoEscritorio || e.Args.Contains("--mostrar")) _mascota.Mostrar();
    }

    private Almacen AbrirAlmacen()
    {
        if (!string.IsNullOrWhiteSpace(_config.RutaCarpeta))
        {
            try
            {
                return new Almacen(Environment.ExpandEnvironmentVariables(_config.RutaCarpeta), _boveda) { OtraProtegida = _datos };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Dialogo.Mensaje("No encuentro la carpeta", $"No puedo usar «{_config.RutaCarpeta}». Uso la de siempre.\n{ex.Message}");
            }
        }
        return new Almacen(_datos, _boveda);
    }

    /// <summary>Si ya hay un Pliego con estos datos, le pide que se muestre.</summary>
    private bool YaAbierta()
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_datos.ToUpperInvariant())))[..16];
        _unica = new Mutex(true, "Pliego-" + id, out var primera);
        _llamada = new EventWaitHandle(false, EventResetMode.AutoReset, "Pliego-mostrar-" + id);
        if (!primera)
        {
            _llamada.Set();
            return true;
        }
        ThreadPool.RegisterWaitForSingleObject(_llamada, (_, _) => Dispatcher.BeginInvoke(() => _mascota?.Mostrar()),
                                               null, Timeout.Infinite, executeOnlyOnce: false);
        return false;
    }

    // ================= mostrar, ocultar, panel =================

    private void Alternar()
    {
        if (_enDialogo) return; // primero hay que cerrar la ventana abierta
        if (_mascota.Presente) Ocultar();
        else _mascota.Mostrar();
    }

    private void Ocultar()
    {
        _panel?.Close();
        _mascota.Ocultar();
        Bloquear();
    }

    private void AlternarPanel()
    {
        // Al pulsar la mascota con el panel abierto, este ya se ha cerrado solo al perder el foco
        if (_panel is not null) { _panel.Close(); return; }
        if (DateTime.Now - _panelCerrado < TimeSpan.FromMilliseconds(300)) return;
        AbrirPanel();
    }

    private void AbrirPanel()
    {
        if (_enDialogo) return;
        if (_panel is not null) { _panel.Activate(); return; }
        if (!Desbloquear()) return;

        var panel = _panel = new PanelWindow(_almacen, _boveda, _programas, _config.PanelEnProgramas);
        panel.ArchivosSoltados += Guardar;
        panel.PideAnadir += AnadirPrograma;
        panel.PestanaCambiada += enProgramas =>
        {
            _config.PanelEnProgramas = enProgramas;
            GuardarConfig();
        };
        panel.Closed += (_, _) =>
        {
            _panel = null;
            _panelCerrado = _ultimoUsoClave = DateTime.Now;
        };

        var zona = SystemParameters.WorkArea;
        if (_mascota.Presente)
        {
            var aLaIzquierda = _mascota.Left + _mascota.Width / 2 > zona.Left + zona.Width / 2;
            panel.Left = aLaIzquierda ? _mascota.Left - panel.Width : _mascota.Left + _mascota.Width;
            panel.Top = _mascota.Top + _mascota.Height - panel.Height;
        }
        else
        {
            panel.Left = zona.Right - panel.Width - 8;
            panel.Top = zona.Bottom - panel.Height - 8;
        }
        panel.Left = Math.Clamp(panel.Left, SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - panel.Width);
        panel.Top = Math.Clamp(panel.Top, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - panel.Height);
        panel.Show();
    }

    private void AnadirPrograma()
    {
        if (_enDialogo) return;
        _panel?.Close(); // se cerraría igual al perder el foco
        ConDialogo(() =>
        {
            Intentar("añadir el programa", () =>
            {
                if (Dialogo.AnadirPrograma(AppsWindows.Instaladas()) is { } nuevo) _programas.Anadir(nuevo);
            });
            return true;
        });
        _panelCerrado = DateTime.MinValue;
        AbrirPanel();
    }

    // ================= guardar archivos =================

    private async void Guardar(string[] rutas)
    {
        if (_enDialogo)
        {
            _mascota.Figura.Negar();
            return;
        }
        // Un acceso directo no es un archivo que esconder: moverlo rompería el icono del escritorio
        if (rutas.Any(r => r.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || r.EndsWith(".url", StringComparison.OrdinalIgnoreCase)))
        {
            _mascota.Figura.Negar();
            _mascota.Decir("Los programas se añaden desde la pestaña Programas.");
            return;
        }
        _trabajando++; // mientras tanto no se bloquea la carpeta
        try
        {
            if (!Desbloquear())
            {
                _mascota.Figura.Negar();
                return;
            }

            await _cola.WaitAsync();
            var guardados = new List<string>();
            var avisos = new List<string>();
            try
            {
                _mascota.Figura.AbrirBoca(true);
                var mover = _config.MoverAlSoltar;
                foreach (var ruta in rutas)
                {
                    var nombre = Path.GetFileName(ruta);
                    try
                    {
                        var r = await Task.Run(() => _almacen.Guardar(ruta, mover));
                        if (r.Guardado) guardados.Add(nombre);
                        if (r.Aviso is not null) avisos.Add(r.Aviso);
                    }
                    catch (Exception ex) when (EsFalloDeArchivo(ex))
                    {
                        avisos.Add($"No he podido guardar «{nombre}»: {ex.Message}");
                    }
                }
            }
            finally
            {
                _cola.Release();
            }

            if (guardados.Count > 0)
            {
                _mascota.Figura.Comer();
                var que = guardados.Count == 1 ? $"«{guardados[0]}»" : $"{guardados.Count} cosas";
                avisos.Insert(0, _config.MoverAlSoltar ? $"Me quedo con {que}." : $"He copiado {que}.");
            }
            else
            {
                _mascota.Figura.Negar();
            }
            _mascota.Decir(string.Join("\n", avisos.Distinct().Take(3)));
            _panel?.Recargar();
        }
        finally
        {
            _trabajando--;
            _ultimoUsoClave = DateTime.Now;
            if (_trabajando == 0 && _bloqueoPendiente) Bloquear();
            ActualizarCandado();
        }
    }

    private static bool EsFalloDeArchivo(Exception e) =>
        e is IOException or UnauthorizedAccessException or CryptographicException
          or InvalidOperationException or NotSupportedException or ArgumentException;

    // ================= PIN =================

    /// <summary>true si se puede usar la carpeta (no hay PIN o se ha escrito bien).</summary>
    private bool Desbloquear()
    {
        if (_enDialogo) return false;
        _bloqueoPendiente = false;
        _ultimoUsoClave = DateTime.Now;
        if (!_boveda.Existe || _boveda.Abierta) return true;

        var abierta = false;
        Intentar("abrir la carpeta", () => abierta = ConDialogo(() => Dialogo.Desbloquear(_boveda)));
        if (abierta) CifrarPendientes();
        ActualizarCandado();
        return abierta;
    }

    /// <summary>Cifrar o descifrar en bloque: en segundo plano, de uno en uno y sin bloquear a mitad.</summary>
    private async Task<T> EnSegundoPlano<T>(Func<T> trabajo)
    {
        _trabajando++;
        try
        {
            await _cola.WaitAsync();
            try { return await Task.Run(trabajo); }
            finally { _cola.Release(); }
        }
        finally
        {
            _trabajando--;
            _ultimoUsoClave = DateTime.Now;
            if (_trabajando == 0 && _bloqueoPendiente) Bloquear();
        }
    }

    private async void CifrarPendientes(bool decirResultado = false)
    {
        try
        {
            var (hechos, fallos) = await EnSegundoPlano(_almacen.CifrarPendientes);
            if (fallos.Count > 0) _mascota.Decir($"Sin cifrar (¿abiertos en otro programa?): {string.Join(", ", fallos.Take(3))}");
            else if (decirResultado) _mascota.Decir(hechos == 0 ? "PIN puesto. Lo nuevo irá cifrado." : $"PIN puesto. He cifrado {hechos} archivo(s).");
            _panel?.Recargar();
        }
        catch (Exception e) when (EsFalloDeArchivo(e))
        {
            _mascota.Decir($"No he podido cifrar: {e.Message}");
        }
    }

    private bool Ocupado()
    {
        if (_trabajando == 0) return false;
        _mascota.Decir("Espera, estoy trabajando con un archivo.");
        return true;
    }

    private void Bloquear()
    {
        if (!_boveda.Existe) return;
        if (_trabajando > 0)
        {
            _bloqueoPendiente = true;
            return;
        }
        _bloqueoPendiente = false;
        _panel?.Close();
        _boveda.Cerrar();
        _almacen.LimpiarTemporales();
        ActualizarCandado();
    }

    private void ActivarPin()
    {
        if (_enDialogo || Ocupado()) return;
        if (_almacen.HayCifrados)
        {
            Dialogo.Mensaje("Falta boveda.json", "Hay archivos cifrados con una clave anterior. Recupera boveda.json en la carpeta de datos antes de poner un PIN nuevo.");
            return;
        }

        var creado = ConDialogo(() =>
        {
            _panel?.Close();
            var pin = Dialogo.PinNuevo("Poner PIN y cifrar",
                "Los archivos se cifrarán con AES-256. Sin el PIN o la clave de recuperación no se podrán leer.");
            if (pin is null) return false;
            var hecho = false;
            Intentar("activar el PIN", () =>
            {
                Dialogo.ClaveDeRecuperacion(_boveda.Crear(pin));
                hecho = true;
            });
            return hecho;
        });
        if (creado) CifrarPendientes(decirResultado: true);
    }

    private void CambiarPin()
    {
        if (_enDialogo || Ocupado()) return;
        _boveda.Cerrar(); // obliga a escribir el actual
        if (!Desbloquear()) return;
        ConDialogo(() =>
        {
            if (Dialogo.PinNuevo("Cambiar PIN", "Elige el PIN nuevo. La clave de recuperación no cambia.") is { } pin)
                Intentar("cambiar el PIN", () => _boveda.CambiarPin(pin));
            return true;
        });
    }

    private async void QuitarPin()
    {
        if (_enDialogo || Ocupado()) return;
        _panel?.Close();
        _boveda.Cerrar();
        if (!Desbloquear()) return;
        if (!ConDialogo(() => Dialogo.Confirmar("Quitar PIN", "Los archivos volverán a guardarse sin cifrar.", "Descifrar y quitar")))
            return;

        try
        {
            var fallos = await EnSegundoPlano(_almacen.DescifrarTodo);
            // La clave solo se borra si no queda ningún archivo que dependa de ella
            if (fallos.Count > 0 || _almacen.HayCifrados || _trabajando > 0)
            {
                Dialogo.Mensaje("El PIN sigue puesto", "No he podido descifrar: " +
                    (fallos.Count > 0 ? string.Join(", ", fallos.Take(5)) : "quedan archivos pendientes. Vuelve a intentarlo."));
            }
            else
            {
                _boveda.Eliminar();
                _almacen.LimpiarTemporales();
                _mascota.Decir("PIN quitado.");
            }
        }
        catch (Exception e) when (EsFalloDeArchivo(e))
        {
            Dialogo.Mensaje("No se ha podido quitar el PIN", e.Message);
        }
        ActualizarCandado();
    }

    private void ActualizarCandado() => _mascota.Figura.Bloqueado = _boveda.Existe && !_boveda.Abierta;

    private void AlCambiarSesion(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason != SessionSwitchReason.SessionLock) return;
        // En modo escritorio la mascota se queda en su sitio; lo cifrado se bloquea igual
        if (_config.ModoEscritorio) Dispatcher.BeginInvoke(() => { _panel?.Close(); Bloquear(); });
        else Dispatcher.BeginInvoke(Ocultar);
    }

    // ================= menú =================

    private ContextMenu Menu()
    {
        var menu = new ContextMenu();
        if (_enDialogo)
        {
            menu.Items.Add(new MenuItem { Header = "Cierra primero la ventana abierta", IsEnabled = false });
            return menu;
        }

        MenuItem Item(string texto, Action? accion = null, bool? marcado = null, string atajo = "")
        {
            var m = new MenuItem { Header = texto, InputGestureText = atajo, IsChecked = marcado == true };
            // BeginInvoke: primero se cierra el menú y luego se abre lo que sea
            if (accion is not null) m.Click += (_, _) => Dispatcher.BeginInvoke(accion);
            return m;
        }

        menu.Items.Add(Item(_mascota.Presente ? "Ocultar" : "Mostrar", Alternar, atajo: _atajo.ToString()));
        menu.Items.Add(Item("Ver archivos", AbrirPanel));
        menu.Items.Add(Item("Abrir la carpeta en el Explorador",
            () => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_almacen.Raiz}\""))));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Nuevo recordatorio…", () => ConDialogo(() =>
        {
            if (Dialogo.NuevoRecordatorio() is not { } r) return false;
            Intentar("guardar el recordatorio", () => _avisos.Anadir(r));
            _mascota.Decir($"Apuntado para el {r.Cuando:dd/MM} a las {r.Cuando:HH:mm}.");
            return true;
        })));
        menu.Items.Add(new Separator());

        if (_boveda.Existe)
        {
            menu.Items.Add(Item("Bloquear ahora", () => { Bloquear(); }));
            menu.Items.Add(Item("Cambiar PIN…", CambiarPin));
            menu.Items.Add(Item("Quitar PIN…", QuitarPin));
        }
        else
        {
            menu.Items.Add(Item("Poner PIN y cifrar…", ActivarPin));
        }
        menu.Items.Add(new Separator());

        menu.Items.Add(Item("Cambiar atajo…", CambiarAtajo));
        var tamano = Item("Tamaño");
        foreach (var (nombre, ancho) in new[] { ("Pequeño", 100.0), ("Mediano", Configuracion.TamanoPorDefecto), ("Grande", 170.0) })
            tamano.Items.Add(Item(nombre, () =>
            {
                _config.Tamano = ancho;
                _mascota.PonerTamano(ancho);
                _mascota.Colocar(_mascota.Left, _mascota.Top);
                GuardarConfig();
            }, marcado: Math.Abs(_config.Tamano - ancho) < 1));
        menu.Items.Add(tamano);
        menu.Items.Add(Item("Vivir en el escritorio (detrás de las ventanas)", () =>
        {
            _config.ModoEscritorio = !_config.ModoEscritorio;
            _mascota.EnEscritorio = _config.ModoEscritorio;
            if (_config.ModoEscritorio) _mascota.Mostrar();
            GuardarConfig();
        }, marcado: _config.ModoEscritorio));
        menu.Items.Add(Item("Al soltar, mover (quitar el original)", () =>
        {
            _config.MoverAlSoltar = !_config.MoverAlSoltar;
            GuardarConfig();
        }, marcado: _config.MoverAlSoltar));
        menu.Items.Add(Item("Arrancar con Windows",
            () => Intentar("cambiar el arranque", () => Arranque.Activado = !Arranque.Activado),
            marcado: Arranque.Activado));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Salir", Salir));
        return menu;
    }

    private void CambiarAtajo() => ConDialogo(() =>
    {
        _atajoGlobal.Soltar(); // para poder volver a pulsar el actual
        var nuevo = Dialogo.CambiarAtajo(_atajo, _atajoGlobal.Registrar);
        if (nuevo is not null)
        {
            _atajo = nuevo;
            _config.Atajo = nuevo.ToString();
            GuardarConfig();
        }
        _atajoGlobal.Registrar(_atajo);
        return true;
    });

    // ================= varios =================

    private void CadaPoco()
    {
        if (_boveda.Abierta && _panel is null && _trabajando == 0 && !_enDialogo &&
            DateTime.Now - _ultimoUsoClave > TimeSpan.FromMinutes(_config.MinutosParaBloquear))
            Bloquear();

        List<string> textos;
        try { textos = _avisos.Pendientes(DateTime.Now); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }

        foreach (var texto in textos)
        {
            if (!_mascota.Presente) _bandeja.Notificar(texto);
            _mascota.Decir(texto);
        }
    }

    /// <summary>Evita que se apilen dos diálogos a la vez.</summary>
    private bool ConDialogo(Func<bool> accion)
    {
        if (_enDialogo) return false;
        _enDialogo = true;
        try { return accion(); }
        finally { _enDialogo = false; }
    }

    private static void Intentar(string que, Action accion)
    {
        try { accion(); }
        catch (Exception e) when (EsFalloDeArchivo(e))
        {
            Dialogo.Mensaje($"No se ha podido {que}", e.Message);
        }
    }

    private void GuardarConfig() => Intentar("guardar la configuración", () => _config.Guardar(RutaConfig));

    private void Salir()
    {
        if (_enDialogo || Ocupado()) return;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_bandeja is not null)
        {
            SystemEvents.SessionSwitch -= AlCambiarSesion;
            _mascota.EnEscritorio = false; // suelta los ganchos de Windows
            _atajoGlobal.Dispose();
            _bandeja.Dispose();
            _boveda.Cerrar();
            _almacen.LimpiarTemporales();
        }
        base.OnExit(e);
    }

    private void AlFallar(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        try { File.AppendAllText(Path.Combine(_datos, "errores.log"), $"{DateTime.Now:s}  {e.Exception}\n"); }
        catch (IOException) { }
        Dialogo.Mensaje("Algo ha fallado", e.Exception.Message + "\nLo he apuntado en errores.log.");
    }
}
