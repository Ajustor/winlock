# Shared by install.ps1 and uninstall.ps1. Windows PowerShell 5.1. Keep the UTF-8 BOM: without it,
# Windows PowerShell reads the accents wrong.
#
# These scripts run elevated: they never compile code (Add-Type writes to the user's temporary folder), and
# call system programs by their full path. They never stop a process nor end the scheduled task: the
# application and its guardian would stop together, and leave the session open.

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

$TaskName = 'WinLock'
$TaskFolder = '\'
$ManifestName = 'WinLock.files.sha256'
$AppFileName = 'WinLock.App.exe'
$AdministratorsSid = 'S-1-5-32-544'

# ---- User and elevation

function Get-CurrentSid { [Security.Principal.WindowsIdentity]::GetCurrent().User.Value }

function Test-Elevated {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# True for an administrator, elevated or not: the group is then in the token, for refusals only.
function Test-AdministratorAccount {
    $claims = [Security.Principal.WindowsIdentity]::GetCurrent().Claims
    @($claims | Where-Object { $_.Value -eq $AdministratorsSid }).Count -gt 0
}

# Owner of the desktop of this session: not the current account if another one was typed in the UAC prompt.
function Get-SessionUserSid {
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $owners = @(Get-CimInstance Win32_Process -Filter "Name = 'explorer.exe' AND SessionId = $session" |
        ForEach-Object { (Invoke-CimMethod -InputObject $_ -MethodName GetOwnerSid).Sid } |
        Sort-Object -Unique)
    if ($owners.Count -eq 1) { $owners[0] } else { $null }
}

# The scheduled task is for the user of the desktop, whatever the account that elevates.
function Resolve-TaskUser([string]$RequestedSid, [string]$CurrentSid, [string]$SessionSid) {
    if ($RequestedSid) {
        if ($RequestedSid -notmatch '\AS-1-[0-9]+(-[0-9]+)+\z') { throw 'Identifiant d''utilisateur invalide.' }
        if ($RequestedSid -eq $CurrentSid -or $RequestedSid -eq $SessionSid) { return $RequestedSid }
        throw 'L''utilisateur de cette session n''a pas pu être vérifié. Rien n''a été modifié.'
    }
    if ($SessionSid -and $SessionSid -ne $CurrentSid) {
        throw 'Lancez ce programme par un double-clic, sans « Exécuter en tant qu''administrateur » : il demande lui-même les droits.'
    }
    $CurrentSid
}

# Runs the same script elevated, in its own window, and returns its exit code.
function Invoke-Elevated([string]$Script, [string]$UserSid) {
    $powershell = [IO.Path]::Combine([Environment]::SystemDirectory, 'WindowsPowerShell\v1.0\powershell.exe')
    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -UserSid {1}' -f $Script, $UserSid
    try {
        $process = Start-Process -FilePath $powershell -ArgumentList $arguments -Verb RunAs -PassThru
    }
    catch {
        throw 'Les droits d''administrateur ont été refusés. Rien n''a été modifié.'
    }
    # The handle is taken now: the exit code would be lost if the process ended first.
    $null = $process.Handle
    $process.WaitForExit()
    $process.ExitCode
}

# ---- Questions

function Read-YesNo([string]$Question, [bool]$Default) {
    $choices = if ($Default) { 'O/n' } else { 'o/N' }
    while ($true) {
        $answer = (Read-Host "$Question ($choices)").Trim()
        if (-not $answer) { return $Default }
        if ($answer -match '\A(o|oui)\z') { return $true }
        if ($answer -match '\A(n|non)\z') { return $false }
    }
}

function Get-WinLockProcess { @(Get-Process -Name 'WinLock.App', 'WinLock.Guardian' -ErrorAction SilentlyContinue) }

# WinLock offers « Quitter » only when the session is unlocked: as long as one of its processes runs, in any
# session, nothing is done. This is what refuses to work under the black screen.
function Wait-WinLockStopped(
    [scriptblock]$GetProcess = { Get-WinLockProcess },
    [scriptblock]$Ask = { param($text) Read-Host $text },
    [int]$PatienceSeconds = 5
) {
    while (@(& $GetProcess).Count -gt 0) {
        Write-Host ''
        Write-Host 'WinLock est en cours d''exécution. Rien ne sera modifié tant qu''il tourne.' -ForegroundColor Yellow
        Write-Host '  1. Si l''écran est verrouillé par WinLock, déverrouillez-le d''abord.'
        Write-Host '  2. Dans la zone de notification, clic droit sur le cadenas de WinLock, puis « Quitter ».'
        Write-Host '     Si un autre utilisateur a une session ouverte avec WinLock, faites de même dans sa session.'
        $answer = & $Ask 'Appuyez ensuite sur Entrée, ou tapez A pour abandonner'
        if ("$answer".Trim() -eq 'a') { throw 'Abandon : WinLock est encore en cours d''exécution. Rien n''a été modifié.' }

        # The guardian ends just after the application.
        for ($i = 0; $i -lt $PatienceSeconds * 4 -and @(& $GetProcess).Count -gt 0; $i++) { Start-Sleep -Milliseconds 250 }
    }
}

# ---- Installed folder

function Get-Layout([string]$ProgramFiles) {
    $target = Join-Path $ProgramFiles 'WinLock'
    [pscustomobject]@{ Root = $ProgramFiles; Target = $target; Staging = "$target.new"; Previous = "$target.old" }
}

# Files of a version: relative path -> SHA-256. Throws if the list is missing or unexpected.
function Read-Manifest([string]$Folder) {
    $path = Join-Path $Folder $ManifestName
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Fichier manquant : $path" }
    $files = @{}
    foreach ($line in [IO.File]::ReadAllLines($path)) {
        # Plain relative paths only: these files are copied and deleted with administrator rights.
        if ($line -notmatch '\A([0-9A-F]{64})  ([\w][\w.+-]*(\\[\w][\w.+-]*)*)\z' -or $Matches[2].Contains('..')) {
            throw "Liste de fichiers illisible : $path"
        }
        $files[$Matches[2]] = $Matches[1]
    }
    if (-not $files.ContainsKey($AppFileName)) { throw "Liste de fichiers illisible : $path" }
    $files
}

function Test-Link([string]$Path) {
    ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) -ne 0
}

