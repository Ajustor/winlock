# Builds the Windows package of a release: WinLock-<Version>-win-x64.msi. PowerShell 7.
# Everything is built in a temporary folder: the working tree stays clean. Nothing is installed.
#Requires -Version 7
[CmdletBinding()]
param(
    # X.Y.Z or X.Y.Z-rc.N, without the "v" of the tag.
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputDirectory,
    # Largest package accepted, in bytes.
    [long]$MaximumSize = 1000000
)

Set-StrictMode -Version 3
$ErrorActionPreference = 'Stop'

# Also refuses an invalid version.
$msiVersion = & (Join-Path $PSScriptRoot 'msi-version.ps1') -Version $Version
$fileVersion = "$(($Version -split '-')[0]).0"

$root = Split-Path $PSScriptRoot
$installer = Join-Path $root 'installer'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$work = Join-Path ([IO.Path]::GetTempPath()) "winlock-package-$([guid]::NewGuid().ToString('N'))"
$app = Join-Path $work 'app'

function Assert-That([bool]$Condition, [string]$Failure) {
    if (-not $Condition) { throw "Package refused: $Failure" }
}

# The .NET runtime is not included. The JSON needs reflection, hence no trimming.
function Publish-App {
    $options = @(
        '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false', '--nologo'
        '--artifacts-path', (Join-Path $work 'build'), '-o', $app
        '-p:PublishTrimmed=false', '-p:DebugType=none', '-p:DebugSymbols=false', '-p:SatelliteResourceLanguages=fr'
        "-p:Version=$Version", '-p:IncludeSourceRevisionInInformationalVersion=false'
    )
    # The application brings the files of its guardian, except the .exe: with AppHostDotNetSearch, the SDK
    # forgets the one of a referenced project.
    foreach ($name in 'WinLock.Guardian', 'WinLock.App') {
        # The .NET messages must not become the output of this script.
        & dotnet publish (Join-Path $root "src/$name/$name.csproj") @options | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish of $name failed ($LASTEXITCODE)." }
    }
}

function Assert-Published {
    $files = Get-ChildItem $app -Recurse -File
    $unwanted = @($files.Name | Where-Object { $_ -match '\.pdb$|xunit|testhost|\.Tests\.|runtimeconfig\.dev|^Microsoft\.Windows\.SDK\.NET|^coreclr\.dll$' })
    Assert-That ($unwanted.Count -eq 0) "unwanted files: $($unwanted -join ', ')."

    # Less than 1 MB once compressed: about 40 % of this.
    $size = ($files | Measure-Object Length -Sum).Sum
    Assert-That ($size -le 2.4MB) "$size bytes, more than the limit."

    $frameworks = @{ 'WinLock.App' = 'Microsoft.WindowsDesktop.App'; 'WinLock.Guardian' = 'Microsoft.NETCore.App' }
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
        Assert-That (-not $runtime.ContainsKey('includedFrameworks')) "$name includes the .NET runtime."
        $needed = @($runtime['framework']; $runtime['frameworks']) | Where-Object { $_ -and $_.name -ceq $frameworks[$name] }
        Assert-That ("$($needed.version)" -clike '10.*') "$name does not need $($frameworks[$name]) 10."

        # DOTNET_STARTUP_HOOKS and DOTNET_ROOT, set by the user, must not choose the code that runs elevated.
        Assert-That ($runtime.configProperties['System.StartupHookProvider.IsSupported'] -eq $false) "$name accepts startup hooks."

        # SHA-256 of "dotnet-search": the placeholder that the SDK overwrites when AppHostDotNetSearch is set.
        $launcher = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $app "$name.exe")))
        Assert-That (-not $launcher.Contains('19ff3e9c3602ae8e841925bb461a0adb064a1f1903667a5e0d87e8f608f425ac')) "$name.exe follows DOTNET_ROOT."
    }
}

# WiX validates the package (ICE) in the same build.
function Build-Package {
    & dotnet build (Join-Path $installer 'WinLock.Setup/WinLock.Setup.csproj') -c Release --nologo `
        --artifacts-path (Join-Path $work 'build') -p:DebugType=none "-p:Version=$Version" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "The build of WinLock.Setup failed ($LASTEXITCODE)." }

    & dotnet build (Join-Path $installer 'WinLock.Msi/WinLock.Msi.wixproj') -c Release --nologo `
        "-p:BaseIntermediateOutputPath=$work/msi-obj/" "-p:OutputPath=$work/msi/" `
        "-p:ReleaseVersion=$Version" "-p:MsiVersion=$msiVersion" "-p:ContentDirectory=$app" `
        "-p:SetupProgram=$(Join-Path $work 'build/bin/WinLock.Setup/release/WinLock.Setup.exe')" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "The build of the package failed ($LASTEXITCODE)." }
    (Get-ChildItem (Join-Path $work 'msi') -Recurse -Filter *.msi).FullName
}

