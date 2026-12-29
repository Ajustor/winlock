# Installs or updates WinLock for the current user. Started by Installer.cmd.
# -UserSid is given by the script to itself when it asks for the administrator rights.
param([string]$UserSid)

# First of all: an elevated script must not load a module from the user's documents.
$env:PSModulePath = [IO.Path]::Combine($PSHOME, 'Modules')
. (Join-Path $PSScriptRoot 'common.ps1')

# ---- Protection of the folder

# Fails if anyone but the system and the administrators can modify an item: WinLock starts elevated
# without asking, and would offer its rights to any program able to replace its files.
function Assert-Protected([string]$Path, [switch]$Recurse) {
    $trusted = @(
        'S-1-5-18' # System
        $AdministratorsSid
        'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464' # TrustedInstaller
    )
    # Write, append, attributes, delete, permissions, ownership, and the generic rights that imply them.
    $write = 0x2 -bor 0x4 -bor 0x10 -bor 0x40 -bor 0x100 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000 -bor 0x40000000
    $sidType = [Security.Principal.SecurityIdentifier]

    $items = @(Get-Item -LiteralPath $Path -Force)
    if ($Recurse) { $items += @(Get-ChildItem -LiteralPath $Path -Recurse -Force) }
    foreach ($item in $items) {
        $acl = Get-Acl -LiteralPath $item.FullName
        $isExposed = $trusted -notcontains $acl.GetOwner($sidType).Value -or (Test-Link $item.FullName)
        foreach ($rule in $acl.GetAccessRules($true, $true, $sidType)) {
            # Inherit-only entries do not apply to the item itself: they are seen again on its children.
            $applies = ($rule.PropagationFlags -band [Security.AccessControl.PropagationFlags]::InheritOnly) -eq 0
            if ($applies -and $rule.AccessControlType -eq 'Allow' -and ([int]$rule.FileSystemRights -band $write) -and
                $trusted -notcontains $rule.IdentityReference.Value) {
                $isExposed = $true
            }
        }
        if ($isExposed) {
            throw "Le dossier d'installation n'est pas assez protégé : un utilisateur ordinaire peut modifier $($item.FullName)."
        }
    }
}

# ---- Scheduled task