# Only a folder written by the installer has a valid list of its files.
function Test-OwnFolder([string]$Folder) {
    if (-not (Test-Path -LiteralPath $Folder -PathType Container) -or (Test-Link $Folder)) { return $false }
    try { $null = Read-Manifest $Folder; $true } catch { $false }
}

# Deletes the listed files, then the folders left empty. Anything else stays, and is returned.
function Remove-OwnFolder([string]$Folder) {
    if (-not (Test-OwnFolder $Folder)) { throw "Ce dossier n'est pas une installation de WinLock : $Folder" }
    $files = Read-Manifest $Folder
    $parents = @{}
    foreach ($name in $files.Keys) {
        $path = Join-Path $Folder $name
        for ($parent = Split-Path $name; $parent; $parent = Split-Path $parent) { $parents[$parent] = $true }
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
    }

    foreach ($parent in ($parents.Keys | Sort-Object Length -Descending)) {
        $path = Join-Path $Folder $parent
        if ((Test-Path -LiteralPath $path) -and -not (Get-ChildItem -LiteralPath $path -Force)) { Remove-Item -LiteralPath $path }
    }

    # The list goes last: after an interruption, the folder is still recognised.
    $others = @(Get-ChildItem -LiteralPath $Folder -Force | Where-Object { $_.Name -ne $ManifestName })
    if ($others.Count -eq 0) {
        Remove-Item -LiteralPath (Join-Path $Folder $ManifestName) -Force
        Remove-Item -LiteralPath $Folder
    }
    $others | ForEach-Object { $_.FullName }
}

# A running program, and the libraries it uses, cannot be opened for writing.
function Assert-Unused([string]$Folder) {
    foreach ($name in (Read-Manifest $Folder).Keys) {
        $path = Join-Path $Folder $name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
        for ($attempt = 1; ; $attempt++) {
            try { [IO.File]::Open($path, 'Open', 'ReadWrite', 'None').Dispose(); break }
            catch {
                # An antivirus may be reading the file for a moment.
                if ($attempt -ge 10) { throw "Un fichier de WinLock est utilisé : $name. Fermez WinLock, puis recommencez." }
                Start-Sleep -Milliseconds 300
            }
        }
    }
}

# Renames the installed folder, all or nothing. Windows can rename a folder whose programs run: they are
# looked for before, and again once nothing can start from the folder any more.
function Move-Aside($Layout) {
    Assert-Unused $Layout.Target
    Move-Folder $Layout.Target $Layout.Previous
    try { Assert-Unused $Layout.Previous }
    catch {
        Move-Folder $Layout.Previous $Layout.Target
        throw
    }
}

function Move-Folder([string]$From, [string]$To) {
    if (Test-Path -LiteralPath $To) { throw "Ce dossier est en trop : $To. Vérifiez son contenu, supprimez-le, puis recommencez." }
    for ($attempt = 1; ; $attempt++) {
        try { [IO.Directory]::Move($From, $To); return }
        catch {
            if ($attempt -ge 10) {
                throw "Le dossier $From est utilisé. Fermez WinLock et les fenêtres ouvertes sur ce dossier, puis recommencez."
            }
            Start-Sleep -Milliseconds 300
        }
    }
}

# ---- Scheduled task

function Get-NamedTask { Get-ScheduledTask -TaskPath $TaskFolder -TaskName $TaskName -ErrorAction SilentlyContinue }

# Another program may have a task of the same name.
function Test-OwnTask($Task, [string]$AppPath) {
    $commands = @($Task.Actions | ForEach-Object { if ($_.PSObject.Properties['Execute']) { "$($_.Execute)".Trim('"') } })
    $commands.Count -eq 1 -and $commands[0] -eq $AppPath
}

function Unregister-OwnTask([string]$AppPath) {
    $task = Get-NamedTask
    if ($task -and (Test-OwnTask $task $AppPath)) {
        Unregister-ScheduledTask -TaskPath $TaskFolder -TaskName $TaskName -Confirm:$false
    }
}
