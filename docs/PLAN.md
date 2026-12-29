# Plan

Statut : `[ ]` à faire, `[x]` accepté. La spec fait foi : `docs/SPEC.md`.

## [ ] 1. Scaffold Windows
Tier : light. Dépend de : rien.
Solution .NET 10 selon la section Architecture de la spec : `Domain`, `Application`, `Infrastructure`, `App`, `Guardian`, les trois projets de tests xUnit et `spike/`. Tests du sens des dépendances. Analyseurs activés, avertissements en erreurs. Aucun comportement.
Vérification : `dotnet build` et `dotnet test` passent.

## [ ] 2. Validation technique de l'écran noir (go / no-go)
Tier : heavy. Dépend de : 1.
Prototype dans `spike/` : écran noir, hooks, détection du bureau sécurisé, anti-veille, libération automatique obligatoire. Ordre des essais : (a) sortie Ctrl+Alt+Suppr → PIN ; (b) `LockWorkStation` pendant une bascule de bureau ; (c) clic, saisie et capture simulés ; (d) fenêtre élevée au premier plan ; (e) tactile et gestes du pavé ; (f) notifications au-dessus de l'écran noir. Résultats dans `docs/SPIKE.md`.
Vérification : essais physiques faits avec l'utilisateur, puis essai avec Claude computer use et Chrome visible.
**Si (c) échoue avec les vrais outils : arrêt et retour vers l'utilisateur** (alternative : agents dans une VM ou une session séparée, vrai Win+L sur l'hôte).

## [ ] 3. Protocole et cryptographie
Tier : careful. Dépend de : 1.
`Domain` : nonce, téléphone associé, limitation des échecs. `Application` : messages, encadrement, cas d'usage de déverrouillage et d'association, ports. `Infrastructure` : vérification ECDSA, stockage de la configuration. Vecteurs de test partagés dans `docs/test-vectors.json` pour l'app Android.
Vérification : tests unitaires, dont rejeu, expiration, mauvaise clef, message trop long ou tronqué.

## [ ] 4. Verrou complet
Tier : careful. Dépend de : 2.
Machine à états dans `Domain`, cas d'usage dans `Application`, blocage, session et anti-veille dans `Infrastructure`, écran noir, tray et raccourci dans `App`, selon les conclusions de `docs/SPIKE.md`. Suppression de `spike/`.
Vérification : tests de la machine à états ; critères 1, 2, 5 et 6 avec l'utilisateur.

## [ ] 5. Gardien
Tier : careful. Dépend de : 4.
Surveillance mutuelle, battement, sonde des hooks.
Vérification : critère 4, en tuant chaque process.

## [ ] 6. Serveur Bluetooth et association
Tier : careful. Dépend de : 3, 4.
Serveur RFCOMM dans `Infrastructure`, dialogue d'association, branchement sur la machine à états. Résiste aux coupures de l'adaptateur et de la connexion.
Vérification : tests avec un transport simulé, puis essai réel en tâche 8.

## [ ] 7. App Android
Tier : medium. Dépend de : 2, 3.
Vérifier d'abord les plateformes et build-tools installés ; demander avant d'installer un paquet SDK. Projet Gradle avec wrapper, clef Keystore, invite biométrique, client RFCOMM, écran unique, packages `domain`, `data`, `ui`.
Vérification : `gradlew assembleDebug` et tests unitaires sur `docs/test-vectors.json`.

## [ ] 8. Essai de bout en bout
Orchestrateur et utilisateur, téléphone branché en USB. Dépend de : 5, 6, 7.
Vérification : tous les critères de « Définition de terminé ».

## [ ] 9. Installation et mode d'emploi
Tier : medium. Dépend de : 8.
Publication Release, script d'installation et de désinstallation (tâche planifiée si l'élévation est nécessaire), README court.
Vérification : installation, redémarrage, verrouillage, désinstallation propre.
