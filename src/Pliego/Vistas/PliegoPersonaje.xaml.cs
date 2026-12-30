using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Pliego.Vistas;

/// <summary>Umbra (el dibujo de Pliego) y todas sus animaciones. No sabe nada de archivos.</summary>
public partial class PliegoPersonaje : UserControl
{
    private readonly DispatcherTimer _parpadeo = new();
    private readonly DispatcherTimer _finGesto = new();
    private bool _dormido;
    private bool _abierta;

    public PliegoPersonaje()
    {
        InitializeComponent();

        // Cada capa recibe su dibujo de SpritesUmbra
        Capa.Filas = SpritesUmbra.Cuerpo;
        Ojos.Filas = SpritesUmbra.Ojos;
        OjosDormido.Filas = SpritesUmbra.OjosDormido;
        OjosFeliz.Filas = SpritesUmbra.OjosFeliz;
        SonrisaGrande.Filas = SpritesUmbra.Sonrisa;
        Boca.Filas = SpritesUmbra.Boca;
        ManoIzquierda.Filas = SpritesUmbra.Mano;
        ManoDerecha.Filas = SpritesUmbra.Mano;
        ManoDerecha.LayoutTransform = new ScaleTransform(-1, 1); // la izquierda, reflejada
        Candado.Filas = SpritesUmbra.Candado;
        PapelDibujo.Filas = SpritesUmbra.Papel;
        Zeta1.Filas = Zeta2.Filas = SpritesUmbra.Zeta;

        _parpadeo.Tick += (_, _) => Parpadear();
        _finGesto.Tick += (_, _) => { _finGesto.Stop(); PonerCara(); };
    }

    public bool Dormido => _dormido;

    public bool Bloqueado
    {
        set => Candado.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- aparecer y desaparecer ----------

    public void Aparecer()
    {
        _dormido = _abierta = false;
        PonerCara();
        Boca.Visibility = Visibility.Collapsed;
        Golpe.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        Golpe.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        Respirar(TimeSpan.FromSeconds(1.6));
        ProgramarParpadeo();

        var rebote = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut };
        Todo.BeginAnimation(OpacityProperty, De(0, 1, 200));
        Sombra.BeginAnimation(OpacityProperty, De(0, 1, 300));
        EntradaEscala.BeginAnimation(ScaleTransform.ScaleXProperty, De(0.2, 1, 450, rebote));
        EntradaEscala.BeginAnimation(ScaleTransform.ScaleYProperty, De(0.2, 1, 450, rebote));
        EntradaMover.BeginAnimation(TranslateTransform.YProperty, De(40, 0, 450, rebote));
    }

    public void Desaparecer(Action alTerminar)
    {
        var tirón = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseIn };
        var fundido = De(1, 0, 280, new QuadraticEase { EasingMode = EasingMode.EaseIn });
        fundido.Completed += (_, _) => { Parar(); alTerminar(); };

