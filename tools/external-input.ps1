# Recette : joue le role d'un agent non eleve sous l'ecran noir. Clic, saisie et capture sur sa propre fenetre.
# A lancer avec Windows PowerShell 5.1 (powershell.exe). Ne tape jamais si une autre fenetre a le premier plan.
param([ValidateRange(1, 60)][int]$DelaySeconds = 15)

$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if ($identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'A lancer depuis un terminal non eleve.'
}

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class Agent
{
    // INPUT for a 64-bit process: mouse and keyboard fields overlap.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
        [FieldOffset(20)] public uint MouseFlags;
        [FieldOffset(10)] public ushort Character;
        [FieldOffset(12)] public uint KeyFlags;
    }

    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);

    public static bool Click(int x, int y)
    {
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        Input move = new Input();
        move.X = (int)(((x - left) * 65536L + 32768) / width);
        move.Y = (int)(((y - top) * 65536L + 32768) / height);
        move.MouseFlags = 0x0001 | 0x4000 | 0x8000;
        Input down = new Input();
        down.MouseFlags = 0x0002;
        Input up = new Input();
        up.MouseFlags = 0x0004;
        return Send(new Input[] { move, down, up });
    }

    public static bool Type(string text)
    {
        List<Input> inputs = new List<Input>();
        foreach (char character in text)
        {
            Input key = new Input();
            key.Type = 1;
            key.Character = character;
            key.KeyFlags = 0x0004;
            inputs.Add(key);
            key.KeyFlags = 0x0004 | 0x0002;
            inputs.Add(key);
        }
        return Send(inputs.ToArray());
    }

    private static bool Send(Input[] inputs)
    {
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) == inputs.Length;
    }
}
'@

function Wait-Interface([int]$Milliseconds) {
    $end = [Diagnostics.Stopwatch]::StartNew()
    while ($end.ElapsedMilliseconds -lt $Milliseconds) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 20
    }
}

function Get-Center($Control) {
    $Control.PointToScreen((New-Object Drawing.Point ([int]($Control.Width / 2)), ([int]($Control.Height / 2))))
}

function Write-Result([string]$Step, [bool]$Succeeded) {
    Write-Output ('{0} {1}' -f $(if ($Succeeded) { 'OK   ' } else { 'ECHEC' }), $Step)
}

$null = [Agent]::SetProcessDPIAware()
$text = 'essai winlock'
$color = [Drawing.Color]::FromArgb(200, 40, 150)
$script:clicks = 0

$form = New-Object Windows.Forms.Form -Property @{ Text = 'Recette WinLock'; ClientSize = '560,340'; StartPosition = 'CenterScreen'; AutoScaleMode = 'None'; TopMost = $true }
$button = New-Object Windows.Forms.Button -Property @{ Text = 'Cible'; Bounds = '20,20,200,60' }
$box = New-Object Windows.Forms.TextBox -Property @{ Bounds = '240,35,300,30' }
$panel = New-Object Windows.Forms.Panel -Property @{ BackColor = $color; Bounds = '20,100,520,220' }
$button.Add_Click({ $script:clicks++ })
$form.Controls.AddRange(@($button, $box, $panel))

try {
    $form.Show()
    Write-Output "Verrouillez maintenant. Debut dans $DelaySeconds s."
    Wait-Interface ($DelaySeconds * 1000)

    $point = Get-Center $button
    $sent = [Agent]::Click($point.X, $point.Y)
    Wait-Interface 400
    Write-Result "Clic ($script:clicks recu)" ($sent -and $script:clicks -eq 1)

    $point = Get-Center $box
    $null = [Agent]::Click($point.X, $point.Y)
    Wait-Interface 400
    if ([Agent]::GetForegroundWindow() -eq $form.Handle -and $box.Focused) {
        $null = [Agent]::Type($text)
        Wait-Interface 400
    }
    Write-Result "Saisie ($($box.TextLength) caracteres sur $($text.Length))" ($box.Text -ceq $text)

    $image = New-Object Drawing.Bitmap 1, 1
    $graphics = [Drawing.Graphics]::FromImage($image)
    $graphics.CopyFromScreen((Get-Center $panel), [Drawing.Point]::Empty, $image.Size)
    $pixel = $image.GetPixel(0, 0)
    $graphics.Dispose()
    $image.Dispose()
    # Tolerance: colour profiles and HDR change the values slightly.
    $near = [Math]::Abs($pixel.R - $color.R) -le 40 -and [Math]::Abs($pixel.G - $color.G) -le 40 -and [Math]::Abs($pixel.B - $color.B) -le 40
    Write-Result "Capture (couleur lue : $($pixel.R),$($pixel.G),$($pixel.B))" $near
}
finally {
    $form.Dispose()
}
