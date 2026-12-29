# Recette du gardien : agit en differe, clavier et souris etant bloques, puis mesure l'arrivee du vrai verrou.
# A lancer eleve : WinLock l'est. Le resultat est ecrit dans %TEMP%\winlock-gardien.txt, lisible apres le PIN.
param(
    [Parameter(Mandatory)][ValidateSet('KillApp', 'KillGuardian', 'SuspendApp', 'SuspendGuardian', 'MeasureIdle')][string]$Action,
    [ValidateRange(5, 60)][int]$DelaySeconds = 20,
    # Sortie de secours : au-dela, l'app et le gardien sont arretes quoi qu'il arrive.
    [ValidateRange(10, 60)][int]$RescueSeconds = 25
)

$ErrorActionPreference = 'Stop'
$report = Join-Path $env:TEMP 'winlock-gardien.txt'

function Write-Report([string]$Text) {
    $line = '{0:HH:mm:ss.fff}  {1}' -f (Get-Date), $Text
    Write-Output $line
    Add-Content -Path $report -Value $line -Encoding UTF8
}

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class Trial
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size; public uint Time; }

    [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr process);
    [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr process);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int infoClass, out IntPtr buffer, out int size);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr memory);

    public static uint IdleMilliseconds()
    {
        LastInput info = new LastInput();
        info.Size = 8;
        return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) : uint.MaxValue;
    }

    public static bool IsLocked()
    {
        IntPtr buffer;
        int size;
        if (!WTSQuerySessionInformationW(IntPtr.Zero, -1, 25, out buffer, out size)) return false;
        try { return size >= 20 && Marshal.ReadInt32(buffer) == 1 && Marshal.ReadInt32(buffer, 16) == 0; }
        finally { WTSFreeMemory(buffer); }
    }
}
'@

function Get-Single([string]$Name) {
    $found = @(Get-Process -Name $Name -ErrorAction SilentlyContinue)
    if ($found.Count -ne 1) { throw "$($found.Count) process $Name : lancer WinLock une seule fois avant ce script." }
    # Garde la poignee : l'identifiant ne peut pas etre repris par un autre process.
    $null = $found[0].Handle
    $found[0]
}

try {
    Set-Content -Path $report -Value "Essai $Action" -Encoding UTF8
    $app = Get-Single 'WinLock.App'
    $guardian = Get-Single 'WinLock.Guardian'
    Write-Report "App $($app.Id), gardien $($guardian.Id). Action dans $DelaySeconds s : verrouillez maintenant."

    if ($Action -eq 'MeasureIdle') {
        # Lecture seule : dit si la sonde des hooks compte comme une activite pour Windows.
        Start-Sleep -Seconds $DelaySeconds
        for ($i = 0; $i -lt 15; $i++) {
            Write-Report "Inactivite vue par Windows : $([Trial]::IdleMilliseconds()) ms"
            Start-Sleep -Seconds 1
        }
        return
    }

    Start-Sleep -Seconds $DelaySeconds
    if ([Trial]::IsLocked()) { throw 'Windows est deja verrouille : essai sans valeur.' }

    $clock = [Diagnostics.Stopwatch]::StartNew()
    switch ($Action) {
        'KillApp' { $app.Kill() }
        'KillGuardian' { $guardian.Kill() }
        'SuspendApp' { $null = [Trial]::NtSuspendProcess($app.Handle) }
        'SuspendGuardian' { $null = [Trial]::NtSuspendProcess($guardian.Handle) }
    }
    Write-Report "$Action fait."

    $lockedAfter = $null
    while ($clock.Elapsed.TotalSeconds -lt $RescueSeconds) {
        if (-not $lockedAfter -and [Trial]::IsLocked()) {
            $lockedAfter = $clock.Elapsed
            Write-Report ('Verrou Windows apres {0:N2} s (attendu : moins de 5 s).' -f $lockedAfter.TotalSeconds)
        }
        Start-Sleep -Milliseconds 20
    }
    if (-not $lockedAfter) { Write-Report 'ECHEC : aucun verrou Windows.' }
    Write-Report "App arretee : $($app.HasExited). Gardien arrete : $($guardian.HasExited)."
}
catch {
    Write-Report "ERREUR : $($_.Exception.Message)"
    Start-Sleep -Seconds 5
}
finally {
    # Un process suspendu ne peut pas appliquer sa propre liberation automatique.
    if ($Action -like 'Suspend*') {
        foreach ($process in @($guardian, $app)) {
            if ($process -and -not $process.HasExited) {
                $process.Kill()
                Write-Report "Secours : $($process.ProcessName) arrete par le script."
            }
        }
    }
}
