# Validation technique de l'écran noir

Tâche 2 de `docs/PLAN.md`, terminée. Le prototype `spike/WinLock.Spike` a été supprimé en tâche 4 : les commandes ci-dessous restent comme trace. Les essais sans résultat sont repris pour l'app réelle dans `docs/RECETTE.md`.

## 1. Relevé de la machine

`WinLock.Spike --probe`, le 29/12/2026 :

| Point | Valeur | Conséquence |
|---|---|---|
| Windows | 11 26H2, 26300.10251 | |
| Moniteurs | 2560×1600 (principal) et 3840×2160, 150 % chacun | deux fenêtres noires ; DPI mixte non testable ici |
| Écran tactile, stylet | aucun | volet « tactile » de (e) sans objet sur ce PC |
| Pavé de précision | 1 | gestes à tester en (e) |
| Process | non élevé | (d) est décisif |
| UAC | invite sur le bureau sécurisé, protection de l'administrateur inactive | une invite UAC doit produire une bascule |
| Verrouillage par inactivité (stratégie, MDM, écran de veille imposé) | non défini | aucun verrou d'entreprise trouvé |
| `DisableLockWorkstation` | non défini | `LockWorkStation` autorisé |
| Alimentation | secteur, 100 % ; veille moderne S0 seule (`powercfg /a`) | |
| Veille et écran | secteur : jamais ; batterie : 3 min (`powercfg /q`) | voir « Énergie » ci-dessous |

## 2. Ce que l'on sait avant d'essayer

**Doc** : documentation officielle ou code source. **Tiers** : constat d'un tiers. **À tester** : aucune source trouvée.