# Priority 4 is a normal process; the default, 7, is below normal and would delay the keyboard and mouse
# hooks. AllowHardTerminate: WinLock ignores requests to close, so « Fin » in the Task Scheduler must not go
# further and stop the application with its guardian, which the scheduler keeps in the same job.
function Get-TaskXml([string]$AppPath, [string]$Sid) {
    $command = [Security.SecurityElement]::Escape("`"$AppPath`"")
    $folder = [Security.SecurityElement]::Escape((Split-Path $AppPath))
    @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>WinLock</Author>
    <Description>Démarre WinLock à l'ouverture de session. Pour l'arrêter, utilisez « Quitter » dans son menu.</Description>
  </RegistrationInfo>
  <Principals>
    <Principal id="Author">
      <UserId>$Sid</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <AllowHardTerminate>false</AllowHardTerminate>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <Priority>4</Priority>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
  </Settings>
  <Triggers>
    <LogonTrigger>
      <UserId>$Sid</UserId>
    </LogonTrigger>
  </Triggers>
  <Actions Context="Author">
    <Exec>
      <Command>$command</Command>
      <WorkingDirectory>$folder</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
}

# Everything that touches the system outside the folders, so that the check script can replace it.
function Get-SystemOperation {
    @{
        AssertProtected = { param($path, $recurse) Assert-Protected $path -Recurse:$recurse }
        ExportTask = {
            param($appPath)
            $task = Get-NamedTask
            if (-not $task) { return }
            if (-not (Test-OwnTask $task $appPath)) {
                throw "Une tâche planifiée nommée « $TaskName » existe déjà et n'appartient pas à WinLock. Renommez-la ou supprimez-la, puis recommencez."
            }
            Export-ScheduledTask -TaskPath $TaskFolder -TaskName $TaskName
        }
        RegisterTask = {
            param($xml)
            $null = Register-ScheduledTask -TaskPath $TaskFolder -TaskName $TaskName -Xml $xml -Force
        }
        UnregisterTask = { param($appPath) Unregister-OwnTask $appPath }
    }
}

# ---- Installation

function Assert-Complete([string]$Source) {
    try { $files = Read-Manifest $Source }
    catch { throw 'Archive incomplète. Extrayez toute l''archive ZIP dans un nouveau dossier, puis recommencez.' }
    foreach ($name in $files.Keys) {
        if (-not (Test-Path -LiteralPath (Join-Path $Source $name) -PathType Leaf)) {
            throw "Fichier manquant : $name. Un antivirus l'a peut-être retiré. Extrayez de nouveau toute l'archive ZIP, puis recommencez."
        }
    }
}

# What an interrupted run may have left: back to one complete version, or to none.
function Repair-Layout($Layout) {
    if (-not (Test-Path -LiteralPath $Layout.Target) -and (Test-OwnFolder $Layout.Previous)) {
        Move-Folder $Layout.Previous $Layout.Target
    }
    foreach ($path in $Layout.Staging, $Layout.Previous) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        if (-not (Test-Link $path) -and -not (Get-ChildItem -LiteralPath $path -Force)) { Remove-Item -LiteralPath $path; continue }
        if (-not (Test-OwnFolder $path) -or @(Remove-OwnFolder $path).Count -gt 0) {
            throw "Ce dossier empêche l'installation : $path. Vérifiez son contenu, supprimez-le, puis recommencez."
        }
    }
    if ((Test-Path -LiteralPath $Layout.Target) -and -not (Test-OwnFolder $Layout.Target)) {
        throw "Ce dossier existe déjà et n'a pas été créé par cet installateur : $($Layout.Target). Vérifiez son contenu, supprimez-le, puis recommencez."
    }
}

# Only listed files are copied: an archive extracted over an older one gives no mix. They are checked once
# out of reach of ordinary programs.
function Copy-ToStaging([string]$Source, $Layout, $Operation) {
    $null = New-Item -ItemType Directory -Path $Layout.Staging
    Copy-Item -LiteralPath (Join-Path $Source $ManifestName) -Destination $Layout.Staging
    $files = Read-Manifest $Layout.Staging
    foreach ($name in $files.Keys) {
        $path = Join-Path $Layout.Staging $name
        $null = New-Item -ItemType Directory -Path (Split-Path $path) -Force
        Copy-Item -LiteralPath (Join-Path $Source $name) -Destination $path
    }

    & $Operation.AssertProtected $Layout.Staging $true
    foreach ($name in $files.Keys) {
        $path = Join-Path $Layout.Staging $name
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $files[$name]) {
            throw "Fichier abîmé ou d'une autre version : $name. Extrayez toute l'archive ZIP dans un nouveau dossier, puis recommencez."
        }
    }
    # Downloaded files are marked: the user has already accepted them by running the installer.
    Get-ChildItem -LiteralPath $Layout.Staging -Recurse -File -Force | ForEach-Object { Unblock-File -LiteralPath $_.FullName }
}

# Returns the leftovers of the previous version, normally none. If it throws, the previous version is back.
function Install-Files([string]$Source, [string]$ProgramFiles, [string]$Sid, $Operation) {
    $layout = Get-Layout $ProgramFiles
    $appPath = Join-Path $layout.Target $AppFileName
    & $Operation.AssertProtected $layout.Root $false
    $previousTask = & $Operation.ExportTask $appPath
    Repair-Layout $layout

    $isUpdate = Test-Path -LiteralPath $layout.Target
    $step = 'copy'
    try {
        Copy-ToStaging $Source $layout $Operation
        if ($isUpdate) {
            Move-Aside $layout
            $step = 'moved'
        }
        Move-Folder $layout.Staging $layout.Target
        $step = 'switched'
        & $Operation.RegisterTask (Get-TaskXml $appPath $Sid)
    }
    catch {
        $failure = $_.Exception.Message
        try { Undo-Install $layout $step $isUpdate $previousTask $Operation }
        catch {
            throw "$failure`n`nLe retour en arrière a échoué aussi : $($_.Exception.Message)`nWinLock n'est plus utilisable : redémarrez le PC, puis relancez Installer.cmd."
        }
        $state = if ($isUpdate) { 'La version précédente est toujours installée.' } else { 'Rien n''a été installé.' }
        throw "$failure`n`n$state"
    }

    if ($isUpdate) {
        # The new version is in place: a leftover is not a failure.
        try { Remove-OwnFolder $layout.Previous } catch { $layout.Previous }
    }
}

