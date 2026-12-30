using System.Text.Json;

namespace Pliego.Nucleo;

/// <summary>Un acceso a un programa. Destino es "app:ID" (instalado en Windows) o una dirección web.</summary>
public sealed record Programa(string Nombre, string Destino, string Bloque)
{
    public const string PrefijoApp = "app:";

    public bool EsApp => Destino.StartsWith(PrefijoApp, StringComparison.Ordinal);
    public string IdApp => EsApp ? Destino[PrefijoApp.Length..] : "";

    /// <summary>Solo se admiten apps instaladas y direcciones http/https: nada de rutas ni órdenes sueltas.</summary>
    public static bool DestinoValido(string destino) =>
        destino.StartsWith(PrefijoApp, StringComparison.Ordinal)
            ? destino.Length > PrefijoApp.Length && destino.IndexOf('"') < 0
            : Uri.TryCreate(destino, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);
}

/// <summary>La lista de programas de este equipo (programas.json). Pliego no mueve ni toca los programas.</summary>
public sealed class ListaProgramas
{
    public const string Ocio = "Diario y ocio";
    public const string Trabajo = "Trabajo";
    public static readonly string[] Bloques = [Ocio, Trabajo];

    private static readonly JsonSerializerOptions Opciones = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _ruta;
    private readonly List<Programa> _todos;

    private ListaProgramas(string ruta, List<Programa> todos)
    {
        _ruta = ruta;
        _todos = todos;
    }

    public IReadOnlyList<Programa> Todos => _todos;

    private static List<Programa> PorDefecto() =>
    [
        new("SoundCloud", "app:soundcloud.com-11A6A179_mz0ydhkgwkv3y!App", Ocio),
        new("Spotify", "app:SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", Ocio),
        new("Google Play Games", @"app:{6D809377-6AF0-444B-8957-A3773F02200E}\Google\Play Games\Bootstrapper.exe", Ocio),
        new("Discord", "app:com.squirrel.Discord.Discord", Ocio),
        new("Suno", "https://suno.com", Trabajo),
        new("HeyGen", "https://app.heygen.com", Trabajo),
    ];

    /// <summary>La primera vez trae la lista inicial. Si el archivo está estropeado, se aparta.</summary>
    public static ListaProgramas Cargar(string ruta)
    {
        if (!File.Exists(ruta)) return new(ruta, PorDefecto());
        try
        {
            var leidos = JsonSerializer.Deserialize<List<Programa?>>(File.ReadAllText(ruta), Opciones) ?? [];
            return new(ruta, [.. leidos.OfType<Programa>().Where(p =>
                !string.IsNullOrWhiteSpace(p.Nombre) && p.Destino is not null && Programa.DestinoValido(p.Destino))]);
        }
        catch (JsonException)
        {
            File.Copy(ruta, ruta + ".mal", overwrite: true);
            return new(ruta, PorDefecto());
        }
    }

    /// <summary>Añade o, si ese destino ya estaba, lo sustituye.</summary>
    public void Anadir(Programa nuevo)
    {
        if (string.IsNullOrWhiteSpace(nuevo.Nombre) || !Programa.DestinoValido(nuevo.Destino))
            throw new ArgumentException("Ese acceso no es válido.");
        _todos.RemoveAll(p => p.Destino.Equals(nuevo.Destino, StringComparison.OrdinalIgnoreCase));
        _todos.Add(nuevo);
        Guardar();
    }

    public void Quitar(Programa programa)
    {
        if (_todos.Remove(programa)) Guardar();
    }

    public void Mover(Programa programa, string bloque)
    {
        var i = _todos.IndexOf(programa);
        if (i < 0) return;
        _todos[i] = programa with { Bloque = bloque };
        Guardar();
    }

    private void Guardar() => ArchivoSeguro.EscribirTexto(_ruta, JsonSerializer.Serialize(_todos, Opciones));
}
