# Recette : eteint le Bluetooth du PC apres un delai, puis le rallume. Clavier et souris etant bloques, il faut un script.
# A lancer avec Windows PowerShell 5.1 (powershell.exe) : PowerShell 7 n'expose pas ces types WinRT.
param(
    [ValidateRange(0, 120)][int]$DelaySeconds = 20,
    [ValidateRange(1, 60)][int]$OffSeconds = 10,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
[void][Windows.Devices.Radios.Radio, Windows.System.Devices, ContentType = WindowsRuntime]

$asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
    $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
}

function Wait-Operation($Operation, [Type]$ResultType) {
    $task = $asTask.MakeGenericMethod($ResultType).Invoke($null, @($Operation))
    $task.Wait()
    $task.Result
}

function Set-Radio($Radio, [string]$State) {
    $access = Wait-Operation ($Radio.SetStateAsync($State)) ([Windows.Devices.Radios.RadioAccessStatus])
    Write-Output "Bluetooth $State : $access"
}

$radios = Wait-Operation ([Windows.Devices.Radios.Radio]::GetRadiosAsync()) `
    ([System.Collections.Generic.IReadOnlyList[Windows.Devices.Radios.Radio]])
$bluetooth = $radios | Where-Object { $_.Kind -eq 'Bluetooth' } | Select-Object -First 1
if (-not $bluetooth) { throw 'Aucun adaptateur Bluetooth.' }
Write-Output "Bluetooth : $($bluetooth.State)"

if (-not $CheckOnly) {
    Start-Sleep -Seconds $DelaySeconds
    try {
        Set-Radio $bluetooth 'Off'
        Start-Sleep -Seconds $OffSeconds
    }
    finally {
        Set-Radio $bluetooth 'On'
    }
}
