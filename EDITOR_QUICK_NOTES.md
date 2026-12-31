# Frosty Editor quick notes

The short version of what changed in the Editor. Full notes: [EDITOR_PATCH_NOTES.md](EDITOR_PATCH_NOTES.md). Mod Manager changes: [QUICK_NOTES.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/QUICK_NOTES.md).

DAI = Dragon Age: Inquisition, DAV = Dragon Age: The Veilguard, MEA = Mass Effect: Andromeda, SWBF2 = Star Wars Battlefront II.

Questions or problems? Join the Discord server: https://discord.gg/Fwxf3sxRu5

## Not released yet

The Editor has not been released yet. These changes will be in the first Editor release.

### New
- A second layout, Unreal (Themes > UI Layout). It works like the Unreal Editor, with assets along the bottom, values on the right and panels you can move anywhere, also to other monitors. Original stays the default and works as before
- Save your own arrangements of the panels and start with one every time, or pick one of five ready-made ones
- Floating panels snap to each other, make room for one you put between them, and can share a window
- My Changes: everything your project changes in one list, with Compare and Revert on each row
- Find Anything (Ctrl+P): one box for assets, folders, menu entries, tools and options
- Drag a file from Windows onto an asset to import it, or a project or mod onto the window to open it
- Undo and Redo for every change to your project (Ctrl+Z, Ctrl+Y), also imports and reverts, with a list of the steps in the Unreal layout
- A Themes menu with every theme and both UI layouts, as in the Mod Manager
- What's New for the Editor and the Scenery Editor on the Home page, with the change log behind All Changes
- A few questions at the first start help you pick a layout. Skip them with one tick, or open them again with Help > First Start Setup
- Guided tours of the Editor, the 3D viewer, the Bundle Editor, the Scenery Editor and the windows of the Unreal layout (Help > Guided Tours)
- New Load Profile window with the Mod Manager's Split View and Shelves: search, sorting, your own categories, and recent projects you open with one click. The old one is still there as Original
- A sound player with a bar to drag, skip back and forward, volume and the time, in both layouts
- DAI batch export also does sounds (WAV, one file per track, voice lines in your language or all of them) and EBX (BIN, XML or YAML)
- DAV batch export: meshes, textures and sounds, a folder or the whole game, without having to pick skeletons
- DAV sounds: replace or export music, effects, ambient sounds and voice lines from the track's right-click menu. No DEX needed
- DAV strand hair: export a hair's strands to Blender as USD curves, comb, cut or delete them, and import them back. No new strands yet. The tiles show the normal mesh of each hair
- Red warnings against asset and mod theft: on the Home Page, in the Import window, and once in a message before your first import
- A message at every start says the Editor is only for testing and to work on a copy of your project. Tick "Don't show this again" to turn it off
- Mod creators: tick "Don't let this Editor import this mod" when you export, and this Editor never imports or opens that mod, not even for you. It shows greyed out with a red note. Off by default, and Options > Mod Settings can start it ticked. The mod works as before in the Mod Manager
- One cache folder for every Editor and Mod Manager you have (Options > Performance > Shared Cache Folder), so a new version doesn't have to build the cache again. Off by default

### UI (Unreal layout)
- Content Browser with tiles or a list, back and forward, and buttons for the most common types. A wide list has two or three sets of columns
- The tiles show the textures and the models themselves, the models in color
- Textures with one channel show in gray and not in red. A Grayscale button does it for all of them
- Compare shows the game's version of an edited texture or model next to yours, with a line to drag between them
- Every viewer, tool and small window matches the layout
- Bundle Editor with its three steps side by side
- String editors where you type right into the text
- Conversations as one list with a search
- Textures zoom with the mouse wheel
- A box over the 3D view of a mesh lists the camera controls
- Output Log with colors and a search

### UI (both layouts)
- New Options window with groups on the left and a search, in the Original layout too. No one should be assaulted by that hot mess
- The window at the start shows every step with its time, as in the Mod Manager. Options > Layout and Theme > Progress View has the short one

