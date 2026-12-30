# WinLock : spécification

## But

Rendre le PC inutilisable par une personne présente devant lui, sans arrêter les process ni empêcher les agents de piloter le bureau. Le déverrouillage se fait par empreinte sur un téléphone Android, en Bluetooth.

## Objectifs

- Écran noir sur tous les moniteurs. Clavier, souris, pavé tactile et écran tactile physiques inopérants.
- Les agents continuent de fonctionner : Claude Code en terminal, Chrome visible, et tout programme qui simule clics et saisie ou capture l'écran.
- Pas de veille automatique ni d'extinction d'écran pendant le verrouillage.
- Déverrouillage sans réseau, par un geste volontaire.
- Au moindre doute, passage au vrai verrou Windows (« fail closed »).

## Hors périmètre

- Résister à un attaquant compétent disposant de temps ou de matériel (périphérique USB malveillant, démontage, redémarrage).
- Remplacer l'écran de connexion Windows (credential provider).
- Garantir le fonctionnement de Claude Desktop computer use : non utilisé, non testé.
- Déverrouillage automatique par proximité, iOS, plusieurs PC, publication sur le Play Store.
- Modifier la fermeture du capot ou le bouton d'alimentation : les réglages Windows s'appliquent, une mise en veille par ce biais suspend les agents.

## Stack

- PC : C#, .NET 10, `net10.0-windows10.0.22621.0`, WinForms, P/Invoke, tests xUnit. Windows 11.
- Téléphone : Kotlin, Android 12 minimum (minSdk 31), Jetpack Compose, `androidx.biometric`, Gradle wrapper versionné.
- Liaison : Bluetooth classique RFCOMM. Le PC est serveur, le téléphone se connecte. UUID du service : `7c1f0b5e-3a64-4d0e-9b57-52a1c8e6d94f`.

## Architecture

Clean architecture. Les dépendances pointent uniquement vers l'intérieur : `Domain` ← `Application` ← `Infrastructure` et exécutables.

| Projet | Couche | Responsabilité | Dépend de |
|---|---|---|---|
| `src/WinLock.Domain` | Domaine | États et transitions du verrou, nonce, téléphone associé, règles d'échec. Aucune dépendance externe. | – |
| `src/WinLock.Application` | Application | Cas d'usage (verrouiller, déverrouiller, associer, réagir à une anomalie), protocole, et interfaces des ports. | Domain |
| `src/WinLock.Infrastructure` | Infrastructure | Implémente les ports : hooks, session, énergie, Bluetooth, cryptographie, fichier de configuration, canal du gardien. | Application |
| `src/WinLock.App` | Présentation | Tray, fenêtres noires, dialogue d'association, composition des dépendances. | Application, Infrastructure |
| `src/WinLock.WinRT` | Bibliothèque | Aucun code : les seuls types WinRT utilisés, générés par CsWinRT à la compilation, à la place de la bibliothèque de 26 Mo du SDK. | Rien |
| `src/WinLock.Guardian` | Exécutable | Process de surveillance : verrouille Windows si l'app meurt ou ne répond plus. | Application, Infrastructure |

- `Domain` et `Application` ciblent `net10.0` : tout appel Win32 ou WinRT y est impossible à compiler.
- Ports déclarés dans `Application` : `ILockScreen`, `IInputBlocker`, `IWindowsSession`, `IPowerManager`, `IPhoneTransport`, `IPhonePresence`, `IPairingPrompt`, `ISignatureVerifier`, `IPairingStore`, `IGuardianLink`, `IEventLog`. L'horloge est `TimeProvider`. Un port n'est créé que lorsqu'un cas d'usage s'en sert.
- `ILockScreen` et `IPairingPrompt` sont implémentés dans `App` ; les autres dans `Infrastructure`.
- Tests : `tests/WinLock.Domain.Tests`, `tests/WinLock.Application.Tests` (ports simulés), `tests/WinLock.Infrastructure.Tests` (cryptographie et stockage réels), `tests/WinLock.Architecture.Tests` (sens des dépendances).
- `spike/` : prototype jetable de la validation, hors architecture, supprimé ensuite.
- `android/` suit le même découpage par packages : `domain`, `data` (Keystore, RFCOMM), `ui`. Un seul module Gradle.

### États

