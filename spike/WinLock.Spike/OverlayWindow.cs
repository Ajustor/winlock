using System.ComponentModel;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>
/// Fenêtre noire d'un moniteur. Créée cachée ; tout échec de réglage empêche de l'afficher.
/// Ne pas répondre HTTRANSPARENT à WM_NCHITTEST : cela n'agit que dans ce thread, et l'auto-essai réussirait
/// même si les styles ne laissaient pas passer les clics des autres process.
/// </summary>
internal sealed class OverlayWindow : NativeWindow, IDisposable
{
    private const int WindowStylePopup = unchecked((int)0x80000000);
    private const int ExTopmost = 0x00000008;
    private const int ExTransparent = 0x00000020;
    private const int ExToolWindow = 0x00000080;
    private const int ExLayered = 0x00080000;
    private const int ExNoActivate = 0x08000000;

    private const int MessagePaint = 0x000F;
    private const int MessageEraseBackground = 0x0014;
    private const int MessageMouseActivate = 0x0021;
    private const int MessageDpiChanged = 0x02E0;

    private static readonly Color TextColor = Color.FromArgb(0x5A, 0x5A, 0x5A);

    private readonly SpikeLog _log;

    public OverlayWindow(MonitorArea monitor, SpikeLog log)
    {
        Monitor = monitor;
        _log = log;
        CreateHandle(new CreateParams
        {
            Caption = "",
            Style = WindowStylePopup,
            ExStyle = ExLayered | ExTransparent | ExNoActivate | ExToolWindow | ExTopmost,
            X = monitor.Bounds.X,
            Y = monitor.Bounds.Y,
            Width = monitor.Bounds.Width,
            Height = monitor.Bounds.Height,
        });

        // Opaque : une fenêtre « layered » ne s'affiche pas sans cet appel.
        Check(NativeMethods.SetLayeredWindowAttributes(Handle, 0, 255, NativeMethods.LWA_ALPHA), "SetLayeredWindowAttributes");

        // Avant l'affichage : une fenêtre noire visible dans les captures aveuglerait les agents.
        Check(NativeMethods.SetWindowDisplayAffinity(Handle, NativeMethods.WDA_EXCLUDEFROMCAPTURE), "SetWindowDisplayAffinity");
        Check(NativeMethods.GetWindowDisplayAffinity(Handle, out var affinity), "GetWindowDisplayAffinity");
        if (affinity != NativeMethods.WDA_EXCLUDEFROMCAPTURE)
        {
            throw new InvalidOperationException($"Affinité d'affichage inattendue : 0x{affinity:X}.");
        }
    }

    public MonitorArea Monitor { get; }

    public void Show() => Check(
        NativeMethods.SetWindowPos(
            Handle,
            NativeMethods.HWND_TOPMOST,
            Monitor.Bounds.X,
            Monitor.Bounds.Y,
            Monitor.Bounds.Width,
            Monitor.Bounds.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_SHOWWINDOW),
        "SetWindowPos(affichage)");

    /// <returns>Faux si la remise au premier plan ou la position a échoué.</returns>
    public bool BringToTop()
    {
        var ok = NativeMethods.SetWindowPos(
            Handle,
            NativeMethods.HWND_TOPMOST,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE);
        if (!ok)
        {
            _log.Write($"SetWindowPos(premier plan) : erreur {Marshal.GetLastPInvokeError()}");
            return false;
        }

        return NativeMethods.IsWindowVisible(Handle)
            && NativeMethods.GetWindowRect(Handle, out var rect)
            && Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom) == Monitor.Bounds;
    }

    public void Refresh() => NativeMethods.InvalidateRect(Handle, 0, false);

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
                m.Result = 3; // MA_NOACTIVATE
                return;
            case MessageDpiChanged:
                // Taille déjà en pixels physiques ; les changements de moniteurs sont suivis par OverlaySet.
                m.Result = 0;
                return;
            default:
                base.WndProc(ref m);
                return;
        }
    }

    protected override void OnThreadException(Exception e) => DeadMan.Crash(_log, e);

    private static void Check(bool ok, string call)
    {
        if (!ok)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"{call} a échoué.");
        }
    }

    private void Paint()
    {
        var hdc = NativeMethods.BeginPaint(Handle, out var paint);
        if (hdc == 0)
        {
            _log.Write("BeginPaint a échoué.");
            return;
        }

        try
        {
            var area = new Rectangle(Point.Empty, Monitor.Bounds.Size);
            using var target = Graphics.FromHdc(hdc);
            if (!Monitor.IsPrimary)
            {
                target.Clear(Color.Black);
                return;
            }

            using var buffer = BufferedGraphicsManager.Current.Allocate(target, area);
            buffer.Graphics.Clear(Color.Black);
            DrawLockText(buffer.Graphics, area);
            buffer.Render();
        }
        finally
        {
            NativeMethods.EndPaint(Handle, in paint);
        }
    }

    private void DrawLockText(Graphics graphics, Rectangle area)
    {
        var now = DateTime.Now;
        (string Text, float Points)[] lines =
        [
            (now.ToString("HH:mm", CultureInfo.InvariantCulture), 48),
            ("Verrouillé. Déverrouillez avec votre téléphone.", 14),
            ("Secours : Ctrl+Alt+Suppr, puis votre PIN Windows.", 11),
            ($"Prototype : libération automatique dans {DeadMan.RemainingSeconds} s.", 11),
        ];

        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var brush = new SolidBrush(TextColor);
        using var format = new StringFormat { Alignment = StringAlignment.Center };
        var fonts = Array.ConvertAll(lines, line => new Font("Segoe UI", line.Points * Monitor.Dpi / 72f, GraphicsUnit.Pixel));
        try
        {
            var spacing = 12f * Monitor.Dpi / 96f;
            var height = fonts.Sum(font => font.GetHeight(graphics) + spacing) - spacing;

            // Décalage contre le marquage : quelques pixels par minute.
            var shift = (now.Minute % 5 * 4) - 8;
            var y = ((area.Height - height) / 2f) + shift;
            for (var i = 0; i < lines.Length; i++)
            {
                var lineHeight = fonts[i].GetHeight(graphics);
                graphics.DrawString(lines[i].Text, fonts[i], brush, new RectangleF(shift, y, area.Width, lineHeight + spacing), format);
                y += lineHeight + spacing;
            }
        }
        finally
        {
            Array.ForEach(fonts, font => font.Dispose());
        }
    }
}
