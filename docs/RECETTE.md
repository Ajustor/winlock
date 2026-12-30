# Recette du verrou

Essais physiques des tâches 4 (essais 1 à 10), 6 (essais 11 à 19), 5 (essais 20 à 26), 9 (essais 27 à 33), 12 et 13 (essais 34 à 39), 12 et 14 (essais 40 à 52), 18 (essais 53 à 57), 15 (essais 58 à 67), avec l'utilisateur. Critères visés : 1 à 5 de `docs/SPEC.md`. Suite des essais reportés dans `docs/SPIKE.md`.

## Avant de commencer

- Enregistrer les documents, brancher le secteur, mettre en pause les agents qui pilotent le bureau.
- Dans PowerShell 7 **non élevé**, à la racine du dépôt :

```powershell
dotnet build src/WinLock.App
function Start-WinLock([int]$Seconds) {
    Start-Process "$PWD\src\WinLock.App\bin\Debug\net10.0-windows10.0.22621.0\WinLock.App.exe" -Verb RunAs -ArgumentList '--dev-release-after', $Seconds
}
function Show-WinLockLog { Get-Content "$env:LOCALAPPDATA\WinLock\logs\winlock.log" -Tail 25 }
```

- **Lancer** : `Start-WinLock` demande l'élévation (UAC), puis l'icône en cadenas apparaît.
- **Verrouiller** : Ctrl+Alt+Maj+L, puis Entrée pour accepter l'avertissement « Aucun téléphone n'est associé », s'il s'affiche.
- **Le délai part du premier verrouillage** et n'est jamais annulé : l'app s'arrête à son terme, même déverrouillée. Relancer `Start-WinLock` avant chaque essai ; s'il répond « déjà lancé », attendre la fin du délai ou choisir Quitter dans le menu.

**Sorties de secours** : Ctrl+Alt+Suppr puis PIN ; sinon attendre la fin du compte à rebours affiché.

Après chaque essai, lire `Show-WinLockLog`. Le journal donne des totaux, jamais les touches.

## Essais

Dans l'ordre. **Si l'essai 1 échoue, arrêter tout.**

### 1. Raccourci, blocage et sortie par le PIN

```powershell
Start-WinLock 60
```

- **À faire** : ouvrir un Bloc-notes vide, y cliquer, verrouiller. Taper 10 lettres, faire 5 clics et un tour de molette. Puis Ctrl+Alt+Suppr, ne plus rien toucher, et saisir le PIN quand l'écran de verrouillage arrive.
- **Attendu** : tous les moniteurs noirs ; sur le principal, l'heure, les deux phrases et le compte à rebours. Le vrai verrou arrive seul. Après le PIN, bureau normal, Bloc-notes vide, aucune touche coincée (essayer Maj, Ctrl, Alt et L). Journal : au moins 10 `key presses`, 5 `clicks`, `wheel steps` non nul, `Windows lock confirmed`, `Unlocked by Windows`.
- **Résultat** :

### 2. Libération automatique

```powershell
Start-WinLock 10
```

- **À faire** : verrouiller, ne rien toucher.
- **Attendu** : au bout de 10 s, bureau normal et icône disparue. Le journal s'arrête sans `Stopped`.
- **Résultat** :

### 3. Win+L

```powershell
Start-WinLock 60
```

- **À faire** : sans verrouiller WinLock, Win+L, puis PIN. Ensuite verrouiller WinLock, Win+L, puis PIN.
- **Attendu** : la première fois, aucun écran noir au retour. La seconde, vrai verrou Windows, puis bureau normal après le PIN. Noter si Win+L reste sans effet sous l'écran noir ; dans ce cas, sortir par Ctrl+Alt+Suppr.
- **Résultat** :

### 4. Invite UAC sous l'écran noir

```powershell
Start-WinLock 60
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'Start-Sleep 20; Start-Process cmd.exe -Verb RunAs'
```

- **À faire** : verrouiller dans les 15 s, puis attendre. Refuser l'invite si elle s'affiche. PIN.
- **Attendu** : vrai verrou peu après la bascule, avec ou sans refus de l'invite. Autre issue à noter : l'invite reste en attente dans la barre des tâches, et l'écran noir tient jusqu'au délai.
- **Résultat** :

### 5. Fenêtre élevée au premier plan

```powershell
Start-WinLock 60
Start-Process notepad.exe -Verb RunAs
```

- **À faire** : coller un long texte dans ce Bloc-notes élevé, y cliquer, verrouiller. Taper 10 lettres, faire 5 clics à des endroits différents et trois tours de molette. Sortir par Ctrl+Alt+Suppr et PIN.
- **Attendu** : texte, curseur et défilement inchangés. Journal : au moins 10 `key presses`, 5 `clicks`, `wheel steps` non nul.
- **Résultat** :

