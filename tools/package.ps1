# Builds the Windows archive of a release: WinLock-<Version>-win-x64.zip. PowerShell 7.
# Everything is built in a temporary folder: the working tree stays clean.
#Requires -Version 7
[CmdletBinding()]
param(
    # X.Y.Z or X.Y.Z-rc.N, without the "v" of the tag.
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputDirectory
)

Set-StrictMode -Version 3
$ErrorActionPreference = 'Stop'

# Same limits as the version code of the Android application, in docs/SPEC.md.
if ($Version -cnotmatch '\A(?<core>(0|[1-9][0-9]{0,3})\.(0|[1-9][0-9]?)\.(0|[1-9][0-9]?))(-rc\.([1-9]|[1-8][0-9]|9[0-8]))?\z') {
    throw "Invalid version '$Version'. Expected X.Y.Z or X.Y.Z-rc.N, with Y and Z up to 99 and N from 1 to 98."
}
$fileVersion = "$($Matches.core).0"

$root = Split-Path $PSScriptRoot
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$work = Join-Path ([IO.Path]::GetTempPath()) "winlock-package-$([guid]::NewGuid().ToString('N'))"
$package = Join-Path $work 'package'
$app = Join-Path $package 'app'

function Assert-That([bool]$Condition, [string]$Failure) {
    if (-not $Condition) { throw "Package refused: $Failure" }
}

# One publish: the application brings its guardian. The JSON needs reflection, hence no trimming.
function Publish-App {
    $options = @(
        '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '--nologo'
        '--artifacts-path', (Join-Path $work 'build'), '-o', $app
        '-p:PublishTrimmed=false', '-p:DebugType=none', '-p:DebugSymbols=false', '-p:SatelliteResourceLanguages=fr'
        "-p:Version=$Version", '-p:IncludeSourceRevisionInInformationalVersion=false'
    )
    # The .NET messages must not become the output of this script.
    & dotnet publish (Join-Path $root 'src/WinLock.App/WinLock.App.csproj') @options | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }
}

function Assert-Published {
    $unwanted = @(Get-ChildItem $app -Recurse -File -Name | Where-Object { $_ -match '\.pdb$|xunit|testhost|\.Tests\.|runtimeconfig\.dev' })
    Assert-That ($unwanted.Count -eq 0) "unwanted files: $($unwanted -join ', ')."

    foreach ($name in 'WinLock.App', 'WinLock.Guardian') {
        foreach ($extension in 'exe', 'dll') {
            $path = Join-Path $app "$name.$extension"
            Assert-That (Test-Path $path) "$name.$extension is missing."
            $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
            Assert-That ($info.FileVersion -ceq $fileVersion) "$name.$extension has the file version $($info.FileVersion)."
            Assert-That ($info.ProductVersion -ceq $Version) "$name.$extension has the version $($info.ProductVersion)."
        }

        $assembly = Join-Path $app "$name.dll"
        $assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($assembly).Version
        Assert-That ("$assemblyVersion" -ceq $fileVersion) "$name.dll has the assembly version $assemblyVersion."

        # AssemblyConfigurationAttribute as stored. A debug build would accept --dev-release-after.
        $content = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($assembly))
        Assert-That ($content.Contains("$([char]1)$([char]0)$([char]7)Release$([char]0)$([char]0)")) "$name.dll is not a release build."

        # A self-contained program names the runtime it includes, the others the one that they need.
        $runtime = (Get-Content (Join-Path $app "$name.runtimeconfig.json") -Raw | ConvertFrom-Json -AsHashtable).runtimeOptions
        Assert-That ($runtime.ContainsKey('includedFrameworks')) "$name is not self-contained."
    }
    Assert-That (Test-Path (Join-Path $app 'coreclr.dll')) 'the .NET runtime is missing.'
}

# Read by the installer: what to copy and to check, then what to remove. Same format as sha256sum.
function Write-Manifest {
    $lines = Get-ChildItem $app -Recurse -File | Sort-Object FullName | ForEach-Object {
        "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)  $([IO.Path]::GetRelativePath($app, $_.FullName))"
    }
    [IO.File]::WriteAllLines((Join-Path $app 'WinLock.files.sha256'), [string[]]$lines)
}

try {
    $null = New-Item -ItemType Directory -Path $app -Force
    Publish-App
    Assert-Published

    # Copied as they are: Windows PowerShell needs their byte order mark.
    $setup = Join-Path $PSScriptRoot 'installer'
    $uninstaller = 'Desinstaller.cmd', 'uninstall.ps1', 'common.ps1' | ForEach-Object { Join-Path $setup $_ }
    Copy-Item -LiteralPath $uninstaller -Destination $app
    Copy-Item -LiteralPath $uninstaller -Destination $package
    'Installer.cmd', 'install.ps1', 'LISEZMOI.txt' | ForEach-Object { Copy-Item -LiteralPath (Join-Path $setup $_) -Destination $package }
    Write-Manifest

    # Fails if a file has this name, unlike New-Item -Force.
    $null = [IO.Directory]::CreateDirectory($output)
    $archive = Join-Path $output "WinLock-$Version-win-x64.zip"
    Remove-Item -LiteralPath $archive -Force -ErrorAction Ignore
    [IO.Compression.ZipFile]::CreateFromDirectory($package, $archive)
    Write-Host "Created $archive"
}
finally {
    if (Test-Path $work) { Remove-Item $work -Recurse -Force -ErrorAction Continue }
}