- `Unlocked` → `Locked` (écran noir) → `Unlocked` par signature valide.
- `Unlocked` → `WindowsLocked`, sans écran noir ni blocage, quand Windows se verrouille de lui-même (Win+L) : le téléphone voit ainsi l'état réel.
- `Locked` → `WindowsLocked` (vrai verrou) sur anomalie → `Unlocked` quand Windows signale l'ouverture de session (PIN ou biométrie).

L'écran noir reste affiché dans `WindowsLocked` et n'est retiré que sur `WTS_SESSION_UNLOCK`. Le vrai verrou est redemandé toutes les 500 ms jusqu'à sa confirmation (`WTS_SESSION_LOCK`) : un appel fait pendant le bureau sécurisé est accepté mais peut rester sans effet. Jusqu'à la confirmation, l'écran noir et le blocage restent actifs. Une fois le verrou confirmé, les entrées physiques passent de nouveau, car Windows protège la session et l'utilisateur doit pouvoir saisir son PIN. Une signature du téléphone reçue dans cet état est refusée : elle ne peut pas ouvrir Windows.

### Écran noir

- Une fenêtre par moniteur : `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`. Les clics simulés la traversent et elle ne prend pas le focus.
- `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` : invisible dans les captures.
- DPI par moniteur (v2). Recréation des fenêtres quand les moniteurs changent.
- Remise au premier plan périodique.

### Blocage des entrées

- Hooks bas niveau `WH_KEYBOARD_LL` et `WH_MOUSE_LL` : les entrées sans drapeau `INJECTED` sont supprimées, les entrées simulées passent. Conséquence assumée : tout logiciel déjà lancé qui simule des entrées passe aussi.
- Les hooks tournent sur un thread dédié, sans travail bloquant.
- Le tactile et les gestes du pavé de précision peuvent échapper aux hooks. Ils sont détectés par Raw Input ; la parade (suppression ou vrai verrou) est fixée par la validation technique.
- L'app tourne élevée (`requireAdministrator`), pour que les hooks agissent aussi quand une fenêtre élevée a le premier plan. À l'installation, une tâche planifiée la lance sans invite UAC. Les binaires sont alors sous Program Files : un dossier modifiable sans droits admin offrirait une élévation à n'importe quel programme. Les exécutables ignorent `DOTNET_ROOT` et `DOTNET_STARTUP_HOOKS`, que l'utilisateur contrôle. **Limite** : d'autres variables de l'utilisateur (`DOTNET_GCPath`, `DOTNET_ADDITIONAL_DEPS`, `CORECLR_PROFILER_PATH`…) sont encore lues ; un programme malveillant déjà lancé dans la session pourrait s'en servir pour obtenir les droits d'administrateur.
- La souris synthétisée par Windows à partir du tactile est bloquée même si elle est marquée `INJECTED`.

### Passage au vrai verrou (`LockWorkStation`)

Déclencheurs :
- bascule vers le bureau sécurisé : Ctrl+Alt+Suppr **ou invite UAC**, traités pareil. Un agent qui déclenche une invite UAC coupe donc le pilotage du bureau ;
- app ou gardien arrêté ;
- hooks muets : l'app injecte régulièrement un événement neutre marqué et vérifie que son hook le voit. Souris : déplacement d'au moins 1 pixel, supprimé par le hook, car Windows ne transmet pas un déplacement nul ;
- échec d'affichage de l'écran noir ou d'installation des hooks au verrouillage.

### Gardien

L'app et le gardien se surveillent par canal nommé, avec un battement par seconde. Après 3 s de silence en état `Locked`, celui qui survit appelle `LockWorkStation`. Hors verrouillage, le gardien ne fait rien.

