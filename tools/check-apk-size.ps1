# Refuses an APK that has grown too much: shrinking disabled, or a heavy new library.
# Example: ./tools/check-apk-size.ps1 -Path android/app/build/outputs/apk/release/app-release.apk
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    # Largest APK accepted, in bytes. It was 1457243 when this limit was set.
    [long]$MaximumSize = 1700000
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

$size = (Get-Item -LiteralPath $Path).Length
if ($size -gt $MaximumSize) { throw "APK refused: $size bytes, more than $MaximumSize." }
"$size bytes, $MaximumSize at most."
