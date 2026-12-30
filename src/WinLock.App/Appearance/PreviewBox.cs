using System.Runtime.InteropServices;
using WinLock.App.Overlay;

namespace WinLock.App.Appearance;

/// <summary>A monitor, reduced: painted by the same code as the lock screen.</summary>
internal sealed class PreviewBox : Control
{
    private readonly bool _isPrimary;
    private Backdrop _backdrop = Backdrop.Default;
    private MonitorArea _monitor;

    /// <param name="isPrimary">Whether the text is displayed.</param>
    public PreviewBox(bool isPrimary)
    {
        _isPrimary = isPrimary;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Graphic;
        TabStop = false;
    }

    /// <param name="backdrop">Belongs to this control from now on. Null paints it black.</param>
    /// <param name="monitor">Size and scale to reproduce.</param>
    public void Show(Backdrop? backdrop, MonitorArea monitor)
    {
        _backdrop.Dispose();
        _backdrop = backdrop ?? Backdrop.Default;
        _monitor = monitor;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_monitor.Bounds.IsEmpty)
        {
            return;
        }

        try
        {
            PaintMonitor(e.Graphics);
        }
        catch (Exception exception) when (exception is ExternalException or ArgumentException or OutOfMemoryException)
        {
            // An error of this window must not be taken for one of the lock screen, which could be in use.
            e.Graphics.ResetTransform();
            e.Graphics.Clear(Color.Black);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _backdrop.Dispose();
        }

        base.Dispose(disposing);
    }

    private void PaintMonitor(Graphics graphics)
    {
        var size = _monitor.Bounds.Size;
        graphics.ScaleTransform((float)ClientSize.Width / size.Width, (float)ClientSize.Height / size.Height);
        if (_isPrimary)
        {
            OverlayPainter.Paint(graphics, _backdrop, size, _monitor.Dpi, DateTime.Now, releaseIn: null);
        }
        else
        {
            OverlayPainter.PaintBackground(graphics, _backdrop, size);
        }
    }
}
