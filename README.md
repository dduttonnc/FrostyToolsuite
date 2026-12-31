# Frosty Toolsuite (Dragon Age: Inquisition, Dragon Age: The Veilguard, Mass Effect: Andromeda and more)

Note: This is not the main repository for this project. It's only the public-facing "front" where people can access the source code and the releases. 

This version runs Dragon Age: Inquisition, Dragon Age: The Veilguard and Mass Effect: Andromeda (in addition to the games listed below) from one Universal Frosty Mod Manager, with fixes for DAI `.daimod` mods and a much faster cache build and mod apply. 

> **New in 1.8?** See [What's New](https://github.com/dduttonnc/FrostyToolsuite/blob/main/WHATSNEW.md) for how this version compares with the original Frosty and J-Lyt's.

<a title="Downloads" href="https://github.com/dduttonnc/FrostyToolsuite/releases">
  <img alt="Downloads" src="https://img.shields.io/github/downloads/dduttonnc/FrostyToolsuite/total?color=white&label=Downloads&logo=github&style=flat-square"></a>
<a title="Discord" href="https://discord.gg/Fwxf3sxRu5">
  <img alt="Discord" src="https://img.shields.io/badge/Discord-Join%20the%20server-5865F2?logo=discord&logoColor=white&style=flat-square"></a>

## Tested games

* Dragon Age: Inquisition (EA app, Steam)
* Dragon Age: The Veilguard (EA app, Steam)
* Mass Effect: Andromeda (EA app, Steam)
* Dead Space (2023) (EA app, Steam)
* Star Wars Battlefront (2015) (EA app)
* Star Wars Battlefront II (EA app)
* Mirror's Edge Catalyst (EA app, needs xpawelsky's offline fix)
* Need for Speed Unbound (EA app, single player only)
* Untested platforms like EA, Steam, or Epic does not mean not supported. It just means the team lacked ownership to test on that platform or hasn't had the chance to test on that platform. However, in theory, FMM should work with that game/platform.

Other games the original Frosty supports can still be picked, with an 'untested' warning first.
This version will never support 100% online games. However, some online games with single player modes may be supported in the future. 
Online only games (Plants vs Zombies Garden Warfare, Anthem, Need for Speed Edge and Battlefield 2042) are marked Not Supported and can't be loaded.
Frosty can mod games with online parts using single player mods, but it will never bypass anti-cheat itself.
Games with anti-cheat that aren't 100% online, like Plants vs Zombies Garden Warfare 2, Battlefield 1 and Battlefield V, can be loaded with a warning first. Their anti-cheat may stop mods from loading.

## Delisted games

