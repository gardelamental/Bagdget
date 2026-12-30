# Bagdget

Bagdget est une application de personnalisation de Windows 11. Le projet est en développement et cette préversion est destinée aux essais et aux retours.

[Télécharger la préversion](../../releases/tag/v1.20.0-preview.1) · [Signaler un problème ou proposer une idée](../../issues/new/choose)

![Les réglages des packs de curseurs dans Bagdget](docs/curseurs.png)

## Essayer Bagdget

Sur Windows 11 x64, télécharge et lance `Bagdget-1.20.0-preview.1-win-x64.exe` depuis la page de la préversion. L’exécutable embarque le runtime .NET. Ferme une autre instance de Bagdget si elle est ouverte.

- Dock avec applications épinglées, réglages système et calendrier.
- Thèmes et fonds d’écran animés, horloge du bureau et widget de musique.
- Curseurs personnalisés par rôle, fichiers ANI, CUR et PNG, packs partageables et bascule par application.
- Sélection de l’écran, filtre de couleur et viseur personnalisable.

Depuis **Visuel PC**, tu peux revenir à l’apparence de Windows. Tu peux aussi exécuter Bagdget avec l’argument `--restore` pour restaurer les réglages Windows gérés par l’application.

## Modifier le projet

Le projet C# / WPF se trouve dans `Atelier.csproj`. Avec le SDK .NET 10 sur Windows, ouvre ce fichier dans ton IDE ou lance ces commandes à la racine du dépôt.

```powershell
dotnet build Atelier.csproj
dotnet run --project Atelier.csproj
```

Pour générer un exécutable autonome Windows x64, lance `Creer-exe.cmd`. Le résultat se trouve dans `Application/Bagdget.exe`.

Utilise les **Issues** pour décrire un bug ou proposer une idée. Pour une modification du code, ouvre une **pull request** avec les étapes de vérification. Pour un bug visuel, indique la version de Windows, la résolution et le thème actif.

## Visuels

La préversion publique inclut des variantes procédurales de Mercure et Spectre. L’import de tes propres images reste disponible depuis le panneau des thèmes.

Le logo Spotify sert à identifier les contenus de Spotify. Bagdget est un projet indépendant.
