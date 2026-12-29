# WinLock : spécification

## But

Rendre le PC inutilisable par une personne présente devant lui, sans arrêter les process ni empêcher les agents de piloter le bureau. Le déverrouillage se fait par empreinte sur un téléphone Android, en Bluetooth.

## Objectifs

- Écran noir sur tous les moniteurs. Clavier, souris, pavé tactile et écran tactile physiques inopérants.
- Claude computer use et Chrome visible continuent de fonctionner (clics, saisie, captures).
- Pas de veille automatique ni d'extinction d'écran pendant le verrouillage.
- Déverrouillage sans réseau, par un geste volontaire.
- Au moindre doute, passage au vrai verrou Windows (« fail closed »).

## Hors périmètre

- Résister à un attaquant compétent disposant de temps ou de matériel (périphérique USB malveillant, démontage, redémarrage).
- Remplacer l'écran de connexion Windows (credential provider).
- Déverrouillage automatique par proximité, iOS, plusieurs PC, publication sur le Play Store.
- Modifier la fermeture du capot ou le bouton d'alimentation : les réglages Windows s'appliquent, une mise en veille par ce biais suspend les agents.

## Stack

- PC : C#, .NET 10, `net10.0-windows10.0.22621.0`, WinForms, P/Invoke, tests xUnit. Windows 11.
- Téléphone : Kotlin, Android 12 minimum (minSdk 31), Jetpack Compose, `androidx.biometric`, Gradle wrapper versionné.
- Liaison : Bluetooth classique RFCOMM. Le PC est serveur, le téléphone se connecte.

## Architecture

Clean architecture. Les dépendances pointent uniquement vers l'intérieur : `Domain` ← `Application` ← `Infrastructure` et exécutables.

| Projet | Couche | Responsabilité | Dépend de |
|---|---|---|---|
| `src/WinLock.Domain` | Domaine | États et transitions du verrou, nonce, téléphone associé, règles d'échec. Aucune dépendance externe. | – |
| `src/WinLock.Application` | Application | Cas d'usage (verrouiller, déverrouiller, associer, réagir à une anomalie), protocole, et interfaces des ports. | Domain |
| `src/WinLock.Infrastructure` | Infrastructure | Implémente les ports : hooks, session, énergie, Bluetooth, cryptographie, fichier de configuration, canal du gardien. | Application |
| `src/WinLock.App` | Présentation | Tray, fenêtres noires, dialogue d'association, composition des dépendances. | Application, Infrastructure |
| `src/WinLock.Guardian` | Exécutable | Process de surveillance : verrouille Windows si l'app meurt ou ne répond plus. | Application, Infrastructure |

- `Domain` et `Application` ciblent `net10.0` : tout appel Win32 ou WinRT y est impossible à compiler.
- Ports déclarés dans `Application` : `ILockScreen`, `IInputBlocker`, `IWindowsSession`, `IPowerManager`, `IPhoneTransport`, `ISignatureVerifier`, `IPairingStore`, `IGuardianLink`. L'horloge est `TimeProvider`. Un port n'est créé que lorsqu'un cas d'usage s'en sert.
- `ILockScreen` est implémenté dans `App` ; les autres dans `Infrastructure`.
- Tests : `tests/WinLock.Domain.Tests`, `tests/WinLock.Application.Tests` (ports simulés), `tests/WinLock.Architecture.Tests` (sens des dépendances).
- `spike/` : prototype jetable de la validation, hors architecture, supprimé ensuite.
- `android/` suit le même découpage par packages : `domain`, `data` (Keystore, RFCOMM), `ui`. Un seul module Gradle.

### États

- `Unlocked` → `Locked` (écran noir) → `Unlocked` par signature valide.
- `Locked` → `WindowsLocked` (vrai verrou) sur anomalie → `Unlocked` quand Windows signale l'ouverture de session (PIN ou biométrie).

L'écran noir reste affiché dans `WindowsLocked` et n'est retiré que sur `WTS_SESSION_UNLOCK`. Si le vrai verrou est demandé mais non confirmé (`WTS_SESSION_LOCK`) sous 2 s, la demande est répétée ; l'écran noir et le blocage restent actifs.

### Écran noir

- Une fenêtre par moniteur : `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`. Les clics simulés la traversent et elle ne prend pas le focus.
- `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` : invisible dans les captures.
- DPI par moniteur (v2). Recréation des fenêtres quand les moniteurs changent.
- Remise au premier plan périodique.

### Blocage des entrées

- Hooks bas niveau `WH_KEYBOARD_LL` et `WH_MOUSE_LL` : les entrées sans drapeau `INJECTED` sont supprimées, les entrées simulées passent. Conséquence assumée : tout logiciel déjà lancé qui simule des entrées passe aussi.
- Les hooks tournent sur un thread dédié, sans travail bloquant.
- Le tactile et les gestes du pavé de précision peuvent échapper aux hooks. Ils sont détectés par Raw Input ; la parade (suppression ou vrai verrou) est fixée par la validation technique.
- Une fenêtre élevée au premier plan peut échapper aux hooks d'un process non élevé. Si c'est confirmé, l'app tourne élevée, lancée par une tâche planifiée.

### Passage au vrai verrou (`LockWorkStation`)

Déclencheurs :
- bascule vers le bureau sécurisé : Ctrl+Alt+Suppr **ou invite UAC**, traités pareil. Un agent qui déclenche une invite UAC coupe donc le pilotage du bureau ;
- app ou gardien arrêté ;
- hooks muets : l'app injecte régulièrement un événement neutre marqué et vérifie que son hook le voit ;
- échec d'affichage de l'écran noir ou d'installation des hooks au verrouillage.

