using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pliego.Nucleo;

public enum ResultadoPin { Correcto, Incorrecto, EnEspera, OtroEquipo }

/// <summary>
/// Guarda la clave maestra en boveda.json, envuelta de dos formas:
/// con el PIN (PBKDF2 + AES-GCM y además DPAPI) y con una clave de recuperación aleatoria.
/// </summary>
public sealed class Boveda
{
    private const int Iteraciones = 600_000;
    private const int FallosGratis = 5;
    private const string Base32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    private sealed class Fichero
    {
        public byte[] SalPin { get; set; } = [];
        public byte[] ClavePin { get; set; } = [];
        public byte[] SalRecuperacion { get; set; } = [];
        public byte[] ClaveRecuperacion { get; set; } = [];
        public int Fallos { get; set; }
        public DateTime? EsperaHasta { get; set; }
    }

    private readonly string _ruta;
    private readonly Func<DateTime> _ahora;
    private byte[]? _maestra;

    public Boveda(string ruta, Func<DateTime>? ahora = null)
    {
        _ruta = ruta;
        _ahora = ahora ?? (() => DateTime.UtcNow);
    }

    /// <summary>Hay PIN configurado.</summary>
    public bool Existe => File.Exists(_ruta) || File.Exists(Copia);
    public bool Abierta => _maestra is not null;
    /// <summary>Una copia: así bloquear no borra la clave que está usando otro hilo.</summary>
    public byte[] Clave => (byte[]?)_maestra?.Clone() ?? throw new InvalidOperationException("La carpeta está bloqueada.");
    private string Copia => _ruta + ".bak";

    public TimeSpan Espera
    {
        get
        {
            if (!Existe) return TimeSpan.Zero;
            var hasta = Leer().EsperaHasta;
            return hasta is { } h && h > _ahora() ? h - _ahora() : TimeSpan.Zero;
        }
    }

    public static bool PinValido(string pin) => pin.Length is >= 6 and <= 12 && pin.All(char.IsAsciiDigit);

    /// <summary>Activa el PIN y devuelve la clave de recuperación (solo se ve esta vez).</summary>
    public string Crear(string pin)
    {
        if (Existe) throw new InvalidOperationException("Ya hay un PIN.");
        if (!PinValido(pin)) throw new ArgumentException("El PIN son de 6 a 12 números.");

        var maestra = RandomNumberGenerator.GetBytes(32);
        var codigo = NuevoCodigo();
        var f = new Fichero { SalRecuperacion = RandomNumberGenerator.GetBytes(16) };
        f.ClaveRecuperacion = Envolver(maestra, DeRecuperacion(codigo, f.SalRecuperacion));
        PonerPin(f, pin, maestra);
        Guardar(f);
        _maestra = maestra;
        return codigo;
    }

    public ResultadoPin Abrir(string pin)
    {
        var f = Leer();
        if (f.EsperaHasta is { } h && h > _ahora()) return ResultadoPin.EnEspera;

        byte[] envuelta;
        try { envuelta = ProtectedData.Unprotect(f.ClavePin, null, DataProtectionScope.CurrentUser); }
        catch (CryptographicException) { return ResultadoPin.OtroEquipo; }

        try
        {
            _maestra = Desenvolver(envuelta, DePin(pin, f.SalPin));
        }
        catch (CryptographicException)
        {
            f.Fallos++;
            if (f.Fallos >= FallosGratis)
            {
                var segundos = 30 * Math.Pow(2, Math.Min(f.Fallos - FallosGratis, 6));
                f.EsperaHasta = _ahora().AddSeconds(segundos);
            }
            Guardar(f);
            return ResultadoPin.Incorrecto;
        }

        // Solo se reescribe si hace falta: cuanto menos se toque este archivo, mejor
        if (f.Fallos != 0 || f.EsperaHasta is not null || !File.Exists(_ruta) || !File.Exists(Copia))
        {
            f.Fallos = 0;
            f.EsperaHasta = null;
            Guardar(f);
        }
        return ResultadoPin.Correcto;
    }

