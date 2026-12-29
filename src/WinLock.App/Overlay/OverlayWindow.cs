using System.ComponentModel;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace WinLock.App.Overlay;

/// <summary>
/// Black window of one monitor. Simulated clicks go through it and screen captures do not see it.
/// Do not answer HTTRANSPARENT to WM_NCHITTEST: that only works inside this thread, and would hide
/// styles that stop the clicks of other programs.
/// </summary>
internal sealed class OverlayWindow : NativeWindow, IDisposable
{
    private const int StylePopup = unchecked((int)0x80000000);
    private const int ExTopmost = 0x00000008;
    private const int ExTransparent = 0x00000020;
    private const int ExToolWindow = 0x00000080;
    private const int ExLayered = 0x00080000;
    private const int ExNoActivate = 0x08000000;

    private const int MessagePaint = 0x000F;
    private const int MessageClose = 0x0010;
    private const int MessageEraseBackground = 0x0014;
    private const int MessageMouseActivate = 0x0021;
    private const int MessageDisplayChange = 0x007E;
    private const int MessageDpiChanged = 0x02E0;

    private readonly MonitorArea _monitor;
    private readonly Func<int?> _releaseIn;

    /// <summary>Creates the window, hidden. Throws if it could not cover the monitor as expected.</summary>
    public OverlayWindow(MonitorArea monitor, Func<int?> releaseIn)
    {
        _monitor = monitor;
        _releaseIn = releaseIn;
        CreateHandle(new CreateParams
        {
            Caption = "",
            Style = StylePopup,
            ExStyle = ExLayered | ExTransparent | ExNoActivate | ExToolWindow | ExTopmost,
            X = monitor.Bounds.X,
            Y = monitor.Bounds.Y,
            Width = monitor.Bounds.Width,
            Height = monitor.Bounds.Height,
        });
        try
        {
            // Opaque: a layered window is not displayed without this call.
            Check(NativeMethods.SetLayeredWindowAttributes(Handle, 0, 255, NativeMethods.LWA_ALPHA), "SetLayeredWindowAttributes");

            // Before it is shown: agents must not capture a black screen.
            Check(NativeMethods.SetWindowDisplayAffinity(Handle, NativeMethods.WDA_EXCLUDEFROMCAPTURE), "SetWindowDisplayAffinity");
            Check(NativeMethods.GetWindowDisplayAffinity(Handle, out var affinity), "GetWindowDisplayAffinity");
            if (affinity != NativeMethods.WDA_EXCLUDEFROMCAPTURE)
            {
                throw new InvalidOperationException($"Unexpected display affinity: 0x{affinity:X}.");
            }
        }
        catch
        {
            DestroyHandle();
            throw;
        }
    }

    /// <summary>Windows changed the monitors. Do not destroy the window from this event.</summary>
    public event Action? DisplayChanged;

    /// <summary>Covers the monitor, already painted when this returns.</summary>
    public void Show()
    {
        Check(
            NativeMethods.SetWindowPos(
                Handle,
                NativeMethods.HWND_TOPMOST,
                _monitor.Bounds.X,
                _monitor.Bounds.Y,
                _monitor.Bounds.Width,
                _monitor.Bounds.Height,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_SHOWWINDOW),
            "SetWindowPos");
        _ = NativeMethods.UpdateWindow(Handle);
        if (!IsCovering())
        {
            throw new InvalidOperationException("The black window does not cover its monitor.");
        }
    }

    /// <summary>Goes back above the other windows, and shows itself again if it was hidden or moved.</summary>
    public void BringToTop()
    {
        const uint flags = NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER
            | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE;
        if (!NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, flags) || !IsCovering())
        {
            Show();
        }
    }

    public void Repaint() => NativeMethods.InvalidateRect(Handle, 0, false);

    public void Dispose() => DestroyHandle();

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case MessagePaint:
                Paint();
                m.Result = 0;
                return;
            case MessageEraseBackground:
                m.Result = 1;
                return;
            case MessageMouseActivate:
                const int noActivate = 3;
                m.Result = noActivate;
                return;
            case MessageClose:
            case MessageDpiChanged:
                // Another program asks to close, or Windows suggests a size: the monitor decides.
                m.Result = 0;
                return;
            case MessageDisplayChange:
                DisplayChanged?.Invoke();
                m.Result = 0;
                return;
            default:
                base.WndProc(ref m);
                return;
        }
    }

    protected override void OnThreadException(Exception e) =>
        System.Windows.Forms.Application.OnThreadException(e);

    private static void Check(bool succeeded, string call)
    {
        if (!succeeded)
        {
            var error = Marshal.GetLastPInvokeError();
            throw new Win32Exception(error, $"{call}: error {error}");
        }
    }

    private bool IsCovering() =>
        NativeMethods.IsWindowVisible(Handle)
        && NativeMethods.GetWindowRect(Handle, out var rect)
        && Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom) == _monitor.Bounds;

    private void Paint()
    {
        var hdc = NativeMethods.BeginPaint(Handle, out var paint);
        if (hdc == 0)
        {
            throw new InvalidOperationException("BeginPaint failed.");
        }

        try
        {
            using var target = Graphics.FromHdc(hdc);
            if (!_monitor.IsPrimary)
            {
                target.Clear(Color.Black);
                return;
            }

            var area = new Rectangle(Point.Empty, _monitor.Bounds.Size);
            using var buffer = BufferedGraphicsManager.Current.Allocate(target, area);
            buffer.Graphics.Clear(Color.Black);
            DrawText(buffer.Graphics, area);
            buffer.Render();
        }
        finally
        {
            NativeMethods.EndPaint(Handle, in paint);
        }
    }

    private void DrawText(Graphics graphics, Rectangle area)
    {
        var now = DateTime.Now;
        var lines = OverlayText.Create(now, _releaseIn());
        var scale = _monitor.Dpi / 96f;
        var spacing = 12 * scale;
        var shift = OverlayText.Shift(now) * scale;

        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var brush = new SolidBrush(OverlayText.Color);
        using var format = new StringFormat { Alignment = StringAlignment.Center };
        var fonts = Array.ConvertAll(
            lines, line => new Font(OverlayText.FontName, line.Points * _monitor.Dpi / 72f, GraphicsUnit.Pixel));
        try
        {
            var heights = Array.ConvertAll(fonts, font => font.GetHeight(graphics) + spacing);
            var y = ((area.Height - (heights.Sum() - spacing)) / 2) + shift;
            for (var i = 0; i < lines.Length; i++)
            {
                graphics.DrawString(lines[i].Text, fonts[i], brush, new RectangleF(shift, y, area.Width, heights[i]), format);
                y += heights[i];
            }
        }
        finally
        {
            Array.ForEach(fonts, font => font.Dispose());
        }
    }
}