Précisions :
- **Armement** : au verrouillage, avant l'écran noir, l'app arme le gardien et attend sa confirmation, 2 s au plus. Sans confirmation, le verrou n'est pas protégé : c'est une anomalie, donc le vrai verrou Windows. Le gardien n'est désarmé qu'au déverrouillage légitime, juste avant le retrait de l'écran noir ; il reste armé dans `WindowsLocked`.
- **Battement utile** : l'app ne bat que si la file du contrôleur, le thread des fenêtres et celui des hooks ont chacun répondu. Le gardien bat depuis le thread qui verrouille.
- **Mort** : détectée par le handle du process, sans attendre les 3 s. Le vrai verrou est redemandé toutes les 500 ms jusqu'à ce que l'état WTS le confirme, puis le gardien s'arrête.
- **App figée** : son écran noir masquerait le bureau après le PIN. Une fois Windows verrouillé, et après 5 s de silence, le gardien met fin à l'app. Une app seulement ralentie qui reprend avant ce délai est conservée.
- **Mise en veille** : si celui qui mesure le silence n'a pas tourné lui-même pendant plus de 2 s, le compte repart de zéro.
- **Gardien perdu** : en `Locked`, anomalie, sans remplacement. Hors verrouillage, il est relancé après 1 s, puis 2, 4, jusqu'à 60 s. S'il ne démarre jamais, l'app l'annonce une fois.
- **Canal** : créé par l'app avant le lancement du gardien, nom aléatoire, instance unique, clients réseau refusés, accès réservé à l'utilisateur au niveau d'intégrité de l'app. Chaque côté vérifie l'identifiant du process d'en face en gardant un handle sur lui. Un process élevé du même utilisateur reste hors de portée de cette protection : il peut déjà modifier les deux process.
- **Libération de développement** : l'app désarme le gardien juste avant de s'arrêter. Le gardien n'a ni option ni code de sortie particulier à reconnaître.
- **Limites** : tuer les deux process à la fois laisse la session ouverte. Si l'app meurt, l'anti-veille s'arrête avec elle. `App` référence `Guardian` uniquement pour copier son exécutable.
- **Fermeture de session, arrêt de Windows** : aucune exception, car un arrêt peut être annulé après la fin de l'app. Windows arrête le gardien après l'app.
- **Sonde des hooks** : tout événement vu par un hook prouve qu'il vit. Sans événement depuis 2 s, l'app injecte un déplacement d'un pixel et retour, ou le relâchement de la touche non attribuée 0xE8, marqués et supprimés par le hook. Trois sondes manquées de suite, à 1 s d'intervalle, sont une anomalie.

### Énergie

`SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED)` dès le verrouillage et jusqu'au déverrouillage, y compris dans `WindowsLocked` après une anomalie : les agents doivent continuer si quelqu'un tente Ctrl+Alt+Suppr. Aucun effet si l'utilisateur fait Win+L sans avoir verrouillé avec WinLock. Comportement sur batterie à vérifier (machine Modern Standby S0). Une politique d'entreprise d'inactivité peut imposer le vrai verrou : à constater pendant la validation.

## Sécurité du déverrouillage

- Le téléphone crée une clef ECDSA P-256 dans l'Android Keystore : authentification biométrique forte exigée à chaque usage, clef invalidée si une nouvelle empreinte est enregistrée.
- Pour l'association, le PC ne stocke que les clefs publiques et l'identifiant Bluetooth du téléphone, dans `%LOCALAPPDATA%\WinLock\config.json`. Un fichier de la version 1 est lu tel quel. Revenir à la version 1 après une nouvelle association ou après avoir appris l'identifiant : elle annonce une configuration illisible, sans la modifier ; répondre Non puis réinstaller la version 2 conserve l'association.
- À chaque connexion, le PC envoie un nonce aléatoire de 32 octets, valable 30 s et une seule fois.
- Le téléphone signe `"WinLock-unlock-v1" || pcId (16 octets) || nonce`.
- Une seconde clef ECDSA P-256 du Keystore, sans biométrie, ne sert qu'à verrouiller : le téléphone signe `"WinLock-lock-v1" || pcId || nonce`. Elle n'est jamais acceptée pour déverrouiller ni pour associer. Qui tient le téléphone déverrouillé peut donc verrouiller le PC, pas l'ouvrir.
- Après 5 échecs de signature, le PC refuse les tentatives Bluetooth pendant 60 s. Un échec ne déverrouille jamais rien.
- Les appareils doivent être appairés dans Windows : liaison RFCOMM chiffrée et authentifiée.

### Protocole

Messages JSON UTF-8 préfixés par leur longueur (entier 4 octets big-endian, 4 Kio maximum) ; octets en base64.

| Sens | Message | Champs |
|---|---|---|
| PC → tél. | `hello` | `version`, `pcId`, `pcName`, `state`, `nonce` |
| Tél. → PC | `unlock` | `keyId`, `signature` |
| Tél. → PC | `lock` | `keyId` de la clef de verrouillage, `signature` |
| Tél. → PC | `pair` | `publicKey` et `lockPublicKey` (SPKI), `phoneName`, `signature` par la clef `publicKey` de `"WinLock-pair-v2"`, `lockPublicKey`, `pcId` et `nonce` concaténés |
| PC → tél. | `result` | `ok`, `reason` |