# PowerShell cannot read the indexed properties of these objects by itself.
function Invoke-Com($Object, [string]$Name, [string]$Kind, [object[]]$Arguments) {
    $Object.GetType().InvokeMember($Name, $Kind, $null, $Object, $Arguments)
}

# First column -> second column. Read only.
function Read-MsiTable([string]$Path, [string]$Query) {
    $rows = @{}
    $database = Invoke-Com (New-Object -ComObject WindowsInstaller.Installer) 'OpenDatabase' 'InvokeMethod' $Path, 0
    $view = Invoke-Com $database 'OpenView' 'InvokeMethod' $Query
    try {
        $null = Invoke-Com $view 'Execute' 'InvokeMethod'
        while ($record = Invoke-Com $view 'Fetch' 'InvokeMethod') {
            $rows[(Invoke-Com $record 'StringData' 'GetProperty' 1)] = Invoke-Com $record 'StringData' 'GetProperty' 2
        }
    }
    finally {
        # Otherwise the file stays open.
        $null = Invoke-Com $view 'Close' 'InvokeMethod'
        $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
        $null = [Runtime.InteropServices.Marshal]::FinalReleaseComObject($database)
    }
    $rows
}

# Relative path -> SHA-256.
function Get-Content256([string]$Folder) {
    $files = @{}
    foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File -Force) {
        $files[[IO.Path]::GetRelativePath($Folder, $file.FullName)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    $files
}

function Assert-Package([string]$Path) {
    $size = (Get-Item -LiteralPath $Path).Length
    Assert-That ($size -le $MaximumSize) "$size bytes, more than $MaximumSize."

    $properties = Read-MsiTable $Path 'SELECT `Property`, `Value` FROM `Property`'
    $expected = @{
        ProductName = "WinLock $Version"
        ProductVersion = $msiVersion
        # Never changes: Windows would not find the previous version any more.
        UpgradeCode = '{6F1C2B0E-3D0C-4F0B-9E57-6B1B4E0B7A52}'
        ALLUSERS = '1'
        # Without them, Windows could close WinLock under the black screen.
        MSIRESTARTMANAGERCONTROL = 'Disable'
        MSIDISABLERMRESTART = '1'
        REBOOT = 'ReallySuppress'
        # The only names that the command line may give to the elevated part.
        SecureCustomProperties = 'NEWERVERSION;OLDERVERSION'
    }
    foreach ($name in $expected.Keys) {
        Assert-That ($properties[$name] -ceq $expected[$name]) "$name is '$($properties[$name])' instead of '$($expected[$name])'."
    }

    # Two faults of the dialogs that the validation of WiX accepts and that stop the installation.
    $gauges = Read-MsiTable $Path "SELECT ``Control_``, ``Dialog_`` FROM ``EventMapping`` WHERE ``Attribute`` = 'Progress'"
    Assert-That ("$($gauges.Keys)" -ceq 'Bar') "only the gauge can follow the progress, not: $($gauges.Keys)."
    $next = Read-MsiTable $Path "SELECT ``Control``, ``Control_Next`` FROM ``Control`` WHERE ``Dialog_`` = 'ErrorDialog'"
    $chained = @($next.Keys | Where-Object { $next[$_] -and $next[$_] -cne $_ })
    Assert-That ($next.Count -gt 0 -and $chained.Count -eq 0) "ErrorDialog: these controls name another one as the next: $($chained -join ', ')."

    # Administrative installation: only extracts the files.
    $extracted = Join-Path $work 'extracted'
    $msiexec = Start-Process (Join-Path ([Environment]::SystemDirectory) 'msiexec.exe') "/a `"$Path`" /qn TARGETDIR=`"$extracted`"" -Wait -PassThru
    Assert-That ($msiexec.ExitCode -eq 0) "its files cannot be extracted ($($msiexec.ExitCode))."
    $published = Get-Content256 $app
    $packaged = Get-Content256 (Join-Path $extracted 'PFiles64/WinLock')
    $differences = @(@($published.Keys) + @($packaged.Keys) | Sort-Object -Unique | Where-Object { $published[$_] -cne $packaged[$_] })
    Assert-That ($differences.Count -eq 0) "different from the published files: $($differences -join ', ')."
    Assert-That (@($packaged.Keys | Where-Object { $_ -like '*.pdb' }).Count -eq 0) 'it holds debug symbols.'
    Write-Host "Checked $([IO.Path]::GetFileName($Path)): $($packaged.Count) files, $size bytes."
}

try {
    $null = New-Item -ItemType Directory -Path $app -Force
    Publish-App
    Assert-Published
    $built = Build-Package
    Assert-Package $built

    # Fails if a file has this name, unlike New-Item -Force.
    $null = [IO.Directory]::CreateDirectory($output)
    $package = Join-Path $output "WinLock-$Version-win-x64.msi"
    Copy-Item -LiteralPath $built -Destination $package -Force
    Write-Host "Created $package"
}
finally {
    if (Test-Path $work) { Remove-Item $work -Recurse -Force -ErrorAction Continue }
}