### QoL
- Unreal layout: bookmark many assets at once and sort them into folders
- Assets you only look at share one tab (Unreal layout, an option in the Original one). Click its pin to keep it, or middle-click an asset for a tab of its own
- The back and forward buttons of your mouse go to the files you looked at before, and through folders and searches in the Content Browser
- The Content Browser and Find Anything remember your last searches until you close the Editor
- Right-click a tab to close the others, the unchanged ones or all, or to reopen the last closed one
- Enter opens the picked asset
- View Instances, the type picker and the skeleton picker filter while you type
- 3D view of a model: Alt + left drag turns around it, F puts all of it in view, and the mouse wheel no longer flies past it
- 3D view of a model: the camera's speed fits the size of the model, and the mouse wheel changes it while you hold the right button
- Mesh import: a message lists the warnings when it's done, so they no longer sit unseen in the Log. For DAV hair it also says when Strand Hair has to be off to see your edit in game (thanks to flowersforthemachines)
- Old plugins the Editor has replaced (Project Merger and EBX XML Import) are no longer loaded, and a message says what to use instead
- Options > Editor: "Open .fbproject Files With This Editor" replaces "Set as Default Installation", and turning it off works now
- The window opens where it was last time, on the same monitor, at the same size
- Every start saves its log to the Logs folder, with the time of each step
- Expand All and Collapse All buttons beside an asset's property filter, also in the right-click menu of a row
- An × in the Data Explorer's two search boxes clears them
- DAI: longbows, Bianca, Isabela's bow and the wide Orlesian dresses get the right skeleton by themselves, and batch export takes creatures and trees as shape only

### Performance
- The first start with a game (building the cache and indexing) is faster, and so are the starts after it
- Data Explorer: folders with thousands of assets no longer freeze the Editor
- Veilguard and Dead Space: assets are read faster
- No bright blue area while you resize a window with a model or a texture open

### Scenery Editor (SE Build 29)
- A new window for Skyhold in DAI (View > Scenery Editor) that puts models into its rooms (experimental)
- A search through all rooms, a catalog of the models, and undo with a list of the steps
- A map with the game's textures that you can fly through and drag things on, with the ground, the mountains and the frozen lake. The mountains and textures load faster now
- Pick a step of the story, and what you change there counts from that step on
- The game's own things can be hidden or moved. What you hid with a build before 28.1 and still saw in the game is fixed when you open the project. Save it and export your mod again
- Walls you add match the game's own ones around them: the same clean stone, still solid, and soft light that fits. Opening an older project offers to fix the ones in it
- Things you drag no longer slip through floors and walls, and small ones land on tables
- New pieces follow the mouse until you click, Shift+F brings the picked thing to you, Home and End take it up or down a floor
- The map opens with perspective and the controls of the Unreal editor. To get the basic controls back, click Perspective on top of the map and untick Unreal Controls
- Ctrl and a number saves the view you have, the number brings you back
- Check looks for mistakes in your changes, also before every export
- The map is about a third faster than in build 28.1
- Resizing its window is smoother, and the map is easier on the graphics card
- A report you can send when something doesn't look right in the game. It also checks the exported mod

### DAV
- Reshape Cloth Simulation in the mesh import window: small folds are evened out, and a mesh joined with another one usually works too
- Mesh export and import warn in a message when you picked the wrong skeleton and name the right one (thanks to flowersforthemachines)
- Voice files that closed the Editor when opened now open and play