function Undo-Install($Layout, [string]$Step, [bool]$IsUpdate, [string]$PreviousTask, $Operation) {
    if ($Step -eq 'switched') {
        # Without a previous task, the new one may exist, or not.
        if ($PreviousTask) { & $Operation.RegisterTask $PreviousTask }
        else { & $Operation.UnregisterTask (Join-Path $Layout.Target $AppFileName) }
        Move-Folder $Layout.Target $Layout.Staging
    }
    if ($IsUpdate -and $Step -ne 'copy') { Move-Folder $Layout.Previous $Layout.Target }
    if (Test-Path -LiteralPath $Layout.Staging) {
        if (Test-OwnFolder $Layout.Staging) { $null = Remove-OwnFolder $Layout.Staging }
        else { Remove-Item -LiteralPath $Layout.Staging }
    }
}

function Get-Version([string]$Folder) {
    $path = Join-Path $Folder $AppFileName
    if (Test-Path -LiteralPath $path) { [Diagnostics.FileVersionInfo]::GetVersionInfo($path).ProductVersion }
}

function Start-FromTask {
    Start-ScheduledTask -TaskPath $TaskFolder -TaskName $TaskName
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 250
        if (@(Get-WinLockProcess).Count -eq 2) { return $true }
    }
    $false
}

function Invoke-Install {
    $source = Join-Path $PSScriptRoot 'app'
    Assert-Complete $source
    if (-not [Environment]::Is64BitProcess -or [Environment]::OSVersion.Version.Build -lt 22621) {
        throw 'WinLock demande Windows 11 en 64 bits, version 22H2 ou plus récente.'
    }

    if (-not (Test-Elevated)) {
        if (-not (Test-AdministratorAccount)) {
            throw ('WinLock doit tourner avec les droits d''administrateur, et votre compte Windows ne les a pas. ' +
                'Il ne pourrait pas démarrer dans votre session. Rien n''a été installé.')
        }
        Wait-WinLockStopped
        Write-Host 'Windows va demander votre accord. La suite se passe dans une autre fenêtre.'
        return (Invoke-Elevated (Join-Path $PSScriptRoot 'install.ps1') (Get-CurrentSid))
    }

    $sid = Resolve-TaskUser $UserSid (Get-CurrentSid) (Get-SessionUserSid)
    Wait-WinLockStopped

    $programFiles = [Environment]::GetFolderPath('ProgramFiles')
    $target = (Get-Layout $programFiles).Target
    $before = Get-Version $target
    Write-Host "Installation de WinLock $(Get-Version $source) dans $target$(if ($before) { " (version actuelle : $before)" })."
    $leftovers = @(Install-Files $source $programFiles $sid (Get-SystemOperation))

    Write-Host ''
    Write-Host 'WinLock est installé. Il démarrera à chaque ouverture de votre session.' -ForegroundColor Green
    foreach ($path in $leftovers) { Write-Host "À supprimer à la main, reste de l'ancienne version : $path" -ForegroundColor Yellow }
    Write-Host ''
    if (Read-YesNo 'Lancer WinLock maintenant ?' $true) {
        if (Start-FromTask) {
            Write-Host 'WinLock est lancé : cherchez le cadenas dans la zone de notification.'
            Write-Host 'Pour associer votre téléphone, clic droit sur le cadenas, puis « Associer un téléphone ».'
        }
        else {
            Write-Host 'WinLock n''a pas démarré. Fermez puis rouvrez votre session Windows. S''il manque encore, lisez son journal :' -ForegroundColor Yellow
            Write-Host '  %LOCALAPPDATA%\WinLock\logs\winlock.log'
        }
    }
    0
}

# Not when loaded by the check script.
if ($MyInvocation.InvocationName -ne '.') {
    $code = 1
    $isResultHere = Test-Elevated
    try { $code = Invoke-Install }
    catch {
        $isResultHere = $true
        Write-Host "`n$($_.Exception.Message)" -ForegroundColor Red
    }
    if ($isResultHere) { $null = Read-Host "`nAppuyez sur Entrée pour fermer" }
    exit $code
}