        EntradaEscala.BeginAnimation(ScaleTransform.ScaleXProperty, De(1, 0.2, 280, tirón));
        EntradaEscala.BeginAnimation(ScaleTransform.ScaleYProperty, De(1, 0.2, 280, tirón));
        EntradaMover.BeginAnimation(TranslateTransform.YProperty, De(0, 40, 280, tirón));
        Sombra.BeginAnimation(OpacityProperty, De(1, 0, 200));
        Todo.BeginAnimation(OpacityProperty, fundido);
    }

    /// <summary>Con la mascota oculta no debe gastar CPU.</summary>
    private void Parar()
    {
        _parpadeo.Stop();
        _finGesto.Stop();
        Respiro.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        Respiro.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        Flote.BeginAnimation(TranslateTransform.YProperty, null);
        SombraEscala.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        ManoIzqMover.BeginAnimation(TranslateTransform.YProperty, null);
        ManoDerMover.BeginAnimation(TranslateTransform.YProperty, null);
        AnimarZetas(false);
    }

    // ---------- gestos ----------

    /// <summary>Saltito y balanceo al llegar.</summary>
    public void Saludar()
    {
        Salto.BeginAnimation(TranslateTransform.YProperty, Fotogramas((0, 0), (160, -26), (330, 0), (450, -9), (560, 0)));
        Giro.BeginAnimation(RotateTransform.AngleProperty, Fotogramas((0, 0), (150, -8), (330, 7), (480, -4), (620, 0)));
        ManoDerMover.BeginAnimation(TranslateTransform.YProperty,
            Fotogramas((0, 0), (120, -30), (240, -18), (360, -30), (480, -18), (640, 0)));
        Alegrarse(900);
    }

    /// <summary>Abre la boca y se hincha un poco mientras le acercas un archivo.</summary>
    public void AbrirBoca(bool abierta)
    {
        if (abierta == _abierta) return;
        _abierta = abierta;
        if (abierta) Despertar();
        Boca.Visibility = abierta ? Visibility.Visible : Visibility.Collapsed;
        var curva = new BackEase { Amplitude = 0.8, EasingMode = EasingMode.EaseOut };
        Animar(Golpe, ScaleTransform.ScaleXProperty, abierta ? 1.07 : 1, 240, curva);
        Animar(Golpe, ScaleTransform.ScaleYProperty, abierta ? 1.05 : 1, 240, curva);
    }

    public void Comer()
    {
        Despertar();
        _abierta = false;
        Boca.Visibility = Visibility.Visible;

        var caer = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        Papel.BeginAnimation(OpacityProperty, Fotogramas((0, 1), (520, 1), (680, 0)));
        PapelMover.BeginAnimation(TranslateTransform.YProperty, De(-70, 70, 620, caer));
        PapelGiro.BeginAnimation(RotateTransform.AngleProperty, De(-16, 8, 620));
        var encoger = Fotogramas((0, 1), (420, 0.85), (650, 0.3));
        PapelEscala.BeginAnimation(ScaleTransform.ScaleXProperty, encoger);
        PapelEscala.BeginAnimation(ScaleTransform.ScaleYProperty, encoger);

        // La boca se cierra cuando el papel ya ha entrado y el cuerpo hace "glup"
        var cerrar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        cerrar.Tick += (_, _) => { cerrar.Stop(); if (!_abierta) Boca.Visibility = Visibility.Collapsed; };
        cerrar.Start();
        Golpe.BeginAnimation(ScaleTransform.ScaleXProperty, Fotogramas((0, 1), (600, 1), (740, 1.11), (880, 0.95), (1000, 1)));
        Golpe.BeginAnimation(ScaleTransform.ScaleYProperty, Fotogramas((0, 1), (600, 1), (740, 0.86), (880, 1.07), (1000, 1)));
        Alegrarse(1500, despuesDe: 600);
    }

    /// <summary>Dice que no con el cuerpo (carpeta, error, bloqueada).</summary>
    public void Negar()
    {
        Despertar();
        AbrirBoca(false);
        Giro.BeginAnimation(RotateTransform.AngleProperty, Fotogramas((0, 0), (90, -9), (210, 9), (330, -7), (450, 5), (560, 0)));
    }

    public void Dormir()
    {
        if (_dormido) return;
        _dormido = true;
        _parpadeo.Stop();
        PonerCara();
        Respirar(TimeSpan.FromSeconds(2.8));
        AnimarZetas(true);
    }

    public void Despertar()
    {
        if (!_dormido) return;
        _dormido = false;
        PonerCara();
        Respirar(TimeSpan.FromSeconds(1.6));
        AnimarZetas(false);
        ProgramarParpadeo();
        Salto.BeginAnimation(TranslateTransform.YProperty, Fotogramas((0, 0), (110, -12), (240, 0)));
    }

    /// <summary>Los ojos siguen al ratón. dx y dy van de -1 a 1.</summary>
    public void Mirar(double dx, double dy)
    {
        if (_dormido) dx = dy = 0;
        // Los ojos se mueven de píxel en píxel (6 unidades), como en un juego retro
        Mirada.X = Math.Round(Math.Clamp(dx * 1.4, -1, 1)) * 6;
        Mirada.Y = Math.Round(Math.Clamp(dy * 1.4, -1, 1)) * 6;
    }

    // ---------- piezas ----------

    private void Respirar(TimeSpan medio)
    {
        Respiro.BeginAnimation(ScaleTransform.ScaleXProperty, Latido(1.025, medio));
        Respiro.BeginAnimation(ScaleTransform.ScaleYProperty, Latido(0.97, medio));

        // Flota: sube y baja despacio, y la sombra se encoge cuando está más alto
        var vuelta = medio * 1.5;
        Flote.BeginAnimation(TranslateTransform.YProperty, Latido(-8, vuelta, desde: 0));
        SombraEscala.BeginAnimation(ScaleTransform.ScaleXProperty, Latido(0.85, vuelta));
        // Las manos van a su aire, un poco desacompasadas
        ManoIzqMover.BeginAnimation(TranslateTransform.YProperty, Latido(-6, vuelta * 0.8, desde: 2));
        ManoDerMover.BeginAnimation(TranslateTransform.YProperty, Latido(-6, vuelta * 0.9, desde: 0));
    }

    private static DoubleAnimation Latido(double hasta, TimeSpan medio, double desde = 1)
    {
        var a = new DoubleAnimation(desde, hasta, medio)
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Timeline.SetDesiredFrameRate(a, 30);
        return a;
    }

    private void ProgramarParpadeo()
    {
        _parpadeo.Interval = TimeSpan.FromMilliseconds(Random.Shared.Next(2200, 5800));
        _parpadeo.Start();
    }

    private void Parpadear()
    {
        var a = Fotogramas((0, 1), (70, 0.08), (160, 1));
        // De vez en cuando, parpadeo doble
        if (Random.Shared.Next(5) == 0) a = Fotogramas((0, 1), (70, 0.08), (150, 1), (230, 0.08), (320, 1));
        Parpado.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        ProgramarParpadeo();
    }

    private void Alegrarse(int milisegundos, int despuesDe = 0)
    {
        _finGesto.Stop();
        var cara = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(despuesDe) };
        cara.Tick += (_, _) =>
        {
            cara.Stop();
            if (_dormido) return;
            PonerCara(feliz: true);
            _finGesto.Interval = TimeSpan.FromMilliseconds(milisegundos - despuesDe);
            _finGesto.Start();
        };
        cara.Start();
    }

    private void PonerCara(bool feliz = false)
    {
        static Visibility V(bool si) => si ? Visibility.Visible : Visibility.Collapsed;
        Ojos.Visibility = V(!_dormido && !feliz);
        OjosDormido.Visibility = V(_dormido);
        OjosFeliz.Visibility = V(!_dormido && feliz);
        Sonrisa.Visibility = V(!_dormido && !feliz);
        SonrisaGrande.Visibility = V(!_dormido && feliz);
        BocaDormida.Visibility = V(_dormido);
        if (_dormido) Mirada.X = Mirada.Y = 0;
    }

    private void AnimarZetas(bool activas)
    {
        var i = 0;
        foreach (var z in new[] { Zeta1, Zeta2 })
        {
            var mover = (TranslateTransform)z.RenderTransform;
            if (!activas)
            {
                z.BeginAnimation(OpacityProperty, null);
                mover.BeginAnimation(TranslateTransform.YProperty, null);
                continue;
            }
            var inicio = TimeSpan.FromMilliseconds(900 * i++);
            var opacidad = Fotogramas((0, 0), (600, 1), (1800, 0), (2400, 0));
            var subir = Fotogramas((0, 10), (1800, -16), (2400, -16));
            foreach (var a in new[] { opacidad, subir })
            {
                a.BeginTime = inicio;
                a.RepeatBehavior = RepeatBehavior.Forever;
                Timeline.SetDesiredFrameRate(a, 30);
            }
            z.BeginAnimation(OpacityProperty, opacidad);
            mover.BeginAnimation(TranslateTransform.YProperty, subir);
        }
    }

    private static DoubleAnimation De(double desde, double hasta, int ms, IEasingFunction? curva = null) =>
        new(desde, hasta, TimeSpan.FromMilliseconds(ms)) { EasingFunction = curva };

    private static void Animar(Animatable objeto, DependencyProperty propiedad, double hasta, int ms, IEasingFunction? curva = null) =>
        objeto.BeginAnimation(propiedad, new DoubleAnimation(hasta, TimeSpan.FromMilliseconds(ms)) { EasingFunction = curva });

    private static DoubleAnimationUsingKeyFrames Fotogramas(params (int Ms, double Valor)[] puntos)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        foreach (var (ms, valor) in puntos)
            a.KeyFrames.Add(new EasingDoubleKeyFrame(valor, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),
                                                     new SineEase { EasingMode = EasingMode.EaseInOut }));
        return a;
    }
}