### Bug fixes
- Exported mods no longer get values in the wrong places by chance (missing walls in DAI's Skyhold)
- A file that isn't a project no longer freezes the Editor when you open it
- Opening several textures or meshes quickly no longer closes the Editor
- Highlight in the Mesh tab marks the right section
- Removing assets from a bundle asks to save when you close the project
- InitFS Viewer: accents are kept, and a project with InitFS changes opens again
- Ctrl+Z in the BioWare string editor and the InitFS Viewer no longer brings back another line's text
- A string you typed without Update, or a value you were still typing when you closed the tab, is no longer lost
- List rows show the right numbers after Insert or Remove
- A bookmark folder with | or $ in its name no longer empties your bookmarks
- Exported and played sounds no longer miss 24 thousandths of a second right after their start (voice lines and music in DAI and DAV)
- Very loud effects no longer crackle in their loudest spots when played or exported
- 24-bit .wav files can be imported as sounds
- Importing a mod keeps assets this Editor can't read: locked, and back in your mod unchanged (Dead Space RE-ENGINEERED)
- DAV, Dead Space, NFS Unbound: importing a mod right after starting the Editor works
- DAV, Dead Space, NFS Unbound: assets from some other mod tools are read completely (23 in Dead Space RE-ENGINEERED)
- DAV, Dead Space, NFS Unbound: a "list of numbers" type is kept when saving
- Saving a mod no longer fails on an edit that needs a plugin this game doesn't load. It's left out with a warning
- Dead Space: atlas textures (flames, flares, light cookies) open, export and import (import untested in game)
- Textures without any alpha no longer look empty, and 13 Dead Space ones no longer fail to open
- Dead Space: models show their real colors in the 3D view, no more light and dark patches
- Autosave settings changed in Options apply right away instead of after a restart
- Autosave no longer fails for projects with { or } in their name or folder
- A maximized window no longer leaves an empty strip above the taskbar on a second monitor
- BioWare games: text you change after saving counts as unsaved again, so closing the Editor asks first
- A project that needs a missing plugin says which one, instead of "Value cannot be null"
- Removing an entry from a list no longer removes another entry with the same value
- Deleting an instance that is still in use shows a message instead of closing the Editor
- Duplicate no longer takes a name that is already in use, and a failed one leaves nothing behind
- Duplicate with Change Type can turn a texture, mesh, SVG image or sound into another kind of asset
- A DDS in a format the game doesn't have is refused, and the Log lists what works
- Opening an asset that is already open goes to its tab, and Revert closes all its tabs
- An error in a mesh or texture preview no longer closes the Editor, only that preview stops
- A model or texture whose data is missing opens with only its values and a message, it used to close the Editor
- DAI, MEA: importing a mod brings in its new models and textures whole. If your project has a mod like that already, import the mod again with "Replace my edits" ticked
- A failed sound import no longer undoes your earlier changes to that sound
- The 3D view of a model is no longer white on the light themes
- A model shows the textures you imported when you go back to its tab, not only after you open it again
- Switching quickly between tabs with a model no longer crashes the Editor
- The first model opened after a start no longer shows an empty 3D view now and then
- Reverting a change in a saved project counts as unsaved, so closing the Editor asks to save. The same for localized texts
- Importing a Binary File checks the file first. A damaged file or one that isn't an asset is refused, and a file of another type asks before it goes in
- An asset, resource, chunk or sound that can't be read shows a message instead of closing the Editor
- Manage ModData no longer closes the program when a file can't be deleted
- Typing "guid" or "type" in the View Instances filter no longer closes the Editor
- A bookmark's right-click menu works, and Ctrl+D closes all documents
- Plugin windows and icons follow the light themes

## 1.8

The Editor was not released in this version. These changes will be in the first Editor release.

### Thanks
- A huge thank you to flowersforthemachines and ɱετλτίκί. The Veilguard cloth fixes and the ghosting fix exist because they found the problems, sent projects and videos and tested build after build in game

### New
- DAI batch export: Export Folder... on a folder in the Data Explorer (tick more folders in the window, or the whole game; also Tools > Batch Export...), Export Selected... and Export With Textures... in the list. Meshes and textures on several threads (Slow storage box for hard drives, Faster mesh export box for quicker but bigger FBX files), skeletons picked from the mesh name, a log of anything skipped
- DAV: new Reshape Cloth Simulation tick box in the mesh import window. Tick it after you reshaped the cloth part of a cape, skirt or hair, and the cloth hangs and moves in its new shape and is no longer pulled back to the old one. Off by default and still being tested (first in-game tests by flowersforthemachines)
- Help > Guides: how-to guides inside the Editor that stay open next to your work. For Veilguard: editing cloth meshes, Naerys's guide to making a custom swap library, and links to Maze's library mods guide and Gabett's beginner's guide to the Editor. For games the sound import works on: replacing sounds and voice lines
- Import Project and File > Open also take old-format mods (.fbmod with an _01.archive file next to it), from early Frosty Editors or converted from a .daimod
- XML import: right-click an asset > Import, file type XML File (from Export), brings back an XML export you edited. A value it can't read stops it with the line number and nothing changes

### UI
- Own icon, the moon with a pencil badge, so it's easy to tell apart from the Mod Manager on the taskbar

### QoL
- Data Explorer: a Types picker (type "mesh" to narrow it, tick several; they show as tags), a plain "Name contains" box, AND/OR/NOT in any case and a ? help button
- After a search the tree opens down to every match ("Open folders to matches" turns it off), plus Expand all and Collapse all buttons
- Mesh export starts on Meters (a scale you picked before is kept)

### DAI
- Hair and other models from an imported .daimod keep the game's own chunks, so they no longer freeze the Black Emporium
- Import Project shows a "Show on All Mesh Quality" box next to hair from a mod that only replaces LOD0, the most detailed version. Ticked, every detail level gets LOD0, so the hair no longer vanishes below Mesh Quality Ultra. Experimental, only tested with a few hair mods so far, so feedback helps

### Bug fixes
- Exporting a 3D or array texture as an image no longer risks a crash
- Textures that can't be converted to an image now say so (batch export saves them as DDS)
- Check for Updates no longer offers Mod Manager releases
- A reopened project's mod category (Gameplay, for example) no longer shows as Custom in the export window (found by AdamRaichu)
- Exporting a mod no longer crashes on weapon difficulty tables and other plugin-saved assets from early projects or imported mods
- .daimod files are only mentioned when Dragon Age: Inquisition is loaded
- Replacing a sound with a longer one no longer crashes
- An imported sound matches the channels and sample rate of the track it replaces. The changed sound data is stored uncompressed like the game's own, which stops a replaced voice line from silencing the rest of its conversation (tested in DAI and MEA; import a sound again if it was imported with an older build)
- DAV: a mesh imports straight back from the FBX the Editor exported, without the "at least one UV channel" error
- Mesh export keeps the tangents of meshes that store them with the binormal sign (some DAV outfits came back black in the Editor and sparkling in game)
- DAV: cloth meshes (capes, skirts, hair with physics) no longer explode in game after a mesh import that adds or removes vertices (found by flowersforthemachines and ɱετλτίκί)
- DAV: a whole cloth material painted black in BlendWeights now leaves the cloth and follows the bones
- DAV: a duplicated cloth mesh keeps working cloth after a mesh import (found by flowersforthemachines and ɱετλτίκί)
- DAV: meshes changed in the Editor no longer blur, smear or fade in motion with FSR upscaling or frame generation on. Each material's depth copies now follow the shader it is linked to, which is what Replace Shaders used to break. New 'Depth Copies Follow The Shader Links' box in the import window, ticked by default, and Export Mod and Launch repair every mesh in the project, so an older project is put right by exporting it again. Help > Guides has a Veilguard guide, Fixing Blurry Outfits (found by ɱετλτίκί, tested by ɱετλτίκί and flowersforthemachines)
- Windows 11 24H2 and later: no more silent crash from a Windows taskbar bug
- The Autodesk FBX SDK is updated to 2020.3.12, with Autodesk's security fixes for harmful FBX files
- Mesh import takes LOD names like Body_Mat:LOD0 to LOD4 and ignores Blender's .001 endings, so a renamed duplicate no longer lands in the wrong LOD or stops the import, and the log names any object it left out (suggested by Padme4000). When parts or meshes in one .blend share a name, use the LOD0 names, since Blender turns a second lod.000 into lod.001
- DAV, Dead Space, NFS Unbound: saving no longer damages lists of small values (quest graphs, sound patches, animation curves)
- DAV, Dead Space, NFS Unbound: function hooks (ability damage effects, on-hit handlers, damage formulas) are no longer wiped on save
- DAV, Dead Space, NFS Unbound: an asset that can't be read completely shows a warning and is never saved with missing values
- Text with accents, curly quotes or long dashes is saved exactly as the game has it, on any PC
- DAV and NFS Unbound: terrain raster files no longer save a junk file name
- DAV: class info files can be saved again ("Could not find the type Pointer")
- XML and YAML export no longer write decimal commas on some language settings, and numbers keep all their digits (reported by sialivi)
- DAV, Dead Space and NFS Unbound: lists and links inside boxed values (fields that can hold any type) are kept when an asset is saved. They used to be lost or saved empty, or the asset couldn't be saved at all
- Saving right after typing a value (Ctrl+S or the File menu) no longer misses it
- Double-clicking the asset that was selected before New Project or Open works again without a restart
- Clicking away from a localized string box no longer changes its id when the text reads as a number
- DAV: another string id can be typed into a localized string box
- Opening a link inside a boxed value no longer closes the Editor. In DAV, Dead Space and NFS Unbound the link can be edited like any other. Editing a pasted boxed value no longer changes the one it was copied from

## 1.7.9

The Editor was not released in this version. These changes will be in the first Editor release.

### New
- Import Project and Import Folder (toolbar and File menu) bring the edits of other projects into the open one. Pick several projects or a whole folder of them, choose what comes over in one list, and your own edits are kept unless you tick them. Projects from early Frosty Editors import too
- Import Project also takes mods (.fbmod, and .daimod for DAI), and File > Open opens a mod as a new project. Its edits come in as normal edits you can change and export. Click a column title in the import list to sort it, and tick Fit Columns to size the columns to fit
- DAI and MEA: projects and mods are saved so Frosty 1.0.6 can open them. Turn on 'Always Save In The Newest Format' (Options > Editor) for the old way

### UI
- New name and icon: Universal Frosty Editor
- The top left logo is the new moon, in your theme's colors
- Options: every group starts folded once except Launch

### QoL
- DAI and DAV: 'Single Depth Section' is now 'Don't Fix Stretched Shadows' in the import window. Unticked is still the fix
- DAI and DAV: the import asks before skipping a fix. DAI also names the least used bones and tells you what to change in Blender when it can't fix an outfit
- Mesh import with the wrong skeleton gives a clear error instead of 'Index was out of range'
- Number boxes take sums such as 2*3+1
- Rotations show as X, Y, Z and no longer change when you edit a transform. Turn on 'Show Rotations As Yaw, Pitch, Roll' (Options > Editor) for the old way
- A mod export can be cancelled and no longer leaves a half written mod
- SubWorldData and Pathfinding assets can be duplicated
- The localized string list exports as UTF-8. Pick the UTF-16 file type in the save window for the old way
- Opening a .fbproject from Explorer loads its own game, and project files get their own icon
- Hold Shift while the Editor starts to pick another game when Remember Profile is on

### Performance
- The first start after a game update no longer hangs on 'Processing patch results'

### General
- Projects from the Dead Space and NFS Unbound Editor and other 1.0.7 based Editors open (limited testing)
- A project that can't be opened says why, and leaves what you had open alone

### DAI
- Imported outfits with too many bones no longer shoot out into spikes in game. Tick 'Don't Fix Exploding Outfits' in the import window for the old way
- With no room to split an outfit, the import offers to move the weights of its least used bones onto the bones next to them. It names them and asks first
- The DAI import settings only show when DAI is loaded
- .daimods with a configuration script are refused. Install them with the Mod Manager
- Imported textures keep the game's own chunk and stay whole, like DAI Mod Manager. Older projects are fixed when opened
- Mesh export and import pick the skeleton from the mesh's name. Untick 'Pick Skeleton From Mesh Name' (Options > Mesh Options) for the old way

### DAV
- Connections show names such as Out and OnFocus again instead of numbers

### Star Wars Battlefront (2015)
- Opening an UnlockDataCollection asset no longer crashes (untested)

### SWBF2
- The Editor no longer crashes the second time the game is loaded
- Saving a project no longer crashes

### Bug fixes
- Bundles added by one project no longer stay for the next one
- Sounds made of several segments play right
- Importing a localized string list only changes the strings you edited
- The mesh viewer's camera works right after saving with Ctrl+S
- The Bundle Editor no longer crashes on cloth assets in DAI and other older games
- Duplicate now works on cloth assets in DAI and other older games
- Duplicate now works on pathfinding assets in DAI and other older games
- Exporting a VersionData asset as text no longer crashes in older games (untested)
- Find & Replace in the mesh variation database no longer crashes on shaders in DAI and MEA

## 1.7.8

The Editor was not released in this version. These changes will be in the first Editor release.

### UI
- The Editor follows the Theme option and gets the four Dragon Age themes
- Much less ghosting when resizing a window from the left or top. Turn off 'Smooth Window Resize' (Options > Interface) to go back

### QoL
- The mesh import window describes the setting you click
- Expand All and Collapse All buttons in Options

### General
- The Editor shares its settings with the Mod Manager: Launch, Mods & ModData, Logging, Interface, Performance, Updates and the game pages. Turn off 'Share Settings With Mod Manager' (Options > Editor) to go back
- Editor changes now have their own notes

### DAI
- Imported outfit meshes no longer cast long, stretched shadows in game. Tick 'Single Depth Section' in the import window for the old way
- Textures in mods exported from the Editor were black with rainbow patches in game. Fixed
- A mesh exported by the Editor can be imported straight back

### Bug fixes
- Projects made with the 1.0.6.x Editor that have meshes or textures in them open again
- A project that can't be read stops with an error instead of loading forever
- Settings changed in an older Frosty Editor are no longer undone

## 1.7.7.1

The Editor was not released in this version. These changes will be in the first Editor release.

### UI
- The Options window can be resized
- Discord links are back on the start page and in the About window

### Performance
- DAI, MEA and SWBF2: saving is much faster

### General
- Plugins made for Frosty 1.0.6.x load again (some may still fail)

### SWBF2
- The Editor still shows the 'Untested Profile' message (editing SWBF2 is untested)

### Bug fixes
- Editor: saved projects open with their edits again, including projects from Frosty 1.0.6.3
- DAI, MEA and SWBF2: the last value in some lists is no longer zeroed when the Editor saves or a plugin merges mods

## 1.7.6

The Editor was not released in this version. These changes will be in the first Editor release.

### UI
- 'Print Log' is now called 'ModData Build Log'
- The Editor gets the new Dark look

### QoL
- Launching offers to end a game stuck in the background

## 1.7.5

The Editor was not released in this version. These changes will be in the first Editor release.

### UI
- The window shown while mods are applied now shows each step

### Bug fixes
- A plugin that fails at launch no longer closes the Editor

## 1.7

The Editor was not released in this version. These changes will be in the first Editor release.

### General
- Built on J-Lyt's Veilguard Frosty, and the version is now 1.7
