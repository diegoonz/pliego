using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace Pliego.Nucleo;

public sealed record DatosArchivo(string Nombre, long Tamano, DateTime Fecha);

/// <summary>
/// Formato .plg: "PLG1" | sal (16) | largo de los datos (4) | nombre y tamaño cifrados | contenido en trozos.
/// Cada archivo usa su propia clave (derivada de la maestra con la sal), y cada trozo su propio nonce.
/// El último trozo va marcado, así que un archivo cortado no se da por bueno.
/// </summary>
public static class Cifrado
{
    private const int Trozo = 64 * 1024;
    private const int Etiqueta = 16;
    private static readonly byte[] Marca = "PLG1"u8.ToArray();

    public static void Cifrar(Stream origen, Stream destino, byte[] claveMaestra, DatosArchivo datos)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        using var aes = CrearAes(claveMaestra, sal);

        destino.Write(Marca);
        destino.Write(sal);

        var meta = JsonSerializer.SerializeToUtf8Bytes(datos);
        var largo = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(largo, meta.Length);
        destino.Write(largo);
        EscribirBloque(destino, aes, meta, Nonce(0, 0, final: true), sal);

        // Se lee un trozo por adelantado para saber cuál es el último
        var actual = new byte[Trozo];
        var siguiente = new byte[Trozo];
        var n = origen.ReadAtLeast(actual, Trozo, throwOnEndOfStream: false);
        for (long i = 0; ; i++)
        {
            var m = n == Trozo ? origen.ReadAtLeast(siguiente, Trozo, throwOnEndOfStream: false) : 0;
            var final = m == 0;
            EscribirBloque(destino, aes, actual.AsSpan(0, n), Nonce(1, i, final), sal);
            if (final) break;
            (actual, siguiente) = (siguiente, actual);
            n = m;
        }
    }

    public static DatosArchivo LeerDatos(Stream origen, byte[] claveMaestra)
    {
        var (aes, datos, _) = LeerCabecera(origen, claveMaestra);
        aes.Dispose();
        return datos;
    }

    public static DatosArchivo Descifrar(Stream origen, Stream destino, byte[] claveMaestra)
    {
        var (aes, datos, sal) = LeerCabecera(origen, claveMaestra);
        using (aes)
        {
            var actual = new byte[Trozo + Etiqueta];
            var siguiente = new byte[Trozo + Etiqueta];
            var n = origen.ReadAtLeast(actual, actual.Length, throwOnEndOfStream: false);
            for (long i = 0; ; i++)
            {
                var m = n == actual.Length ? origen.ReadAtLeast(siguiente, siguiente.Length, throwOnEndOfStream: false) : 0;
                var final = m == 0;
                destino.Write(AbrirBloque(aes, actual.AsSpan(0, n), Nonce(1, i, final), sal));
                if (final) break;
                (actual, siguiente) = (siguiente, actual);
                n = m;
            }
        }
        return datos;
    }

    private static (AesGcm, DatosArchivo, byte[]) LeerCabecera(Stream origen, byte[] claveMaestra)
    {
        var cabecera = new byte[4 + 16 + 4];
        if (origen.ReadAtLeast(cabecera, cabecera.Length, false) != cabecera.Length || !cabecera.AsSpan(0, 4).SequenceEqual(Marca))
            throw new CryptographicException("No es un archivo de Pliego.");

        var sal = cabecera[4..20];
        var largo = BinaryPrimitives.ReadInt32LittleEndian(cabecera.AsSpan(20));
        if (largo is <= 0 or > 16 * 1024) throw new CryptographicException("Cabecera dañada.");

        var bloque = new byte[largo + Etiqueta];
        origen.ReadExactly(bloque);
        var aes = CrearAes(claveMaestra, sal);
        try
        {
            var meta = AbrirBloque(aes, bloque, Nonce(0, 0, final: true), sal);
            return (aes, JsonSerializer.Deserialize<DatosArchivo>(meta)!, sal);
        }
        catch
        {
            aes.Dispose();
            throw;
        }
    }

    private static AesGcm CrearAes(byte[] maestra, byte[] sal)
    {
        var clave = HKDF.DeriveKey(HashAlgorithmName.SHA256, maestra, 32, sal, "pliego-archivo"u8.ToArray());
        var aes = new AesGcm(clave, Etiqueta);
        CryptographicOperations.ZeroMemory(clave);
        return aes;
    }

    private static byte[] Nonce(byte tipo, long contador, bool final)
    {
        var nonce = new byte[12];
        nonce[0] = tipo;
        BinaryPrimitives.WriteInt64LittleEndian(nonce.AsSpan(1), contador);
        nonce[11] = final ? (byte)1 : (byte)0;
        return nonce;
    }

    private static void EscribirBloque(Stream destino, AesGcm aes, ReadOnlySpan<byte> claro, byte[] nonce, byte[] sal)
    {
        var cifrado = new byte[claro.Length];
        var etiqueta = new byte[Etiqueta];
        aes.Encrypt(nonce, claro, cifrado, etiqueta, sal);
        destino.Write(cifrado);
        destino.Write(etiqueta);
    }

    private static byte[] AbrirBloque(AesGcm aes, ReadOnlySpan<byte> bloque, byte[] nonce, byte[] sal)
    {
        if (bloque.Length < Etiqueta) throw new CryptographicException("Archivo incompleto.");
        var claro = new byte[bloque.Length - Etiqueta];
        aes.Decrypt(nonce, bloque[..claro.Length], bloque[claro.Length..], claro, sal);
        return claro;
    }
}