`keyId` = SHA-256 de la clef publique. Signatures au format DER, SHA-256.

Précisions :
- **Encadrement** : la longueur est un entier non signé qui compte le JSON seul, de 1 à 4096. Hors de cet intervalle, la connexion est coupée sans lire la suite.
- **JSON** : un objet par trame. Le champ `type` porte le nom du message (`hello`, `unlock`, `lock`, `pair`, `result`) ; noms de champs et valeurs en camelCase, casse respectée. Tous les champs sont obligatoires et non nuls, sans doublon. L'ordre des champs et l'échappement sont libres ; un champ inconnu est ignoré.
- **Base64** : alphabet standard (RFC 4648 §4), avec remplissage, sans retour à la ligne.
- **Clef publique** : SPKI DER de 91 octets, courbe nommée P-256, point non compressé (ce que renvoie `PublicKey.getEncoded()`). Toute autre forme est refusée. `keyId` et le code d'association portent sur ces 91 octets.
- **Charge signée** : préfixe en ASCII, sans terminateur ni séparateur, puis les octets bruts.
- `version` : entier, `2`. Les deux apps se mettent à jour ensemble. Une association faite en version 1 reste valable pour déverrouiller ; verrouiller depuis le téléphone demande une nouvelle association.
- `state` : `unlocked`, `locked` ou `windowsLocked`. `phoneName` : 1 à 64 unités UTF-16, pas uniquement des espaces, sans caractère de contrôle.
- **Une tentative par connexion** : le premier `unlock`, `lock` ou `pair` consomme le nonce, même s'il est refusé. Le PC répond `result` puis ferme ; pour réessayer, le téléphone se reconnecte. Un nonce est expiré dès 30 s révolues.
- **Délais du PC** : `hello` puis `result` partent en 5 s au plus, sinon la connexion est coupée. Un téléphone peut lire `hello` et partir. Sans demande complète à l'expiration du nonce, le PC coupe sans répondre. Après `result`, il laisse 2 s au téléphone pour fermer en premier, afin que la réponse ne soit pas perdue. Après sa demande, le téléphone n'envoie plus rien : tout octet reçu vaut une coupure.
- **`lock`** : accepté dans tous les états. Le PC répond `ok` une fois la session protégée : par WinLock, ou par Windows en cas d'anomalie ou s'il était déjà verrouillé. `internalError` si elle est restée ouverte, ou si Windows ne confirme pas son verrou en 5 s. La réponse peut prendre environ 10 s : le téléphone l'attend 12 s, puis annonce un résultat inconnu, jamais un échec. Aucun avertissement n'est affiché sur le PC. Il n'est ni compté dans les échecs ni refusé pendant les 60 s. Sans clef de verrouillage enregistrée : `unknownKey`. `lockPublicKey` identique à `publicKey` ou invalide, ou clef déjà associée pour l'autre usage : `invalidSignature`, compté comme un échec.
- **Coupure** : une demande `unlock` ou `lock` reçue en entier est traitée même si le téléphone est déjà parti. Une demande `pair` est abandonnée.
- **Connexions simultanées** : 4 au plus. Une nouvelle connexion prend la place de la plus ancienne qui n'a pas encore prouvé sa clef ; un client silencieux ne bloque donc personne. Une demande signée en cours de traitement n'est jamais coupée.
- **Trame illisible** : le PC répond `malformedMessage` si le téléphone écoute encore, puis coupe. Si la configuration est illisible avant `hello`, il coupe sans rien envoyer.
- **Appairage** : le service n'est pas découvrable. Le PC refuse aussi, avant `hello`, un appareil dont l'appairage Windows est absent ou non authentifié.
- **Échecs** : seules les signatures invalides comptent, `unlock` et `pair` confondus, toutes connexions confondues. Une signature `unlock` valide, même suivie de `notLocked`, ou une association réussie remettent le compteur à zéro. Les tentatives faites pendant les 60 s sont refusées sans prolonger le délai.

`reason` est toujours présent. Le téléphone traite une valeur inconnue comme un refus générique.

