# WinLock

WinLock rend un PC Windows inutilisable pour qui se trouve devant, **sans arrêter ce qui tourne**. Les écrans deviennent noirs, ou affichent l'image et le message de votre choix, le clavier et la souris ne répondent plus, mais vos programmes et vos agents continuent, y compris ceux qui cliquent, tapent ou capturent l'écran.

Vous déverrouillez avec l'empreinte enregistrée sur votre téléphone Android, en Bluetooth, sans Internet. En cas d'anomalie, WinLock passe au vrai verrou de Windows.

## Limites

WinLock empêche un passant ou un collègue de toucher à votre session. **Il ne remplace pas le verrou de Windows face à une personne compétente** qui a du temps ou du matériel : redémarrage, périphérique USB malveillant, démontage. Dans ce cas, utilisez Win+L.

- Il ne protège pas contre un programme malveillant déjà présent sur le PC.
- Ctrl+Alt+Suppr et les demandes d'autorisation de Windows (UAC) font passer au vrai verrou. Vos programmes continuent, mais plus aucun agent ne peut piloter le bureau jusqu'à la saisie de votre PIN.
- Si l'application **et** son gardien sont arrêtés en même temps, la session reste ouverte.
- Votre message et votre image sont visibles de tous : n'y mettez rien de confidentiel.
- L'écran de verrouillage n'apparaît pas dans les captures d'écran. Une notification peut s'afficher par-dessus.
- L'écran tactile et le stylet n'ont pas été testés.
- WinLock empêche la mise en veille automatique pendant le verrouillage. Le capot et le bouton d'alimentation gardent leur effet habituel, et la veille suspend vos programmes.
- Le verrouillage automatique quand le téléphone s'éloigne arrive 30 à 45 s après la perte du Bluetooth, dont la portée traverse les murs. Il ne remplace pas un verrouillage volontaire.
- Qui tient votre téléphone déverrouillé peut verrouiller le PC, mais pas l'ouvrir sans votre empreinte.
- Android seulement, un seul téléphone par PC. L'ajout d'une empreinte sur le téléphone oblige à refaire l'association.

## Il vous faut

