# a strange visitor

A SMAPI mod for Stardew Valley 1.6.15. Some nights when you go to bed, someone knocks, and a cat is waiting at the door. Look closely, because there are two of them.

**Contains a jump scare and a swaying, warping screen.** You can skip the cutscene. The search for a cheat code is just as spooky, and ends with another jump scare if you run out of time, but you can always refuse it.

- **The black cat** might scratch you, run away, or get lost. If it's lost, it hides somewhere in the valley the next day until 8 PM. Find it and it smiles, runs off, and leaves you a boost that lasts the rest of the day.
- **The devil cat** offers deals: a boost for the whole next day, paid with part of the health or energy you wake up with. You can always refuse, and it never takes your maximum health or energy.
- **Sometimes the devil cat shows a cheat code instead:** a list of items that proves you know a skill. You have 3 minutes to get up, gather them from the chests in your house, farm and farm buildings, and go back to bed. You keep the items and get a strong boost for the whole next day. If you don't own everything, the cat just leaves.

There's a 35% chance of a visit each night. To change it, edit `VisitChance` in `Mods/AStrangeVisitor/config.json`, which appears after you start the game once (`0` is never, `1` is every night). No one visits if you pass out or sleep in a tent.

Click or press Escape to skip ahead in a cutscene, or set `WakeUpScene` to `false` in `config.json` to go straight to the door. If the swaying makes you dizzy, lower `DreamStrength` there (`0` turns it off).

## Install
1. Install [SMAPI](https://smapi.io) if you don't have it yet.
2. Download the zip from the [releases page](https://github.com/tomandesMSH/A-Strange-Visitor-SV/releases).
3. Unzip it into your `Stardew Valley/Mods` folder and start the game through SMAPI.

To uninstall, delete the `AStrangeVisitor` folder from `Mods`.

Singleplayer only. The mod disables itself in multiplayer.

## SMAPI console
- `cat_summon <black|devil>`: start an encounter right away, without sleeping.
- `cat_summon black <scratch|flee|stray>` or `cat_summon devil <deal|code>`: the same, with a specific outcome.
- `cat_code`: show today's cheat code.
- `cat_give`: add whatever you're missing for it to your inventory.

What happens in a summoned encounter still applies to the next day.

## For developers
Run `dotnet build AStrangeVisitor` with the .NET SDK and SMAPI installed. The mod is copied into the game's `Mods` folder automatically.

The door is an original 3D model, rendered with `tools/render_door.py` in Blender and turned into pixel art with `tools/pixelate_door.py`.
