using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>
/// Joue le rôle d'un agent sous l'écran noir : clic, saisie, capture sur une fenêtre à lui.
/// Ne tape jamais si une autre fenêtre a le premier plan.
/// </summary>
internal sealed class SelfTest : IDisposable
{
    private const string UnicodePart = "winlock";
    private const string VirtualKeyPart = "ab";

    private static readonly Color TargetColor = Color.FromArgb(200, 40, 150);

    private readonly SpikeLog _log;
    private readonly OverlaySet _overlays;
    private readonly Form _form;
    private readonly Button _button;
    private readonly TextBox _textBox;
    private readonly Panel _panel;
    private int _clicks;

    public SelfTest(OverlaySet overlays, SpikeLog log)
    {
        _overlays = overlays;
        _log = log;
        _button = new Button { Text = "Cible", Bounds = new Rectangle(20, 20, 200, 60) };
        _button.Click += (_, _) => _clicks++;
        _textBox = new TextBox { Bounds = new Rectangle(240, 35, 300, 30) };
        _panel = new Panel { BackColor = TargetColor, Bounds = new Rectangle(20, 100, 520, 220) };
        _form = new QuietForm
        {
            Text = "WinLock.Spike : essai",
            AutoScaleMode = AutoScaleMode.None,
            FormBorderStyle = FormBorderStyle.FixedToolWindow,
            StartPosition = FormStartPosition.Manual,
            ClientSize = new Size(560, 340),
            TopMost = true,
        };
        _form.Controls.AddRange([_button, _textBox, _panel]);
    }

    public void Dispose() => _form.Dispose();

    public async Task RunAsync()
    {
        try
        {
            await RunStepsAsync();
        }
        catch (Exception e)
        {
            // Tâche non attendue : sans ceci, l'échec resterait invisible.
            _log.Write($"ESSAI interrompu : {e}");
        }
        finally
        {
            _form.Close();
        }
    }

    private async Task RunStepsAsync()
    {
        await Task.Delay(1500);
        var overlay = _overlays.Primary;
        var work = overlay.Monitor.WorkArea;
        _form.Location = new Point(work.X + ((work.Width - _form.Width) / 2), work.Y + ((work.Height - _form.Height) / 2));
        _form.Show();
        PlaceUnder(overlay);
        await Task.Delay(700);

        _ = NativeMethods.GetCursorPos(out var cursor);
        var buttonPoint = CenterOf(_button);
        var reachable = IsOurs(buttonPoint, out var found);
        Report("WindowFromPoint traverse l'écran noir", reachable, $"trouvé : {found}");
        if (!reachable)
        {
            _log.Write("ESSAI abandonné : une autre fenêtre recouvre la cible, le clic l'atteindrait.");
            return;
        }

        Click(buttonPoint);
        await Task.Delay(400);
        Report("Clic simulé", _clicks == 1, $"{_clicks} clic(s) reçu(s)");

        var textPoint = CenterOf(_textBox);
        if (IsOurs(textPoint, out _))
        {
            Click(textPoint);
            await Task.Delay(400);
        }

        if (NativeMethods.GetForegroundWindow() == _form.Handle && _textBox.Focused)
        {
            Type();
            await Task.Delay(400);
            var matches = string.Equals(_textBox.Text, UnicodePart + VirtualKeyPart, StringComparison.OrdinalIgnoreCase);
            Report("Saisie simulée", matches, $"{_textBox.TextLength} caractère(s) reçu(s) sur {UnicodePart.Length + VirtualKeyPart.Length}");
        }
        else
        {
            Report("Saisie simulée", false, "non tentée : la fenêtre d'essai n'a pas le premier plan");
        }

        await CaptureAsync(overlay.Monitor);
        MoveTo(new Point(cursor.X, cursor.Y));
        _log.Write("ESSAI terminé.");
    }