### 6. Gestes du pavé tactile

```powershell
Start-WinLock 90
```

- **À faire** : ouvrir une longue page dans Chrome, noter sa position et son zoom, y placer le pointeur, verrouiller. Faire chaque geste du tableau, à 3 s d'intervalle. Sortir par Ctrl+Alt+Suppr et PIN.
- **Attendu** : page, zoom, bureau virtuel et app au premier plan inchangés. Seuls les trois premiers gestes sont sûrs d'être bloqués ; pour les autres, le résultat décide de la parade.
- **Résultat** :

| Geste | Sans effet ? |
|---|---|
| Un doigt, tapotement, clic appuyé | |
| Défilement à deux doigts | |
| Pincement | |
| Trois doigts, vers le haut puis de côté | |
| Quatre doigts, de côté | |

### 7. Notification au-dessus de l'écran noir

Désactiver « Ne pas déranger ».

```powershell
Start-WinLock 60
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PWD\tools\toast.ps1`"", '-DelaySeconds', '20'
```

- **À faire** : verrouiller dans les 15 s. Quand la notification arrive, tenter de cliquer dessus. Appuyer sur les touches de volume et de luminosité.
- **Attendu** : la notification peut rester visible sur le noir, mais ne réagit pas aux clics. Noter ce qui est visible, dont les indicateurs de volume et de luminosité.
- **Résultat** :

### 8. Programme extérieur non élevé

```powershell
Start-WinLock 60
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\external-input.ps1 -DelaySeconds 20
```

- **À faire** : verrouiller dans les 15 s. Pendant la suite, taper des lettres et cliquer sans arrêt. Sortir par Ctrl+Alt+Suppr et PIN, 30 s après la commande au plus tôt.
- **Attendu** : trois lignes `OK` dans le terminal (clic, saisie, capture), aucune lettre parasite. Journal : `simulated events` non nul.
- **Résultat** :

### 9. Moniteur débranché puis rebranché

```powershell
Start-WinLock 90
```

- **À faire** : verrouiller, débrancher l'écran externe, attendre 5 s, le rebrancher. Sortir par Ctrl+Alt+Suppr et PIN.
- **Attendu** : l'écran rebranché redevient noir aussitôt, le texte reste sur le moniteur principal. Noter tout affichage du bureau, même bref. Un passage au vrai verrou est acceptable, à noter aussi.
- **Résultat** :

### 10. Menu et configuration illisible

Avant l'association d'un téléphone seulement : l'essai remplace la configuration.

```powershell
Set-Content "$env:LOCALAPPDATA\WinLock\config.json" 'illisible'
Start-WinLock 30
```

- **À faire** : répondre Non au message, relancer `Start-WinLock 30`, répondre Oui. Ouvrir le menu de l'icône, puis Quitter.
- **Attendu** : Non ferme l'app sans toucher au fichier. Oui la démarre et laisse un `config.json.<date>.bak` à côté. Icône lisible sur la barre des tâches ; Quitter retire l'icône.
- **Résultat** :

## Téléphone

Le téléphone et le PC sont déjà appairés dans les paramètres Bluetooth, et l'app Android est installée. L'association est conservée d'un lancement à l'autre. **La sortie de secours reste Ctrl+Alt+Suppr puis PIN.**

Avant de commencer, `Start-WinLock 60`, attendre 5 s, puis lire le journal : il doit contenir `Bluetooth: Listening.`. Sinon, noter la ligne `Bluetooth: the service could not start` et arrêter là.

### 11. Association

```powershell
Start-WinLock 60
```

- **À faire** : survoler l'icône. Menu, « Associer un téléphone ». Sur le téléphone, « Associer ce PC », puis l'empreinte. Quand le code arrive, taper Entrée, Espace et O au clavier du PC sans rien cliquer. Comparer les codes, puis cliquer sur « Oui, associer ».
- **Attendu** : le code s'affiche en moins de 2 s, identique des deux côtés, et les touches n'acceptent rien. « Téléphone associé. » sur le PC, confirmation sur le téléphone. L'info-bulle passe de « aucun téléphone associé » à « téléphone associé ». Le PC n'apparaît pas dans la recherche Bluetooth d'un autre appareil, paramètres Bluetooth de Windows fermés.
- **Résultat** :

### 12. Déverrouillage par empreinte

```powershell
Start-WinLock 60
```

- **À faire** : couper le Wi-Fi du téléphone. Verrouiller (aucun avertissement ne doit s'afficher). Sur le téléphone, « Déverrouiller », puis l'empreinte. Mesurer le temps entre l'empreinte et le retour du bureau. Recommencer une fois.
- **Attendu** : bureau normal en moins de 5 s, « Déverrouillé » sur le téléphone. Aucune touche coincée. Journal : `Unlocked by the phone.`.
- **Résultat** :

### 13. Refus et abandon de l'association

```powershell
Start-WinLock 60
```

- **À faire** : trois associations de suite. (a) Répondre « Non ». (b) Quand le code est affiché, appuyer sur Retour sur le téléphone, puis recommencer depuis le téléphone sans toucher au PC, et fermer la fenêtre du PC par la croix. (c) Quand le code est affiché, verrouiller ; déverrouiller avec le téléphone.
- **Attendu** : la fenêtre annonce d'abord que le téléphone déjà associé sera remplacé. (a) Refus affiché des deux côtés. (b) « La connexion avec le téléphone a été interrompue », puis un nouveau code ; la croix vaut un refus. (c) La fenêtre a disparu au retour. L'ancienne association marche toujours, comme le prouve le déverrouillage.
- **Résultat** :

### 14. Déverrouillage hors de l'écran noir

```powershell
Start-WinLock 60
```

- **À faire** : ouvrir l'app Android sans verrouiller. Puis verrouiller, Ctrl+Alt+Suppr, attendre le vrai verrou, et essayer de déverrouiller avec le téléphone. Finir par le PIN.
- **Attendu** : « Déverrouillé » la première fois. Sous le vrai verrou, le téléphone renvoie vers le PIN et Windows reste verrouillé.
- **Résultat** :

### 15. Bluetooth du téléphone coupé puis remis

```powershell
Start-WinLock 90
```

- **À faire** : verrouiller, couper le Bluetooth du téléphone, essayer de déverrouiller. Le remettre, attendre 5 s, réessayer.
- **Attendu** : le téléphone demande d'activer le Bluetooth, l'écran noir reste. Le second essai déverrouille.
- **Résultat** :

### 16. Bluetooth du PC coupé puis remis pendant le verrouillage

```powershell
Start-WinLock 90
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\bluetooth-off-on.ps1 -DelaySeconds 20 -OffSeconds 10
```

- **À faire** : verrouiller dans les 15 s. 25 s après la commande, essayer de déverrouiller (Bluetooth coupé), puis de nouveau 15 s plus tard.
- **Attendu** : premier essai « PC injoignable », l'écran noir reste et Windows ne se verrouille pas. Le second déverrouille. Journal : `BluetoothOff`, puis `Listening` dans les 5 s qui suivent le retour. S'il faut plus de 10 s, le changement n'a pas été signalé par Windows : le noter.
- **Résultat** :

### 17. Deux essais rapprochés

```powershell
Start-WinLock 60
```

- **À faire** : verrouiller. « Déverrouiller » puis annuler l'empreinte, recommencer aussitôt avec l'empreinte. Verrouiller de nouveau et déverrouiller tout de suite.
- **Attendu** : les deux déverrouillages réussissent, sans « PC injoignable » ni attente anormale.
- **Résultat** :

### 18. Mise en veille

Lancer sans verrouiller : l'essai porte sur la reprise du service.

```powershell
Start-WinLock 60
```

- **À faire** : mettre le PC en veille par le menu Démarrer pendant 1 min, le réveiller, saisir le PIN. Attendre 15 s, verrouiller, déverrouiller avec le téléphone.
- **Attendu** : déverrouillage normal. Noter les lignes `Bluetooth:` du journal après le réveil.
- **Résultat** :

### 19. Appareil non appairé

En dernier : l'essai défait l'appairage Bluetooth.

```powershell
Start-WinLock 60
```

- **À faire** : dans les paramètres Bluetooth de Windows, supprimer le téléphone, sans rien changer sur le téléphone. Verrouiller, essayer de déverrouiller. Refuser toute demande d'appairage. Sortir par le PIN, puis refaire l'appairage dans les deux sens.
- **Attendu** : le PC reste verrouillé et le téléphone affiche une erreur. Noter si une demande d'appairage apparaît, et si le journal contient `connection refused`.
- **Résultat** :

## Gardien

Critère 4. Les process de WinLock sont élevés : le script d'essai l'est aussi. Dans la même session PowerShell que `Start-WinLock` :

```powershell
function Start-GuardianTrial([string]$Action) {
    Start-Process powershell.exe -Verb RunAs -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PWD\tools\guardian-trial.ps1`"", '-Action', $Action, '-DelaySeconds', '20'
}
function Show-GuardianTrial { Get-Content "$env:TEMP\winlock-gardien.txt"; Get-Content "$env:LOCALAPPDATA\WinLock\logs\guardian.log" -Tail 10; Show-WinLockLog }
```

`Start-GuardianTrial` demande l'élévation, agit 20 s plus tard, puis mesure l'arrivée du vrai verrou. **Verrouiller dans les 15 s**, puis ne rien toucher jusqu'au verrou Windows. Lire `Show-GuardianTrial` 30 s après le PIN.

**Sorties de secours** : Ctrl+Alt+Suppr puis PIN ; la libération automatique, sauf si l'app est suspendue ; dans ce cas, le script arrête l'app et le gardien 25 s après son action.

### 20. Démarrage et arrêt normal

```powershell
Start-WinLock 60
Start-Sleep 5; Get-Process WinLock.*
```

- **À faire** : vérifier les deux process, puis Quitter dans le menu, sans avoir verrouillé. Relancer `Get-Process WinLock.*`.
- **Attendu** : `WinLock.App` et `WinLock.Guardian`, puis plus aucun des deux. Windows ne se verrouille pas. Journal du gardien : `Watching the application`, puis `Nothing left to watch`, sans `Windows lock`.
- **Résultat** :

### 21. App arrêtée de force

```powershell
Start-WinLock 90
Start-GuardianTrial KillApp
```

- **À faire** : verrouiller, attendre le vrai verrou, saisir le PIN.
- **Attendu** : l'écran noir disparaît et le verrou Windows arrive en moins de 5 s, plutôt 1 s. Noter si le bureau est visible entre les deux et combien de temps. Après le PIN, bureau normal, sans second verrou. Plus aucun process WinLock.
- **Résultat** :

### 22. Gardien arrêté de force

```powershell
Start-WinLock 90
Start-GuardianTrial KillGuardian
```

- **À faire** : verrouiller, attendre le vrai verrou, saisir le PIN. Attendre 5 s, puis `Get-Process WinLock.*`.
- **Attendu** : verrou Windows en moins de 5 s, écran noir gardé jusque-là. Après le PIN, bureau normal et nouveau gardien. Journal : `Anomaly (Windows lock requested): The guardian stopped.`.
- **Résultat** :

### 23. App figée

```powershell
Start-WinLock 90
Start-GuardianTrial SuspendApp
```

- **À faire** : verrouiller, attendre le vrai verrou, patienter 5 s, saisir le PIN.
- **Attendu** : verrou Windows en moins de 5 s. Bureau normal après le PIN : le gardien a mis fin à l'app. Rapport : `App arretee : True`, sans ligne `Secours`.
- **Résultat** :

### 24. Libération automatique et gardien figé

```powershell
Start-WinLock 10
```

- **À faire** : verrouiller, ne rien toucher. Ensuite, `Start-WinLock 90; Start-GuardianTrial SuspendGuardian`, verrouiller, attendre le vrai verrou, saisir le PIN.
- **Attendu** : la première fois, bureau normal au bout de 10 s et **aucun verrou Windows**, même 10 s plus tard. La seconde, verrou Windows en moins de 5 s.
- **Résultat** :

### 25. Sonde des hooks

```powershell
Start-WinLock 60
Start-GuardianTrial MeasureIdle
```

- **À faire** : placer le pointeur au milieu d'un Bloc-notes qui a le focus, verrouiller, ne rien toucher jusqu'à la libération automatique.
- **Attendu** : aucune anomalie pendant 60 s, pointeur et Bloc-notes inchangés, `simulated events` à 0. Le rapport donne l'inactivité vue par Windows : si elle retombe toutes les 2 à 3 s, la sonde compte comme une activité et participe à l'anti-veille ; si elle grandit, elle n'a pas d'effet. Le noter pour l'essai de 30 min.
- **Résultat** :

### 26. Veille et fermeture de session

Enregistrer tous les documents : l'essai ferme la session.

```powershell
Start-WinLock 120
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', 'Start-Sleep 60; shutdown.exe /l'
```

- **À faire** : verrouiller, fermer le capot 20 s, le rouvrir, saisir le PIN si Windows le demande, sinon attendre. Verrouiller de nouveau avant la fermeture de session. Se reconnecter et lire les deux journaux.
- **Attendu** : au réveil, ni `The guardian no longer answers` ni `The application no longer answers`. La session se ferme sans rester bloquée. Le journal du gardien peut finir par `The application stopped while armed`, ce qui est voulu.
- **Résultat** :

## Installation

Tâches 9 et 17. **La version installée n'a pas de libération automatique : la seule sortie de secours est Ctrl+Alt+Suppr puis PIN.** Quitter d'abord toute version de développement. Téléphone déjà appairé dans Windows, .NET 10 Desktop Runtime x64 installé.

```powershell
./tools/package.ps1 -Version 0.1.0-rc.1 -OutputDirectory publish/paquet
./tools/package.ps1 -Version 0.1.0-rc.2 -OutputDirectory publish/paquet

# Installe avec un journal, comme un double-clic. Lire ensuite les lignes utiles.
function Install-WinLock([string]$Version) {
    msiexec /i (Resolve-Path "publish\paquet\WinLock-$Version-win-x64.msi") /l*v "$env:TEMP\winlock-msi.log" | Out-Null
}
function Show-MsiLog { Select-String "$env:TEMP\winlock-msi.log" -Pattern 'returned actual error code', 'Error 1722', 'Erreur 1722', 'reboot' | ForEach-Object Line }
```

Pour la recette d'une release, utiliser à la place le `.msi` téléchargé sur GitHub et noter les avertissements de Windows. Les essais 28 à 30 utilisent `Show-WinLockLog` et `Start-GuardianTrial`, définis plus haut.

### 27. Première installation

- **À faire** :
  1. Si la version 0.1.0-rc.1 du ZIP est installée, la laisser et lancer `Install-WinLock 0.1.0-rc.1` : le programme doit demander de la désinstaller. Suivre ses instructions, puis « Réessayer ».
  2. Cliquer sur « Installer » et refuser une première fois la demande d'autorisation.
  3. Recommencer, accepter, laisser « Lancer WinLock » coché et terminer. Ensuite, dans PowerShell **non élevé** :

```powershell
Get-Process WinLock.* | Select-Object Name, PriorityClass
Set-Content 'C:\Program Files\WinLock\essai.txt' x
Export-ScheduledTask WinLock
[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
Test-Path HKLM:\SOFTWARE\WinLock
Show-MsiLog
```

- **Attendu** : le refus ne modifie rien. Une seule invite d'autorisation, aucune au lancement de WinLock. Cadenas affiché, deux process. L'app est en priorité `Normal`, le gardien en `High` ; une colonne vide se lit dans un terminal élevé. L'écriture est refusée. La tâche porte l'identifiant de l'utilisateur, `HighestAvailable`, `Priority` 4 et `AllowHardTerminate` `false`. `False` pour la clef de registre, rien dans le journal. WinLock est dans le menu Démarrer et dans Paramètres, avec son icône et son numéro `0.1.0-rc.1`. **Si WinLock ne démarre pas depuis la dernière fenêtre, noter le message.**
- **Résultat** :

### 28. Fin de la tâche planifiée, sans verrouiller

- **À faire** : session **déverrouillée**, noter les identifiants de `Get-Process WinLock.*`. Planificateur de tâches, bibliothèque, WinLock, « Fin ». Attendre 1 min, puis relancer `Get-Process WinLock.*`.
- **Attendu** : les deux mêmes process, avec ou sans message d'erreur du Planificateur. **S'ils ont disparu, « Fin » ouvrirait un PC verrouillé : le noter et revoir le lancement du gardien.**
- **Résultat** :

### 29. App arrêtée de force, lancée par la tâche

À faire avant tout usage réel : le Planificateur place l'app et le gardien dans un même groupe de process.

- **À faire** : vérifier que WinLock vient de la tâche (sinon, quitter puis rouvrir la session). `Start-GuardianTrial KillApp`, verrouiller dans les 15 s, attendre le vrai verrou, saisir le PIN.
- **Attendu** : comme l'essai 21, verrou Windows en moins de 5 s. **Si le bureau reste ouvert, ne pas utiliser la version installée.**
- **Résultat** :

### 30. Redémarrage

- **À faire** : sur batterie, redémarrer le PC et ouvrir la session. Verrouiller, déverrouiller avec le téléphone, verrouiller de nouveau, sortir par Ctrl+Alt+Suppr et PIN. Brancher puis débrancher le secteur, attendre 1 min.
- **Attendu** : cadenas présent sans invite ni fenêtre, après un délai à noter. Verrou normal. L'app tourne toujours après le changement d'alimentation. Journal : `Automatic release: none`.
- **Résultat** :

### 31. Mise à jour

- **À faire** :
  1. WinLock lancé, `Install-WinLock 0.1.0-rc.2`. « Réessayer » sans quitter WinLock, puis « Annuler ».
  2. WinLock toujours lancé, essayer l'installation silencieuse dans un terminal **élevé** : `$p = Start-Process msiexec '/i <chemin du .msi> /qn' -PassThru -Wait; $p.ExitCode`.
  3. Verrouiller et déverrouiller avec le téléphone, quitter par le menu, puis `Install-WinLock 0.1.0-rc.2` jusqu'au bout.
  4. Relancer les deux `.msi`, rc.2 puis rc.1.
- **Attendu** : tant que WinLock tourne, la question revient, Windows ne demande rien et WinLock n'est **jamais** fermé. L'installation silencieuse rend `1603`, sans fenêtre, WinLock toujours lancé. Ensuite, une seule ligne WinLock dans Paramètres et une seule tâche. `(Get-Item 'C:\Program Files\WinLock\WinLock.App.exe').VersionInfo.ProductVersion` vaut `0.1.0-rc.2`. Le téléphone déverrouille sans nouvelle association. Windows ne demande pas de redémarrer. À la fin, rc.2 répond « WinLock est déjà installé », rc.1 est refusée.
- **Résultat** :

### 32. Autre compte

La seconde partie seulement si un second compte administrateur existe.

- **À faire** : depuis un compte ordinaire, double-cliquer sur le `.msi`. Puis, depuis le compte habituel, dans un terminal ouvert avec l'autre compte administrateur, `msiexec /i <chemin du .msi>`.
- **Attendu** : deux refus avant toute demande d'autorisation. Le premier, car WinLock ne pourrait pas démarrer dans ce compte. Le second demande un double-clic : la tâche serait pour l'autre compte.
- **Résultat** :

### 33. Désinstallation

- **À faire** : WinLock lancé, le désinstaller depuis Paramètres > Applications. Quitter WinLock quand le programme le demande, puis « Réessayer ». Réinstaller et déverrouiller une fois avec le téléphone. Désinstaller de nouveau.
- **Attendu** : après chaque désinstallation, plus de dossier `C:\Program Files\WinLock`, de raccourci ni de tâche (`Get-ScheduledTask WinLock` échoue), et `%LOCALAPPDATA%\WinLock` intact. L'association marche encore après la réinstallation.
- **Résultat** :

## Verrouillage par le téléphone et présence

Deux apps à jour, puis **nouvelle association** (essai 11). Dans la même session PowerShell. Lire `Show-WinLockLog` après chaque essai : la ligne `Phone probe:` dit ce que Windows a répondu, sans adresse. **Noter chaque ligne nouvelle.**

### 34. Verrouiller depuis le téléphone

```powershell
Start-WinLock 60
```

- **À faire** : « Verrouiller » sur le téléphone. Déverrouiller avec l'empreinte, verrouiller avec Ctrl+Alt+Maj+L, puis de nouveau « Verrouiller » si le téléphone le propose. Finir par l'empreinte.
- **Attendu** : écran noir en moins de 5 s, sans empreinte ni message sur le PC. L'empreinte reste exigée pour déverrouiller. Journal : `Lock request genuine. State: Locked.`.
- **Résultat** :

### 35. Bluetooth du téléphone coupé

```powershell
Start-WinLock 60
```

- **À faire** : ne pas verrouiller. Vérifier dans le menu que « Verrouiller si le téléphone s'éloigne » est coché. Attendre 30 s, couper le Bluetooth du téléphone, chronométrer. Le remettre et déverrouiller avec l'empreinte.
- **Attendu** : verrouillage en 30 à 45 s. Journal : `Phone probe: Answered`, `Phone probe: Missed (…)`, puis `Automatic lock: the phone is gone`. Si `Answered` ou `Inconclusive` reste affiché sans Bluetooth, la détection est à revoir : noter la ligne exacte.
- **Résultat** :

### 36. S'éloigner, puis coupure brève

```powershell
Start-WinLock 120
```

- **À faire** : attendre 30 s, couper le Bluetooth du téléphone 10 s, le remettre, travailler 2 min écran du téléphone éteint. Puis partir avec le téléphone à plus de 20 m pendant 1 min, et revenir.
- **Attendu** : la coupure brève et l'attente ne verrouillent pas. Au retour, le PC est verrouillé ; l'empreinte le rouvre.
- **Résultat** :

### 37. Ouvrir avec le PIN, sans le téléphone

```powershell
Start-WinLock 120
```

- **À faire** : couper le Bluetooth du téléphone, verrouiller, sortir par Ctrl+Alt+Suppr et PIN. Attendre 90 s, téléphone toujours coupé. Écouter un casque Bluetooth pendant ce temps, si possible.
- **Attendu** : le PC ne se reverrouille pas. Noter toute coupure du son : le PC continue d'appeler le téléphone toutes les 10 s.
- **Résultat** :

### 38. Bluetooth du PC coupé

```powershell
Start-WinLock 60
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\bluetooth-off-on.ps1 -DelaySeconds 40 -OffSeconds 60
```

- **À faire** : ne pas verrouiller, garder le téléphone à côté, attendre 2 min.
- **Attendu** : aucun verrouillage. Journal : `Phone watch suspended`, puis `the phone answers` après le retour du Bluetooth.
- **Résultat** :

### 39. Réglage dans le menu

```powershell
Start-WinLock 60
```

- **À faire** : décocher le réglage, quitter, relancer : il doit rester décoché. Couper le Bluetooth du téléphone 1 min, le remettre, recocher. Avec une configuration sans association, survoler l'entrée grisée.
- **Attendu** : aucun verrouillage tant que le réglage est décoché. L'entrée grisée explique pourquoi dans une info-bulle.
- **Résultat** :

## App et widget Android

Lancer WinLock comme aux essais précédents avant chaque essai qui verrouille.

### 40. Ancienne association

- **À faire** : mettre les deux apps à jour depuis la version 0.1.0-rc.1 sans réassocier, déverrouiller, puis verrouiller depuis l'app.
- **Attendu** : le déverrouillage marche. Le verrouillage affiche « Associez de nouveau ce PC pour pouvoir le verrouiller. »
- **Résultat** :

### 41. Nouvelle association

- **À faire** : annuler une association, déverrouiller, puis réussir une association.
- **Attendu** : après l'annulation, l'ancienne association marche encore. Ensuite, verrouillage et déverrouillage marchent.
- **Résultat** :

### 42. Verrouiller depuis l'app

- **À faire** : PC ouvert, un appui sur « Verrouiller ».
- **Attendu** : pas d'empreinte, PC verrouillé, le bouton devient « Déverrouiller ».
- **Résultat** :

### 43. PC déjà verrouillé

- **À faire** : verrouiller avec le widget un PC déjà verrouillé.
- **Attendu** : « Déjà verrouillé », sans erreur.
- **Résultat** :

### 44. Hors de portée

- **À faire** : s'éloigner et ouvrir l'app, puis essayer le widget.
- **Attendu** : « Déverrouiller », avec « Verrouiller » dessous. Le widget dit « PC injoignable », puis revient au nom du PC.
- **Résultat** :

### 45. Widget, app fermée

- **À faire** : retirer l'app des récentes, attendre 5 min, puis appuyer sur « Verrouiller ».
- **Attendu** : « Verrouillage… », « Verrouillé », puis le nom du PC.
- **Résultat** :

### 46. Appuis répétés

- **À faire** : cinq appuis rapides sur « Verrouiller » du widget.
- **Attendu** : un seul verrouillage.
- **Résultat** :

### 47. Verrouiller puis éteindre l'écran du téléphone

- **À faire** : appuyer sur « Verrouiller » du widget, puis éteindre aussitôt l'écran.
- **Attendu** : le PC se verrouille.
- **Résultat** :

### 48. Bluetooth coupé, puis autorisation retirée

- **À faire** : verrouiller avec le widget, Bluetooth du téléphone coupé ; puis Bluetooth remis et autorisation « Appareils à proximité » retirée.
- **Attendu** : « Bluetooth désactivé », puis « Autorisez le Bluetooth ». Un appui sur le texte ouvre l'app.
- **Résultat** :

### 49. Déverrouiller depuis le widget

- **À faire** : PC verrouillé, « Déverrouiller » du widget. Recommencer en annulant l'empreinte.
- **Attendu** : l'empreinte s'affiche sur l'accueil, puis un court résultat ; rien dans les récentes. L'annulation ferme tout.
- **Résultat** :

### 50. Redémarrage du téléphone et mise à jour de l'app

- **À faire** : redémarrer le téléphone, essayer le widget ; puis mettre l'app à jour et recommencer.
- **Attendu** : le widget garde le nom du PC et ses boutons marchent.
- **Résultat** :

### 51. Affichage du widget

- **À faire** : aperçu dans le sélecteur, redimensionnement, paysage, police à 200 %.
- **Attendu** : boutons entiers et lisibles.
- **Résultat** :

### 52. Widget sans association

- **À faire** : ajouter le widget sur un téléphone sans PC associé.
- **Attendu** : « Appuyez pour associer un PC » ouvre l'app.
- **Résultat** :

## APK réduit par R8

Avec l'APK signé d'une préversion, jamais une version debug : seule la version publiée est réduite. En cas de plantage, copier la trace de `adb logcat` et la lire avec [RELEASE.md](RELEASE.md).

### 53. Mise à jour depuis la version 0.1.0

- **À faire** : ouvrir la version 0.1.0 déjà associée, la quitter par le bouton d'accueil, installer la nouvelle par-dessus, puis rouvrir l'app depuis les récentes.
- **Attendu** : pas de plantage, association conservée, état du PC affiché.
- **Résultat** :

### 54. Association

- **À faire** : associer de nouveau le PC, en tournant le téléphone pendant l'invite d'empreinte.
- **Attendu** : l'invite reste ou revient, le code est le même des deux côtés, l'association réussit.
- **Résultat** :

### 55. Déverrouiller et verrouiller depuis l'app

- **À faire** : déverrouiller avec l'empreinte, verrouiller, puis recommencer en annulant l'empreinte.
- **Attendu** : mêmes résultats qu'avec la version 0.1.0 ; l'annulation affiche « Empreinte annulée. »
- **Résultat** :

### 56. Widget

- **À faire** : ajouter un widget depuis le sélecteur. App retirée des récentes, verrouiller puis déverrouiller avec lui.
- **Attendu** : aperçu, icônes et textes présents. Les deux boutons marchent.
- **Résultat** :

### 57. Après un redémarrage du téléphone

- **À faire** : redémarrer le téléphone. Sans ouvrir l'app, verrouiller puis déverrouiller avec le widget.
- **Attendu** : le widget garde le nom du PC et ses boutons marchent.
- **Résultat** :

## Reporté

- **30 min sans veille, secteur puis batterie** (critère 6) : tâche 8. L'essai dépasse les 120 s permises en développement, et la sonde des hooks peut modifier le résultat (essai 25).
- **Écran tactile, stylet, moniteurs de DPI différents** : pas de matériel sur ce PC.

## Écran de verrouillage personnalisé

Tâche 15. Numéros à la suite des précédents. Préparer deux photos, dont une de téléphone prise en hauteur. Pour revenir en arrière : « Rétablir l'écran noir », puis « Enregistrer ».

### 58. Première ouverture et modèles

- **À faire** : `Start-WinLock 120`. Menu du cadenas, « Écran de verrouillage… ». Essayer Noir, Message et Discret, puis Photo : annuler la question, recommencer et choisir la photo prise en hauteur.
- **Attendu** : modèle Noir au départ. L'aperçu suit chaque choix. Annuler ne change rien. La photo est droite et remplit l'aperçu ; elle reste choisie en passant à un autre modèle puis à Photo.
- **Résultat** :

### 59. Le vrai écran, sur deux moniteurs

- **À faire** : enregistrer le modèle Photo, verrouiller. Recommencer avec Message, puis Noir.
- **Attendu** : l'écran principal est identique à l'aperçu, l'autre a le même fond sans texte, puis reste noir avec le modèle Noir. Aucun bureau visible, même un instant, à l'arrivée. La ligne de secours et le compte à rebours sont affichés.
- **Résultat** :

### 60. Pas de clignotement

- **À faire** : verrouiller avec une photo et regarder deux changements de minute.
- **Attendu** : l'heure change et le texte se décale un peu, sans éclair ni fond noir.
- **Résultat** :

### 61. Verrouillage pendant une question

- **À faire** : ouvrir « Choisir une image… », cliquer sur la fenêtre de réglage derrière la question, puis verrouiller par Ctrl+Alt+Maj+L. Sortir par le PIN. Recommencer avec « Autre… » d'une couleur.
- **Attendu** : la fenêtre de réglage ne répond pas pendant la question, qui reste facile à retrouver. Au verrouillage, tout est couvert aussitôt. Au retour, la boîte de dialogue est fermée et la fenêtre de réglage est toujours là, avec ses choix, et répond.
- **Résultat** :

### 62. Verrouillage juste après l'enregistrement

- **À faire** : choisir une grande photo, « Enregistrer », verrouiller aussitôt.
- **Attendu** : écran couvert sans délai, au besoin en noir, puis la photo apparaît en moins d'une seconde environ.
- **Résultat** :

### 63. Moniteur débranché puis rebranché, écran verrouillé

- **À faire** : verrouiller avec une photo sur les deux moniteurs, débrancher le second, le rebrancher. Changer aussi son échelle avant un autre verrouillage.
- **Attendu** : jamais de bureau visible. Le moniteur rebranché est noir un instant au plus, puis montre la photo.
- **Résultat** :

### 64. Agents à travers l'image

- **À faire** : avec une photo, refaire l'essai 8 (clic, saisie et capture par un programme extérieur).
- **Attendu** : mêmes résultats qu'avec l'écran noir ; la capture montre le bureau, pas la photo.
- **Résultat** :

### 65. Fichier abîmé

- **À faire** : quitter WinLock, écrire n'importe quoi dans `%LOCALAPPDATA%\WinLock\lock-screen.json`, relancer, verrouiller.
- **Attendu** : écran noir par défaut, association conservée, une ligne `Lock screen settings unusable` dans le journal.
- **Résultat** :

### 66. Clavier, lecteur d'écran et échelle

- **À faire** : parcourir la fenêtre avec Tab, les flèches, Espace et Échap ; puis avec le Narrateur ; puis à 150 % et 200 %, et en la déplaçant entre deux moniteurs d'échelles différentes.
- **Attendu** : focus toujours visible, chaque choix annoncé avec son groupe, avertissement de lisibilité lu. Aucun texte coupé ; « Enregistrer » toujours accessible.
- **Résultat** :

### 67. Lisibilité de loin

- **À faire** : verrouiller avec chaque modèle et lire l'écran à 2 m, puis avec une photo très claire sans assombrissement.
- **Attendu** : la ligne de secours se lit dans tous les cas. Noter si le gris de Discret est trop pâle.
- **Résultat** :
