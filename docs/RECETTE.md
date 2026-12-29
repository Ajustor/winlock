# Recette du verrou

Essais physiques des tâches 4 (essais 1 à 10), 6 (essais 11 à 19), 5 (essais 20 à 26), 12 et 13 (essais 27 à 32), avec l'utilisateur. Critères visés : 1 à 5 de `docs/SPEC.md`. Suite des essais reportés dans `docs/SPIKE.md`.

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

## Verrouillage par le téléphone et présence

Deux apps à jour, puis **nouvelle association** (essai 11). Dans la même session PowerShell. Lire `Show-WinLockLog` après chaque essai : la ligne `Phone probe:` dit ce que Windows a répondu, sans adresse. **Noter chaque ligne nouvelle.**

### 27. Verrouiller depuis le téléphone

```powershell
Start-WinLock 60
```

- **À faire** : « Verrouiller » sur le téléphone. Déverrouiller avec l'empreinte, verrouiller avec Ctrl+Alt+Maj+L, puis de nouveau « Verrouiller » si le téléphone le propose. Finir par l'empreinte.
- **Attendu** : écran noir en moins de 5 s, sans empreinte ni message sur le PC. L'empreinte reste exigée pour déverrouiller. Journal : `Lock request genuine. State: Locked.`.
- **Résultat** :

### 28. Bluetooth du téléphone coupé

```powershell
Start-WinLock 60
```

- **À faire** : ne pas verrouiller. Vérifier dans le menu que « Verrouiller si le téléphone s'éloigne » est coché. Attendre 30 s, couper le Bluetooth du téléphone, chronométrer. Le remettre et déverrouiller avec l'empreinte.
- **Attendu** : verrouillage en 30 à 45 s. Journal : `Phone probe: Answered`, `Phone probe: Missed (…)`, puis `Automatic lock: the phone is gone`. Si `Answered` ou `Inconclusive` reste affiché sans Bluetooth, la détection est à revoir : noter la ligne exacte.
- **Résultat** :

### 29. S'éloigner, puis coupure brève

```powershell
Start-WinLock 120
```

- **À faire** : attendre 30 s, couper le Bluetooth du téléphone 10 s, le remettre, travailler 2 min écran du téléphone éteint. Puis partir avec le téléphone à plus de 20 m pendant 1 min, et revenir.
- **Attendu** : la coupure brève et l'attente ne verrouillent pas. Au retour, le PC est verrouillé ; l'empreinte le rouvre.
- **Résultat** :

### 30. Ouvrir avec le PIN, sans le téléphone

```powershell
Start-WinLock 120
```

- **À faire** : couper le Bluetooth du téléphone, verrouiller, sortir par Ctrl+Alt+Suppr et PIN. Attendre 90 s, téléphone toujours coupé. Écouter un casque Bluetooth pendant ce temps, si possible.
- **Attendu** : le PC ne se reverrouille pas. Noter toute coupure du son : le PC continue d'appeler le téléphone toutes les 10 s.
- **Résultat** :

### 31. Bluetooth du PC coupé

```powershell
Start-WinLock 60
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\bluetooth-off-on.ps1 -DelaySeconds 40 -OffSeconds 60
```

- **À faire** : ne pas verrouiller, garder le téléphone à côté, attendre 2 min.
- **Attendu** : aucun verrouillage. Journal : `Phone watch suspended`, puis `the phone answers` après le retour du Bluetooth.
- **Résultat** :

### 32. Réglage dans le menu

```powershell
Start-WinLock 60
```

- **À faire** : décocher le réglage, quitter, relancer : il doit rester décoché. Couper le Bluetooth du téléphone 1 min, le remettre, recocher. Avec une configuration sans association, survoler l'entrée grisée.
- **Attendu** : aucun verrouillage tant que le réglage est décoché. L'entrée grisée explique pourquoi dans une info-bulle.
- **Résultat** :

## Reporté

- **30 min sans veille, secteur puis batterie** (critère 6) : tâche 8. L'essai dépasse les 120 s permises en développement, et la sonde des hooks peut modifier le résultat (essai 25).
- **Écran tactile, stylet, moniteurs de DPI différents** : pas de matériel sur ce PC.
