# Essai (f) : affiche une notification Windows apres un delai.
# A lancer avec Windows PowerShell 5.1 (powershell.exe) : PowerShell 7 n'expose pas ces types WinRT.
param([int]$DelaySeconds = 8, [switch]$CheckOnly)

$null = [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]
$null = [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]

$xml = New-Object Windows.Data.Xml.Dom.XmlDocument
$xml.LoadXml('<toast duration="long"><visual><binding template="ToastGeneric"><text>WinLock.Spike</text><text>Notification de test</text></binding></visual></toast>')
$toast = New-Object Windows.UI.Notifications.ToastNotification $xml
$notifier = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe')

Write-Output "Notifications : $($notifier.Setting)"
if (-not $CheckOnly) {
    Start-Sleep -Seconds $DelaySeconds
    $notifier.Show($toast)
}
