# Traduit un tag de release en version, versionCode Android et drapeau de preversion (docs/SPEC.md, section Releases).
# Exemple : ./tools/release-version.ps1 -Tag v0.1.0-rc.1
[CmdletBinding(DefaultParameterSetName = 'Tag')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Tag')][AllowEmptyString()][string]$Tag,
    [Parameter(Mandatory, ParameterSetName = 'SelfCheck')][switch]$SelfCheck
)

$ErrorActionPreference = 'Stop'

function ConvertFrom-ReleaseTag([string]$Tag) {
    # \z et non $, qui accepte un saut de ligne final ; [0-9] et non \d, qui accepte les chiffres non ASCII.
    $pattern = '\Av(?<x>0|[1-9][0-9]{0,3})\.(?<y>0|[1-9][0-9]?)\.(?<z>0|[1-9][0-9]?)(-rc\.(?<n>[1-9][0-9]?))?\z'
    if ($Tag -cnotmatch $pattern) {
        throw "Invalid release tag '$Tag'. Expected vX.Y.Z or vX.Y.Z-rc.N, without leading zeros, Y and Z below 100, N from 1 to 98."
    }

    $prerelease = $Matches.ContainsKey('n')
    $n = $prerelease ? [long]$Matches.n : 99
    if ($prerelease -and $n -gt 98) {
        throw "Invalid release tag '$Tag'. The rc number goes from 1 to 98: 99 is the final version."
    }

    $versionCode = [long]$Matches.x * 1000000 + [long]$Matches.y * 10000 + [long]$Matches.z * 100 + $n
    if ($versionCode -gt 2100000000) {
        throw "Invalid release tag '$Tag'. Its versionCode $versionCode is above the Android limit of 2100000000."
    }

    [pscustomobject]@{
        Version     = $Tag.Substring(1)
        VersionCode = $versionCode
        Prerelease  = $prerelease
    }
}

if (-not $SelfCheck) {
    ConvertFrom-ReleaseTag $Tag
    return
}

$valid = @(
    @('v0.0.0-rc.1', '0.0.0-rc.1', 1, $true),
    @('v0.1.0-rc.1', '0.1.0-rc.1', 10001, $true),
    @('v0.1.0-rc.98', '0.1.0-rc.98', 10098, $true),
    @('v0.1.0', '0.1.0', 10099, $false),
    @('v1.2.3', '1.2.3', 1020399, $false),
    @('v10.20.30-rc.40', '10.20.30-rc.40', 10203040, $true),
    @('v2099.99.99', '2099.99.99', 2099999999, $false)
)
$invalid = @(
    '', 'v', '1.2.3', 'V1.2.3', 'v1.2', 'v1.2.3.4', 'v01.2.3', 'v1.02.3', 'v1.2.03', 'v1.100.0', 'v1.0.100',
    'v2100.0.0', 'v2100.0.0-rc.1', 'v99999999999999999999.0.0',
    'v1.2.3-rc', 'v1.2.3-rc.', 'v1.2.3-rc.0', 'v1.2.3-rc.01', 'v1.2.3-rc.99', 'v1.2.3-rc.100', 'v1.2.3-RC.1',
    'v1.2.3-rc1', 'v1.2.3-beta.1', 'v1.2.3+build', 'v-1.2.3', ' v1.2.3', 'v1.2.3 ', "v1.2.3`n", "v1.2.3`nv1.2.4",
    "v1.2.$([char]0x0663)", 'v1.2.3;id', 'v1.2.3$(id)'
)

$failures = @()
foreach ($case in $valid) {
    $tagName, $version, $versionCode, $prerelease = $case
    try {
        $actual = ConvertFrom-ReleaseTag $tagName
        if ($actual.Version -cne $version -or $actual.VersionCode -ne $versionCode -or $actual.Prerelease -ne $prerelease) {
            $failures += "'$tagName' gave $($actual | ConvertTo-Json -Compress)"
        }
    }
    catch {
        $failures += "'$tagName' was refused: $_"
    }
}
foreach ($tagName in $invalid) {
    $accepted = $true
    try { ConvertFrom-ReleaseTag $tagName | Out-Null } catch { $accepted = $false }
    if ($accepted) { $failures += "'$tagName' was accepted" }
}

if ($failures) { throw "Release tag self-check failed:`n$($failures -join "`n")" }
Write-Output "Release tag self-check passed: $($valid.Count) valid and $($invalid.Count) invalid tags."
