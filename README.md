# Hydralum

[![Download](https://img.shields.io/badge/Download-Latest%20Release-00FFAA?style=flat-square&logo=github)](https://github.com/NewTabGames/Hydralum/releases/latest)
[![License: GPL-3.0](https://img.shields.io/badge/License-GPL--3.0-blue.svg?style=flat-square)](https://www.gnu.org/licenses/gpl-3.0)
[![BepInEx 6 IL2CPP](https://img.shields.io/badge/BepInEx-6%20IL2CPP-purple.svg?style=flat-square)](https://builds.bepinex.dev/projects/bepinex_be)
[![Discord](https://img.shields.io/badge/Discord-Join%20Community-5865F2?style=flat-square&logo=discord&logoColor=white)](https://discord.gg/GBg7hp7qAX)

Hydralum is an Among Us mod for BepInEx 6 (IL2CPP) that combines MalumMenu and HydraMenu into a single package. You can switch between both menus in-game without crashes or conflicting keybinds.

Hydralum by TyGamer4 (GPL-3.0)

## Features

For a complete catalog of all cheats, toggles, protections, and utilities across both menus, see the [Features Documentation](Features.md).

## Installation

### Option 1: Standalone Package (Easiest)

This package comes pre-packaged with BepInEx 6 IL2CPP and the Hydralum DLLs.

1. Go to the [Releases page](https://github.com/NewTabGames/Hydralum/releases/latest) and download the `Hydralum-Standalone-Steam` zip under **Assets** (Microsoft Store / Xbox App players: use `Hydralum-Standalone-MicrosoftStore-XboxApp`).
2. Open your Among Us game folder:
   - Steam: Right-click Among Us -> Manage -> Browse local files.
   - Epic Games: Open your Among Us installation folder.
3. Extract all files from the zip directly into your game folder (where `Among Us.exe` is located).
4. Launch the game. Press `Delete` to open the menu, and click the "Switch" button in the top header to toggle between MalumMenu and HydraMenu.

### Option 2: Manual Install (Existing BepInEx 6 Users)

If you already have BepInEx 6 IL2CPP installed:

1. Download `Hydralum-DLLs` from the [Releases page](https://github.com/NewTabGames/Hydralum/releases/latest) under **Assets**.
2. Place `MalumMenuPlus.dll` and `HydraMenu.dll` into your `Among Us/BepInEx/plugins/` folder.
3. Launch Among Us.

### Optional: Scripting Console Add-on

`HydralumScripting.dll` adds a C# scripting console to MalumMenu (a **Scripting** tab appears after Console). It's a separate, optional download and isn't included in the zips above.

1. Download `HydralumScripting.dll` from the [Releases page](https://github.com/NewTabGames/Hydralum/releases/latest) under **Assets**.
2. Place it in `Among Us/BepInEx/plugins/` next to `MalumMenuPlus.dll`.
3. Launch Among Us, open MalumMenu, and turn on **Enable Scripting Console** in the Scripting tab.

To remove it, delete the DLL; the Scripting tab disappears and nothing else changes.

### Manual BepInEx Setup

Among Us uses Unity IL2CPP, so standard BepInEx 5 will not work. You need BepInEx 6 IL2CPP **x64** (Among Us has been 64-bit on Steam since the 2026-09-29 update; the old x86 loader no longer injects).

1. Download BepInEx 6 IL2CPP x64 (Build 788): [Direct Download](https://builds.bepinex.dev/projects/bepinex_be/788/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.788%2B5b766a3.zip), or get it from the [download page](https://builds.bepinex.dev/projects/bepinex_be) (under Build 788, pick `BepInEx-Unity.IL2CPP-win-x64`)
2. Extract the zip into your Among Us folder so `winhttp.dll` and the `BepInEx` folder sit next to `Among Us.exe`.
3. Run the game once to generate folders, then close it and add the mod DLLs to `BepInEx/plugins/`.

## Keybinds & Navigation

| Key / Control | Action | Description |
| :--- | :--- | :--- |
| `Delete` | Toggle Menu | Opens or closes the active menu (changeable in MalumMenu's Config tab). |
| `Insert` | Toggle HydraMenu | Only with Dual Menu on (see below); otherwise use `Delete` and the Switch button. Changeable in HydraMenu's Config tab. |
| Dual Menu (Malum Config) | Both Menus | When on, both menus can be open at once: the Malum key (`Delete`) toggles only MalumMenu, the Hydra key (`Insert`) toggles only HydraMenu. The two keys can't be set to the same key. |
| `Switch` (Button) | Switch Menus | Located in the top header of both menus to switch between MalumMenu and HydraMenu in-place. |
| `Escape` | Close Match Info Guide | Closes the Match Info guide if it gets stuck open (e.g. opened during a meeting). |

## Requirements

- Game: Among Us (Steam or Epic Games)
- OS: Windows 10 or 11 (64-bit)
- Mod Loader: BepInEx 6 Unity IL2CPP (x64 Build 788 or newer)

## Building from Source

Prerequisites: [.NET 6.0 SDK](https://dotnet.microsoft.com/download/dotnet/6.0)

```bash
git clone https://github.com/NewTabGames/Hydralum.git
cd Hydralum

# Build MalumMenu
dotnet build MalumMenuPlus/MalumMenu-main/src/MalumMenu.csproj -c Release

# Build HydraMenu
dotnet build Hydra-main/src/HydraMenu.csproj -c Release

# Build the optional Scripting Console add-on
dotnet build HydralumScripting/src/HydralumScripting.csproj -c Release
```

Compiled DLLs are output to their respective `bin/Release/net6.0/` folders and copied to `Others/DLLs/` (and to your Among Us `BepInEx/plugins/` folder if it's at the default Steam path).

## Credits & Licensing

- [MalumMenu](https://github.com/scp222thj/MalumMenu) by scp222thj & astra1dev (GPL-3.0)
- [Hydra](https://github.com/MrDiamond64/Hydra) by MrDiamond64 (GPL-3.0)
- [SickoMenu](https://github.com/g0aty/SickoMenu) by g0aty (GPL-3.0)
- [OnyxMenu](https://github.com/Veltrix-s/OnyxMenu) by Veltrix-s (GPL-3.0) - (Mini-map from Onyx, Garbage Slop Menu)

This project is licensed under the GNU General Public License v3.0 (GPL-3.0).