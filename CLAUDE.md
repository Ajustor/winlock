# WinLock

Verrou d'écran Windows laissant tourner les agents, ouvert par empreinte Android. C#/.NET 10 WinForms + Kotlin (`android/`).

## Commandes

- Build : `dotnet build`
- Tests : `dotnet test`
- Installateur Windows : `./tools/package.ps1 -Version X.Y.Z -OutputDirectory publish/paquet` (PowerShell 7)
- Android : `cd android && ./gradlew assembleDebug testDebugUnitTest`

## Règles

- **Ne jamais lancer l'app sans `--dev-release-after <s>` (120 max)** : elle bloque la session réelle de l'utilisateur. Prévenir avant tout lancement.
- En cas d'erreur en état verrouillé : appeler `LockWorkStation`, jamais libérer l'écran.
- Seules les entrées sans drapeau `INJECTED` sont bloquées ; les agents dépendent des autres.
- Aucun travail bloquant dans un callback de hook : Windows le retire en silence.
- Clean architecture : `Domain` ← `Application` ← `Infrastructure`/`App`/`Guardian`. Win32 et WinRT jamais dans `Domain` ni `Application` ; passer par un port.
- Tout changement de protocole met à jour `docs/SPEC.md`, `docs/test-vectors.json` et les deux côtés.
- Mettre à jour `filemap.md` quand un fichier est ajouté ou déplacé.

## Repères

`docs/SPEC.md` (décisions) · `docs/PLAN.md` (tâches) · `docs/RECETTE.md` (essais physiques) · `filemap.md` (navigation)