- Windows 11, 64 bits, version 22H2 ou plus récente, avec le Bluetooth.
- **.NET 10 Desktop Runtime, version x64**, gratuit : sur la [page de Microsoft](https://dotnet.microsoft.com/download/dotnet/10.0), colonne « .NET Desktop Runtime », ligne Windows, choisissez « x64 ». L'installateur de WinLock vérifie sa présence.
- Un compte Windows administrateur, protégé par un PIN ou un mot de passe : c'est votre sortie de secours.
- Un téléphone sous Android 12 ou plus récent, avec une empreinte enregistrée.

## Installer

Sur la [page des versions](https://github.com/Ajustor/winlock/releases), téléchargez l'installateur `WinLock-…-win-x64.msi`, le fichier `WinLock-….apk` et `SHA256SUMS.txt`.

**Vérifier les fichiers.** WinLock n'est pas signé : Windows ne peut pas vous dire d'où il vient. Dans PowerShell, depuis le dossier des téléchargements, les valeurs doivent être celles de `SHA256SUMS.txt`, sans tenir compte des majuscules :

```powershell
Get-FileHash WinLock-*
Get-Content SHA256SUMS.txt
```

**Sur le PC**

1. **Si vous avez la version 0.1.0-rc.1**, installée depuis une archive ZIP, désinstallez-la d'abord : double-cliquez sur `Desinstaller.cmd` dans `C:\Program Files\WinLock` et gardez l'association du téléphone.
2. Double-cliquez sur le fichier `.msi`, sans « Exécuter en tant qu'administrateur ». Si Windows affiche un avertissement, choisissez « Informations complémentaires », puis « Exécuter quand même ».
3. Cliquez sur « Installer » et acceptez la demande d'autorisation, qui indique un éditeur inconnu.
4. Laissez « Lancer WinLock » coché et cliquez sur « Terminer ».

Un cadenas apparaît dans la zone de notification, parfois derrière la flèche « ^ ». WinLock démarre ensuite à chaque ouverture de votre session, sans rien demander.

**Sur le téléphone**, ouvrez le fichier `.apk` et autorisez l'installation quand Android le demande.

## Associer le téléphone

1. Appairez d'abord le téléphone et le PC dans Windows : Paramètres > Bluetooth et appareils.
2. Sur le PC, clic droit sur le cadenas, puis « Associer un téléphone ». Vous avez 2 minutes.
3. Sur le téléphone, ouvrez WinLock, choisissez votre PC, puis « Associer ce PC », et posez votre doigt.
4. Comparez les deux codes. S'ils sont identiques, cliquez sur « Oui, associer » sur le PC.

## Utiliser

- **Verrouiller** : Ctrl+Alt+Maj+L, ou « Verrouiller » dans le menu du cadenas.
- **Verrouiller depuis le téléphone**, à portée Bluetooth : « Verrouiller » dans l'application, sans empreinte.
- **Déverrouiller** : ouvrez WinLock sur le téléphone, appuyez sur « Déverrouiller », posez votre doigt.
- **Secours, sans téléphone** : Ctrl+Alt+Suppr, attendez l'écran de verrouillage de Windows, puis saisissez votre PIN.
- **Widget** : appui long sur l'écran d'accueil du téléphone, « Widgets », puis WinLock. Il verrouille en un appui et déverrouille avec votre empreinte, sans ouvrir l'application.
- **Personnaliser l'écran** : « Écran de verrouillage… » dans le menu du cadenas. Partez d'un modèle (Noir, Photo, Message, Discret), puis changez le fond, les couleurs, le message, l'horloge ou la position du texte. L'aperçu montre le résultat et vous prévient si le texte se lit mal. « Enregistrer » l'applique au prochain verrouillage. WinLock garde sa propre copie de votre image : vous pouvez déplacer ou supprimer l'originale. La ligne de secours reste toujours affichée.
- **Quand le téléphone s'éloigne**, ou que son Bluetooth s'éteint, le PC se verrouille seul. Pour l'éviter, décochez « Verrouiller si le téléphone s'éloigne » dans le menu du cadenas. Si vous ouvrez la session avec votre PIN sans le téléphone, le PC ne se reverrouille pas.

« Quitter » arrête WinLock jusqu'à la prochaine ouverture de session. Pour le relancer avant, ouvrez WinLock depuis le menu Démarrer : Windows demande alors votre autorisation.

## En cas de problème

| Vous voyez | Essayez |
|---|---|
| « PC injoignable » sur le téléphone | Rapprochez-vous, vérifiez que le Bluetooth du PC est activé et que le cadenas est présent. |
| « Ce PC n'est plus appairé » | Appairez de nouveau les deux appareils dans leurs paramètres Bluetooth. |
| « Associez de nouveau » en voulant verrouiller | L'association date d'une version qui ne savait pas verrouiller à distance. Refaites-la avec « Associer un autre PC ». |
| « Résultat inconnu » après un verrouillage | Le PC n'a pas confirmé : vérifiez son écran. |
| « Vos empreintes ont changé » | Refaites l'association avec « Associer un autre PC ». |
| « Le raccourci Ctrl+Alt+Maj+L est déjà utilisé » | Verrouillez depuis le menu du cadenas, ou quittez l'autre programme puis relancez WinLock. |
| Le fond est noir au lieu de votre image | Si cela dure plus d'une seconde, choisissez de nouveau l'image dans « Écran de verrouillage… », puis lisez le journal. |
| Pas de cadenas après l'ouverture de session | Ouvrez WinLock depuis le menu Démarrer, puis lisez le journal. |
| L'installation s'arrête sans explication | Relancez-la avec `msiexec /i WinLock-….msi /l*v journal.txt`, puis cherchez « returned actual error code » dans `journal.txt`. Les codes sont expliqués dans [Refusal.cs](installer/WinLock.Setup/Refusal.cs). |
| Windows bloque WinLock sans proposer « Exécuter quand même » | Le Contrôle intelligent des applications refuse les programmes non signés. Il n'a pas d'exception : WinLock ne peut pas fonctionner tant qu'il est activé. |

Les journaux sont dans `%LOCALAPPDATA%\WinLock\logs` : `winlock.log` pour l'application, `guardian.log` pour le gardien. Ils ne contiennent pas ce que vous tapez, seulement le nombre de touches bloquées.

## Mettre à jour

Quittez WinLock par son menu, puis double-cliquez sur le nouveau fichier `.msi`. L'installateur ne ferme jamais WinLock : tant qu'il tourne, il vous demande de le quitter. L'association et l'écran de verrouillage sont conservés. En cas d'échec, la version précédente reste en place. Pour revenir à une version plus ancienne, désinstallez d'abord WinLock. Sur le téléphone, ouvrez le nouvel `.apk`. Mettez toujours les deux applications à jour ensemble.

## Désinstaller

Quittez WinLock par son menu, puis ouvrez Paramètres > Applications > Applications installées, WinLock, « Désinstaller ».

L'association, l'écran de verrouillage et les journaux sont conservés. Pour les supprimer aussi, appuyez sur Win+R, saisissez `%LOCALAPPDATA%`, puis supprimez le dossier `WinLock`.

Sur le téléphone, appui long sur l'icône de WinLock, puis « Désinstaller ».

## Développer

Il faut le SDK .NET indiqué dans `global.json`, PowerShell 7 et, pour l'application Android, un JDK 21 et le SDK Android.

```powershell
dotnet build
dotnet test
./tools/package.ps1 -Version 0.1.0 -OutputDirectory publish/paquet   # installateur Windows
cd android; ./gradlew assembleDebug testDebugUnitTest
```

**L'application bloque vraiment la session.** Une version de développement ne démarre qu'avec `--dev-release-after <secondes>`, 120 au plus, qui libère l'écran automatiquement. À lire avant tout essai : [la spécification](docs/SPEC.md), [les essais physiques](docs/RECETTE.md) et [la carte des fichiers](filemap.md). Pour publier : [docs/RELEASE.md](docs/RELEASE.md).
