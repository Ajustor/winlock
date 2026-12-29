# Version of the Windows Installer package for a release: X.Y.(Z*100+N) for X.Y.Z-rc.N, X.Y.(Z*100+99) for X.Y.Z.
# Windows Installer compares three numbers only, and would take rc.2 for the same version as rc.1.
# Example: ./tools/msi-version.ps1 -Version 0.1.0-rc.2
[CmdletBinding(DefaultParameterSetName = 'Version')]
param(
    # X.Y.Z or X.Y.Z-rc.N, without the "v" of the tag.
    [Parameter(Mandatory, ParameterSetName = 'Version')][AllowEmptyString()][string]$Version,
    [Parameter(Mandatory, ParameterSetName = 'SelfCheck')][switch]$SelfCheck
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

function ConvertTo-MsiVersion([string]$Version) {
    # Same limits as the version code of the Android application, in docs/SPEC.md.
    if ($Version -cnotmatch '\A(?<x>0|[1-9][0-9]{0,3})\.(?<y>0|[1-9][0-9]?)\.(?<z>0|[1-9][0-9]?)(-rc\.(?<n>[1-9]|[1-8][0-9]|9[0-8]))?\z') {
        throw "Invalid version '$Version'. Expected X.Y.Z or X.Y.Z-rc.N, with Y and Z up to 99 and N from 1 to 98."
    }
    if ([int]$Matches.x -gt 255) { throw "Invalid version '$Version'. Windows Installer allows a major version up to 255." }
    $n = if ($Matches.ContainsKey('n')) { [int]$Matches.n } else { 99 }
    "$($Matches.x).$($Matches.y).$([int]$Matches.z * 100 + $n)"
}

if (-not $SelfCheck) {
    ConvertTo-MsiVersion $Version
    return
}

$failures = @()

# In the order of the releases: each one must be greater than the one before.
$valid = [ordered]@{
    '0.0.0-rc.1' = '0.0.1'; '0.1.0-rc.1' = '0.1.1'; '0.1.0-rc.2' = '0.1.2'; '0.1.0-rc.98' = '0.1.98'; '0.1.0' = '0.1.99'
    '0.1.1-rc.1' = '0.1.101'; '0.1.1' = '0.1.199'; '0.1.99' = '0.1.9999'; '0.2.0-rc.1' = '0.2.1'; '1.2.3' = '1.2.399'; '255.99.99' = '255.99.9999'
}
$previous = [version]'0.0.0'
foreach ($version in $valid.Keys) {
    $actual = ConvertTo-MsiVersion $version
    if ($actual -cne $valid[$version]) { $failures += "'$version' gave $actual" }
    if ([version]$actual -le $previous) { $failures += "'$version' is not after $previous" }
    $previous = [version]$actual
}

$invalid = '', '1.2', 'v1.2.3', '1.2.3.4', '01.2.3', '1.100.0', '1.0.100', '256.0.0', '2099.0.0', '1.2.3-rc', '1.2.3-rc.0', '1.2.3-rc.01', '1.2.3-rc.99',
    '1.2.3-RC.1', '1.2.3-beta.1', "1.2.3`n", '1.2.3;id'
foreach ($version in $invalid) {
    $isAccepted = $true
    try { $null = ConvertTo-MsiVersion $version } catch { $isAccepted = $false }
    if ($isAccepted) { $failures += "'$version' was accepted" }
}

if ($failures) { throw "MSI version self-check failed:`n$($failures -join "`n")" }
"MSI version self-check passed: $($valid.Count) valid and $($invalid.Count) invalid versions."
