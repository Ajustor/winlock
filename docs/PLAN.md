# Plan

Statut : `[ ]` à faire, `[x]` accepté. La spec fait foi : `docs/SPEC.md`.

## [x] 1. Scaffold Windows
Tier : light. Dépend de : rien.
Solution .NET 10 selon la section Architecture de la spec : `Domain`, `Application`, `Infrastructure`, `App`, `Guardian`, les trois projets de tests xUnit et `spike/`. Tests du sens des dépendances. Analyseurs activés, avertissements en erreurs. Aucun comportement.
Vérification : `dotnet build` et `dotnet test` passent.

## [x] 2. Validation technique de l'écran noir (go / no-go)
Tier : heavy. Dépend de : 1.
Prototype dans `spike/` : écran noir, hooks, détection du bureau sécurisé, anti-veille, libération automatique obligatoire. Ordre des essais : (a) sortie Ctrl+Alt+Suppr → PIN ; (b) `LockWorkStation` pendant une bascule de bureau ; (c) clic, saisie et capture simulés ; (d) fenêtre élevée au premier plan ; (e) tactile et gestes du pavé ; (f) notifications au-dessus de l'écran noir. Résultats dans `docs/SPIKE.md`.
Vérification : essais physiques faits avec l'utilisateur, puis essai avec un agent externe et Chrome visible. Résultat : go.
**Si (c) échoue avec les vrais outils : arrêt et retour vers l'utilisateur** (alternative : agents dans une VM ou une session séparée, vrai Win+L sur l'hôte).

## [x] 3. Protocole et cryptographie
Tier : careful. Dépend de : 1.
`Domain` : nonce, téléphone associé, limitation des échecs. `Application` : messages, encadrement, cas d'usage de déverrouillage et d'association, ports. `Infrastructure` : vérification ECDSA, stockage de la configuration. Vecteurs de test partagés dans `docs/test-vectors.json` pour l'app Android.
Vérification : tests unitaires, dont rejeu, expiration, mauvaise clef, message trop long ou tronqué.

## [x] 4. Verrou complet
Tier : careful. Dépend de : 2.
Machine à états dans `Domain`, cas d'usage dans `Application`, blocage, session et anti-veille dans `Infrastructure`, écran noir, tray et raccourci dans `App`, selon les conclusions de `docs/SPIKE.md`. Suppression de `spike/`. Fermer `PairingWindow` à tout verrouillage et refuser de l'ouvrir hors `Unlocked`. Lire la configuration au démarrage et afficher clairement une erreur si elle est illisible, avec une action pour repartir de zéro après confirmation.
Vérification : tests de la machine à états ; critères 1, 2, 5 et 6 avec l'utilisateur, plus les essais reportés dans `docs/SPIKE.md`.

## [x] 5. Gardien
Tier : careful. Dépend de : 4.
Surveillance mutuelle, battement, sonde des hooks. Le bureau `Default` ne prouve pas que la session est ouverte (mesuré) : se fier à l'état WTS.
Vérification : critère 4, en tuant chaque process.

## [x] 6. Serveur Bluetooth et association
Tier : careful. Dépend de : 3, 4.
Serveur RFCOMM dans `Infrastructure`, dialogue d'association, branchement sur la machine à états. Résiste aux coupures de l'adaptateur et de la connexion. Délai maximal sur chaque lecture, réponse `malformedMessage` aux trames illisibles. N'accepter que des liaisons chiffrées et authentifiées.
Vérification : tests avec un transport simulé, puis essai réel en tâche 8.

## [x] 7. App Android
Tier : medium. Dépend de : 2, 3.
Vérifier d'abord les plateformes et build-tools installés ; demander avant d'installer un paquet SDK. Projet Gradle avec wrapper, clef Keystore, invite biométrique, client RFCOMM, écran unique, packages `domain`, `data`, `ui`.
Vérification : `gradlew assembleDebug` et tests unitaires sur `docs/test-vectors.json`.

## [ ] 8. Essai de bout en bout
Orchestrateur et utilisateur, téléphone branché en USB. Dépend de : 5, 6, 7.
Vérification : tous les critères de « Définition de terminé ».

