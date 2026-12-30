using System.Windows;
using System.Windows.Media;

namespace Pliego.Vistas;

/// <summary>
/// Pinta un dibujo de pixel art (filas de letras + paleta) como cuadrados VECTORIALES, no como una imagen.
/// Así se ve igual de nítido a cualquier tamaño y con cualquier escalado de Windows: no hay un PNG que
/// estirar y emborronar. Cada color se dibuja en una sola geometría (menos trabajo para la tarjeta gráfica).
/// </summary>
public sealed class Pixeles : FrameworkElement
{
    private string[] _filas = [];
    private Drawing? _dibujo;

    /// <summary>Lo que mide un píxel del dibujo en unidades de WPF.</summary>
    public double Lado { get; set; } = 6;

    /// <summary>Filas del dibujo; cada letra es un color de <see cref="SpritesUmbra.Paleta"/>.</summary>
    public string[] Filas
    {
        get => _filas;
        set
        {
            _filas = value;
            _dibujo = Construir(value, SpritesUmbra.Paleta);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size disponible) =>
        new(_filas.Length == 0 ? 0 : _filas.Max(f => f.Length) * Lado, _filas.Length * Lado);

    protected override void OnRender(DrawingContext dc)
    {
        if (_dibujo is null) return;
        dc.PushTransform(new ScaleTransform(Lado, Lado));
        dc.DrawDrawing(_dibujo);
        dc.Pop();
    }

    private static readonly Dictionary<string[], Drawing> Cache = new(ReferenceEqualityComparer.Instance);

    private static Drawing Construir(string[] filas, IReadOnlyDictionary<char, Color> paleta)
    {
        if (Cache.TryGetValue(filas, out var hecho)) return hecho;

        var porColor = new Dictionary<char, GeometryGroup>();
        for (var y = 0; y < filas.Length; y++)
        {
            var fila = filas[y];
            for (var x = 0; x < fila.Length;)
            {
                var c = fila[x];
                var largo = 1;
                while (x + largo < fila.Length && fila[x + largo] == c) largo++; // un rectángulo por tramo del mismo color
                if (c != '.' && paleta.ContainsKey(c))
                {
                    if (!porColor.TryGetValue(c, out var grupo)) porColor[c] = grupo = new GeometryGroup();
                    // Un pelín más ancho y alto para que no se vean rendijas entre cuadrados al escalar
                    grupo.Children.Add(new RectangleGeometry(new Rect(x, y, largo + 0.02, 1.02)));
                }
                x += largo;
            }
        }

        var dibujo = new DrawingGroup();
        foreach (var (c, grupo) in porColor)
        {
            var pincel = new SolidColorBrush(paleta[c]);
            pincel.Freeze();
            grupo.Freeze();
            dibujo.Children.Add(new GeometryDrawing(pincel, null, grupo));
        }
        dibujo.Freeze();
        return Cache[filas] = dibujo;
    }
}
