# Checks the logic of the installer in a temporary folder. Never elevates, never creates a task, never looks at
# the WinLock that may be running. Run by the tests of WinLock.App; works in Windows PowerShell 5.1 and 7.
# Keep the UTF-8 BOM, for the accents.
$ErrorActionPreference = 'Stop'
$setup = Join-Path $PSScriptRoot 'installer'
. (Join-Path $setup 'install.ps1')
. (Join-Path $setup 'uninstall.ps1')

$sid = 'S-1-5-21-1-2-3-1001'
$work = Join-Path ([IO.Path]::GetTempPath()) "winlock-check-$([guid]::NewGuid().ToString('N'))"
$script:failures = @()
$script:count = 0

function Assert-Equal($Expected, $Actual, [string]$What) {
    $script:count++
    if ("$Expected" -cne "$Actual") { $script:failures += "$What : expected '$Expected', got '$Actual'" }
}

function Assert-Fails([scriptblock]$Action, [string]$Message, [string]$What) {
    $script:count++
    try { $null = & $Action; $script:failures += "$What : no failure" }
    catch { if ($_.Exception.Message -notlike "*$Message*") { $script:failures += "$What : $($_.Exception.Message)" } }
}

# Stands for a published version: every file holds the name of the version.
function New-Version([string]$Name, [string[]]$Files) {
    $folder = Join-Path $work "source-$Name-$([guid]::NewGuid().ToString('N'))"
    foreach ($file in $Files) {
        $path = Join-Path $folder $file
        $null = New-Item -ItemType Directory -Path (Split-Path $path) -Force
        [IO.File]::WriteAllText($path, $Name)
    }
    Write-List $folder $Files
    $folder
}

function Write-List([string]$Folder, [string[]]$Files) {
    [IO.File]::WriteAllLines((Join-Path $Folder $ManifestName),
        [string[]]($Files | ForEach-Object { "$((Get-FileHash -LiteralPath (Join-Path $Folder $_)).Hash)  $_" }))
}

function New-ProgramFiles { (New-Item -ItemType Directory -Path (Join-Path $work "Program Files $([guid]::NewGuid().ToString('N'))")).FullName }

# The scheduler of the tests is a variable.
$script:task = $null
function New-Operation([hashtable]$Replace = @{}) {
    $operation = @{
        AssertProtected = { param($path, $recurse) }
        ExportTask = { param($appPath) $script:task }
        RegisterTask = { param($xml) $script:task = $xml }
        UnregisterTask = { param($appPath) $script:task = $null }
    }
    foreach ($key in $Replace.Keys) { $operation[$key] = $Replace[$key] }
    $operation
}

function Get-Tree([string]$Folder) {
    (Get-ChildItem -LiteralPath $Folder -Recurse -File -Force | ForEach-Object {
            $name = $_.FullName.Substring($Folder.Length + 1)
            if ($_.Name -eq $ManifestName) { $name } else { "$name=$([IO.File]::ReadAllText($_.FullName))" }
        } | Sort-Object) -join ' '
}

$v1 = @('WinLock.App.exe', 'old.dll', 'fr\text.dll')
$v2 = @('WinLock.App.exe', 'new.dll', 'fr\text.dll')
$tree1 = 'WinLock\fr\text.dll=1 WinLock\old.dll=1 WinLock\WinLock.App.exe=1 WinLock\WinLock.files.sha256'
$tree2 = 'WinLock\fr\text.dll=2 WinLock\new.dll=2 WinLock\WinLock.App.exe=2 WinLock\WinLock.files.sha256'