    /// <summary>Con la clave de recuperación se pone un PIN nuevo (sirve también tras reinstalar Windows).</summary>
    public bool Recuperar(string codigo, string pinNuevo)
    {
        if (!PinValido(pinNuevo)) throw new ArgumentException("El PIN son de 6 a 12 números.");
        var f = Leer();
        byte[] maestra;
        try { maestra = Desenvolver(f.ClaveRecuperacion, DeRecuperacion(codigo, f.SalRecuperacion)); }
        catch (CryptographicException) { return false; }

        PonerPin(f, pinNuevo, maestra);
        f.Fallos = 0;
        f.EsperaHasta = null;
        Guardar(f);
        _maestra = maestra;
        return true;
    }

    public void Cerrar()
    {
        if (_maestra is not null) CryptographicOperations.ZeroMemory(_maestra);
        _maestra = null;
    }

    public void CambiarPin(string pinNuevo)
    {
        if (!PinValido(pinNuevo)) throw new ArgumentException("El PIN son de 6 a 12 números.");
        var f = Leer();
        PonerPin(f, pinNuevo, Clave);
        Guardar(f);
    }

    /// <summary>Quita el PIN. Antes hay que haber descifrado los archivos.</summary>
    public void Eliminar()
    {
        if (!Abierta) throw new InvalidOperationException("Hace falta abrirla antes de quitar el PIN.");
        File.Delete(_ruta);
        File.Delete(Copia);
        Cerrar();
    }

    private static void PonerPin(Fichero f, string pin, byte[] maestra)
    {
        f.SalPin = RandomNumberGenerator.GetBytes(16);
        var envuelta = Envolver(maestra, DePin(pin, f.SalPin));
        f.ClavePin = ProtectedData.Protect(envuelta, null, DataProtectionScope.CurrentUser);
    }

    private static byte[] DePin(string pin, byte[] sal) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, sal, Iteraciones, HashAlgorithmName.SHA256, 32);

    private static byte[] DeRecuperacion(string codigo, byte[] sal)
    {
        var limpio = new string(codigo.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.ASCII.GetBytes(limpio), 32, sal, "pliego-recuperacion"u8.ToArray());
    }

    /// <summary>32 letras al azar (160 bits) en grupos de 4.</summary>
    private static string NuevoCodigo()
    {
        var letras = new string(Enumerable.Range(0, 32).Select(_ => Base32[RandomNumberGenerator.GetInt32(32)]).ToArray());
        return string.Join("-", letras.Chunk(4).Select(g => new string(g)));
    }

    private static byte[] Envolver(byte[] maestra, byte[] clave)
    {
        var salida = new byte[12 + 16 + maestra.Length];
        RandomNumberGenerator.Fill(salida.AsSpan(0, 12));
        using var aes = new AesGcm(clave, 16);
        aes.Encrypt(salida.AsSpan(0, 12), maestra, salida.AsSpan(28), salida.AsSpan(12, 16));
        return salida;
    }

    private static byte[] Desenvolver(byte[] envuelta, byte[] clave)
    {
        if (envuelta.Length != 12 + 16 + 32) throw new CryptographicException("Clave dañada.");
        var maestra = new byte[32];
        using var aes = new AesGcm(clave, 16);
        aes.Decrypt(envuelta.AsSpan(0, 12), envuelta.AsSpan(28), envuelta.AsSpan(12, 16), maestra);
        return maestra;
    }

    /// <summary>Lee boveda.json y, si está dañado o no está, la copia.</summary>
    private Fichero Leer()
    {
        foreach (var ruta in new[] { _ruta, Copia })
        {
            try
            {
                if (File.Exists(ruta) && JsonSerializer.Deserialize<Fichero>(File.ReadAllText(ruta)) is { ClavePin.Length: > 0 } f)
                    return f;
            }
            catch (JsonException) { }
        }
        throw new CryptographicException("boveda.json está dañado. No lo borres: sin él no se pueden descifrar los archivos.");
    }

    private void Guardar(Fichero f)
    {
        var texto = JsonSerializer.Serialize(f);
        ArchivoSeguro.EscribirTexto(_ruta, texto);
        ArchivoSeguro.EscribirTexto(Copia, texto);
    }
}
