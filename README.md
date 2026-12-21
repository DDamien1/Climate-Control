<div align="center">

<img src="macOS/ClimateControl.iconset/icon_256x256.png" width="100" alt="Climate Control">

# Climate Control · Neon Arcade

Contrôlez votre Sensibo depuis votre ordinateur, sans avoir à sortir votre téléphone.

[Windows](#windows--24) · [macOS](#macos--122) · [Stream Deck](#stream-deck--11) · [English](README.en.md)

</div>

Climate Control est un projet indépendant, non affilié à Sensibo, Apple ou Elgato.
Il utilise l'API Sensibo pour piloter un climatiseur associé à votre compte.
Chaque utilisateur doit fournir sa propre clé API.

## Versions de référence

| Plateforme | Version | Fonctionnalités |
| --- | --- | --- |
| Windows | 2.4 | Application WinForms Neon Arcade, widget de bureau |
| macOS | 1.2.2 | Application SwiftUI, barre des menus et widget natif WidgetKit |
| Stream Deck (Windows) | 1.1 | 18 actions locales, sans ouvrir de fenêtre |

Les trois versions ont été validées en usage réel par le mainteneur sur ses appareils.
La compilation locale reste nécessaire ; ce dépôt ne contient pas encore d'installateur binaire précompilé ni notarié.

## Fonctionnalités

- Température ambiante, humidité et consigne.
- Marche/arrêt, modes chaud/froid/auto/sec/ventilation et vitesses selon le modèle.
- Commandes directes depuis le widget de bureau.
- Profils Gaming, Bureau, Nuit, minuteur d'extinction et historique local.
- Mode démonstration sans appareil réel.
- Interface sombre Neon Arcade, accents cyan et magenta.

## Windows · 2.4

**Prérequis :** Windows 10/11, .NET Framework 4.8 (et le compilateur C# Framework fourni avec Windows).
Aucun accès administrateur n'est requis pour l'installation dans le profil utilisateur.

- Première installation : décompressez l'intégralité du projet et lancez `Windows/Installer_neuf.cmd`.
- Mise à jour d'une installation précédente : quittez Climate Control dans la zone de notification, puis lancez `Windows/Installer.cmd`.
- Compilation seule : `Windows/Construire.cmd` crée l'exécutable et son fichier de configuration dans `Windows/dist/`.
- Lancez Climate Control, ouvrez les paramètres et connectez votre compte Sensibo.
- Pour afficher le widget au démarrage, laissez-le visible et ajoutez un raccourci de l'application à `shell:startup` (Win+R).

Les scripts de première installation et de compilation seule sont propres à ce dépôt ; ils ont été vérifiés statiquement, mais pas encore exécutés sur un nouveau PC.

## macOS · 1.2.2

**Prérequis :** macOS 14 (ou ultérieur), Xcode complet 15+ compatible avec votre Mac.
Le DMG est construit localement pour l'architecture native du Mac (Intel ou Apple Silicon).

1. Quittez toute ancienne version et retirez son widget du bureau.
2. Ouvrez Terminal, tapez `bash` suivi d'un espace, glissez `macOS/Construire.command` dans le Terminal, puis validez.
3. Ouvrez le DMG généré, déplacez Climate Control dans Applications et éjectez le DMG.
4. Lancez l'application et connectez votre appareil.
5. Ajoutez **Climate Control · Local** via la galerie de widgets macOS.
6. Cliquez sur **Activer / associer** dans l'application. Si nécessaire, utilisez `Associer.command` en suivant [le guide macOS](macOS/Lisez-moi.txt).
7. Fermez la fenêtre principale sans quitter le processus de la barre des menus.

Si le widget n'apparaît pas, enregistrez l'extension installée :

```bash
pluginkit -a "/Applications/Climate Control.app/Contents/PlugIns/ClimateWidget.appex"
```

Démarrage automatique : Réglages système → Général → Ouverture et extensions → Ouvrir à la connexion, ajoutez Climate Control depuis Applications. Le bouton intégré de démarrage automatique peut nécessiter une approbation macOS. Le widget requiert que le service local soit actif.

La compilation et l'installation locales utilisent une signature ad hoc ; aucune notarisation Apple n'est incluse. La fréquence d'actualisation du widget est gérée par macOS.

## Stream Deck · 1.1

**Prérequis :** Windows, Climate Control 2.4 installé et logiciel Elgato Stream Deck 7.1+ avec prise en charge Node.js 24.

1. Quittez complètement Stream Deck.
2. Lancez `StreamDeck/Installer.cmd`.
3. Relancez Stream Deck et glissez les actions de la catégorie Climate Control vers les touches de votre choix.

Le plugin ne crée ni ne remplace de profil Stream Deck. Il communique avec l'application via des commandes locales et lit son état ; il ne possède pas de clé Sensibo. Ce plugin n'a pas été validé sur macOS.

## Connexion et sécurité

Générez une clé personnelle à partir de [l'espace API de Sensibo](https://home.sensibo.com/me/api) et saisissez-la dans l'application. Ne la publiez jamais dans une issue, une capture ou un dépôt.

- Windows : la clé est protégée par DPAPI et les données restent dans le profil utilisateur.
- macOS : la clé reste dans le Trousseau. Le widget utilise un service TCP local lié à `127.0.0.1:49179`, avec requêtes et réponses authentifiées par HMAC-SHA256. Le code de liaison est indépendant et révocable.
- Le mode démonstration n'envoie aucune commande réelle.
- La climatisation doit être disponible et les commandes tiennent compte de ses capacités. Le minuteur local nécessite que l'application et l'ordinateur restent actifs.

[Consignes de sécurité](SECURITY.md) · [Historique des versions](CHANGELOG.md)

## Organisation

```text
Windows/      Application C# / .NET Framework
macOS/        Application SwiftUI, extension WidgetKit et scripts DMG
StreamDeck/   Extension JavaScript, manifeste et icônes
```

Le code est public ; aucune licence de réutilisation n'a encore été sélectionnée. Les binaires, les données privées et les journaux d'exécution ne sont pas inclus.