try {
    $null = New-Item -ItemType Directory -Path $work

    # Files as Windows PowerShell and the command interpreter need them.
    foreach ($file in Get-ChildItem $setup) {
        $bytes = [IO.File]::ReadAllBytes($file.FullName)
        $text = [Text.Encoding]::UTF8.GetString($bytes)
        if ($file.Extension -eq '.cmd') {
            Assert-Equal 0 @($bytes | Where-Object { $_ -gt 127 }).Count "$($file.Name) is ASCII"
            Assert-Equal 0 ([regex]::Matches($text, '(?<!\r)\n').Count) "$($file.Name) has CRLF line ends"
        }
        else { Assert-Equal '239 187 191' "$($bytes[0..2])" "$($file.Name) has a byte order mark" }

        if ($file.Extension -eq '.ps1') {
            $errors = $null
            $tree = [Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$null, [ref]$errors)
            Assert-Equal 0 @($errors).Count "$($file.Name) is parsed"
            $commands = $tree.FindAll({ param($node) $node -is [Management.Automation.Language.CommandAst] }, $true) | ForEach-Object { $_.GetCommandName() }
            $forbidden = @($commands | Where-Object { $_ -in 'Add-Type', 'Invoke-Expression', 'Stop-Process', 'Stop-ScheduledTask', 'Import-Module' })
            Assert-Equal '' ($forbidden -join ' ') "$($file.Name) calls nothing forbidden"
        }
    }

    # The script as it is started by Installer.cmd. Without the files to install, it stops before anything else.
    $archive = Join-Path $work 'archive (1)'
    $null = New-Item -ItemType Directory -Path $archive
    Copy-Item (Join-Path $setup '*') $archive
    $output = '' | & (Join-Path $archive 'Installer.cmd')
    Assert-Equal 1 $LASTEXITCODE 'Exit code of an incomplete archive'
    Assert-Equal $true ("$output" -like '*Archive incompl*') "Message of an incomplete archive ($output)"

    # First installation, then an update from an archive that holds a leftover of another version.
    $programs = New-ProgramFiles
    Install-Files (New-Version '1' $v1) $programs $sid (New-Operation)
    Assert-Equal $tree1 (Get-Tree $programs) 'Installed files'
    Assert-Equal $true $script:task.Contains("<UserId>$sid</UserId>") 'Task of the user'
    $source2 = New-Version '2' $v2
    [IO.File]::WriteAllText((Join-Path $source2 'leftover.dll'), 'x')
    Assert-Equal 0 @(Install-Files $source2 $programs $sid (New-Operation)).Count 'Update without leftover'
    Assert-Equal $tree2 (Get-Tree $programs) 'Updated files'

    # Every failure of an update gives the previous version and its task back.
    $damaged = New-Version '2' $v2
    [IO.File]::WriteAllText((Join-Path $damaged 'new.dll'), 'damaged')
    $cases = @(
        @('unprotected', $source2, @{ AssertProtected = { param($path, $recurse) if ($recurse) { throw 'unprotected' } } }),
        @('new.dll', $damaged, @{}),
        @('no task', $source2, @{ RegisterTask = { param($xml) if ($xml -ne 'first') { throw 'no task' }; $script:task = $xml } })
    )
    foreach ($case in $cases) {
        $programs = New-ProgramFiles
        $script:task = $null
        Assert-Fails { Install-Files $case[1] $programs $sid (New-Operation $case[2]) } 'Rien n''a été installé' "First installation, $($case[0])"
        Assert-Equal '' (Get-Tree $programs) "Nothing installed, $($case[0])"
        Assert-Equal 0 @(Get-ChildItem $programs).Count "No folder left, $($case[0])"

        $null = Install-Files (New-Version '1' $v1) $programs $sid (New-Operation)
        $script:task = 'first'
        Assert-Fails { Install-Files $case[1] $programs $sid (New-Operation $case[2]) } $case[0] "Update, $($case[0])"
        Assert-Equal $tree1 (Get-Tree $programs) "Previous version is back, $($case[0])"
        Assert-Equal 'first' $script:task "Previous task is back, $($case[0])"
    }

    # A program that runs from the folder: nothing is replaced, nothing is removed.
    $programs = New-ProgramFiles
    $busySource = New-Version '1' $v1
    Copy-Item (Join-Path ([Environment]::SystemDirectory) 'ping.exe') (Join-Path $busySource 'busy.exe')
    Write-List $busySource ($v1 + 'busy.exe')
    $null = Install-Files $busySource $programs $sid (New-Operation)
    $script:task = 'first'
    $names = (Get-ChildItem $programs -Recurse -Name) -join ' '
    $busy = Start-Process (Join-Path $programs 'WinLock\busy.exe') '-n 60 127.0.0.1' -WindowStyle Hidden -PassThru
    try {
        Assert-Fails { Install-Files $source2 $programs $sid (New-Operation) } 'est utilisé' 'Update while in use'
        Assert-Equal $names ((Get-ChildItem $programs -Recurse -Name) -join ' ') 'Files in use are unchanged by an update'
        Assert-Fails { Uninstall-Files $programs { $script:task = $null } } 'est utilisé' 'Removal while in use'
        Assert-Equal $names ((Get-ChildItem $programs -Recurse -Name) -join ' ') 'Files in use are unchanged by a removal'
        Assert-Equal 'first' $script:task 'Task kept while in use'
    }
    finally { $busy.Kill(); $busy.WaitForExit() }

    # Interrupted between the two renames, then before the cleaning.
    $programs = New-ProgramFiles
    $null = Install-Files (New-Version '1' $v1) $programs $sid (New-Operation)
    $layout = Get-Layout $programs
    [IO.Directory]::Move($layout.Target, $layout.Previous)
    Copy-Item $source2 $layout.Staging -Recurse
    Remove-Item (Join-Path $layout.Staging 'leftover.dll')
    Repair-Layout $layout
    Assert-Equal $tree1 (Get-Tree $programs) 'Interrupted update repaired'
    Copy-Item $layout.Target $layout.Previous -Recurse
    $null = Install-Files $source2 $programs $sid (New-Operation)
    Assert-Equal $tree2 (Get-Tree $programs) 'Leftover of an update removed'

    # Folders of others are never touched.
    $programs = New-ProgramFiles
    $null = New-Item -ItemType Directory (Join-Path $programs 'WinLock')
    [IO.File]::WriteAllText((Join-Path $programs 'WinLock\WinLock.App.exe'), 'mine')
    Assert-Fails { Install-Files $source2 $programs $sid (New-Operation) } 'n''a pas été créé par' 'Installation over an unknown folder'
    Assert-Fails { Uninstall-Files $programs { throw 'no' } } 'n''a pas été créé par' 'Removal of an unknown folder'
    Assert-Equal 'WinLock\WinLock.App.exe=mine' (Get-Tree $programs) 'Unknown folder unchanged'

    # Lists that would reach other folders.
    foreach ($name in '..\x.dll', 'a\..\..\x.dll', 'C:\x.dll', '\x.dll', '\\server\x.dll', 'a/x.dll', 'x.dll:y', '') {
        $folder = New-Version '1' $v1
        Add-Content -LiteralPath (Join-Path $folder $ManifestName) "$('A' * 64)  $name"
        Assert-Equal $false (Test-OwnFolder $folder) "List with '$name' refused"
        Assert-Fails { Remove-OwnFolder $folder } 'n''est pas une installation' "Removal with '$name' refused"
    }
    Remove-Item (Join-Path $source2 'new.dll')
    Assert-Fails { Assert-Complete $source2 } 'new.dll' 'Incomplete archive'

    # Removal: a file added by someone stays, the rest goes. A failure gives everything back.
    $programs = New-ProgramFiles
    $null = Install-Files (New-Version '1' $v1) $programs $sid (New-Operation)
    Assert-Fails { Uninstall-Files $programs { throw 'no right' } } 'no right' 'Removal without right on the task'
    Assert-Equal $tree1 (Get-Tree $programs) 'Files are back'
    $target = Join-Path $programs 'WinLock'
    [IO.File]::WriteAllText((Join-Path $target 'fr\mine.txt'), 'mine')
    $script:removedTask = $null
    $left = @(Uninstall-Files $programs { param($appPath) $script:removedTask = $appPath })
    Assert-Equal (Join-Path $target 'WinLock.App.exe') $script:removedTask 'Task removed'
    Assert-Equal "$target.old\fr" ($left -join ' ') 'Kept folder is reported'
    Assert-Equal 'WinLock.old\fr\mine.txt=mine WinLock.old\WinLock.files.sha256' (Get-Tree $programs) 'Kept file'
    Remove-Item "$target.old\fr\mine.txt"
    Assert-Equal 0 @(Uninstall-Files $programs { }).Count 'Second removal'
    Assert-Equal 0 @(Get-ChildItem $programs).Count 'Nothing left'

    # User data: only what WinLock writes.
    $data = Join-Path $work 'data [1]'
    foreach ($name in 'config.json', 'config.json.20260101-120000.bak', 'logs\winlock.log', 'logs\winlock.previous.log', 'logs\guardian.log', 'notes.txt') {
        $null = [IO.Directory]::CreateDirectory((Split-Path (Join-Path $data $name)))
        [IO.File]::WriteAllText((Join-Path $data $name), 'x')
    }
    Assert-Equal $data (Remove-UserData $data) 'Data folder kept for an unknown file'
    Assert-Equal 'notes.txt=x' (Get-Tree $data) 'Unknown data file kept'
    [IO.File]::Delete((Join-Path $data 'notes.txt'))
    Assert-Equal '' (Remove-UserData $data) 'Data removed'
    Assert-Equal $false (Test-Path -LiteralPath $data) 'Data folder removed'

    # A running WinLock is waited for, or the user gives up.
    Assert-Fails { Wait-WinLockStopped { 1 } { 'a' } 0 6>$null } 'Rien n''a été modifié' 'Giving up'
    $script:asked = 0
    Wait-WinLockStopped { if ($script:asked -lt 3) { 1 } } { $script:asked++; '' } 0 6>$null
    Assert-Equal 3 $script:asked 'Asked again until it stops'

    # User of the task.
    $other = 'S-1-5-21-1-2-3-500'
    Assert-Equal $sid (Resolve-TaskUser $sid $sid $null) 'Same account'
    Assert-Equal $sid (Resolve-TaskUser $sid $other $sid) 'Elevated by another account'
    Assert-Equal $sid (Resolve-TaskUser '' $sid $sid) 'Already elevated'
    Assert-Fails { Resolve-TaskUser $sid $other $other } 'vérifié' 'User of another session'
    Assert-Fails { Resolve-TaskUser '' $other $sid } 'double-clic' 'Elevated by another account, without the user'
    Assert-Fails { Resolve-TaskUser 'x" -y' $sid $sid } 'invalide' 'Not an identifier'

    # Protection: this temporary folder belongs to the user, Program Files does not.
    Assert-Fails { Assert-Protected $work } 'pas assez protégé' 'Folder of the user'
    Assert-Protected ([Environment]::GetFolderPath('ProgramFiles'))

    # The task as understood by Windows, without registering it. The folder holds a character to escape.
    $appPath = 'C:\Program Files\R&D\WinLock.App.exe'
    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $definition = $service.NewTask(0)
    $definition.XmlText = Get-TaskXml $appPath $sid
    $settings = $definition.Settings
    Assert-Equal 'False False False PT0S 2 4 False False False True' (@(
            $settings.AllowHardTerminate, $settings.DisallowStartIfOnBatteries, $settings.StopIfGoingOnBatteries
            $settings.ExecutionTimeLimit, $settings.MultipleInstances, $settings.Priority
            $settings.RunOnlyIfIdle, $settings.IdleSettings.StopOnIdleEnd, $settings.RunOnlyIfNetworkAvailable, $settings.Enabled
        ) -join ' ') 'Task settings'
    Assert-Equal "$sid 3 1" "$($definition.Principal.UserId) $($definition.Principal.LogonType) $($definition.Principal.RunLevel)" 'Task principal'
    Assert-Equal "1 9 $sid" "$($definition.Triggers.Count) $($definition.Triggers.Item(1).Type) $($definition.Triggers.Item(1).UserId)" 'Task trigger'
    Assert-Equal "1 `"$appPath`" $(Split-Path $appPath)" "$($definition.Actions.Count) $($definition.Actions.Item(1).Path) $($definition.Actions.Item(1).WorkingDirectory)" 'Task action'
    Assert-Equal $true (Test-OwnTask ([pscustomobject]@{ Actions = @([pscustomobject]@{ Execute = "`"$appPath`"" }) }) $appPath) 'Own task'
    Assert-Equal $false (Test-OwnTask ([pscustomobject]@{ Actions = @([pscustomobject]@{ Execute = 'C:\other.exe' }) }) $appPath) 'Task of another program'
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}

if ($script:failures) {
    Write-Output "Installer check failed:`n$($script:failures -join "`n")"
    exit 1
}
Write-Output "Installer check passed: $($script:count) checks, PowerShell $($PSVersionTable.PSVersion)."
