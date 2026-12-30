using System.IO.Compression;
using System.Security.Cryptography;

namespace Pliego.Nucleo;

/// <param name="Destino">Solo en los accesos: la carpeta real a la que apuntan.</param>
public sealed record Entrada(string Ruta, string Nombre, long Tamano, DateTime Fecha, bool Cifrada, bool EsCarpeta = false,
                             string? Destino = null)
{
    /// <summary>Un acceso no guarda la carpeta: solo recuerda dónde está (repositorios de Git).</summary>
    public bool EsAcceso => Destino is not null;
}

public sealed record ResultadoGuardar(bool Guardado, string? Aviso);

/// <summary>
/// La "carpeta": guardado\ (sin cifrar), cifrado\ (.plg) y temporal\ (copias descifradas para abrir).
/// Guarda archivos y carpetas enteras. Una carpeta sin PIN se copia tal cual dentro de guardado\;
/// con PIN se empaqueta en un ZIP y se cifra como un .plg más, con su nombre terminado en "/".
/// Regla: un original no se borra hasta haber comprobado que la copia es idéntica.
/// </summary>
public sealed class Almacen
{
    // Terminación propia, para no confundirse con archivos del usuario
    private const string Parcial = ".pliego-parcial";
    // En lo cifrado, un nombre que acaba en "/" es una carpeta empaquetada en ZIP
    private const string MarcaCarpeta = "/";
    // Archivo de texto con la ruta de una carpeta que se queda donde está
    private const string Acceso = ".pliego-acceso";
    private readonly Boveda _boveda;

    public Almacen(string raiz, Boveda boveda)
    {
        Raiz = Path.GetFullPath(raiz);
        _boveda = boveda;
        Directory.CreateDirectory(Claros);
        Directory.CreateDirectory(Secretos);
    }

    public string Raiz { get; }
    public string Claros => Path.Combine(Raiz, "guardado");
    public string Secretos => Path.Combine(Raiz, "cifrado");
    private string Temporal => Path.Combine(Raiz, "temporal");

