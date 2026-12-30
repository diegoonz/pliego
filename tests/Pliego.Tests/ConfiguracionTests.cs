using Pliego.Nucleo;

namespace Pliego.Tests;

public sealed class ConfiguracionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pliego-config-").FullName;
    private string Ruta => Path.Combine(_dir, "config.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Sin_archivo_usa_el_tamano_nuevo_y_el_modo_escritorio()
    {
        var c = Configuracion.Cargar(Ruta);
        Assert.Equal(Configuracion.TamanoPorDefecto, c.Tamano);
        Assert.True(c.ModoEscritorio);
        Assert.Equal(Configuracion.VersionActual, c.Version);
    }

    [Fact]
    public void Una_config_antigua_encoge_la_mascota_un_cuarto()
    {
        File.WriteAllText(Ruta, """{ "Atajo": "Ctrl+Alt+M", "Tamano": 170 }""");
        var c = Configuracion.Cargar(Ruta);
        Assert.Equal(128, c.Tamano);
        Assert.True(c.ModoEscritorio);
    }

    [Fact]
    public void La_migracion_solo_se_hace_una_vez()
    {
        File.WriteAllText(Ruta, """{ "Tamano": 170 }""");
        Configuracion.Cargar(Ruta).Guardar(Ruta);
        var otraVez = Configuracion.Cargar(Ruta);
        Assert.Equal(128, otraVez.Tamano);
    }

    [Fact]
    public void Se_respeta_si_desactivas_el_modo_escritorio()
    {
        var c = Configuracion.Cargar(Ruta);
        c.ModoEscritorio = false;
        c.Guardar(Ruta);
        Assert.False(Configuracion.Cargar(Ruta).ModoEscritorio);
    }
}
