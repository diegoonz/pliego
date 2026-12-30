using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Pliego.Sistema;

/// <summary>Icono junto al reloj. El menú es de WPF para que tenga el mismo estilo que el resto.</summary>
internal sealed class Bandeja : IDisposable
{
    private readonly Forms.NotifyIcon _icono;
    private readonly Func<ContextMenu> _menu;

    public Bandeja(Func<ContextMenu> menu, Action alPulsar)
    {
        _menu = menu;
        using var recurso = Application.GetResourceStream(new Uri("pack://application:,,,/Pliego;component/pliego.ico")).Stream;
        _icono = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(recurso, Forms.SystemInformation.SmallIconSize),
            Text = "Pliego",
            Visible = true
        };
        _icono.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) alPulsar();
            else if (e.Button == Forms.MouseButtons.Right) AbrirMenu();
        };
    }

    private void AbrirMenu()
    {
        var menu = _menu();
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
        // Sin esto el menú no se cierra al pulsar fuera
        if (PresentationSource.FromVisual(menu) is HwndSource ventana) Native.SetForegroundWindow(ventana.Handle);
    }

    public void Notificar(string texto) => _icono.ShowBalloonTip(6000, "Pliego", texto, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icono.Visible = false;
        _icono.Dispose();
    }
}
