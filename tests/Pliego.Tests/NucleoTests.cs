using System.Security.Cryptography;
using System.Windows.Input;
using Pliego.Nucleo;

namespace Pliego.Tests;

public sealed class NucleoTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pliego-test-").FullName;
    private readonly Boveda _boveda;
    private readonly Almacen _almacen;

    public NucleoTests()
    {
        _boveda = new Boveda(Path.Combine(_dir, "datos", "boveda.json"));
        _almacen = new Almacen(Path.Combine(_dir, "datos"), _boveda) { Papelera = File.Delete };
    }

    public void Dispose()
    {
        foreach (var f in Directory.GetFiles(_dir, "*", SearchOption.AllDirectories))
            File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(_dir, recursive: true);
    }

    private string Crear(string nombre, int bytes = 100)
    {
        var ruta = Path.Combine(_dir, nombre);
        File.WriteAllBytes(ruta, RandomNumberGenerator.GetBytes(bytes));
        return ruta;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(65536)]
    [InlineData(65537)]
    [InlineData(200_000)]
    public void Cifrar_y_descifrar_devuelve_lo_mismo(int largo)
    {
        var clave = RandomNumberGenerator.GetBytes(32);
        var datos = RandomNumberGenerator.GetBytes(largo);
        var cifrado = new MemoryStream();
        Cifrado.Cifrar(new MemoryStream(datos), cifrado, clave, new DatosArchivo("a.bin", largo, DateTime.Now));

        var salida = new MemoryStream();
        cifrado.Position = 0;
        var meta = Cifrado.Descifrar(cifrado, salida, clave);

        Assert.Equal("a.bin", meta.Nombre);
        Assert.Equal(datos, salida.ToArray());
    }

    [Fact]
    public void Un_archivo_cortado_o_tocado_no_se_descifra()
    {
        var clave = RandomNumberGenerator.GetBytes(32);
        var cifrado = new MemoryStream();
        Cifrado.Cifrar(new MemoryStream(new byte[200_000]), cifrado, clave, new DatosArchivo("a", 200_000, DateTime.Now));
        var bytes = cifrado.ToArray();

        // Cortado justo en el borde de un trozo
        var finalEntero = 200_000 - 3 * 65536 + 16;
        Assert.ThrowsAny<CryptographicException>(() =>
            Cifrado.Descifrar(new MemoryStream(bytes[..^finalEntero]), new MemoryStream(), clave));

        bytes[^40] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() =>
            Cifrado.Descifrar(new MemoryStream(bytes), new MemoryStream(), clave));
    }

    [Fact]
    public void Mover_quita_el_original_y_no_pisa_nombres_repetidos()
    {
        var uno = Crear("nota.txt");
        Assert.True(_almacen.Guardar(uno, mover: true).Guardado);
        Assert.False(File.Exists(uno));

        var otro = Crear("nota.txt");
        Assert.True(_almacen.Guardar(otro, mover: false).Guardado);
        Assert.True(File.Exists(otro));

        Assert.Equal(["nota (2).txt", "nota.txt"], _almacen.Listar().Select(e => e.Nombre).Order());
    }

    [Fact]
    public void No_guarda_la_carpeta_que_lo_contiene_ni_lo_que_ya_tiene()
    {
        Assert.False(_almacen.Guardar(_dir, mover: true).Guardado);
        _almacen.Guardar(Crear("a.txt"), mover: true);
        var dentro = _almacen.Listar().Single().Ruta;

        Assert.False(_almacen.Guardar(dentro, mover: true).Guardado);
        Assert.True(File.Exists(dentro));
    }

    [Fact]
    public void Si_el_original_es_de_solo_lectura_avisa_y_no_lo_pierde()
    {
        var ruta = Crear("fijo.txt");
        File.SetAttributes(ruta, FileAttributes.ReadOnly);

        var r = _almacen.Guardar(ruta, mover: true);

        Assert.True(r.Guardado);
        Assert.NotNull(r.Aviso);
        Assert.True(File.Exists(ruta));
    }

    [Fact]
    public void Con_PIN_se_cifra_todo_se_oculta_al_bloquear_y_se_recupera()
    {
        var contenido = File.ReadAllBytes(Crear("antes.txt"));
        _almacen.Guardar(Path.Combine(_dir, "antes.txt"), mover: true);

        var codigo = _boveda.Crear("432100");
        Assert.Equal(1, _almacen.CifrarPendientes().Hechos);
        Assert.Empty(Directory.GetFiles(_almacen.Claros));

        _boveda.Cerrar();
        Assert.Empty(_almacen.Listar());
        Assert.Equal(1, _almacen.Cuantos);
        Assert.False(_almacen.Guardar(Crear("despues.txt"), mover: true).Guardado);

        Assert.Equal(ResultadoPin.Incorrecto, _boveda.Abrir("000000"));
        Assert.True(_boveda.Recuperar(codigo.ToLowerInvariant(), "999999"));
        _boveda.Cerrar();
        Assert.Equal(ResultadoPin.Correcto, _boveda.Abrir("999999"));

        var entrada = _almacen.Listar().Single();
        Assert.Equal("antes.txt", entrada.Nombre);
        var temporal = _almacen.ParaAbrir(entrada);
        Assert.Equal(contenido, File.ReadAllBytes(temporal));
        Assert.True(new FileInfo(temporal).IsReadOnly);
        var paraSacar = _almacen.ParaArrastrar(entrada);
        Assert.False(new FileInfo(paraSacar).IsReadOnly);
        _almacen.LimpiarTemporales();
        Assert.False(File.Exists(temporal));
        Assert.False(File.Exists(paraSacar));

        _boveda.CambiarPin("246800");
        _boveda.Cerrar();
        Assert.Equal(ResultadoPin.Correcto, _boveda.Abrir("246800"));

        Assert.Empty(_almacen.DescifrarTodo());
        _boveda.Eliminar();
        Assert.Equal(contenido, File.ReadAllBytes(Path.Combine(_almacen.Claros, "antes.txt")));
    }

    [Fact]
    public void Si_boveda_json_se_estropea_se_usa_la_copia()
    {
        var ruta = Path.Combine(_dir, "b2.json");
        var b = new Boveda(ruta);
        b.Crear("123456");
        b.Cerrar();
        File.WriteAllBytes(ruta, new byte[50]);

        Assert.True(b.Existe);
        Assert.Equal(ResultadoPin.Correcto, b.Abrir("123456"));
        b.Cerrar();
        File.Delete(ruta);
        Assert.Equal(ResultadoPin.Correcto, b.Abrir("123456"));
    }

    [Fact]
    public void Un_archivo_danado_no_impide_descifrar_los_demas()
    {
        _boveda.Crear("123456");
        _almacen.Guardar(Crear("bueno.txt"), mover: true);
        File.WriteAllBytes(Path.Combine(_almacen.Secretos, "roto.plg"), new byte[80]);

        Assert.Single(_almacen.DescifrarTodo());
        Assert.True(File.Exists(Path.Combine(_almacen.Claros, "bueno.txt")));
        Assert.True(_almacen.HayCifrados);
    }

    [Fact]
    public void Un_archivo_acabado_en_parcial_se_ve_y_no_se_borra()
    {
        _almacen.Guardar(Crear("video.parcial"), mover: true);
        _almacen.LimpiarParciales();
        Assert.Equal("video.parcial", _almacen.Listar().Single().Nombre);
    }

    [Fact]
    public void Tras_cinco_fallos_hay_que_esperar()
    {
        var ahora = DateTime.UtcNow;
        var b = new Boveda(Path.Combine(_dir, "b.json"), () => ahora);
        b.Crear("123400");
        b.Cerrar();

        for (var i = 0; i < 5; i++) Assert.Equal(ResultadoPin.Incorrecto, b.Abrir("000000"));
        Assert.Equal(ResultadoPin.EnEspera, b.Abrir("123400"));

        ahora = ahora.AddSeconds(31);
        Assert.Equal(ResultadoPin.Correcto, b.Abrir("123400"));
    }

    [Fact]
    public void Los_recordatorios_salen_una_vez_y_los_diarios_se_repiten()
    {
        var avisos = new Avisos(Path.Combine(_dir, "datos"));
        var ahora = new DateTime(2026, 11, 28, 18, 0, 0);
        avisos.Anadir(new Recordatorio { Texto = "una vez", Cuando = ahora.AddMinutes(-1) });
        avisos.Anadir(new Recordatorio { Texto = "diario", Cuando = ahora.AddDays(-3), CadaDia = true });
        File.WriteAllText(Path.Combine(avisos.Buzon, "tarea.txt"), "Copia terminada");

        Assert.Equal(["Copia terminada", "diario", "una vez"], avisos.Pendientes(ahora).Order());
        Assert.Empty(avisos.Pendientes(ahora));
        Assert.Equal(ahora.AddDays(1), avisos.Leer().Single().Cuando);
    }

    [Theory]
    [InlineData("Ctrl+Alt+M", true)]
    [InlineData("win+shift+7", true)]
    [InlineData("M", false)]
    [InlineData("Shift+M", false)]
    [InlineData("Ctrl+Alt", false)]
    [InlineData("Ctrl+Nada", false)]
    public void Atajos_validos(string texto, bool vale) => Assert.Equal(vale, Atajo.TryParse(texto, out _));

    [Fact]
    public void Atajo_se_escribe_igual_que_se_lee()
    {
        Assert.True(Atajo.TryParse("ctrl+alt+m", out var a));
        Assert.Equal((ModifierKeys.Control | ModifierKeys.Alt, Key.M), (a.Modificadores, a.Tecla));
        Assert.Equal("Ctrl+Alt+M", a.ToString());
    }
}