    private async Task CaptureAsync(MonitorArea monitor)
    {
        var area = _panel.RectangleToScreen(_panel.ClientRectangle);
        area.Offset(-monitor.Bounds.X, -monitor.Bounds.Y);
        foreach (var (name, capture) in ScreenCapture.Methods(monitor))
        {
            try
            {
                var (match, black) = await Task.Run(() =>
                {
                    using var image = capture();
                    return ScreenCapture.Measure(image, area, TargetColor);
                });
                Report($"Capture {name}", match > 0.9, $"fenêtre visible à {match:P0}, noir pur sur {black:P0} de l'image");
            }
            catch (Exception e) when (e is ExternalException or InvalidOperationException or TimeoutException)
            {
                Report($"Capture {name}", false, e.Message);
            }
        }
    }

    private void Report(string step, bool ok, string detail) => _log.Write($"ESSAI {(ok ? "OK   " : "ÉCHEC")} {step} ({detail})");

    private void PlaceUnder(OverlayWindow overlay)
    {
        const uint flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE;
        if (!NativeMethods.SetWindowPos(_form.Handle, overlay.Handle, 0, 0, 0, 0, flags))
        {
            _log.Write($"SetWindowPos(fenêtre d'essai) : erreur {Marshal.GetLastPInvokeError()}");
        }
    }

    private bool IsOurs(Point point, out string found)
    {
        var window = NativeMethods.WindowFromPoint(new NativeMethods.Point { X = point.X, Y = point.Y });
        var root = NativeMethods.GetAncestor(window, NativeMethods.GA_ROOT);
        found = root == _form.Handle ? "fenêtre d'essai" : WindowInfo.Describe(root);
        return root == _form.Handle;
    }

    private static Point CenterOf(Control control) =>
        control.PointToScreen(new Point(control.ClientSize.Width / 2, control.ClientSize.Height / 2));

    private void Click(Point point) => Send(
        [
            Move(point),
            new NativeMethods.Input { Type = NativeMethods.INPUT_MOUSE, MouseFlags = NativeMethods.MOUSEEVENTF_LEFTDOWN },
            new NativeMethods.Input { Type = NativeMethods.INPUT_MOUSE, MouseFlags = NativeMethods.MOUSEEVENTF_LEFTUP },
        ]);

    private void MoveTo(Point point) => Send([Move(point)]);

    // Un seul appel à SendInput : aucun autre événement ne s'intercale, donc le premier plan vérifié reste le bon.
    private void Type() => Send(
        [
            .. UnicodePart.SelectMany(character => Key(0, character, NativeMethods.KEYEVENTF_UNICODE)),
            .. VirtualKeyPart.SelectMany(character => Key(char.ToUpperInvariant(character), '\0', 0)),
        ]);

    private static NativeMethods.Input[] Key(ushort virtualKey, char scan, uint flags) =>
    [
        new() { Type = NativeMethods.INPUT_KEYBOARD, KeyVirtualKey = virtualKey, KeyScanCode = scan, KeyFlags = flags },
        new() { Type = NativeMethods.INPUT_KEYBOARD, KeyVirtualKey = virtualKey, KeyScanCode = scan, KeyFlags = flags | NativeMethods.KEYEVENTF_KEYUP },
    ];

    private static NativeMethods.Input Move(Point point)
    {
        var left = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var top = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        var width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        var height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
        return new NativeMethods.Input
        {
            Type = NativeMethods.INPUT_MOUSE,
            MouseX = (int)((((point.X - left) * 65536L) + 32768) / width),
            MouseY = (int)((((point.Y - top) * 65536L) + 32768) / height),
            MouseFlags = NativeMethods.MOUSEEVENTF_MOVE | NativeMethods.MOUSEEVENTF_ABSOLUTE | NativeMethods.MOUSEEVENTF_VIRTUALDESK,
        };
    }

    private unsafe void Send(NativeMethods.Input[] inputs)
    {
        fixed (NativeMethods.Input* first = inputs)
        {
            var sent = NativeMethods.SendInput((uint)inputs.Length, first, sizeof(NativeMethods.Input));
            if (sent != inputs.Length)
            {
                _log.Write($"SendInput : {sent}/{inputs.Length} événements insérés, erreur {Marshal.GetLastPInvokeError()}");
            }
        }
    }

    /// <summary>S'affiche sans prendre le premier plan : c'est au clic simulé de l'activer.</summary>
    private sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
