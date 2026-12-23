# ot0-randomizer

A randomizer for Octopath Traveler 0 (OT0) on Steam which shuffles chests, shops, enemy drops, weaknesses, random battles, and music, and can even change where loading zones lead. Seeds are made and loaded from a Randomizer button on the title screen, and each one comes with a spoiler log.

![The title screen with the Randomizer button between Options and Quit Game](docs/images/title.jpg)

Not affiliated with Square Enix.

## Before using

Saves: A seed affects every save you load while it is installed, including older ones. The randomizer doesn't edit your save files, but it is still recommended to make your own backup in a separate folder and to start each seed in a new slot.

Getting stuck: No seed has been played to the end of the story yet, so there may be some that can't be finished. When this occurs, load a different seed to continue.

Game updates: After a game update, the Randomizer button may stop working until this project is updated. Seeds made before the update should also be made again, since they contain data from the older version.

## Requirements

This program works with OT0 on Steam (made for version 1.0.8.0). The .NET 10 SDK and Visual Studio with the C++ tools are needed to build it.

AES key: The game's data files are encrypted, and the key is not included here. For the program to work, you must put the key into a text file named aes.txt.

Oodle DLL (`oo2core*.dll`): The data files are also compressed with Oodle, and the game has it baked straight into the exe. Although the license doesn't allow shipping a copy here, plenty of other software uses it, and the randomizer checks:

1. the folder ot0-rando.exe runs from
2. any Unreal Engine install under `Program Files\Epic Games`
3. your Steam library

None of those? Put a copy next to ot0-rando.exe. Please note that it has to be 64-bit.

## Building

```
dotnet build -c Release
src\Ot0RandoMenu\build.bat
```

The randomizer: `src\Ot0RandoCli\bin\Release\net10.0\ot0-rando.exe`

The title screen button: `src\Ot0RandoMenu\build\DSOUND.dll`

## Installing

Close the game and put DSOUND.dll into the folder containing Octopath_Traveler0-Win64-Shipping.exe, which is Octopath_Traveler0\Binaries\Win64 inside the install folder. To access this folder, go to the OT0 page on Steam, click the settings icon, and then navigate to the manage submenu. You will then see a button which says "Browse local files".

In the same folder, create a folder named OT0Randomizer. Copy everything from `src\Ot0RandoCli\bin\Release\net10.0` into it, along with your aes.txt.

To uninstall, run `ot0-rando remove` from the OT0Randomizer folder, and then delete that folder, DSOUND.dll, and OT0Randomizer.log.

## Usage

If you followed all of the steps above, a Randomizer button should appear on the title screen. The menu uses the same controls as the title screen, and C or Esc goes back.

New Randomizer: Choose a preset, change any settings you want, and select Create. The seed is random unless you type your own number.

![The New Randomizer page with the preset, seed, and settings](docs/images/new-randomizer.jpg)

Load Randomizer: Lists every seed you have made. Selecting one loads it into the game.

Apply Randomizer to Save: Keeps track of which seed each save is played with. The save itself remains unchanged.

Unload Seed: Returns the game to normal without uninstalling the randomizer. The seed stays in the list, so it can be loaded again.

The game has to restart to load/unload a seed, and the menu offers to do this for you. After the restart, select New Game to start from the beginning, or Continue to use the seed with an existing save.

If the button doesn't appear, the log is at OT0Randomizer.log next to the DLL.

## Settings

Selecting a setting displays what it does at the bottom of the screen.

![The Chests and World settings](docs/images/settings.jpg)

Chests: Which chests are randomized (ground items, black chests, locked chests, etc.), and whether weapons can only turn into other weapons.

Shops: Which items are randomized, and how much they cost.

Drops: Enemy drops and steals, and how likely they are.

Enemies: Weaknesses, random battles, encounter rate, HP, attack, EXP, JP, and leaves.

World: Loading zones, music, and an open world setting which unlocks fast travel to places you haven't visited yet.

Chests, shops, drops, and steals each have three modes. Tiers swaps items of similar worth, shuffle swaps any items, and random can put any item anywhere, including more than once, although no item goes missing.

## Presets

- Default: Chests, shops, drops, steals, and weaknesses, all balanced.
- Chests: Only chests.
- Items: Chests, shops, drops, and steals.
- Doors: Only loading zones.
- Enemies: Only weaknesses and random battles.
- Open: The same as default, with the entire map open for fast travel.
- Chaos: Everything with no balancing. The first door you take can lead to enemies far above your level.
- Off: Nothing, as a base for your own settings.

## Spoiler log

Each seed has a spoiler.txt in its own folder under OT0Randomizer\seeds. It lists every chest, shop, enemy, and loading zone along with what was there before, and ends with where to find each item.

```
Cliftlands Region > Gray Grotto
    1. Olive of Life (L)   (was Energizing Pomegranate (M))
       chest, Map_DP_Cliff_N0_1001_A1, eTreBX_DPCl1A1_001, 9 steps from the exit to Coastlands Region > Middlesea (FP_Sea_N0_9001_A1)
    2. Sunlands Spear   (was Shadow Soulstone (M))
       chest, Map_DP_Cliff_N0_1001_A1, eTreBX_DPCl1A1_002, 18 steps from the exit to Coastlands Region > Middlesea (FP_Sea_N0_9001_A1)
```

## The command-line version

The exact same settings with no GUI. This also works without DSOUND.dll.

```
ot0-rando make --install                      # random seed, default settings, straight into the game
ot0-rando make --seed hello --preset chests   # makes a seed without installing it
ot0-rando make --set doors=any --set exp=200  # changes single settings
ot0-rando settings > my.ini                   # every setting explained
ot0-rando make --settings my.ini
ot0-rando install --from seeds\hello
ot0-rando remove                              # takes the seed out of the game
```

`--game <folder>`: needed if the game isn't found on its own.

`--oodle <dll>`: uses a specific Oodle DLL.

## Misc

- Loading zones work in both directions, and every area can still be reached on foot.
- Key items, masteries, recipes, and Wishvale items are never moved.
- The original game files remain unchanged. The seed is a separate file named Ot0Rando_P.pak in the Paks folder.
- MIT license, see [LICENSE](LICENSE).