EA has delisted these Frostbite games on PC, so I will never be able to test them with the Mod Manager. Whether they work depends on community testing and feedback. If you still own one, please let us know how it goes on [Discord](https://discord.gg/Fwxf3sxRu5).

The Mod Manager can load these, but they are untested:

* FIFA 17, 18, 19, 20, 21, 22 and 23 (2016 to 2022)
* Madden NFL 19, 20, 22 and 23 (2018 to 2022)

Frosty has no game profile for these, so the Mod Manager can't load them:

* Battlefield: Bad Company 2 (2010)
* Medal of Honor: Warfighter (2012)
* Need for Speed: The Run (2011)
* Madden NFL 21 (2020)
* EA Sports FC 24 (2023) and EA Sports FC 25 (2024)
* Madden NFL 24 (2023) and Madden NFL 25 (2024)

Anthem (2019) is delisted too, but it's online only and its servers are closed, so it stays Not Supported.

## Release

Download the latest release from [releases](https://github.com/dduttonnc/FrostyToolsuite/releases/latest). 
[PATCH_NOTES.md](PATCH_NOTES.md), with a quick summary in [QUICK_NOTES.md](QUICK_NOTES.md). Universal Frosty Editor changes are in [EDITOR_PATCH_NOTES.md](EDITOR_PATCH_NOTES.md), with a quick summary in [EDITOR_QUICK_NOTES.md](EDITOR_QUICK_NOTES.md).
The changelogs are auto generated and tend to be extremely verbose and technical at this time. I will eventually clean them up. 

## Support

Questions, problems or crash reports about this version (1.7 and later): join the Discord server at https://discord.gg/Fwxf3sxRu5

For the original Frosty Toolsuite (1.0.6.3), the Frosty team's Discord server is https://discord.gg/sB8ZUAT

## Build

1. Clone the repository: ``git clone https://github.com/dduttonnc/FrostyToolsuite.git --recurse-submodules``
2. Open the solution (found under FrostyEditor) with **Visual Studio 2026** or newer, and set the configuration to ``Developer - Debug`` or ``Release - Final``.
3. In the Visual Studio Installer, add the **Desktop development with C++** workload with **MSVC v143 - VS 2022 C++ x64/x86 build tools (v14.44-17.14)** and **C++/CLI support for v143**. FrostyShaders also needs ``fxc.exe`` from the Windows SDK.
4. Use **Build Solution** (or **Rebuild Solution**) to build everything, including the plugins. Don't build single projects on their own.

## Credits

This is a merge of multiple forks with multiple bug fixes, performance enhancements, and new features. Thanks to everyone whose work it is built on:
* **This version**
	* **Mod Manager**: Dave (Tall Bear), Chris (Hawthornecub), Brian (CedarCub)
	* **Editor**: Dave (Tall Bear), Chris (Hawthornecub), Brian (CedarCub), Derek (Mars71), Don (ZeichMan65), Candice (GeekGirl86)

* **Original Frosty Toolsuite**: GalaxyMan2015 and the Frosty team, https://github.com/CadeEvs/FrostyToolsuite
* **Frosty for Dragon Age: The Veilguard**: J-Lyt, https://github.com/J-Lyt/FrostyToolsuite
* **Dead Space (2023) mod support**: based on HarGabt's Frosty 1.0.7 fork, https://github.com/HarGabt/FrostyToolsuite
* **Mirror's Edge Catalyst offline fix** (not included, get it from the link): xpawelsky, https://github.com/xpawelsky/me-catalyst-offline-menu-fix
* **Bioware Localization plugin**: KrrKs
* **Veilguard swap library guide** (Help > Guides in the Mod Manager and Editor): Naerys, aka NaerysDellamorte, used with her permission
* **Mesh Variation Database plugin**: J-Lyt, https://github.com/J-Lyt/MeshVariationDbPlugin. We use a fork with two Find & Replace fixes for older games, https://github.com/dduttonnc/MeshVariationDbPlugin
* **Contributors along the way**: Mophead, Wannkunstbeikor, Brawltendo, Dyvinia, Zhpete, NoOneOfSignificance, AllyJaxx, MrJTGaming, Wavebend, CosmicDreamsofCode
* **Frosty Toolsuite v2**, the next generation, is at https://github.com/FrostyToolsuite/FrostyToolsuite
* **Icons** on the Build ModData and Advanced tools, and the Mod Manager's Lucide icon set: Lucide, https://lucide.dev
* **The other icon sets** in the Mod Manager's Icons option: Tabler Icons (https://tabler.io/icons), Phosphor Icons (https://phosphoricons.com), Material Design Icons by Google (https://fonts.google.com/icons) and Ionicons (https://ionic.io/ionicons)

### Quality Assurance

* **QA Leads**: flowers 🌸, ɱετλτίκί, Padme4000
* **QA Testers**: Naerys, Dani 🤠, Toarie

The full list is in the About window of the Mod Manager and Editor.

## License

The Content, Name, Code, and all assets (except the icon sets) are licensed under a Creative Commons Attribution-NonCommercial-NoDerivatives 4.0 International License. This version is published with permission from the Frosty team. Universal Frosty Modifications, Optimizations & Additions: Copyright © 2026 David Dutton / Tall Bear

The icons from Lucide, and the `FrostyLucide.ttf` icon font built from them, keep their own license (ISC, and MIT for the ones that came from Feather). The full text is in `FrostyModManager/ThirdParty/Lucide-LICENSE.txt`, and in the `ThirdParty` folder of a release.

The Mesh Variation Database plugin (`Plugins/MeshVariationDbPlugin`) keeps its own license, GPL-3. The full text is in its `LICENSE` file.

The other icon sets, and the `Frosty<set>.ttf` icon fonts built from them, keep their own licenses too: Tabler Icons, Phosphor Icons and Ionicons are MIT, Material Design Icons is Apache 2.0. The Material icons were made into a font and resized, nothing else was changed. The full texts are next to the Lucide one (`Tabler-LICENSE.txt`, `Phosphor-LICENSE.txt`, `Material-LICENSE.txt`, `Ionicons-LICENSE.txt`).

The Autodesk FBX SDK (`libfbxsdk.dll`), which the Editor uses to export and import FBX files, keeps its own license from Autodesk:

> This software contains Autodesk® FBX® code developed by Autodesk, Inc. Copyright 2019 Autodesk, Inc. All rights, reserved. Such code is provided “as is” and Autodesk, Inc. disclaims any and all warranties, whether express or implied, including without limitation the implied warranties of merchantability, fitness for a particular purpose or non-infringement of third party rights. In no event shall Autodesk, Inc. be liable for any direct, indirect, incidental, special, exemplary, or consequential damages (including, but not limited to, procurement of substitute goods or services; loss of use, data, or profits; or business interruption) however caused and on any theory of liability, whether in contract, strict liability, or tort (including negligence or otherwise) arising in any way out of such code.