    /// <summary>Cómo borrar desde el panel. Por defecto, a la papelera.</summary>
    public Action<string> Papelera { get; set; } = ruta =>
    {
        if (Directory.Exists(ruta))
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(ruta,
                Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        else
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(ruta,
                Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    };

    public bool EstaDentro(string ruta)
    {
        var completa = Path.GetFullPath(ruta);
        return Contiene(Raiz, completa) || (OtraProtegida is not null && Contiene(Path.GetFullPath(OtraProtegida), completa));
    }

    /// <summary>Otra carpeta que tampoco se puede "guardar" (la de config.json y boveda.json).</summary>
    public string? OtraProtegida { get; init; }

    /// <summary>Número de cosas guardadas (archivos y carpetas), también con la carpeta bloqueada.</summary>
    public int Cuantos => Directory.EnumerateFiles(Claros).Count(NoEsParcial)
                        + Directory.EnumerateDirectories(Claros).Count(NoEsParcial)
                        + Directory.EnumerateFiles(Secretos, "*.plg").Count();

    public List<Entrada> Listar()
    {
        var lista = new List<Entrada>();
        foreach (var ruta in Directory.EnumerateFiles(Claros).Where(NoEsParcial))
        {
            var info = new FileInfo(ruta);
            if (EsAcceso(ruta))
            {
                var destino = File.ReadAllText(ruta).Trim();
                var nombre = Path.GetFileName(Path.TrimEndingDirectorySeparator(destino));
                lista.Add(new Entrada(ruta, nombre, 0, info.LastWriteTime, false, EsCarpeta: true, Destino: destino));
                continue;
            }
            lista.Add(new Entrada(ruta, info.Name, info.Length, info.LastWriteTime, false));
        }
        foreach (var ruta in Directory.EnumerateDirectories(Claros).Where(NoEsParcial))
        {
            var info = new DirectoryInfo(ruta);
            var tamano = info.EnumerateFiles("*", TodoDentro).Sum(f => f.Length);
            lista.Add(new Entrada(ruta, info.Name, tamano, info.LastWriteTime, false, EsCarpeta: true));
        }

        if (_boveda.Abierta)
        {
            foreach (var ruta in Directory.EnumerateFiles(Secretos, "*.plg"))
            {
                try
                {
                    using var f = File.OpenRead(ruta);
                    var d = Cifrado.LeerDatos(f, _boveda.Clave);
                    var carpeta = d.Nombre.EndsWith(MarcaCarpeta, StringComparison.Ordinal);
                    lista.Add(new Entrada(ruta, d.Nombre.TrimEnd('/'), d.Tamano, d.Fecha, true, carpeta));
                }
                catch (Exception e) when (e is CryptographicException or EndOfStreamException)
                {
                    lista.Add(new Entrada(ruta, "(archivo dañado)", 0, File.GetLastWriteTime(ruta), true));
                }
            }
        }

        return [.. lista.OrderBy(e => e.Nombre, StringComparer.CurrentCultureIgnoreCase)];
    }

    public ResultadoGuardar Guardar(string origen, bool mover)
    {
        if (Directory.Exists(origen)) return GuardarCarpeta(origen, mover);
        var info = new FileInfo(origen);
        if (!info.Exists) return new(false, "Ese archivo ya no está.");
        if (info.LinkTarget is not null) return new(false, "No guardo enlaces simbólicos.");
        if (EstaDentro(info.FullName)) return new(false, "Ese archivo ya lo tengo yo.");
        if (_boveda.Existe && !_boveda.Abierta) return new(false, "La carpeta está bloqueada.");

        // Mientras se copia nadie puede escribir en el original; sí se permite borrarlo (lo hacemos nosotros)
        using var fuente = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (_boveda.Existe) GuardarCifrado(fuente, Datos(info));
        else GuardarClaro(fuente, info);

        if (!mover) return new(true, null);
        try
        {
            File.Delete(info.FullName);
            return new(true, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(true, $"He guardado una copia, pero no he podido quitar el original de «{info.Name}».");
        }
    }

    private void GuardarClaro(FileStream fuente, FileInfo info)
    {
        var destino = NombreLibre(Claros, info.Name);
        var parcial = destino + Parcial;
        try
        {
            using (var salida = new FileStream(parcial, FileMode.Create, FileAccess.Write))
            {
                fuente.CopyTo(salida);
                salida.Flush(flushToDisk: true);
            }

            fuente.Position = 0;
            var original = SHA256.HashData(fuente);
            using (var copia = File.OpenRead(parcial))
                if (!SHA256.HashData(copia).AsSpan().SequenceEqual(original))
                    throw new IOException("La copia no coincide con el original.");

            File.SetLastWriteTime(parcial, info.LastWriteTime);
            File.Move(parcial, destino);
        }
        finally
        {
            if (File.Exists(parcial)) File.Delete(parcial);
        }
    }

    private static DatosArchivo Datos(FileInfo info) => new(info.Name, info.Length, info.LastWriteTime);

    private string GuardarCifrado(Stream fuente, DatosArchivo datos)
    {
        var destino = Path.Combine(Secretos, Guid.NewGuid().ToString("N") + ".plg");
        var parcial = destino + Parcial;
        try
        {
            using (var salida = new FileStream(parcial, FileMode.Create, FileAccess.Write))
            {
                Cifrado.Cifrar(fuente, salida, _boveda.Clave, datos);
                salida.Flush(flushToDisk: true);
            }

            // Comprobación: descifrar lo escrito y comparar con el original
            fuente.Position = 0;
            var original = SHA256.HashData(fuente);
            using var hash = SHA256.Create();
            using (var cifrado = File.OpenRead(parcial))
            using (var comprobador = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write))
                Cifrado.Descifrar(cifrado, comprobador, _boveda.Clave);
            if (!hash.Hash!.AsSpan().SequenceEqual(original))
                throw new IOException("La copia cifrada no coincide con el original.");

            File.Move(parcial, destino);
            return destino;
        }
        finally
        {
            if (File.Exists(parcial)) File.Delete(parcial);
        }
    }

    /// <summary>
    /// Ruta para abrir el archivo. Si está cifrado, se descifra a temporal\ en solo lectura:
    /// así nadie edita una copia que se va a borrar al bloquear.
    /// </summary>
    public string ParaAbrir(Entrada e) => e.EsAcceso ? DestinoExistente(e)
        : !e.Cifrada ? e.Ruta
        : e.EsCarpeta ? CarpetaTemporal(e, "abrir", soloLectura: true)
        : CopiaTemporal(e, "abrir", soloLectura: true);

    /// <summary>Ruta para arrastrarlo fuera (la copia que se lleve el usuario es normal).</summary>
    public string ParaArrastrar(Entrada e) => e.EsAcceso ? DestinoExistente(e)
        : !e.Cifrada ? e.Ruta
        : e.EsCarpeta ? CarpetaTemporal(e, "sacar", soloLectura: false)
        : CopiaTemporal(e, "sacar", soloLectura: false);

    private string CopiaTemporal(Entrada e, string uso, bool soloLectura)
    {
        var carpeta = Path.Combine(Temporal, uso, Path.GetFileNameWithoutExtension(e.Ruta));
        Directory.CreateDirectory(carpeta);
        var destino = Path.Combine(carpeta, NombreSeguro(e.Nombre));
        // Si ya está abierto en otro programa se reutiliza esa copia
        if (!File.Exists(destino))
        {
            DescifrarA(e.Ruta, destino);
            if (soloLectura) File.SetAttributes(destino, FileAttributes.ReadOnly);
        }
        return destino;
    }

    /// <summary>Copia (descifrada si hace falta) a otra carpeta, sin pisar nada.</summary>
    public string SacarA(Entrada e, string carpeta)
    {
        var destino = NombreLibre(carpeta, NombreSeguro(e.Nombre));
        if (e.EsAcceso) CopiarCarpetaComprobada(DestinoExistente(e), destino);
        else if (e.EsCarpeta && e.Cifrada) DescifrarCarpetaA(e.Ruta, destino, soloLectura: false);
        else if (e.EsCarpeta) CopiarCarpetaComprobada(e.Ruta, destino);
        else if (e.Cifrada) DescifrarA(e.Ruta, destino);
        else File.Copy(e.Ruta, destino);
        return destino;
    }

    public void Borrar(Entrada e) => Papelera(e.Ruta);

    public bool HayCifrados => Directory.EnumerateFiles(Secretos, "*.plg").Any();

    /// <summary>Cifra lo que haya en claro. Un archivo que falle no para a los demás.</summary>
    public (int Hechos, List<string> Fallos) CifrarPendientes()
    {
        var hechos = 0;
        var fallos = new List<string>();
        foreach (var ruta in Directory.GetFiles(Claros).Where(NoEsParcial).Where(r => !EsAcceso(r)))
        {
            var info = new FileInfo(ruta);
            try
            {
                using var fuente = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var cifrado = GuardarCifrado(fuente, Datos(info));
                try
                {
                    info.IsReadOnly = false;
                    info.Delete();
                    hechos++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Si el original no se deja borrar, se quita la copia para no duplicarla en cada intento
                    File.Delete(cifrado);
                    throw;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
            {
                fallos.Add(info.Name);
            }
        }
        foreach (var ruta in Directory.GetDirectories(Claros).Where(NoEsParcial))
        {
            var nombre = Path.GetFileName(ruta);
            try
            {
                var cifrado = CifrarCarpeta(ruta);
                try
                {
                    BorrarCarpeta(ruta);
                    hechos++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    File.Delete(cifrado);
                    throw;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or InvalidDataException)
            {
                fallos.Add(nombre);
            }
        }
        return (hechos, fallos);
    }

    /// <summary>Devuelve todo a claro. Lo que falle se queda cifrado y se informa.</summary>
    public List<string> DescifrarTodo()
    {
        var fallos = new List<string>();
        foreach (var ruta in Directory.GetFiles(Secretos, "*.plg"))
        {
            var nombre = Path.GetFileName(ruta);
            try
            {
                DatosArchivo datos;
                using (var f = File.OpenRead(ruta)) datos = Cifrado.LeerDatos(f, _boveda.Clave);
                nombre = NombreSeguro(datos.Nombre);
                if (datos.Nombre.EndsWith(MarcaCarpeta, StringComparison.Ordinal))
                    DescifrarCarpetaA(ruta, NombreLibre(Claros, nombre), soloLectura: false);
                else
                    DescifrarA(ruta, NombreLibre(Claros, nombre));
                File.Delete(ruta);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or InvalidDataException)
            {
                fallos.Add(nombre);
            }
        }
        return fallos;
    }

    /// <summary>Restos de una operación cortada. El original seguía intacto, así que se pueden borrar.</summary>
    public void LimpiarParciales()
    {
        foreach (var resto in Directory.GetFiles(Claros, "*" + Parcial).Concat(Directory.GetFiles(Secretos, "*" + Parcial)))
        {
            try
            {
                File.SetAttributes(resto, FileAttributes.Normal);
                File.Delete(resto);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        foreach (var resto in Directory.GetDirectories(Claros, "*" + Parcial))
        {
            try { BorrarCarpeta(resto); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Borra las copias descifradas. Las que estén en uso se intentan la próxima vez.</summary>
    public void LimpiarTemporales()
    {
        if (!Directory.Exists(Temporal)) return;
        foreach (var archivo in Directory.GetFiles(Temporal, "*", SearchOption.AllDirectories))
        {
            try
            {
                File.SetAttributes(archivo, FileAttributes.Normal);
                File.Delete(archivo);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        // De dentro hacia fuera, para que las carpetas queden vacías antes de borrarlas
        foreach (var carpeta in Directory.GetDirectories(Temporal, "*", SearchOption.AllDirectories).OrderByDescending(c => c.Length))
        {
            try { Directory.Delete(carpeta); }
            catch (IOException) { }
        }
    }

    // ================= carpetas =================

    /// <summary>
    /// Todo lo de dentro, ocultos y de sistema incluidos. No hace falta saltarse los enlaces: una carpeta
    /// con enlaces no se acepta (ver <see cref="TieneEnlaces"/>), y así sí entran los archivos de OneDrive,
    /// que Windows marca como "punto de reanálisis" aunque no son enlaces.
    /// </summary>
    private static readonly EnumerationOptions TodoDentro = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = 0,
        IgnoreInaccessible = false
    };

    private ResultadoGuardar GuardarCarpeta(string origen, bool mover)
    {
        var completa = Path.GetFullPath(origen);
        if (string.Equals(Path.GetPathRoot(completa), completa, StringComparison.OrdinalIgnoreCase))
            return new(false, "No guardo un disco entero.");
        var info = new DirectoryInfo(Path.TrimEndingDirectorySeparator(completa));
        if (info.LinkTarget is not null) return new(false, "No guardo enlaces a carpetas.");
        if (EstaDentro(info.FullName)) return new(false, "Esa carpeta ya la tengo yo.");
        if (Contiene(info.FullName, Raiz) || (OtraProtegida is not null && Contiene(info.FullName, Path.GetFullPath(OtraProtegida))))
            return new(false, "Esa carpeta me contiene a mí: no puedo guardarla.");
        if (TieneEnlaces(info))
            return new(false, $"«{info.Name}» tiene enlaces o «junctions» dentro y al quitar el original podría perderse algo. No la guardo.");
        if (_boveda.Existe && !_boveda.Abierta) return new(false, "La carpeta está bloqueada.");

        // Un repositorio de Git no se mueve: GitHub Desktop, VS Code y los remotos lo buscan en su ruta.
        // Se guarda un acceso y el repo sigue donde está, así commits y pulls funcionan igual.
        if (EsRepositorio(info)) return GuardarAcceso(info);

        // Antes de copiar nada: si hay algo abierto dentro, el original no se podría quitar entero.
        // Renombrar una carpeta falla si algún archivo suyo está en uso, así que es una buena prueba.
        if (mover && !SePuedeApartar(info.FullName))
            return new(false, $"Hay algo abierto dentro de «{info.Name}» (¿un editor, GitHub Desktop, una terminal?). Ciérralo y vuelve a soltármela. No he tocado nada.");

        if (_boveda.Existe) CifrarCarpeta(info.FullName);
        else CopiarCarpetaComprobada(info.FullName, NombreLibre(Claros, info.Name));

        if (!mover) return new(true, null);

        // La copia ya está comprobada archivo por archivo. Primero se aparta el original con otro nombre
        // (todo o nada): si eso falla, el original queda intacto y no a medias.
        var apartada = info.FullName + ".pliego-borrando";
        try
        {
            Directory.Move(info.FullName, apartada);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(true, $"He guardado una copia, pero algo ha abierto «{info.Name}» mientras tanto y la he dejado entera donde estaba.");
        }
        try
        {
            BorrarCarpeta(apartada);
            return new(true, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(true, $"He guardado una copia. Queda por borrar «{Path.GetFileName(apartada)}»: ya no hace falta, puedes quitarla tú.");
        }
    }

    /// <summary>true si la carpeta es (o contiene en su raíz) un repositorio de Git.</summary>
    private static bool EsRepositorio(DirectoryInfo carpeta) =>
        Directory.Exists(Path.Combine(carpeta.FullName, ".git")) || File.Exists(Path.Combine(carpeta.FullName, ".git"));

    private ResultadoGuardar GuardarAcceso(DirectoryInfo carpeta)
    {
        var ya = Directory.EnumerateFiles(Claros, "*" + Acceso)
            .Any(a => Path.GetFullPath(File.ReadAllText(a).Trim()).Equals(carpeta.FullName, StringComparison.OrdinalIgnoreCase));
        if (ya) return new(false, $"«{carpeta.Name}» ya la tengo como acceso.");
        var archivo = NombreLibre(Claros, carpeta.Name + Acceso);
        ArchivoSeguro.EscribirTexto(archivo, carpeta.FullName);
        return new(true, $"«{carpeta.Name}» es un repositorio de Git: la dejo donde está y guardo un acceso, así los commits y pulls siguen igual.");
    }

    /// <summary>Prueba a renombrar la carpeta y la devuelve a su nombre: falla si hay algo en uso dentro.</summary>
    private static bool SePuedeApartar(string carpeta)
    {
        var prueba = carpeta + ".pliego-prueba";
        try
        {
            Directory.Move(carpeta, prueba);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        Directory.Move(prueba, carpeta);
        return true;
    }

    private static bool EsAcceso(string ruta) => ruta.EndsWith(Acceso, StringComparison.OrdinalIgnoreCase);

    private static string DestinoExistente(Entrada e) =>
        Directory.Exists(e.Destino) ? e.Destino!
        : throw new IOException($"La carpeta «{e.Nombre}» ya no está en {e.Destino}. Si la has movido, quita el acceso y vuelve a soltármela.");

    /// <summary>
    /// Copia una carpeta entera a <paramref name="destino"/> comprobando cada archivo con SHA-256.
    /// Se trabaja en "destino.pliego-parcial" y solo al final se renombra: o está entera o no está.
    /// </summary>
    private static void CopiarCarpetaComprobada(string origen, string destino)
    {
        var parcial = destino + Parcial;
        try
        {
            Directory.CreateDirectory(parcial);
            foreach (var carpeta in Directory.EnumerateDirectories(origen, "*", TodoDentro))
                Directory.CreateDirectory(Path.Combine(parcial, Path.GetRelativePath(origen, carpeta)));

            foreach (var archivo in Directory.EnumerateFiles(origen, "*", TodoDentro))
            {
                var relativa = Path.GetRelativePath(origen, archivo);
                var copia = Path.Combine(parcial, relativa);
                using (var fuente = new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    using (var salida = new FileStream(copia, FileMode.CreateNew, FileAccess.Write))
                    {
                        fuente.CopyTo(salida);
                        salida.Flush(flushToDisk: true);
                    }
                    fuente.Position = 0;
                    var original = SHA256.HashData(fuente);
                    using var leida = File.OpenRead(copia);
                    if (!SHA256.HashData(leida).AsSpan().SequenceEqual(original))
                        throw new IOException($"La copia de «{relativa}» no coincide con el original.");
                }
                File.SetLastWriteTime(copia, File.GetLastWriteTime(archivo));
                // Se conserva "oculto", pero no "solo lectura" (impediría borrarla luego)
                File.SetAttributes(copia, File.GetAttributes(archivo) & FileAttributes.Hidden | FileAttributes.Archive);
            }
            Directory.SetLastWriteTime(parcial, Directory.GetLastWriteTime(origen));
            Directory.Move(parcial, destino);
        }
        finally
        {
            if (Directory.Exists(parcial)) BorrarCarpeta(parcial);
        }
    }

    /// <summary>
    /// Empaqueta la carpeta en un ZIP (en temporal\), comprueba el ZIP contra los originales y lo cifra
    /// como un .plg cuyo nombre acaba en "/". El ZIP sin cifrar se borra siempre al acabar.
    /// </summary>
    private string CifrarCarpeta(string origen)
    {
        Directory.CreateDirectory(Temporal);
        var zip = Path.Combine(Temporal, Guid.NewGuid().ToString("N") + ".zip" + Parcial);
        try
        {
            long total = 0;
            using var paquete = new FileStream(zip, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            using (var escribir = new ZipArchive(paquete, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var carpeta in Directory.EnumerateDirectories(origen, "*", TodoDentro))
                    escribir.CreateEntry(Relativa(origen, carpeta) + "/");
                foreach (var archivo in Directory.EnumerateFiles(origen, "*", TodoDentro))
                {
                    var entrada = escribir.CreateEntry(Relativa(origen, archivo), CompressionLevel.Fastest);
                    var fecha = File.GetLastWriteTime(archivo);
                    if (fecha.Year is >= 1980 and <= 2107) entrada.LastWriteTime = fecha; // límites del formato ZIP
                    using var fuente = new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    using var dentro = entrada.Open();
                    fuente.CopyTo(dentro);
                    total += fuente.Length;
                }
            }
            paquete.Flush(flushToDisk: true);

            // Comprobación: cada archivo del ZIP tiene que ser idéntico a su original
            paquete.Position = 0;
            using (var leer = new ZipArchive(paquete, ZipArchiveMode.Read, leaveOpen: true))
            {
                foreach (var archivo in Directory.EnumerateFiles(origen, "*", TodoDentro))
                {
                    var entrada = leer.GetEntry(Relativa(origen, archivo))
                                  ?? throw new IOException($"Falta «{Path.GetFileName(archivo)}» en la copia.");
                    using var copia = entrada.Open();
                    using var fuente = new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    if (!SHA256.HashData(copia).AsSpan().SequenceEqual(SHA256.HashData(fuente)))
                        throw new IOException($"La copia de «{Path.GetFileName(archivo)}» no coincide con el original.");
                }
            }

            paquete.Position = 0;
            var datos = new DatosArchivo(Path.GetFileName(origen) + MarcaCarpeta, total, Directory.GetLastWriteTime(origen));
            return GuardarCifrado(paquete, datos);
        }
        finally
        {
            if (File.Exists(zip)) File.Delete(zip);
        }
    }

    /// <summary>Descifra una carpeta guardada con PIN y la deja en <paramref name="destino"/>.</summary>
    private void DescifrarCarpetaA(string origen, string destino, bool soloLectura)
    {
        Directory.CreateDirectory(Temporal);
        var zip = Path.Combine(Temporal, Guid.NewGuid().ToString("N") + ".zip" + Parcial);
        var parcial = destino + Parcial;
        try
        {
            using (var entrada = File.OpenRead(origen))
            using (var salida = new FileStream(zip, FileMode.CreateNew, FileAccess.Write))
                Cifrado.Descifrar(entrada, salida, _boveda.Clave);

            // ExtractToDirectory ya rechaza rutas que intenten salirse de la carpeta ("..\")
            ZipFile.ExtractToDirectory(zip, parcial, overwriteFiles: false);
            if (soloLectura)
                foreach (var archivo in Directory.EnumerateFiles(parcial, "*", TodoDentro))
                    File.SetAttributes(archivo, File.GetAttributes(archivo) | FileAttributes.ReadOnly);
            Directory.Move(parcial, destino);
        }
        finally
        {
            if (File.Exists(zip)) File.Delete(zip);
            if (Directory.Exists(parcial)) BorrarCarpeta(parcial);
        }
    }

    private string CarpetaTemporal(Entrada e, string uso, bool soloLectura)
    {
        var carpeta = Path.Combine(Temporal, uso, Path.GetFileNameWithoutExtension(e.Ruta));
        var destino = Path.Combine(carpeta, NombreSeguro(e.Nombre));
        // Si ya se abrió antes (y no se ha bloqueado), se reutiliza
        if (!Directory.Exists(destino))
        {
            Directory.CreateDirectory(carpeta);
            DescifrarCarpetaA(e.Ruta, destino, soloLectura);
        }
        return destino;
    }

    /// <summary>Borra una carpeta entera aunque tenga archivos de solo lectura.</summary>
    private static void BorrarCarpeta(string ruta)
    {
        foreach (var archivo in Directory.EnumerateFiles(ruta, "*", TodoDentro))
            File.SetAttributes(archivo, FileAttributes.Normal);
        Directory.Delete(ruta, recursive: true);
    }

    /// <summary>
    /// true si dentro hay enlaces simbólicos o «junctions». Al borrar el original se podría perder lo que
    /// apuntan, o entrar en un bucle. Los archivos de OneDrive no cuentan: no tienen destino de enlace.
    /// </summary>
    private static bool TieneEnlaces(DirectoryInfo carpeta)
    {
        var soloEste = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
        var pendientes = new Stack<DirectoryInfo>();
        pendientes.Push(carpeta);
        while (pendientes.TryPop(out var actual))
        {
            foreach (var hijo in actual.EnumerateFileSystemInfos("*", soloEste))
            {
                if (hijo.LinkTarget is not null) return true;
                if (hijo is DirectoryInfo sub) pendientes.Push(sub);
            }
        }
        return false;
    }

    /// <summary>true si <paramref name="hijo"/> es <paramref name="padre"/> o está dentro de ella.</summary>
    private static bool Contiene(string padre, string hijo)
    {
        padre = Path.TrimEndingDirectorySeparator(padre);
        hijo = Path.TrimEndingDirectorySeparator(hijo);
        return hijo.Equals(padre, StringComparison.OrdinalIgnoreCase)
            || hijo.StartsWith(padre + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string Relativa(string origen, string ruta) => Path.GetRelativePath(origen, ruta).Replace('\\', '/');

    private void DescifrarA(string origen, string destino)
    {
        var parcial = destino + Parcial;
        try
        {
            DatosArchivo datos;
            using (var entrada = File.OpenRead(origen))
            using (var salida = new FileStream(parcial, FileMode.Create, FileAccess.Write))
            {
                datos = Cifrado.Descifrar(entrada, salida, _boveda.Clave);
                salida.Flush(flushToDisk: true);
            }
            File.SetLastWriteTime(parcial, datos.Fecha);
            File.Move(parcial, destino);
        }
        finally
        {
            if (File.Exists(parcial)) File.Delete(parcial);
        }
    }

    private static bool NoEsParcial(string ruta) => !ruta.EndsWith(Parcial, StringComparison.OrdinalIgnoreCase);

    private static string NombreSeguro(string nombre)
    {
        var solo = Path.GetFileName(nombre.TrimEnd('/', '\\'));
        return string.IsNullOrWhiteSpace(solo) || solo is "." or ".." ? "archivo" : solo;
    }

    /// <summary>"foto.png", "foto (2).png", "foto (3).png"…</summary>
    private static string NombreLibre(string carpeta, string nombre)
    {
        var destino = Path.Combine(carpeta, nombre);
        for (var i = 2; File.Exists(destino) || Directory.Exists(destino); i++)
            destino = Path.Combine(carpeta, $"{Path.GetFileNameWithoutExtension(nombre)} ({i}){Path.GetExtension(nombre)}");
        return destino;
    }
}
