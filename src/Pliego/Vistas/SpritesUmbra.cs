using System.Windows.Media;

namespace Pliego.Vistas;

/// <summary>
/// Los dibujos de Umbra, píxel a píxel. Cada letra es un color de <see cref="Paleta"/> y '.' es transparente.
/// Las capas de la cara usan la misma rejilla que el cuerpo (32 de ancho) para quedar alineadas.
/// Generado con un script de Python a partir de media figura reflejada (por eso es simétrica).
/// </summary>
internal static class SpritesUmbra
{
    public static readonly IReadOnlyDictionary<char, Color> Paleta = new Dictionary<char, Color>
    {
        ['K'] = (Color)ColorConverter.ConvertFromString("#070914"), // contorno
        ['D'] = (Color)ColorConverter.ConvertFromString("#141a36"), // capa oscura
        ['M'] = (Color)ColorConverter.ConvertFromString("#232c5e"), // capa
        ['L'] = (Color)ColorConverter.ConvertFromString("#3b4a9a"), // borde de luz
        ['H'] = (Color)ColorConverter.ConvertFromString("#5a6fd0"), // brillo
        ['I'] = (Color)ColorConverter.ConvertFromString("#04050c"), // interior de la capucha
        ['R'] = (Color)ColorConverter.ConvertFromString("#e0283f"), // broche
        ['r'] = (Color)ColorConverter.ConvertFromString("#8f1424"), // broche en sombra
        ['C'] = (Color)ColorConverter.ConvertFromString("#7df6ff"), // brillo cian
        ['c'] = (Color)ColorConverter.ConvertFromString("#2bb8d9"), // cian apagado
        ['W'] = (Color)ColorConverter.ConvertFromString("#ffffff"), // blanco
        ['G'] = (Color)ColorConverter.ConvertFromString("#f2b84b"), // oro
        ['g'] = (Color)ColorConverter.ConvertFromString("#b07a22"), // oro oscuro
        ['P'] = (Color)ColorConverter.ConvertFromString("#e9f2ff"), // papel
        ['p'] = (Color)ColorConverter.ConvertFromString("#9fb3d6"), // renglón
    };

    /// <summary>Capucha con puntas, luna en la frente, broche rojo y capa deshilachada.</summary>
    public static readonly string[] Cuerpo =
    [
        ".",
        ".",
        ".",
        "...KK......................KK",
        "...KLKK...KKKKKKKKKKKK...KKLK",
        "...KLLMKKKMMMMMMMMMMMMKKKMLLK",
        "...KLMMMMMMLLLLLCCLLLMMMMMMLK",
        "..KLMMMLLLLLHHHCHHHHLLLLLMMMLK",
        "..KLMMLLHHHMMMMMCCMMMHHHLLMMLK",
        "..KMMLHMMKKKKKKKKKKKKKKMMHLMMK",
        "..KMLHMKIIIIIIIIIIIIIIIIKMHLMK",
        "..KMLMKIIIIIIIIIIIIIIIIIIKMLMK",
        "..KMLMKIIIIIIIIIIIIIIIIIIKMLMK",
        "..KMLMKIIIIIIIIIIIIIIIIIIKMLMK",
        "..KMLMKIIIIIIIIIIIIIIIIIIKMLMK",
        "..KMMLMKIIIIIIIIIIIIIIIIKMLMMK",
        "..KMMLMMKIIIIIIIIIIIIIIKMMLMMK",
        "..KMMMLMMKKIIIIIIIIIIKKMMLMMMK",
        ".KMMMLMMMMKKKKRRRRKKKKMMMMLMMMK",
        ".KMMMLMMDDDDDDRrrRDDDDDDMMLMMMK",
        "KMMMLMMDDDDDDDRRRRDDDDDDDMMLMMMK",
        "KMMLMDDDDDDDDDDrrDDDDDDDDDDMLMMK",
        "KMMLMDDDDDDDDDDDDDDDDDDDDDDMLMMK",
        "KMLMDDDDDDDDDDDDDDDDDDDDDDDDMLMK",
        "KMLMDDDDDDDDDDDDDDDDDDDDDDDDMLMK",
        "KMMDDDDDDDDDDDDDDDDDDDDDDDDDDMMK",
        ".KMDDDDDDDDDDDDDDDDDDDDDDDDDDMK",
        ".KDDDKDDDDDKDDDDDDDDKDDDDDKDDDK",
        "..KDK.KDDDK.KDDDDDDK.KDDDK.KDK",
        "..KK...KDK...KDKKDK...KDK...KK",
        "........K.....KKKK.....K"
    ];
    /// <summary>Ojos rasgados que brillan.</summary>
    public static readonly string[] Ojos =
    [
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        "...........CC......CC",
        "...........cCC....CCc"
    ];
    /// <summary>Ojos cerrados.</summary>
    public static readonly string[] OjosDormido =
    [
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        "...........ccc....ccc"
    ];
    /// <summary>Ojos contentos (^ ^).</summary>
    public static readonly string[] OjosFeliz =
    [
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        "............C......C",
        "...........C.C....C.C"
    ];
    /// <summary>Boca abierta: cuando le acercas un archivo.</summary>
    public static readonly string[] Boca =
    [
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        "..............CCCC",
        ".............cccccc"
    ];
    /// <summary>Sonrisa al saludar o tras comerse un archivo.</summary>
    public static readonly string[] Sonrisa =
    [
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        ".",
        "............C......C",
        ".............CCCCCC"
    ];
    /// <summary>Mano flotante (la derecha es la misma reflejada).</summary>
    public static readonly string[] Mano =
    [
        "..KK",
        ".KLMK",
        "KLMMK",
        "KMMDK",
        ".KKK"
    ];
    /// <summary>Hay PIN y está bloqueado.</summary>
    public static readonly string[] Candado =
    [
        "..KKKK",
        ".KG..GK",
        ".KG..GK",
        "KGGGGGGK",
        "KGGgGGGK",
        "KGGgGGGK",
        "KggggggK",
        ".KKKKKK"
    ];
    /// <summary>El archivo que se traga.</summary>
    public static readonly string[] Papel =
    [
        "KKKKK",
        "KPPPKK",
        "KPPPPPK",
        "KpppppK",
        "KPPPPPK",
        "KpppPPK",
        "KPPPPPK",
        "KKKKKKK"
    ];
    /// <summary>Cuando duerme.</summary>
    public static readonly string[] Zeta =
    [
        "CCCC",
        "..C",
        ".C",
        "CCCC"
    ];
}
