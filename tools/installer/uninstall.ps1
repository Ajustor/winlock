# Uninstalls WinLock. Started by Desinstaller.cmd, from the archive or from the installed folder.
# -UserSid is given by the script to itself when it asks for the administrator rights.
param([string]$UserSid)

# First of all: an elevated script must not load a module from the user's documents.
$env:PSModulePath = [IO.Path]::Combine($PSHOME, 'Modules')
. (Join-Path $PSScriptRoot 'common.ps1')

# The task stays if the folder is in use. Returns what is left behind.
function Uninstall-Files([string]$ProgramFiles, [scriptblock]$UnregisterTask = { param($appPath) Unregister-OwnTask $appPath }) {
    $layout = Get-Layout $ProgramFiles
    $appPath = Join-Path $layout.Target $AppFileName
    if (Test-Path -LiteralPath $layout.Target) {
        if (-not (Test-OwnFolder $layout.Target)) {
            throw "Ce dossier n'a pas été créé par l'installateur de WinLock : $($layout.Target). Rien n'a été supprimé."
        }
        if (Test-OwnFolder $layout.Previous) { Remove-OwnFolder $layout.Previous }
        Move-Aside $layout
        try { & $UnregisterTask $appPath }
        catch {
            Move-Folder $layout.Previous $layout.Target
            throw
        }
    }
    else { & $UnregisterTask $appPath }

    # Also what an interrupted run may have left.
    foreach ($path in $layout.Previous, $layout.Staging) {
        if (Test-OwnFolder $path) { Remove-OwnFolder $path }
    }
}

# Only the files written by WinLock. Never elevated: the user could redirect this folder elsewhere.
function Remove-UserData([string]$Folder) {
    if (-not (Test-Path -LiteralPath $Folder)) { return }
    $logs = Join-Path $Folder 'logs'
    if ((Test-Link $Folder) -or ((Test-Path -LiteralPath $logs) -and (Test-Link $logs))) { return $Folder }
    $files = @(Get-ChildItem -LiteralPath $Folder -File -Force | Where-Object { $_.Name -match '\Aconfig\.json(\.tmp|\..+\.bak)?\z' })
    if (Test-Path -LiteralPath $logs) {
        $files += @(Get-ChildItem -LiteralPath $logs -File -Force | Where-Object { $_.Name -match '\A(winlock|guardian)(\.previous)?\.log\z' })
    }
    foreach ($file in $files) { Remove-Item -LiteralPath $file.FullName -Force }
    foreach ($path in $logs, $Folder) {
        if ((Test-Path -LiteralPath $path) -and -not (Get-ChildItem -LiteralPath $path -Force)) { Remove-Item -LiteralPath $path }
    }
    if (Test-Path -LiteralPath $Folder) { $Folder }
}

function Show-Leftover([object[]]$Paths) {
    foreach ($path in $Paths) { Write-Host "Conservé, car WinLock ne l'a pas créé ou n'a pas pu le supprimer : $path" -ForegroundColor Yellow }
}

function Invoke-Uninstall {
    if (-not [Environment]::Is64BitProcess) { throw 'Lancez Desinstaller.cmd par un double-clic.' }
    $data = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'WinLock'
    $programFiles = [Environment]::GetFolderPath('ProgramFiles')

    if (Test-Elevated) {
        Wait-WinLockStopped
        Show-Leftover @(Uninstall-Files $programFiles)
        Write-Host 'WinLock est désinstallé de ce PC.' -ForegroundColor Green
        if (-not $UserSid) {
            Write-Host "L'association du téléphone et les journaux sont conservés. Pour les supprimer, effacez ce dossier : $data"
        }
        return 0
    }

    if (-not (Read-YesNo 'Désinstaller WinLock de ce PC ?' $false)) { throw 'Abandon. Rien n''a été modifié.' }
    Wait-WinLockStopped
    $withData = Read-YesNo 'Supprimer aussi l''association du téléphone et les journaux ?' $false
    Write-Host 'Windows va demander votre accord. La suite se passe dans une autre fenêtre.'
    $code = Invoke-Elevated (Join-Path $PSScriptRoot 'uninstall.ps1') (Get-CurrentSid)
    if ($code -ne 0) { throw 'La désinstallation n''a pas abouti.' }

    # The elevated window is already closed.
    $layout = Get-Layout $programFiles
    Show-Leftover @($layout.Target, $layout.Previous | Where-Object { Test-Path -LiteralPath $_ })

    Write-Host 'WinLock est désinstallé de ce PC.' -ForegroundColor Green
    if ($withData) { Show-Leftover @(Remove-UserData $data) }
    else { Write-Host "L'association du téléphone et les journaux sont conservés dans $data" }
    Write-Host ''
    Write-Host 'Sur le téléphone : appui long sur l''icône de WinLock, puis « Désinstaller ».'
    Write-Host 'L''appairage Bluetooth se supprime dans les paramètres Bluetooth du téléphone et du PC.'
    0
}

# Not when loaded by the check script.
if ($MyInvocation.InvocationName -ne '.') {
    # The installed folder cannot be removed while it is the current folder.
    [Environment]::CurrentDirectory = [Environment]::SystemDirectory
    $code = 1
    try { $code = Invoke-Uninstall }
    catch { Write-Host "`n$($_.Exception.Message)" -ForegroundColor Red }
    # The elevated window stays open only if there is something to read.
    if (-not $UserSid -or $code -ne 0) { $null = Read-Host "`nAppuyez sur Entrée pour fermer" }
    exit $code
}
