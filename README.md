# a strange visitor

A SMAPI mod for Stardew Valley 1.6.15. When you go to bed, the door opens and a black cat or a devil cat walks in.

## Install
1. Install [SMAPI](https://smapi.io) if you don't have it yet.
2. Download the zip from the [releases page](https://github.com/tomandesMSH/A-Strange-Visitor-SV/releases).
3. Unzip it into your `Stardew Valley/Mods` folder and start the game through SMAPI.

To uninstall, delete the `AStrangeVisitor` folder from `Mods`.

Singleplayer only. The mod disables itself in multiplayer.

## SMAPI console
- `cat_summon <black|devil>`: start an encounter right away, without sleeping.

## For developers
Run `dotnet build AStrangeVisitor` with the .NET SDK and SMAPI installed. The mod is copied into the game's `Mods` folder automatically.