| Sujet | Statut | Constat |
|---|---|---|
| Hook trop lent | Doc | Retiré en silence, délai plafonné à 1 s ([LowLevelKeyboardProc](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc)). D'où le thread dédié et la sonde. |
| Fenêtre élevée au premier plan | Doc, indirecte | PowerToys non élevé n'intercepte plus certaines touches quand une app élevée a le focus ([PowerToys administrateur](https://learn.microsoft.com/en-us/windows/powertoys/administrator)). La page des hooks n'en parle pas. Clavier et souris : à tester en (d). |
| Entrées simulées vers une fenêtre élevée | Doc | `SendInput` ne vise qu'un niveau d'intégrité égal ou inférieur, et l'échec n'est pas signalé ([SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)). |
| Win+L et Ctrl+Alt+Suppr | Doc | Réservés par Windows, non remplaçables ([Keyboard Manager](https://learn.microsoft.com/en-us/windows/powertoys/keyboard-manager)). Win+L physique donnerait donc le vrai verrou : acceptable. |
| Gestes du pavé | À tester | Les contacts arrivent par la collection HID 0x0D/0x05 ([pavé de précision](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/touchpad-windows-precision-touchpad-collection)). Rien n'indique que les hooks puissent les supprimer. |
| `LockWorkStation` pendant le bureau sécurisé | À tester | Appel asynchrone, réservé au bureau interactif ; un succès ne prouve pas le verrou ([LockWorkStation](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-lockworkstation)). Le cas exact n'est pas décrit. |
| Clics à travers l'écran noir | Doc | `LAYERED` + `TRANSPARENT` : les événements souris vont à la fenêtre du dessous ([Window Features](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features)). |
| `WDA_EXCLUDEFROMCAPTURE` | Doc | La fenêtre « n'apparaît pas du tout » hors du moniteur, sans détail par API ([SetWindowDisplayAffinity](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity)). |
| Même sujet, par API | Tiers | Absente de BitBlt, DXGI et Windows.Graphics.Capture en 23H2 ; `PrintWindow` ignore l'option ([Habr](https://habr.com/post/1025310/)). |
| Notifications, menu Démarrer | Tiers | Placés dans des bandes supérieures à celle des fenêtres ordinaires, même « topmost » ([ADeltaX](https://blog.adeltax.com/window-z-order-in-windows-10/)). Ils devraient donc apparaître sur l'écran noir. |
| Passer au-dessus de tout | Doc | Possible avec UIAccess : exécutable signé, installé sous Program Files, usage réservé à l'accessibilité ([UIAccess](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-securityoverview)). |
| Rendu de Chrome sous l'écran noir | Doc (code) | Chrome cesse de dessiner s'il se croit couvert, mais ignore les fenêtres `WS_EX_TRANSPARENT` ([hwnd_util.cc](https://github.com/chromium/chromium/blob/main/ui/gfx/win/hwnd_util.cc)). |
| Énergie sur batterie | Doc | En veille moderne sur batterie, les demandes « système » cessent 5 min après le délai de veille ([PowerSetRequest](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-powersetrequest)), soit vers 8 min ici. **Menace le critère 6.** Le maintien de l'écran allumé suffit-il ? À tester plus tard, sur 30 min. |

Vérifié sans rien afficher : `SetWindowDisplayAffinity` accepte une fenêtre `LAYERED` sur ce Windows (valeur relue), et les captures BitBlt et DXGI du prototype fonctionnent.

## 3. Avant chaque séance

- Fermer ou mettre en pause les autres agents qui pilotent le bureau. Les agents en terminal peuvent continuer.
- Enregistrer les documents ouverts. Brancher le secteur.
- Dans PowerShell 7, à la racine du dépôt :

```powershell
dotnet build spike/WinLock.Spike
$spike = "$PWD\spike\WinLock.Spike\bin\Debug\net10.0-windows10.0.22621.0\WinLock.Spike.exe"
function Show-SpikeLog { Get-ChildItem "$env:TEMP\WinLock.Spike\*.log" | Sort-Object LastWriteTime | Select-Object -Last 1 | Get-Content }
```

**Sorties de secours**, de la plus douce à la plus radicale :
1. attendre le compte à rebours affiché ;
2. Ctrl+Alt+Suppr → Verrouiller → PIN ;
3. depuis un agent en terminal : `Stop-Process -Name WinLock.Spike -Force` (terminal élevé si le prototype l'est).

Codes de sortie : 0 session déverrouillée, 2 arguments refusés, 3 libération automatique, 4 erreur. Après chaque essai, lire `Show-SpikeLog` : la dernière ligne `BILAN` donne les compteurs. Le journal ne contient ni touche ni texte.

## 4. Essais

Dans l'ordre. **Si (a) échoue, arrêter tout.** Les actions sont comptées pour être comparées au journal.

### (a) Sortie Ctrl+Alt+Suppr → PIN

```powershell
& $spike --dev-release-after 20; Show-SpikeLog
```

- **À faire** : dès l'écran noir, Ctrl+Alt+Suppr, « Verrouiller », puis PIN.
- **Attendu** : écran noir sur les deux moniteurs, texte sur le principal seulement. L'écran sécurisé s'affiche et répond au clavier et à la souris. Après le PIN, bureau normal et code 0. Journal : bureau d'entrée `Default -> …`, `WTS_SESSION_LOCK`, `WTS_SESSION_UNLOCK`, « sortie propre ». Si les 20 s expirent pendant la manœuvre : code 3, essai valable tant que l'écran sécurisé et le PIN ont répondu.
- **Contrôle de la sonde** : aucune ligne `SONDE` avant Ctrl+Alt+Suppr. S'il y en a une par seconde, la sonde est à revoir avant la tâche 5 ; les autres essais restent valables.
- **Résultat** : **réussi**, 29/12/2026. Écran sécurisé et PIN utilisables, `WTS_SESSION_LOCK` puis `WTS_SESSION_UNLOCK`, sortie propre. Sonde : le hook souris ne voit jamais le déplacement nul (15 fois sur 15) alors qu'il bloque bien les vrais déplacements. **Fausse alarme : autre événement souris à trouver pour la tâche 5.** Le hook clavier voit la sonde. Observé en plus : Gestionnaire des tâches (élevé) ouvert depuis Ctrl+Alt+Suppr ; la sonde clavier n'a alors plus été vue (une mesure). Indice que l'élévation est nécessaire, et `--lock-on-switch` indispensable.

### (b) `LockWorkStation` pendant la bascule

**b1, Ctrl+Alt+Suppr**

```powershell
& $spike --dev-release-after 40 --lock-on-switch; Show-SpikeLog
```

- **À faire** : Ctrl+Alt+Suppr, puis attendre 5 s sans rien toucher. Si rien ne se passe, Échap. PIN ensuite.
- **Attendu** : l'écran de verrouillage arrive seul. Journal : « Verrou Windows confirmé N ms après la bascule, X appel(s) ». Noter N, X, et si le verrou n'est venu qu'après Échap.
- **Résultat** : **réussi**, 29/12/2026. Verrou confirmé 727 ms après la bascule, en 2 appels : le premier, fait pendant le bureau sécurisé, est accepté sans effet visible ; le second, au retour sur `Default`, verrouille. La répétition est nécessaire.

**b2, invite UAC**

```powershell
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile','-Command','Start-Sleep 10; Start-Process cmd.exe -Verb RunAs'
& $spike --dev-release-after 40 --lock-on-switch; Show-SpikeLog
```

- **À faire** : rien pendant 20 s. Refuser l'invite si elle s'affiche. PIN si l'écran de verrouillage arrive.
- **Attendu** : bascule puis vrai verrou, comme en b1. Autre issue possible, à noter : l'invite reste en attente dans la barre des tâches, sans bascule. L'agent serait alors bloqué, mais l'écran resterait protégé.
- **Résultat** :

**b3, Win+L physique**

```powershell
& $spike --dev-release-after 30; Show-SpikeLog
```

- **À faire** : Win+L.
- **Attendu** : vrai verrou Windows. Noter si le hook l'a bloqué à la place.
- **Résultat** :

### (c) Clic, saisie et capture simulés

```powershell
& $spike --dev-release-after 40 --self-test; Show-SpikeLog
```

- **À faire** : ne rien toucher pendant 15 s. Ensuite, compter : 10 frappes de lettres, 5 clics, un tour de molette, quelques déplacements de souris, une pression sur la touche Windows.
- **Attendu** : six lignes `ESSAI OK` (WindowFromPoint, clic, saisie, trois captures). `BILAN` : au moins 11 relâchements clavier bloqués (10 lettres et la touche Windows), 5 clics bloqués, molette bloquée. Le curseur ne bouge pas. Après la libération, aucune lettre dans le terminal et aucune touche coincée : appuyer sur Maj, Ctrl, Alt et Windows pour le vérifier.
- **Limite** : l'essai simule depuis le process qui possède l'écran noir. Seul (g) prouve le cas d'un outil externe.
- **Résultat** : **réussi**, 29/12/2026. Six `ESSAI OK` : clic, saisie 9/9, captures BitBlt et DXGI sans zone noire. 17 appuis clavier, 1 clic et 83 déplacements physiques bloqués ; aucun effet constaté par l'utilisateur. Molette non mesurée (aucun événement reçu) : à refaire en (d) ou (e).

### (d) Fenêtre élevée au premier plan

Ouvrir un Bloc-notes élevé, vide : `Start-Process notepad.exe -Verb RunAs`.

**d1, prototype non élevé**

```powershell
Start-Sleep 8; & $spike --dev-release-after 30; Show-SpikeLog
```

- **À faire** : pendant les 8 s, cliquer dans le Bloc-notes élevé. Sous l'écran noir : 10 frappes de lettres, 5 clics.
- **Attendu** : probablement une fuite. Les lettres sont dans le Bloc-notes et les compteurs restent à 0. Vérifier dans le journal que le premier plan est bien noté « élevé : oui » ou « refusé ». Noter à part le clavier, la souris et les lignes `SONDE`.
- **Résultat** :

**d2, prototype élevé** : ouvrir un terminal administrateur à la racine du dépôt, y redéfinir `$spike` et `Show-SpikeLog`, puis relancer la commande de d1 avec les mêmes gestes.

- **Attendu** : Bloc-notes vide, 10 relâchements et 5 clics bloqués, aucune ligne `SONDE`.
- **Résultat** : **réussi pour le clavier**, 29/12/2026 : Bloc-notes élevé au premier plan, 49 appuis physiques sur 49 bloqués, sonde clavier toujours vue. Aucun clic ni tour de molette reçu pendant l'essai : à mesurer à la recette de la tâche 4.

### (e) Pavé tactile

Ouvrir une longue page dans Chrome et placer le pointeur dessus. Noter la position de défilement.

```powershell
Start-Sleep 8; & $spike --dev-release-after 60; Show-SpikeLog
```

- **À faire** : pendant les 8 s, cliquer dans la page. Sous l'écran noir, avec 3 s de pause entre chaque geste : un doigt, tapotement, clic appuyé, défilement à deux doigts, zoom par pincement, trois doigts vers le haut puis vers le côté, quatre doigts vers le côté.
- **Attendu** : un doigt, tapotement et clic bloqués. Défilement, zoom et gestes à trois ou quatre doigts : inconnus. Après la libération, comparer la page, son zoom, le bureau virtuel et l'app au premier plan. Le journal date le nombre de contacts et les changements de premier plan.
- **À surveiller** : « clics et molette » simulés doit rester à 0. Sinon, Windows marque le pavé comme injecté et la règle de blocage de la spec ne suffit plus.
- **Écran tactile** : sans objet, aucun numériseur sur ce PC.
- **Résultat** :

| Geste | Bloqué ? | Contacts vus par Raw Input |
|---|---|---|
| Un doigt, tapotement, clic | | |
| Défilement à deux doigts | | |
| Pincement | | |
| Trois doigts | | |
| Quatre doigts | | |

### (f) Fenêtres au-dessus de l'écran noir

Désactiver « Ne pas déranger ».

```powershell
Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File',"`"$PWD\spike\WinLock.Spike\toast.ps1`"",'-DelaySeconds','10'
& $spike --dev-release-after 40; Show-SpikeLog
```

- **À faire** : regarder. Quand la notification apparaît, tenter de cliquer dessus. Appuyer sur les touches de volume et de luminosité.
- **Attendu** : la notification est probablement visible au-dessus du noir, mais ne réagit pas aux clics. Le journal nomme la fenêtre et sa bande, et dit si elle « RESTE au-dessus ». C'est une fuite d'affichage, pas de contrôle.
- **Résultat** :

### (g) Outils réels : computer use et Chrome visible

L'essai qui décide. À faire avec le prototype non élevé, **puis élevé si (d) impose l'élévation** : l'écran noir et les hooks appartiendraient alors à un process plus privilégié que l'outil.

Ouvrir un Bloc-notes ordinaire et une fenêtre Chrome. Donner la consigne à Claude Desktop avant de verrouiller, puis lancer aussitôt :

> Attends 20 secondes. Fais une capture d'écran et décris-la. Clique dans le Bloc-notes et tape « essai winlock ». Dans Chrome, ouvre example.com, clique sur le lien de la page, puis fais une nouvelle capture. Ouvre le menu Démarrer, puis ferme-le.

```powershell
& $spike --dev-release-after 120; Show-SpikeLog
```

- **À faire** : pendant que Claude travaille, 10 frappes et 5 clics physiques. Regarder si le menu Démarrer apparaît sur le noir.
- **Attendu** :

| Étape | Attendu | Computer use | Chrome visible |
|---|---|---|---|
| Capture | bureau normal, sans zone noire | | |
| Clic | atteint la bonne fenêtre, aucun refus de l'outil | | |
| Saisie | texte complet | | |
| Entrées physiques | ni perturbation ni lettre parasite | | |
| Menu Démarrer | utilisable ; visible sur le noir ? | | |

- **Si 120 s ne suffisent pas** : couper la consigne en deux essais.
- **En cas d'échec** : relever le message exact. Première piste : l'outil demande à Windows quelle fenêtre est sous le pointeur ou au premier plan, et pourrait prendre l'écran noir pour une app non autorisée. Refaire la même consigne sans le prototype, pour écarter un problème propre à l'outil. Chrome piloté par une extension ou par DevTools n'utilise pas forcément les entrées Windows : noter l'outil employé.
- **Résultat** : **partiel**, 29/12/2026, prototype non élevé. Un process externe (PowerShell, `SendInput`) a, sous l'écran noir : capturé le bureau et une fenêtre Chrome sans zone noire ; cliqué et tapé dans le Bloc-notes (fichier enregistré relu : « essai winlock ») ; cliqué un bouton dans un Chrome visible. Même essai : 35 appuis clavier physiques bloqués. Computer use retiré du périmètre par l'utilisateur (agents : Claude Code et Chrome). Même essai avec l'app élevée : à la recette de la tâche 4.

## 5. Non couvert par ces essais

- Veille sur 30 min, secteur et batterie (critère 6). La sonde injecte un événement par seconde, ce qui peut suffire à repousser la veille : mesurer avec et sans elle.
- Branchement ou débranchement d'un moniteur pendant le verrou, et moniteurs de DPI différents.
- Écran tactile et stylet.
- Capture par Windows.Graphics.Capture, sauf si l'outil réel l'emploie.

## 6. Décision

**GO**, 29/12/2026. L'écran noir bloque les entrées physiques et laisse agir les programmes externes.

Acquis pour la suite :
- app élevée ; d1 (non élevé) n'a pas été mené, le choix de l'élévation repose sur la documentation, l'indice relevé en (a) et le succès de d2 ;
- vrai verrou redemandé jusqu'à confirmation ;
- sonde souris à refaire avec un déplacement non nul.

Reporté à la recette de la tâche 4 (`docs/RECETTE.md`) : b2, b3, molette et clics avec fenêtre élevée, gestes du pavé (e), notifications (f), agent externe avec l'app élevée, 30 min sans veille.
