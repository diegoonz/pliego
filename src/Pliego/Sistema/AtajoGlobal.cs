using System.Windows.Input;
using System.Windows.Interop;
using Pliego.Nucleo;

namespace Pliego.Sistema;

/// <summary>
/// Atajo que funciona aunque la app no tenga el foco. Windows manda el mensaje WM_HOTKEY
/// a una ventana invisible "solo para mensajes" que creamos aquí.
/// </summary>
internal sealed class AtajoGlobal : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int Id = 1;
    private static readonly IntPtr SoloMensajes = new(-3);

    private readonly HwndSource _ventana;
    private bool _registrado;

    public AtajoGlobal()
    {
        _ventana = new HwndSource(new HwndSourceParameters("PliegoAtajo") { ParentWindow = SoloMensajes });
        _ventana.AddHook(Mensaje);
    }

    public event Action? Pulsado;

    /// <summary>false si otro programa ya tiene esa combinación.</summary>
    public bool Registrar(Atajo atajo)
    {
        Soltar();
        // Los valores de ModifierKeys (Alt=1, Ctrl=2, Shift=4, Win=8) son los mismos que los MOD_ de Windows
        _registrado = Native.RegisterHotKey(_ventana.Handle, Id, (uint)atajo.Modificadores | MOD_NOREPEAT,
                                            (uint)KeyInterop.VirtualKeyFromKey(atajo.Tecla));
        return _registrado;
    }

    public void Soltar()
    {
        if (_registrado) Native.UnregisterHotKey(_ventana.Handle, Id);
        _registrado = false;
    }

    private IntPtr Mensaje(IntPtr ventana, int mensaje, IntPtr w, IntPtr l, ref bool tratado)
    {
        if (mensaje == WM_HOTKEY && w.ToInt32() == Id)
        {
            tratado = true;
            Pulsado?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Soltar();
        _ventana.Dispose();
    }
}
