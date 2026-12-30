using System.Text.Json;

namespace Pliego.Nucleo;

/// <summary>Lo que se guarda en config.json.</summary>
public sealed class Configuracion
{
    public string Atajo { get; set; } = "Ctrl+Alt+M";

    /// <summary>Versión del formato. 2: mascota un 25 % más pequeña y modo escritorio.</summary>
    public int Version { get; set; }

    /// <summary>Ancho de la mascota en unidades de WPF.</summary>
    public double Tamano { get; set; } = TamanoPorDefecto;

    public const double TamanoPorDefecto = 128;

    /// <summary>
    /// true: la mascota vive en el escritorio, siempre colocada y por debajo de todas las ventanas.
    /// false: modo antiguo, flota por encima de todo y se llama con el atajo.
    /// </summary>
    public bool ModoEscritorio { get; set; } = true;

    /// <summary>Carpeta donde se guardan los archivos. Vacío = la carpeta de datos.</summary>
    public string RutaCarpeta { get; set; } = "";

    /// <summary>true: al soltar se mueve; false: se copia.</summary>
    public bool MoverAlSoltar { get; set; } = true;

    public int MinutosParaBloquear { get; set; } = 2;
    public int MinutosParaDormir { get; set; } = 3;

    /// <summary>Última pestaña usada en el panel.</summary>
    public bool PanelEnProgramas { get; set; }

    public double? PosX { get; set; }
    public double? PosY { get; set; }

    public const int VersionActual = 2;

    // Sin escapar "+" ni las tildes, para poder editar el archivo a mano
    private static readonly JsonSerializerOptions Opciones = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static Configuracion Cargar(string ruta)
    {
        if (!File.Exists(ruta)) return new Configuracion { Version = VersionActual };
        try
        {
            var c = JsonSerializer.Deserialize<Configuracion>(File.ReadAllText(ruta), Opciones) ?? new Configuracion();
            if (c.Version < 2)
            {
                // Config de antes: la mascota pasa a ser un 25 % más pequeña y se estrena el modo escritorio
                c.Tamano = Math.Round(c.Tamano * 0.75);
                c.ModoEscritorio = true;
            }
            c.Version = VersionActual;
            c.Tamano = Math.Clamp(c.Tamano, 80, 400);
            c.MinutosParaBloquear = Math.Max(1, c.MinutosParaBloquear);
            c.MinutosParaDormir = Math.Max(1, c.MinutosParaDormir);
            return c;
        }
        catch (JsonException)
        {
            // Se aparta el archivo estropeado para no machacar lo que hubiera escrito a mano
            File.Copy(ruta, ruta + ".mal", overwrite: true);
            return new Configuracion { Version = VersionActual };
        }
    }

    public void Guardar(string ruta) => ArchivoSeguro.EscribirTexto(ruta, JsonSerializer.Serialize(this, Opciones));
}

public static class ArchivoSeguro
{
    /// <summary>Escribe en un temporal, lo vuelca al disco y renombra: si se va la luz no queda un JSON a medias.</summary>
    public static void EscribirTexto(string ruta, string texto)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        var temporal = ruta + ".tmp";
        using (var f = new FileStream(temporal, FileMode.Create, FileAccess.Write))
        {
            f.Write(System.Text.Encoding.UTF8.GetBytes(texto));
            f.Flush(flushToDisk: true);
        }
        File.Move(temporal, ruta, overwrite: true);
    }
}
