using System.Security.Cryptography;
using Pliego.Nucleo;

namespace Pliego.Tests;

/// <summary>Guardar carpetas enteras (demos, scripts, pruebas…), con y sin PIN.</summary>
public sealed class CarpetasTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pliego-carpetas-").FullName;
    private readonly Boveda _boveda;
    private readonly Almacen _almacen;

    public CarpetasTests()
    {
        _boveda = new Boveda(Path.Combine(_dir, "datos", "boveda.json"));
        _almacen = new Almacen(Path.Combine(_dir, "datos"), _boveda)
        {
            Papelera = r => { if (Directory.Exists(r)) Directory.Delete(r, true); else File.Delete(r); }
        };
    }

    public void Dispose()
    {
        foreach (var f in Directory.GetFiles(_dir, "*", SearchOption.AllDirectories))
            File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Una carpeta de demo con subcarpetas, una vacía y un archivo oculto.</summary>
    private string Demo(string nombre)
    {
        var raiz = Path.Combine(_dir, nombre);
        Directory.CreateDirectory(Path.Combine(raiz, "cmd", "vacia"));
        File.WriteAllBytes(Path.Combine(raiz, "demo.exe"), RandomNumberGenerator.GetBytes(200_000));
        File.WriteAllText(Path.Combine(raiz, "cmd", "lanzar.cmd"), "@echo hola");
        var oculto = Path.Combine(raiz, "config.ini");
        File.WriteAllText(oculto, "x=1");
        File.SetAttributes(oculto, FileAttributes.Hidden);
        return raiz;
    }

    /// <summary>Huella de toda la carpeta: rutas, contenidos y subcarpetas.</summary>
    private static string Huella(string carpeta)
    {
        var archivos = Directory.EnumerateFiles(carpeta, "*", SearchOption.AllDirectories).Order()
            .Select(f => Path.GetRelativePath(carpeta, f) + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
        var carpetas = Directory.EnumerateDirectories(carpeta, "*", SearchOption.AllDirectories)
            .Select(d => Path.GetRelativePath(carpeta, d)).Order();
        return string.Join("|", archivos) + "#" + string.Join("|", carpetas);
    }

    [Fact]
    public void Sin_PIN_guarda_la_carpeta_entera_y_quita_el_original()
    {
        var demos = Demo("Demos");
        var antes = Huella(demos);

        var r = _almacen.Guardar(demos, mover: true);

        Assert.True(r.Guardado);
        Assert.False(Directory.Exists(demos));
        var e = Assert.Single(_almacen.Listar());
        Assert.True(e.EsCarpeta);
        Assert.Equal("Demos", e.Nombre);
        Assert.Equal(antes, Huella(_almacen.ParaAbrir(e)));
    }

    [Fact]
    public void Sacar_una_carpeta_la_devuelve_entera()
    {
        var demos = Demo("Demos");
        var antes = Huella(demos);
        _almacen.Guardar(demos, mover: true);
        var fuera = Directory.CreateDirectory(Path.Combine(_dir, "fuera")).FullName;

        var sacada = _almacen.SacarA(_almacen.Listar().Single(), fuera);

        Assert.Equal(antes, Huella(sacada));
    }

    [Fact]
    public void No_guarda_la_carpeta_que_lo_contiene_ni_las_que_tienen_enlaces()
    {
        Assert.False(_almacen.Guardar(_dir, mover: true).Guardado);

        var conEnlace = Demo("ConEnlace");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(conEnlace, "atajo"), _dir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return; // en Windows crear enlaces puede requerir el modo desarrollador
        }
        Assert.False(_almacen.Guardar(conEnlace, mover: true).Guardado);
        Assert.True(Directory.Exists(conEnlace));
    }

    [Fact]
    public void Con_PIN_la_carpeta_va_cifrada_y_vuelve_identica()
    {
        Demo("Vieja");
        _almacen.Guardar(Path.Combine(_dir, "Vieja"), mover: true);
        _boveda.Crear("432100");
        Assert.Equal(1, _almacen.CifrarPendientes().Hechos);
        Assert.Empty(Directory.GetDirectories(_almacen.Claros));

        var nueva = Demo("Secretas");
        var antes = Huella(nueva);
        Assert.True(_almacen.Guardar(nueva, mover: true).Guardado);
        // El ZIP intermedio, que va sin cifrar, no se queda en el disco
        var temporal = Path.Combine(_almacen.Raiz, "temporal");
        Assert.Empty(Directory.Exists(temporal) ? Directory.GetFiles(temporal, "*", SearchOption.AllDirectories) : []);

        var e = _almacen.Listar().Single(x => x.Nombre == "Secretas");
        Assert.True(e.EsCarpeta && e.Cifrada);
        Assert.Equal(antes, Huella(_almacen.ParaAbrir(e)));

        _almacen.LimpiarTemporales();
        _boveda.Cerrar();
        Assert.Empty(_almacen.Listar());
        Assert.Equal(2, _almacen.Cuantos);

        Assert.Equal(ResultadoPin.Correcto, _boveda.Abrir("432100"));
        Assert.Empty(_almacen.DescifrarTodo());
        var vuelta = _almacen.Listar().Single(x => x.Nombre == "Secretas");
        Assert.False(vuelta.Cifrada);
        Assert.Equal(antes, Huella(vuelta.Ruta));
    }

    [Fact]
    public void Una_copia_de_carpeta_a_medias_no_se_ve_y_se_limpia()
    {
        Directory.CreateDirectory(Path.Combine(_almacen.Claros, "Cortada.pliego-parcial"));
        Assert.Empty(_almacen.Listar());
        _almacen.LimpiarParciales();
        Assert.Empty(Directory.GetDirectories(_almacen.Claros));
    }

    [Fact]
    public void Un_repositorio_de_Git_se_guarda_como_acceso_y_no_se_mueve()
    {
        var repo = Demo("Portatil");
        Directory.CreateDirectory(Path.Combine(repo, ".git", "objects"));
        File.WriteAllText(Path.Combine(repo, ".git", "HEAD"), "ref: refs/heads/main");
        var antes = Huella(repo);

        var r = _almacen.Guardar(repo, mover: true);

        Assert.True(r.Guardado);
        Assert.Equal(antes, Huella(repo)); // el repo sigue intacto en su sitio
        var e = Assert.Single(_almacen.Listar());
        Assert.True(e.EsAcceso && e.EsCarpeta);
        Assert.Equal("Portatil", e.Nombre);
        Assert.Equal(repo, _almacen.ParaAbrir(e));
        Assert.False(_almacen.Guardar(repo, mover: true).Guardado); // no se duplica

        _almacen.Borrar(e); // quitar el acceso no borra el repo
        Assert.Empty(_almacen.Listar());
        Assert.Equal(antes, Huella(repo));
    }

    [Fact]
    public void Con_PIN_un_acceso_no_se_cifra()
    {
        var repo = Demo("Repo");
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        _almacen.Guardar(repo, mover: true);
        _boveda.Crear("432100");
        Assert.Equal(0, _almacen.CifrarPendientes().Hechos);
        Assert.True(_almacen.Listar().Single().EsAcceso);
    }

    [Fact]
    public void Con_algo_abierto_dentro_no_mueve_ni_deja_nada_a_medias()
    {
        if (!OperatingSystem.IsWindows()) return; // el bloqueo de archivos abiertos es cosa de Windows
        var demos = Demo("Abierta");
        var antes = Huella(demos);
        using (new FileStream(Path.Combine(demos, "cmd", "lanzar.cmd"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var r = _almacen.Guardar(demos, mover: true);
            Assert.False(r.Guardado);
        }
        Assert.Equal(antes, Huella(demos));
        Assert.Empty(_almacen.Listar());
    }
}