| `reason` | Sens |
|---|---|
| `none` | Accepté ; seule valeur possible avec `ok` = `true` |
| `malformedMessage` | Message illisible, incomplet ou inattendu |
| `nonceExpired` / `nonceUsed` | Nonce périmé / déjà consommé |
| `tooManyFailures` | Tentatives refusées pendant 60 s |
| `notPaired` | Aucun téléphone associé au PC |
| `unknownKey` | `keyId` différent de celui du téléphone associé |
| `invalidSignature` | Signature ou clef publique invalide |
| `notLocked` | Signature valide, mais le PC n'est pas en `Locked` : rien à déverrouiller, ou Windows attend le PIN |
| `pairingClosed` | Fenêtre d'association fermée, expirée ou déjà occupée par une autre demande |
| `pairingRejected` | Refus de l'utilisateur sur le PC |
| `internalError` | Erreur du PC, par exemple configuration illisible |

`docs/test-vectors.json` fixe des valeurs communes aux deux apps. Les charges signées y sont exactes à l'octet ; les trames servent au décodage.

### Association

Possible uniquement en `Unlocked`, après l'action « Associer un téléphone » du tray, pendant 2 minutes. Les deux écrans affichent un code à 6 chiffres dérivé de SHA-256(`publicKey || lockPublicKey || pcId || nonce`) et l'utilisateur confirme sur le PC. Une nouvelle association remplace la précédente ; c'est aussi la procédure après l'ajout d'une empreinte.

- **Code** : les 4 premiers octets du SHA-256, lus comme entier non signé big-endian, modulo 1 000 000, complétés à gauche par des zéros sur 6 chiffres.
- Le PC vérifie la signature avant d'afficher le code. Le nonce est contrôlé à la réception de `pair` : la confirmation peut dépasser 30 s, mais pas la fin des 2 minutes.
- Une seule demande de confirmation à la fois. L'acceptation ou le refus de l'utilisateur ferme la fenêtre d'association ; une signature invalide ou une connexion coupée la laisse ouverte.
- **Limite** : si la réponse du PC se perd juste après son acceptation, le téléphone et le PC ne gardent pas la même clef. Il faut refaire l'association ; le PIN Windows reste utilisable.
- **Limite** : un code à 6 chiffres sans engagement préalable ne protège pas seul contre un intermédiaire actif. La protection vient de l'appairage Bluetooth authentifié par Windows, exigé avant l'association.

### Présence du téléphone

Si le PC perd le téléphone pendant que la session est ouverte, il se verrouille comme par « Verrouiller ».

- **Mesure** : le PC interroge le téléphone (requête SDP sans cache), sans que l'app Android tourne. Essai du 29/12/2026 : 6 réponses sur 6, en 1,4 à 5,6 s. Une connexion du téléphone authentifiée par une signature vaut une réponse.
- **Rythme** : une mesure toutes les 10 s en `Unlocked` seulement. Verrouillage après 3 mesures manquées de suite et au moins 20 s depuis la dernière réponse.
- **Armement** : seulement après une première réponse depuis l'ouverture de la session. Ouvrir avec le PIN sans le téléphone ne reverrouille donc pas.
- **Sans conclusion** : Bluetooth du PC éteint, absent ou en erreur, réveil du PC, téléphone retiré des appareils appairés, configuration illisible. La surveillance attend une nouvelle réponse avant de se réarmer. Une erreur que Windows n'explique pas (`OtherError`), un succès sans service ni liaison, ou l'absence de réponse en 10 s, compte comme une mesure manquée si le Bluetooth du PC est allumé avant et après.
- **Connexion en cours** : pas de mesure ni de verrouillage automatique tant qu'un téléphone est connecté.
- **Réglage** : « Verrouiller si le téléphone s'éloigne » dans le tray, activé par défaut, disponible quand un téléphone est associé et déjà reconnu.
- **Adresse** : l'identifiant Bluetooth est retenu à la première signature valide du téléphone (`pair`, `unlock` ou `lock`), jamais écrit dans les journaux.
- **Limites** : la portée est celle du Bluetooth, murs compris ; le verrouillage arrive environ 30 à 45 s après la perte. Éteindre le téléphone ou son Bluetooth verrouille le PC. Une adresse Bluetooth peut être imitée : cela empêche ce verrouillage automatique, sans jamais déverrouiller.

## Interface

**Tray** : Verrouiller · Associer un téléphone · Verrouiller si le téléphone s'éloigne (case à cocher) · Écran de verrouillage… · Quitter (ces deux derniers et l'association sont indisponibles en `Locked`). Raccourci global Ctrl+Alt+Maj+L.
Sans téléphone associé, le verrouillage reste possible après un avertissement : la sortie se fait par le PIN Windows.

