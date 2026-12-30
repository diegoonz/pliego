using System.Windows.Input;

namespace Pliego.Nucleo;

/// <summary>Una combinación de teclas como "Ctrl+Alt+M".</summary>
public sealed record Atajo(ModifierKeys Modificadores, Key Tecla)
{
    public static bool TryParse(string? texto, out Atajo atajo)
    {
        atajo = new Atajo(ModifierKeys.Control | ModifierKeys.Alt, Key.M);
        if (string.IsNullOrWhiteSpace(texto)) return false;

        var mods = ModifierKeys.None;
        var tecla = Key.None;
        foreach (var parte in texto.Split('+', StringSplitOptions.TrimEntries))
        {
            switch (parte.ToLowerInvariant())
            {
                case "ctrl": mods |= ModifierKeys.Control; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "shift" or "mayús" or "mayus": mods |= ModifierKeys.Shift; break;
                case "win": mods |= ModifierKeys.Windows; break;
                default:
                    var nombre = parte.Length == 1 && char.IsDigit(parte[0]) ? "D" + parte : parte;
                    if (tecla != Key.None || !Enum.TryParse(nombre, ignoreCase: true, out tecla)) return false;
                    break;
            }
        }

        if (!EsValido(mods, tecla)) return false;
        atajo = new Atajo(mods, tecla);
        return true;
    }

    /// <summary>Exige Ctrl, Alt o Win: una letra sola (o con Mayús) bloquearía la escritura.</summary>
    public static bool EsValido(ModifierKeys mods, Key tecla) =>
        tecla != Key.None && (mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0;

    public override string ToString()
    {
        var partes = new List<string>();
        if (Modificadores.HasFlag(ModifierKeys.Control)) partes.Add("Ctrl");
        if (Modificadores.HasFlag(ModifierKeys.Alt)) partes.Add("Alt");
        if (Modificadores.HasFlag(ModifierKeys.Shift)) partes.Add("Shift");
        if (Modificadores.HasFlag(ModifierKeys.Windows)) partes.Add("Win");
        var t = Tecla.ToString();
        partes.Add(t.Length == 2 && t[0] == 'D' && char.IsDigit(t[1]) ? t[1..] : t);
        return string.Join("+", partes);
    }
}
