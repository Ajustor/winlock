# Publier une version

Un tag `vX.Y.Z` (finale) ou `vX.Y.Z-rc.N` (préversion) poussé sur GitHub lance `.github/workflows/release.yml` : tests des deux apps, installateur Windows `.msi`, APK signé, puis release avec les deux fichiers et `SHA256SUMS.txt`. Les règles sont dans [SPEC.md](SPEC.md), section Releases.

Commandes pour PowerShell 7, à la racine du dépôt.

## Une seule fois : la clef de signature Android

Android n'accepte une mise à jour que si elle est signée par la même clef. **Perdre cette clef ou son mot de passe oblige à désinstaller l'app, puis à refaire l'association.**

### 1. Créer le keystore, hors du dépôt

```powershell
$keystore = "$HOME\winlock-release.p12"
keytool -genkeypair -keystore $keystore -storetype PKCS12 -alias winlock -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=WinLock"
```

`keytool` demande le mot de passe sans l'afficher. Choisis-le long, en lettres sans accent et en chiffres. Ne le passe jamais en argument : il resterait dans l'historique.

Note ensuite l'empreinte SHA-256 du certificat, qui n'est pas secrète :

```powershell
keytool -list -keystore $keystore -alias winlock
```

### 2. Sauvegarder

Garde le fichier `.p12` et son mot de passe dans un gestionnaire de mots de passe, plus une copie du fichier hors de ce PC. GitHub ne permet pas de relire un secret : ce n'est pas une sauvegarde.

### 3. Enregistrer les quatre secrets

```powershell
$repo = 'Ajustor/winlock'
[Convert]::ToBase64String([IO.File]::ReadAllBytes($keystore)) | gh secret set ANDROID_KEYSTORE_BASE64 --repo $repo
gh secret set ANDROID_KEYSTORE_PASSWORD --repo $repo
gh secret set ANDROID_KEY_ALIAS --repo $repo
gh secret set ANDROID_KEY_PASSWORD --repo $repo
gh secret list --repo $repo
```

Les trois commandes du milieu demandent la valeur sans l'afficher :

- `ANDROID_KEYSTORE_PASSWORD` : le mot de passe du keystore ;
- `ANDROID_KEY_ALIAS` : `winlock` ;
- `ANDROID_KEY_PASSWORD` : **le même mot de passe**, car un keystore PKCS12 n'en a qu'un.

La dernière commande affiche les noms des secrets, jamais leurs valeurs.

## Publier

Le commit doit être sur `master`, déjà poussé, avec une CI verte.

```powershell
git switch master
git pull --ff-only
$tag = 'v0.1.0-rc.1'
./tools/release-version.ps1 -Tag $tag   # vérifie le tag et affiche le versionCode
git tag $tag
git push origin $tag
gh run list --workflow release.yml --limit 1
gh run watch
```

Le numéro inscrit dans le `.msi` est différent, car Windows Installer ne compare que trois nombres : `0.1.0-rc.2` devient `0.1.2`, et `0.1.0` devient `0.1.99` (`./tools/msi-version.ps1`). Paramètres affiche le vrai numéro. Le premier nombre d'une version ne peut pas dépasser 255.

Pour une version finale, mêmes commandes avec `$tag = 'v0.1.0'`, une fois la dernière rc essayée sur le téléphone et sur le PC.

À la première release, compare l'empreinte SHA-256 affichée par l'étape « Verify the signature and the version » avec celle notée plus haut (`keytool` l'écrit en majuscules avec des `:`). Si une app compilée en debug est déjà sur le téléphone, désinstalle-la d'abord, puis refais l'association : sa signature est différente.

## Lire un plantage Android

Les noms de classes sont ceux du code, mais R8 change les numéros de ligne. Le fichier `mapping.txt` de la version les rétablit. Le workflow le garde 90 jours, hors de la release :

```powershell
gh run list --workflow release.yml             # l'identifiant de l'exécution du tag
gh run download <id> --name android-mapping --dir publish/mapping
& "$env:ANDROID_HOME/cmdline-tools/latest/bin/retrace.bat" publish/mapping/mapping.txt trace.txt
```

`trace.txt` est la trace copiée de `adb logcat`. Son `r8-map-id-…` doit être le `pg_map_id` écrit au début de `mapping.txt`. Après 90 jours, recompiler le tag refait le fichier ; vérifier cet identifiant.

## Si la release échoue

Rien n'est publié avant la dernière étape. Regarde d'abord l'erreur : `gh run view <id> --log-failed`.

| Situation | Que faire |
| --- | --- |
| Panne passagère ou secret manquant, corrigé depuis | `gh run rerun <id> --failed`. Au-delà de 7 jours, les fichiers intermédiaires ont expiré : `gh run rerun <id>` |
| Erreur dans le code, tag rc | Corriger sur `master`, puis publier la rc suivante |
| Erreur dans le code, tag final, **rien de publié** | Supprimer le tag (ci-dessous), corriger sur `master`, recréer le tag |
| « A release or a draft already exists », et c'est un brouillon | `gh release delete <tag> --repo Ajustor/winlock` (le tag reste), puis `gh run rerun <id> --failed` |
| « APK refused », taille dépassée | Chercher ce qui a grossi. Si c'est voulu, relever la limite de `tools/check-apk-size.ps1` et de [SPEC.md](SPEC.md), puis comme une erreur dans le code |
| Une release publiée est mauvaise | Ne pas la remplacer : publier un numéro supérieur |

```powershell
git tag -d v0.1.0
git push origin --delete v0.1.0
```

Ne réutilise jamais un tag déjà publié : quelqu'un peut avoir installé ses fichiers, et le `.msi` refuse de remplacer une version par une autre de même numéro.

**Ne change jamais l'`UpgradeCode`** de `installer/WinLock.Msi/Package.wxs` : les mises à jour ne trouveraient plus la version installée.