## [x] 9. Installation et mode d'emploi
Tier : medium. Dépend de : 5, 6.
Publication Release, script d'installation et de désinstallation (Program Files, tâche planifiée élevée), README court. Pas de trimming : le JSON utilise la réflexion.
Vérification : installation, redémarrage, verrouillage, désinstallation propre.

## [x] 10. CI : build et tests
Tier : light. Dépend de : 1.
`.github/workflows/ci.yml` sur chaque push vers `master` et chaque pull request : job Windows (`dotnet build`, `dotnet test`). Le job Android s'ajoute avec la tâche 7. Permissions en lecture seule, actions épinglées par SHA.
Vérification : exécution verte sur GitHub après le push.

## [x] 11. CI : releases Windows et Android
Tier : medium. Dépend de : 7, 9, 10.
`.github/workflows/release.yml` selon la section Releases de la spec.
Vérification : un tag de préversion `v0.1.0-rc.1` produit une release avec les trois fichiers ; l'APK s'installe sur le téléphone et l'archive Windows démarre.

## [x] 12. Verrouillage depuis le téléphone
Dépend de : 9, 11. Demande de l'utilisateur. Portée Bluetooth uniquement. Un seul appui, sans empreinte : seconde clef Keystore sans biométrie, échangée à l'association, qui ne peut que verrouiller. Le déverrouillage exige toujours l'empreinte. Une nouvelle association est nécessaire.
Vérification : verrouillage depuis l'app ; la clef de verrouillage est refusée pour déverrouiller. Code relu et testé ; essais physiques 34 et 40 à 44 à faire.

## [x] 13. Verrouillage à la perte du téléphone
Dépend de : 12. Demande de l'utilisateur. Si le PC perd la connexion avec le téléphone, il se verrouille. Conception dans SPEC.md.
Vérification : s'éloigner verrouille ; une coupure brève ne verrouille pas. Code relu et testé ; essais physiques 35 à 39 à faire, le 35 en premier.

## [x] 14. Widget Android
Dépend de : 12. Demande de l'utilisateur. Verrouiller en un appui ; déverrouiller ouvre l'invite d'empreinte.
Vérification : les deux actions depuis l'écran d'accueil. Code relu et testé ; essais physiques 43 à 52 à faire.

## [x] 15. Personnalisation de l'écran de verrouillage
Dépend de : 9, 11. Demande de l'utilisateur : image de fond, couleurs, message, horloge et disposition. Maquette à valider avant le code.
Vérification : code relu et testé, rendus comparés à la maquette validée ; essais physiques 58 à 67 à faire.

## [x] 16. Application Windows de moins de 1 Mo
Dépend de : 9, 13. Demande de l'utilisateur. .NET n'est plus embarqué : le runtime .NET 10 Desktop x64 doit être installé. `Microsoft.Windows.SDK.NET.dll` (26 Mo) est remplacé par une projection CsWinRT réduite aux types utilisés. L'app élevée ignore `DOTNET_ROOT` et les startup hooks, que l'utilisateur contrôle.
Vérification : fichiers publiés de moins de 1 Mo compressés ; mêmes tests ; association, déverrouillage et présence réels. Mesuré : 690 Ko compressés. Reste l'essai avec le téléphone, commun aux tâches 12 et 13.

## [x] 17. Installateur MSI
Dépend de : 16. Demande de l'utilisateur. Un seul fichier `WinLock-X.Y.Z-win-x64.msi` de moins de 1 Mo remplace le ZIP et ses scripts. WiX 5.0.2 : les versions suivantes imposent un contrat de maintenance. Un petit programme .NET Framework 4.8, présent dans Windows 11, fait les contrôles et la tâche planifiée. Jamais d'arrêt forcé de WinLock : l'installation refuse de continuer tant qu'il tourne.
Vérification : validation ICE, extraction administrative ; installation, mise à jour et désinstallation réelles avec l'utilisateur. Mesuré : 631 Ko. Code relu et testé ; essais physiques 27 à 33 à faire.

## [x] 18. APK de moins de 2 Mo
Dépend de : 12, 14. Demande de l'utilisateur. R8 et réduction des ressources, dex compressé, français seulement.
Vérification : 25,4 Mo → 1,46 Mo ; la CI construit la version réduite à chaque push. Reste l'essai sur le téléphone (RECETTE, essais 53 à 57), obligatoire avant la release.
