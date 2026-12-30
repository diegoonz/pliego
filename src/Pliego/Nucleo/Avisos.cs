using System.Text;
using System.Text.Json;

namespace Pliego.Nucleo;

public sealed class Recordatorio
{
    public string Texto { get; set; } = "";
    public DateTime Cuando { get; set; }
    public bool CadaDia { get; set; }
}

/// <summary>
/// Dos fuentes de avisos: los recordatorios (recordatorios.json) y el buzón avisos\,
/// donde cualquier script puede dejar un .txt para que Pliego lo diga.
/// </summary>
public sealed class Avisos
{
    private const int LargoMaximo = 200;
    // Sin escapar "+" ni las tildes, para poder editar el archivo a mano
    private static readonly JsonSerializerOptions Opciones = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private readonly string _recordatorios;

    public Avisos(string carpetaDatos)
    {
        _recordatorios = Path.Combine(carpetaDatos, "recordatorios.json");
        Buzon = Path.Combine(carpetaDatos, "avisos");
        Directory.CreateDirectory(Buzon);
    }

    public string Buzon { get; }

    public List<Recordatorio> Leer()
    {
        if (!File.Exists(_recordatorios)) return [];
        try { return JsonSerializer.Deserialize<List<Recordatorio>>(File.ReadAllText(_recordatorios), Opciones) ?? []; }
        catch (JsonException)
        {
            File.Copy(_recordatorios, _recordatorios + ".mal", overwrite: true);
            return [];
        }
    }

    public void Anadir(Recordatorio r)
    {
        var lista = Leer();
        lista.Add(r);
        Guardar(lista);
    }

    /// <summary>Devuelve los textos que tocan ahora y actualiza el archivo.</summary>
    public List<string> Pendientes(DateTime ahora)
    {
        var textos = new List<string>();
        var lista = Leer();
        var tocan = lista.Where(r => r.Cuando <= ahora).ToList();
        foreach (var r in tocan)
        {
            textos.Add(r.Texto);
            if (r.CadaDia)
                while (r.Cuando <= ahora) r.Cuando = r.Cuando.AddDays(1);
            else
                lista.Remove(r);
        }
        if (tocan.Count > 0) Guardar(lista);

        foreach (var archivo in Directory.GetFiles(Buzon, "*.txt"))
        {
            try
            {
                string texto;
                using (var lector = new StreamReader(archivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    var trozo = new char[LargoMaximo];
                    texto = new string(trozo, 0, lector.ReadBlock(trozo, 0, LargoMaximo)).Trim();
                }
                File.Delete(archivo);
                if (texto.Length > 0) textos.Add(texto);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Todavía lo están escribiendo: se lee en la siguiente vuelta
            }
        }
        return textos;
    }

    private void Guardar(List<Recordatorio> lista) =>
        ArchivoSeguro.EscribirTexto(_recordatorios, JsonSerializer.Serialize(lista, Opciones));
}