### Gardien

L'app et le gardien se surveillent par canal nommé, avec un battement par seconde. Après 3 s de silence en état `Locked`, celui qui survit appelle `LockWorkStation`. Hors verrouillage, le gardien ne fait rien.

### Énergie

`SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED)` pendant `Locked`, relâché ensuite. Comportement sur batterie à vérifier (machine Modern Standby S0). Une politique d'entreprise d'inactivité peut imposer le vrai verrou : à constater pendant la validation.

## Sécurité du déverrouillage

- Le téléphone crée une clef ECDSA P-256 dans l'Android Keystore : authentification biométrique forte exigée à chaque usage, clef invalidée si une nouvelle empreinte est enregistrée.
- Le PC ne stocke que la clef publique, dans `%LOCALAPPDATA%\WinLock\config.json`.
- À chaque connexion, le PC envoie un nonce aléatoire de 32 octets, valable 30 s et une seule fois.
- Le téléphone signe `"WinLock-unlock-v1" || pcId (16 octets) || nonce`.
- Après 5 échecs de signature, le PC refuse les tentatives Bluetooth pendant 60 s. Un échec ne déverrouille jamais rien.
- Les appareils doivent être appairés dans Windows : liaison RFCOMM chiffrée et authentifiée.

### Protocole

Messages JSON UTF-8 préfixés par leur longueur (entier 4 octets big-endian, 4 Kio maximum) ; octets en base64.

| Sens | Message | Champs |
|---|---|---|
| PC → tél. | `hello` | `version`, `pcId`, `pcName`, `state`, `nonce` |
| Tél. → PC | `unlock` | `keyId`, `signature` |
| Tél. → PC | `pair` | `publicKey` (SPKI), `phoneName`, `signature` de `"WinLock-pair-v1"`, `pcId` et `nonce` concaténés |
| PC → tél. | `result` | `ok`, `reason` |

`keyId` = SHA-256 de la clef publique. Signatures au format DER, SHA-256.

### Association

Possible uniquement en `Unlocked`, après l'action « Associer un téléphone » du tray, pendant 2 minutes. Les deux écrans affichent un code à 6 chiffres dérivé de SHA-256(`publicKey || pcId || nonce`) et l'utilisateur confirme sur le PC. Une nouvelle association remplace la précédente ; c'est aussi la procédure après l'ajout d'une empreinte.

## Interface

**Tray** : Verrouiller · Associer un téléphone · Quitter (indisponible en `Locked`). Raccourci global Ctrl+Alt+Maj+L.
Sans téléphone associé, le verrouillage reste possible après un avertissement : la sortie se fait par le PIN Windows.

**Écran noir** : fond `#000000`. Au centre du moniteur principal, en gris `#5A5A5A`, Segoe UI : l'heure (48 pt), puis « Verrouillé. Déverrouillez avec votre téléphone. » (14 pt), puis « Secours : Ctrl+Alt+Suppr, puis votre PIN Windows. » (11 pt). Le bloc se décale de quelques pixels chaque minute contre le marquage. Autres moniteurs entièrement noirs.

**Téléphone** : un seul écran, thème sombre. Nom du PC, état (« Verrouillé », « Déverrouillé », « Hors de portée »), un grand bouton « Déverrouiller » qui ouvre l'invite d'empreinte. Sans association : la liste des appareils appairés et un bouton « Associer ce PC ». Les erreurs disent quoi faire (« Bluetooth désactivé. Activez-le pour déverrouiller. »).

## Sûreté du développement

L'app bloque la session réelle de l'utilisateur.
- `--dev-release-after <s>` (1 à 120) libère tout automatiquement, par un minuteur indépendant du thread d'interface.
- Les builds Debug et le spike refusent de démarrer sans cette option.
- La sortie de secours Ctrl+Alt+Suppr → PIN est prouvée avant tout autre essai.
- Aucun lancement interactif sans prévenir l'utilisateur.

## Définition de terminé (MVP)

1. Verrouillé, aucune entrée physique n'atteint une application, y compris avec une fenêtre élevée au premier plan.
2. Claude computer use et Chrome visible réalisent un clic, une saisie et une capture à travers l'écran noir.
3. L'empreinte sur le téléphone déverrouille en moins de 5 s, Wi-Fi coupé.
4. Tuer l'app ou le gardien déclenche le vrai verrou en moins de 5 s.
5. Ctrl+Alt+Suppr déclenche le vrai verrou ; le PIN rend ensuite un bureau normal.
6. Pas de veille en 30 minutes verrouillé, sur secteur et sur batterie.
7. Un nonce rejoué, expiré ou signé par une autre clef est refusé (tests automatisés).

## Releases

- Déclenchées par un tag `vX.Y.Z` ; un suffixe (`v0.1.0-rc.1`) crée une préversion. Le tag est la seule source de version pour les deux apps.
- `versionCode` Android = `X * 1000000 + Y * 10000 + Z * 100 + n`, avec `n` = numéro de rc (1 à 98) ou 99 pour une version finale.
- Les tests des deux apps doivent passer avant publication. La release n'est créée que si les deux builds réussissent.
- Fichiers : `WinLock-X.Y.Z-win-x64.zip` (Release, autonome, avec les scripts d'installation), `WinLock-X.Y.Z.apk` (signé), `SHA256SUMS.txt`.
- La clef de signature Android est unique et permanente : la perdre oblige à désinstaller l'app puis à refaire l'association. Elle est fournie par les secrets GitHub `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`, et n'entre jamais dans le dépôt. Sans ces secrets, la release échoue au lieu de publier un APK signé en debug.
- L'exécutable Windows n'est pas signé : SmartScreen peut avertir au premier lancement.