**Écran de verrouillage** : noir par défaut, personnalisable. « Écran noir » désigne ces fenêtres dans tout ce document, quel que soit leur fond.

- **Contenu**, sur le moniteur principal, en Segoe UI : l'heure et la date (« mercredi 30 décembre »), chacune facultative ; un message de 120 caractères au plus, sur 4 lignes au plus, « Verrouillé. » s'il est vide ; puis « Secours : Ctrl+Alt+Suppr, puis votre PIN Windows. », **toujours affiché**. Les builds de développement ajoutent leur compte à rebours.
- **Choix** : fond uni ou image assombrie de 0 à 80 % par pas de 5 ; couleur du texte ; taille de l'heure ; position du texte parmi 9 ; autres moniteurs noirs ou avec le même fond, sans texte.
- **Modèles** : Noir (défaut, texte `#8A8A8A` sur `#000000`), Photo, Message, Discret. Un modèle garde l'image déjà choisie. Photo sans image en demande une : aucune n'est fournie.
- **Tailles**, en centièmes de la largeur du moniteur (de 16/9 de sa hauteur s'il est plus large) : heure 3,8, 5,6 ou 10 ; date 1,9 ; message 1,8 ; secours 1,35 ; marge 5. Tout grandit si la ligne de secours fait moins de 12 pixels à 100 %, et rétrécit si le texte ne tient pas.
- **Marquage** : le texte se décale de quelques pixels chaque minute, sans jamais sortir de l'écran.
- **Lisibilité** : sous un contraste de 4,5, la fenêtre de réglage avertit sans interdire. Sur une image, ce sont les pixels assombris derrière chaque ligne qui comptent, à 2 % près. La ligne de secours reste lisible quoi qu'il arrive : couleur du texte, sinon blanc ou noir, sinon blanc sur une plaque noire.
- **Fenêtre de réglage** : l'aperçu utilise le dessin de l'écran réel, aux proportions du moniteur principal. Un choix enregistré s'applique au prochain verrouillage. Un verrouillage couvre la fenêtre et ferme les boîtes de dialogue qu'elle a ouvertes.

Le verrou passe avant l'apparence :
- L'image est décodée, réduite et assombrie à l'avance, pour chaque taille de moniteur, sur un autre thread : au démarrage, à l'enregistrement et quand les moniteurs changent. Le verrouillage ne prend que ce qui est prêt. Sinon le fond est noir, puis l'image apparaît dès qu'elle est prête.
- Cette préparation n'utilise pas `Graphics.DrawImage` : GDI+ n'en exécute qu'un à la fois par process, et le premier affichage l'attendrait.
- Réglages absents, abîmés ou invalides : écran noir par défaut. Image tronquée ou illisible : fond noir, avec le texte choisi. Échec de dessin : écran noir par défaut. Chaque cas est écrit dans le journal. Seul l'échec de ce dernier dessin est une anomalie.
- Images prêtes : 33 millions de pixels en tout (133 Mo), moniteur principal d'abord ; au-delà, les moniteurs restent noirs.

**Données de l'écran de verrouillage** : `%LOCALAPPDATA%\WinLock\lock-screen.json`, à part de l'association. L'app est élevée et n'importe quel programme de l'utilisateur peut modifier ce fichier : il n'est jamais cru.
- L'image y est incluse en base64 : elle est remplacée en même temps que les réglages, et le fichier ne contient aucun chemin. Le chemin d'origine n'est ni gardé ni journalisé.
- L'image choisie est reconnue à son contenu, JPEG ou PNG seulement, avec 60 Mo et 70 millions de pixels au plus, vérifiés avant tout décodage. WinLock en garde une copie JPEG de 3840 pixels de côté et 12 Mo au plus, redressée selon l'EXIF, sans métadonnées.
- À la lecture : taille du fichier bornée, chaque champ vérifié, aucun champ inconnu, mêmes contrôles sur l'image.
- Limites : une copie modifiée au milieu peut s'afficher déformée ou grise, la ligne de secours restant lisible. La question qui demande l'image exécute du code de l'explorateur Windows dans l'app élevée, sur son propre thread pour ne jamais retarder un verrouillage. L'import d'une très grande photo demande un instant plusieurs centaines de Mo.
- Un lien à la place du dossier ou du fichier est refusé. L'écriture passe par un fichier temporaire au nom imprévisible, puis un renommage.

**Téléphone** : un seul écran, thème sombre. Nom du PC, état (« Verrouillé », « Déverrouillé », « Hors de portée »), un grand bouton rond : « Déverrouiller », qui ouvre l'invite d'empreinte, ou « Verrouiller », immédiat, quand le PC est déverrouillé. État inconnu : « Déverrouiller », avec « Verrouiller » en bouton secondaire dessous. Sans association : la liste des appareils appairés et un bouton « Associer ce PC ». Les erreurs disent quoi faire (« Bluetooth désactivé. Activez-le pour déverrouiller. »).

**Widget Android** : une ligne redimensionnable avec le nom du PC et deux boutons, « Verrouiller » et « Déverrouiller ». Pas d'état permanent : il serait souvent faux. « Verrouiller » agit sans ouvrir l'app et affiche « Verrouillage… », puis « Verrouillé » ou l'erreur courte pendant quelques secondes. « Déverrouiller » ouvre directement l'invite d'empreinte. Sans association, le widget ouvre l'app.

## Sûreté du développement

L'app bloque la session réelle de l'utilisateur.
- `--dev-release-after <s>` (1 à 120) libère tout automatiquement, `s` secondes après chaque verrouillage, par un thread indépendant qui tue le process.
- Les builds Debug refusent de démarrer sans cette option ; les builds Release la refusent, car elle ouvrirait le verrou.
- La sortie de secours Ctrl+Alt+Suppr → PIN est prouvée avant tout autre essai.
- Aucun lancement interactif sans prévenir l'utilisateur.

## Définition de terminé (MVP)

1. Verrouillé, aucune entrée physique n'atteint une application, y compris avec une fenêtre élevée au premier plan.
2. Un programme externe non élevé réalise un clic, une saisie et une capture à travers l'écran noir, dans une application ordinaire et dans Chrome visible.
3. L'empreinte sur le téléphone déverrouille en moins de 5 s, Wi-Fi coupé.
4. Tuer l'app ou le gardien déclenche le vrai verrou en moins de 5 s.
5. Ctrl+Alt+Suppr déclenche le vrai verrou ; le PIN rend ensuite un bureau normal.
6. Pas de veille en 30 minutes verrouillé, sur secteur et sur batterie.
7. Un nonce rejoué, expiré ou signé par une autre clef est refusé (tests automatisés).

## Releases

- Déclenchées par un tag `vX.Y.Z` ; un suffixe (`v0.1.0-rc.1`) crée une préversion. Le tag est la seule source de version pour les deux apps.
- `versionCode` Android = `X * 1000000 + Y * 10000 + Z * 100 + n`, avec `n` = numéro de rc (1 à 98) ou 99 pour une version finale.
- Les tests des deux apps doivent passer avant publication. La release n'est créée que si les deux builds réussissent.
- Fichiers : `WinLock-X.Y.Z-win-x64.msi` (Release, 1 Mo au plus ; le runtime .NET 10 Desktop x64 est un prérequis, vérifié à l'installation), `WinLock-X.Y.Z.apk` (signé, 1,7 Mo au plus), `SHA256SUMS.txt`.
- Le `.msi` ne ferme jamais WinLock : sous l'écran noir, cela ouvrirait la session. Il refuse de continuer tant qu'il tourne. Il refuse aussi une version plus ancienne et la réparation, que n'importe quel compte pourrait lancer. Windows ne comparant que trois nombres, `X.Y.Z-rc.N` devient `X.Y.(100 Z + N)` et `X.Y.Z` devient `X.Y.(100 Z + 99)`.
- La clef de signature Android est unique et permanente : la perdre oblige à désinstaller l'app puis à refaire l'association. Elle est fournie par les secrets GitHub `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`, et n'entre jamais dans le dépôt. Sans ces secrets, la release échoue au lieu de publier un APK signé en debug.
- L'APK est réduit par R8 : code et ressources inutilisés retirés, dex compressé, bibliothèques en français seulement (textes en anglais pour elles si le téléphone n'est pas en français). Les noms de classes ne changent pas. Une version réduite s'essaie sur le téléphone avant publication, voir [RECETTE.md](RECETTE.md).
- L'exécutable Windows n'est pas signé : SmartScreen peut avertir au premier lancement.
