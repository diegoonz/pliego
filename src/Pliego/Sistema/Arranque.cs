using Microsoft.Win32;

namespace Pliego.Sistema;

/// <summary>"Arrancar con Windows": una entrada en la clave Run del usuario (no pide permisos de administrador).</summary>
internal static class Arranque
{
    private const string Clave = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Nombre = "Pliego";

    public static bool Activado
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Clave);
            return k?.GetValue(Nombre) is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Clave);
            if (value) k.SetValue(Nombre, $"\"{Environment.ProcessPath}\"");
            else k.DeleteValue(Nombre, throwOnMissingValue: false);
        }
    }
}
