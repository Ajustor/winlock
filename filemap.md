# Filemap

- `docs/SPEC.md` — comportement, sécurité, protocole, interface ; à lire avant toute tâche
- `docs/PLAN.md` — tâches, dépendances, statut ; à mettre à jour après chaque acceptation
- `CLAUDE.md` — commandes et règles non évidentes
- `WinLock.slnx` — solution : `src/`, `tests/`, `spike/`
- `global.json` — version du SDK .NET
- `Directory.Build.props` — réglages communs : nullable, analyseurs, avertissements en erreurs
- `Directory.Packages.props` — versions des paquets NuGet, centralisées
- `src/WinLock.Domain/` — états et règles du verrou ; aucune dépendance
- `src/WinLock.Application/` — cas d'usage, protocole, ports
- `src/WinLock.Infrastructure/` — implémentation des ports (Win32, WinRT, Bluetooth, stockage)
- `src/WinLock.App/` — exécutable WinForms : tray, écran noir, composition
- `src/WinLock.App/app.manifest` — compatibilité Windows 10/11 et `asInvoker` ; le DPI se règle dans le `.csproj`
- `src/WinLock.Guardian/` — exécutable sans interface : surveillance de l'app
- `tests/WinLock.Domain.Tests/` — tests du domaine
- `tests/WinLock.Application.Tests/` — tests des cas d'usage, ports simulés
- `tests/WinLock.Architecture.Tests/DependencyDirectionTests.cs` — sens des dépendances, lu dans les `.csproj`
- `spike/WinLock.Spike/` — prototype jetable de la validation technique, hors architecture
