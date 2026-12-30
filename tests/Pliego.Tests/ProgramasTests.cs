using Pliego.Nucleo;

namespace Pliego.Tests;

public sealed class ProgramasTests : IDisposable
{
    private readonly string _carpeta = Directory.CreateTempSubdirectory("pliego-prog-").FullName;
    private string Ruta => Path.Combine(_carpeta, "programas.json");

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    [Fact]
    public void LaPrimeraVezTraeLosDosBloques()
    {
        var lista = ListaProgramas.Cargar(Ruta);

        Assert.Equal(4, lista.Todos.Count(p => p.Bloque == ListaProgramas.Ocio));
        Assert.Equal(2, lista.Todos.Count(p => p.Bloque == ListaProgramas.Trabajo));
        Assert.All(lista.Todos, p => Assert.True(Programa.DestinoValido(p.Destino)));
    }

    [Fact]
    public void AnadirMoverYQuitarSeConservan()
    {
        var lista = ListaProgramas.Cargar(Ruta);
        var nuevo = new Programa("Ejemplo", "https://example.com", ListaProgramas.Ocio);

        lista.Anadir(nuevo);
        lista.Anadir(nuevo); // repetido: no se duplica
        lista.Mover(nuevo, ListaProgramas.Trabajo);

        var leido = Assert.Single(ListaProgramas.Cargar(Ruta).Todos, p => p.Nombre == "Ejemplo");
        Assert.Equal(ListaProgramas.Trabajo, leido.Bloque);

        lista = ListaProgramas.Cargar(Ruta);
        lista.Quitar(leido);
        Assert.DoesNotContain(ListaProgramas.Cargar(Ruta).Todos, p => p.Nombre == "Ejemplo");
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData("file:///C:/algo.bat")]
    [InlineData("app:")]
    [InlineData("app:uno\" /dos")]
    public void NoAdmiteDestinosRaros(string destino) => Assert.False(Programa.DestinoValido(destino));

    [Fact]
    public void UnArchivoEstropeadoSeAparta()
    {
        File.WriteAllText(Ruta, "{ esto no es una lista");

        Assert.NotEmpty(ListaProgramas.Cargar(Ruta).Todos);
        Assert.True(File.Exists(Ruta + ".mal"));
    }
}