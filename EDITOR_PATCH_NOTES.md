# Frosty Editor patch notes

Editor notes for three Frosty programs, each with its own version numbers, newest first:

1. [Frosty by Tall Bear](#1-frosty-by-tall-bear): v1.8.3, v1.8.2, v1.8.1, v1.8, v1.7.9.1, v1.7.9, v1.7.8, v1.7.7.2, v1.7.7.1, v1.7.6, v1.7.5, v1.7.4, v1.7.3, v1.7.2, v1.7.1, v1.7 and v1.0.6.4-dai.1
2. [J-Lyt's Frosty](#2-j-lyts-frosty): v1.0.7 builds
3. [Original Frosty Toolsuite](#3-original-frosty-toolsuite): v1.0.0 to v1.0.6.4

Frosty by Tall Bear is built on J-Lyt's Frosty, which is built on the original Frosty Toolsuite. The short version is in [EDITOR_QUICK_NOTES.md](EDITOR_QUICK_NOTES.md), and the full detail behind each change is in [docs/EDITOR_CHANGELOG.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/docs/EDITOR_CHANGELOG.md) on GitHub.

Mod Manager changes, and changes the two programs share, are in [PATCH_NOTES.md](https://github.com/dduttonnc/FrostyToolsuite/blob/main/PATCH_NOTES.md) on GitHub.

# 1. Frosty by Tall Bear

Frosty Editor changes. Changes it shares with the Mod Manager (game support, cache, applying mods, launching) are in PATCH_NOTES.md. https://github.com/dduttonnc/FrostyToolsuite

Not released yet
--------
The Editor has not been released yet. The changes below will be in the first Editor release.

New:
- Editor: a second layout, Unreal (Themes > UI Layout), that works like the Unreal Editor. The assets are along the bottom, the values of the open one on the right, and everything is a panel you can move. It does all the Original layout does. Original stays the default and works as before, and you can switch at any time without a restart
- Editor (Unreal layout): drag a panel by its tab beside another one, into its row of tabs or out into its own window, also on another monitor. Window > Every Panel in Its Own Window spreads them all out, and Everything Back in One Window undoes it. The Content Browser, the open asset and Details stay on the monitor the Editor is on, from left to right, and the panels that help go to the others. They make room when the Scenery Editor opens there and come back when it closes. Your arrangement is there again at the next start, one for each set of monitors. When a monitor is switched off, its panels move to the others, and they go back when it is on again
- Editor (Unreal layout): drop a tab onto another floating panel and the two share one window. Floating panels also snap to each other and to the edges of the monitor, and an outline shows where a dragged tab will land. Snap and Match the Size (Layout > Snap Floating Panels) also gives it the height or the width of its neighbor. While you drag, Shift matches the size just once and Alt places it freely
- Editor (Unreal layout): drag a floating panel to the edge of the monitor or between two others and a blue area shows where it goes. When you let go, it takes that place and the others move over and resize. Pull the border between two panels and both change. With Snap and Match the Size, a panel now also stops at the next one on every side. Alt leaves the other panels alone
- Editor (Unreal layout): Layout at the bottom right has five ready-made arrangements and Save This Layout for your own. A saved one comes back as it was, in one window or spread over your monitors. Use This at Every Start makes the Editor open with it, and Options > Layout and Theme > Start With has the same choice. Reset Layout puts the panels back to how the picked one had them
- Editor (Unreal layout): the Content Browser takes the place of the Data Explorer. It shows the assets as tiles or as a list you can sort, with two or three sets of columns side by side when there is room. It goes through subfolders, has back and forward, and buttons for the most common types. The Content Browser button at the bottom left hides it and brings it back. Ctrl+Space jumps to its search, also when it's closed
- Editor (Unreal layout): the tiles of the Content Browser show the textures and the models themselves, the models in color (some games leave a few of them gray). The pictures are made in the background while you scroll, and what you import or edit gets a new one. Those of the models are kept in the Caches folder, up to 1 GB, so they are there right away after a restart. Options > Interface > Pictures on the Tiles turns them off
- Editor (Unreal layout): My Changes lists everything your project changes in one panel, with what is different about each: the texture, the mesh, the properties, the bundles and so on. Texts, InitFS files and chunks are in it too. A double-click opens an asset, and Compare opens it with the game's version next to yours. Revert works for one row or for all the ones you pick. You can filter and sort the list or see only what isn't saved yet. The count at the bottom left opens it
- Editor (Unreal layout): Find Anything, with Ctrl+P or the box at the top, looks through everything at once: assets, folders, open tabs, panels, menu entries, tools, guides, recent projects and every option. Type a part of the name, pick with the arrow keys and press Enter. Ctrl+Enter shows an asset in the Content Browser, and an option opens Options right at that place. type:, NOT, OR and contains: work as in the Content Browser. With nothing typed it lists what you used last
- Editor (Unreal layout): drag a file from Windows onto an asset to import it: onto its tile, its row in My Changes, its tab or the open view. A frame shows which asset gets the file, or which kinds of files it takes. Textures, models, sounds, Lua scripts and everything else with an import can do it, and most assets take an .xml or .bin made with Export. A sound with more than one track wants the file on the track. Drop a project or mod anywhere to open it, or hold Ctrl to import it into the open project
- Editor: Undo and Redo for the whole project, with Ctrl+Z and Ctrl+Y (or Ctrl+Shift+Z): values, imports, reverts, duplicates, bundles, texts and whole projects you import. Every change is one step with a name, back to the moment you opened the project. An import that shows several windows is still one step. In a box you are typing in, Ctrl+Z takes back the typing first. The Lua script box does that too, until you compile. The Scenery Editor keeps its own Undo
- Editor (Unreal layout): an Edit menu that says what Undo and Redo would do next, and an Undo History panel with every step. Click one to go back or forward to it
- Editor: a Themes menu with every theme and both UI layouts, as in the Mod Manager. The current ones have a check mark, and a click changes them right away
- Editor: the Home page shows What's New for the Editor and the Scenery Editor. All Changes opens the change log that used to be there
- Editor: a few questions at the first start, such as which layout you want and whether the panels should go into windows of their own. One tick skips all of it, every page has a Skip, and Help > First Start Setup opens it again
- Editor: guided tours that show you around, one each for the Editor, the 3D viewer, the Bundle Editor, the Scenery Editor (Dragon Age: Inquisition) and, in the Unreal layout, windows and monitors. The part a tour is about stays bright, a small card says what it does, and you can try it right there. Start them on the last page of First Start Setup or any time under Help > Guided Tours, and stop with End Tour or Esc
- Editor: a new Load Profile window with Split View and Shelves, the two layouts the Mod Manager has. Search and sort your games, put them into categories of your own, and drag them into the order you like. It takes your categories over from the Mod Manager the first time. The recent projects of a game are listed beside it, and a click on one loads the game and opens it. The game you used last is picked already, so Enter is enough. Pick Original under Layout for the window from before
- Editor: a sound player with a bar to click or drag to any place, skip back and forward, volume and the time. Space pauses, the arrow keys skip, and a click on the wave form jumps to that place. When you unplug your headphones, Play goes on with the speaker Windows uses then. It works in both layouts
- Editor: batch export (Dragon Age: Inquisition) also exports sounds and EBX, both unticked to start. Sounds: one WAV per track, numbered like the tracks in the sound editor. Voice lines come in the language picked in the Editor's options, or English when its voices aren't installed. A box exports every installed language, and Export Selected takes every sound you picked. EBX: the data of every asset in the ticked folders as BIN, XML or YAML. BIN and XML can be imported back, YAML can't
- Editor: batch export for Dragon Age: The Veilguard, meshes and textures: a folder, the whole game or what you select in the list. You don't have to pick skeletons: each mesh gets the one with the same bones as in the game. Head and body meshes come out the same as when you export them one by one, so heads still look distorted. 8 meshes where the skeleton isn't certain (cannons and a few prototypes) come out as shape only. 51 low-detail crowd copies (swarm) of characters, weapons and tools are skipped, because the Editor can't read them yet. The log lists all of those, and meshes in your project that were imported with another skeleton. Export With Textures takes the textures of a mesh's own materials, not the ones only another color of it uses
- Editor (Veilguard): music, effects, ambient sounds and voice lines can be replaced and exported. Open the sound, right-click a track and pick Import (.wav or .mp3) or Export. Every track opens now, voice lines too. Your file is converted to the channels and sample rate of the track. Most music has 4 channels, and a mono or stereo file plays from the front speakers of those. The main menu music has an intro before its loop: the loop starts where it did, or at the loop point saved in your .wav. Mods with replaced sounds don't need DEX
- Editor (Veilguard): batch export also does sounds, one WAV per track, with voice lines in the Editor's language or in every installed language
- Editor (Veilguard): strand hair can be exported, changed in a 3D program and put back. In the Unreal layout its tile shows the normal mesh of the same hair, so you can see which hair is which (the few hairs that don't have one keep the plain icon). Right-click a hair's strand asset (its name ends in _strand), pick Export and USD Curves, and open the file in Blender 4 or newer, where it shows up as hair curves. Move, comb, cut or delete strands, export from Blender as USD (.usdc and .usda both work), then pick Import on the same asset. The hair keeps its movement in the game. Loose hair that you make much longer also gets heavier and calmer, like the game's own long hair. If you set its mass, friction, damping, lift, drag or wind yourself, your value stays. Strands you add yourself are left out, and roots have to stay where they are on the head. If the Blender scene also has an unchanged copy of the same hair, delete it or export with Selection Only. When you put a hair into a beard's files, import the strands into the hair itself, and both change. OBJ export is there too, for a look at the lines
- Editor: warnings against asset and mod theft, in the same red on every theme. The box on the Home Page and the Import window say we don't condone it, and a message before your first import (Import Project, Import Folder or opening a mod) asks you to only use your own work or work you have permission to use. The message is shown once
- Editor: a message at every start says this Editor is only for testing and to never work with an original project, only a copy. "Don't show this again" turns it off for every game. A note about a plugin that wasn't loaded goes in the same message, so you don't get two
- Editor: mod creators can keep a mod they export from being imported again. Tick "Don't let this Editor import this mod" in the Export Mod window, and this Editor never imports or opens that mod, not even for you, so keep your project file. Import Project shows such a mod greyed out, with a red note that its creator turned off importing. The box is off by default. "Don't Let This Editor Import My Mods" (Options > Mod Settings) starts it ticked for every export. The mod works as before in the Mod Manager, older versions included. It is a request this Editor follows, not a lock, and other programs can still open the mod. It only counts for mods exported with the box ticked, so a mod you already published has to be exported and uploaded again
- Editor and Mod Manager: a shared folder for the cache files (Options > Performance > Shared Cache Folder, or in the First Start Setup), off by default. Pick a folder once, and every Editor and Mod Manager that has this option uses the same files, also a new version you put in a folder of its own. It counts from the next start. When two of them start at the same time, the second one waits until the first is done with the cache

UI:
- Editor (Unreal layout): every viewer and tool got a look of its own there: meshes, textures, sounds, conversations, scripts, both string editors, the Bundle Editor, Chunk/Res Editor, InitFS Viewer, Type Explorer and Animation Editor. The small windows (Options, Import, Export and questions) match them
- Editor (Unreal layout): the Bundle Editor has its three steps side by side: pick bundles, tick assets, add or remove. The buttons say how many assets and bundles they work on
- Editor (Unreal layout): the two string editors show each text open for typing, with no Edit window. What you typed counts as soon as you go somewhere else, and Revert brings back the game's text
- Editor (Unreal layout): a conversation is one list with the speakers in color and a search for a speaker or a line
- Editor (Unreal layout): the mouse wheel zooms into a texture, a drag moves it, and Fit shows all of it again
- Editor: textures with one channel (BC4, L8 and the like) show in gray and not in red, and a Grayscale button in the texture view shows every texture that way. Exports stay the same
- Editor: Compare in the texture view and in the 3D view of a model puts the game's version next to yours, with a line you can drag between them. Both have the same camera, light and zoom, and a label says how big each one is. The button works once the texture, the model, its look or one of its textures is changed
- Editor (Unreal layout): a box over the 3D view of a mesh lists the camera controls. Close it with the ×, and Show > Camera Controls brings it back
- Editor (Unreal layout): Output Log has colors, a search and buttons for only the warnings or only the errors
- Editor: Options has its groups on the left and a search. The Original layout gets the new Options window too. No one should be assaulted by that hot mess
- Editor: the window at the start shows every step with its time, like the Mod Manager's, and what each CPU thread works on while the cache is built and the game is indexed. Simple under Options > Layout and Theme > Progress View brings the one line back
- Editor (Unreal layout): it starts with a dark theme of its own and works with every other one. The Original layout keeps the theme you had

QoL:
- Editor (Unreal layout): bookmark many assets at once with Ctrl+B, sort them into folders, and find them in the Content Browser and in a panel of their own
- Editor (Unreal layout): assets you open to look around share one tab, with its name in italics, so the Editor doesn't fill up with tabs. A click on its pin keeps it, and another click makes it the shared tab again. It also stays when you change something in it or double-click it. Middle-click an asset, or pick Open in New Tab in its right-click menu, and it gets a tab of its own. Options > Interface > One Preview Tab turns all this off, or on for the Original layout
- Editor: the back and forward buttons of your mouse bring back the files you looked at before, also when their tab is closed by now. Over the Content Browser they go through its folders and searches
- Editor (Unreal layout): click into the search of the Content Browser to see your last searches, as long as the Editor stays open. Find Anything lists its own too
- Editor: the edges and corners of its windows are easier to grab, floating panels too. A scroll bar or button right at the edge still works as before
- Editor: tooltips change as soon as the mouse is over the next button. On newer Windows the first one stayed until the mouse stopped or was far enough away
- Editor: right-click a tab to close the others, the unchanged ones or all of them. Reopen Closed Tab (Ctrl+Shift+T) brings the last one back
- Editor: Enter opens the asset you picked in the Data Explorer or the Content Browser
- Editor (Unreal layout): Revert asks first and says what goes away
- Editor (Unreal layout): the Content Browser and My Changes both highlight the asset in the front tab if they show it, so it's clear which one you are working on. Your folder and your search stay as they are
- Editor: "Open folders to matches" also works for Show Only Modified, and for Changed by your project in the Unreal layout. All folders open down to the assets you changed
- Editor (Unreal layout): Enter takes over a value you typed under Details. Going to another tab, saving or closing the tab does that too
- Editor (Unreal layout): Chunk/Res Editor: Export and Import also work with nothing picked and ask for the file or the ID then, and every column can be sorted
- Editor (Unreal layout): Esc closes the small windows, and they open in the middle of the Editor
- Editor: in the 3D view of a model, Alt + left drag turns around it, as in the Unreal Editor. F puts the whole model in view from the side you look at, and Home goes back to the first view. The mouse wheel goes closer in small steps and no longer flies past the model
- Editor: the camera in the 3D view of a model flies at a speed that fits the size of the model. It was the same for all of them, so small ones were gone in no time. Pick 0.25x to 4x, or turn the mouse wheel while you hold the right button. The next model you open keeps that speed
- Editor: lists filter while you type in View Instances, the type picker and the skeleton picker, with no Enter needed
- Editor: when a mesh import has warnings, a message lists them when it's done, a wrong skeleton first. Until now they were only in the Log window, where they were easy to miss. A clean import shows nothing. "Don't show this again" turns it off, and Show Import Warnings (Options > Mesh Options) turns it back on. An import that fails says why in a message too. In Veilguard the message also tells you when the game has a strand version of the hair you imported, since the game draws that one instead of your mesh while Strand Hair is on in its settings. That line comes up once per hair until you close the Editor (thanks to flowersforthemachines)
- Editor: old plugins the Editor has replaced with its own feature are no longer loaded, since they can slow it down or crash it. For now that's Project Merger (use File > Import Project...) and EBX XML Import (use right-click > Import, XML File). A message names each one the first time it's found and the Log window says it at every start. The files are left alone, so you can take them out of the Plugins folder yourself
- Editor: the option 'Set as Default Installation' is now called 'Open .fbproject Files With This Editor' (Options > Editor). The box shows which program Windows really uses, so it is clear when another program or another copy of Frosty opens the files, and turning it off undoes it. Windows may ask once after you turn it on. Pick this Editor and Always
- Editor: the window opens where it was last time, on the same monitor, at the same size and maximized or not. If that place is no longer on a screen it opens maximized on the main one, as before
- Editor: the log is saved to the Logs folder at every start, like in the Mod Manager, and has the time of every step of the start, so it's easy to see what was slow
- Editor: Expand All and Collapse All buttons beside the filter of an asset's properties. Right-click a row to do the same for that row and everything in it. One click opens up to 3000 rows so big assets don't freeze the Editor, and the next click opens more. Lists with more than 3000 entries stay closed until you open them yourself
- Editor: a small × at the right edge of the Data Explorer's filter box and its "Name contains" box clears the box
- Editor (DAI): the skeleton is also picked by itself for longbows, Bianca, Isabela's bow and the wide Orlesian dresses, in the export and import windows and in batch export
- Editor (DAI): batch export no longer skips skinned meshes with no known skeleton (creatures, trees, the combat heads of the followers and a few others). They come out as shape only, with no skeleton or weights, and the log lists them

Performance:
- Editor: the first start with a game is faster. It builds the cache like the Mod Manager does now, and the indexing after it uses the whole processor
- Editor: later starts are faster too, since the cache is read in bigger pieces
- Editor: its cache file is the same as the Mod Manager's now, so with the shared folder only one of them has to build it. The Editor then only adds its index. The cache of an older Editor still works
- Editor: folders with thousands of assets no longer freeze the Editor when you click them, leave them or edit an asset in them. The Data Explorer only draws the rows you can see now, and so do the lists on the References tab
- Editor (DAI): the tab with the delay loaded bundles opens quickly, since it only draws the rows you can see
- Editor (Unreal layout): the Content Browser can show all assets of a game at once, also the 834,654 of Veilguard
- Editor (Veilguard, Dead Space): assets are read faster, which you notice most where the Editor needs many of them at once
- Editor: no bright blue area at the edge of a window any more while you resize it with a model or a texture open
- Editor: a closed texture tab no longer stays in memory

Scenery Editor (SE Build 29):
- A new window for Skyhold in Dragon Age: Inquisition (View > Scenery Editor), experimental. It stays open beside the Editor, also on a second screen, opens where you left it, and has the Editor's menus and icons. Its build number is in both title bars, since it gets new builds more often than the Editor
- Work on a copy of your project. Adding, hiding and moving things is tested in game, story steps from this window aren't yet
- The Scene list has the rooms and everything in them, with an eye beside each thing to hide it or bring it back. The search above it also finds a thing in all rooms, and Changes only leaves what your project changes. What you picked is under Details, right below
- The Catalog beside it works like the Data Explorer: it finds a model, lists every place it stands at and adds it to the room you're in
- You can add, move, copy or remove a piece, and pick the story step it shows up or goes away at. A new piece follows the mouse until you click where it goes, and Escape takes it away again
- The window to choose a model sorts them into groups like Furniture or Walls and Pillars. It keeps the ones you used last and shows how big each one is
- The Story list on the map shows Skyhold at each step of the story. With Change at this step ticked, what you hide, move, copy or add there counts from that step on, and before it everything stays as it was. Untick it to only look. The map says Edit Mode or Preview Mode, so you know which one it is
- Story steps that somebody wired by hand in a project can be read and changed too, and the window says when a thing also depends on something else, like a romance
- Click one of the game's own things in the list or on the map to hide it, always or from a story step on, or to move it somewhere else. Both can be put back. Copy also works for the game's own things
- Loose things like barrels, chairs, trees and bushes can be hidden and moved too, trees and bushes just can't have a story step, and the window tells you when you try. What the game ties to a scene, a door or a note stays locked, and the window says so
- The game only loads a room's things near that room, so a thing you move far away goes into the files of a room that is loaded there, and the window tells you
- Walls you add, copy or move look like the game's own ones around them now. They get the same clean stone and are still solid, where they had moss and rough stone in the game before. Clean look under Details turns it off for one of them, and a few rooms can't have it. When you open or import a project or mod made with an older build, a message offers to do the same for what is already in it
- The soft light of added things fits too, by day and by night. The game stores the light of its own walls, floors and pillars in pictures. Every mod you export has room of its own in there for the ones you added, filled with what the game has right beside them. Most props have no light stored that way and get light that fits their surroundings. Your project stays as it is. Fit the Light of Added Things, behind the gear above the Scene list, turns that off. All of Skyhold's soft light is in the same few files, so when two mods change them the one that wins in the Mod Manager counts, and walls and floors added by the other one can be too dark. A mod with added walls gets about 8 MB bigger
- A thing you drag, copy or add with perspective no longer slips through the floor or a wall, also when you look at it from close to the floor. Walls stop it, and it goes onto the floor you see under the mouse
- Things hidden with a build before 28.1 could still show up in the game. That's fixed. A project or mod made with one is fixed when you open or import it, and a message tells you. Save the project and export your mod again
- Changes count right away and get a star until you save the project, and each one can be undone. The arrow next to Undo and Redo lists the steps, and a click on one goes back or forward to it
- Check looks for mistakes in your changes: the same model twice in one spot, things that won't show in the game where they stand, models a room doesn't have and rooms with missing parts. A click takes you there. Export to Mod does the same check, tells you once what it found and whether that does any harm in the game, and you can always export anyway
- A map shows the rooms with the real shapes of their models. It opens with perspective, and you can fly anywhere in the castle, also through walls and the ground. The room you fly into is picked by itself, unless you turn that off
- It shows one floor at a time or all of them. The floors go from the lake and the army camp in the valley up to the mountains, in groups you can fold
- The ground is on it too, with grass, dirt, cobbles, snow and rock, and so are the mountains, the glacier and the frozen lake
- From Above is the old way to look at the map. It's marked as deprecated, always has the basic controls and will be removed one day
- W, A, S, D or the arrow keys move the map as fast as you set it, the field of view has a slider, and the directions of the mouse can be inverted. Climb Offset sets how fast you go up or down when you fly with the camera tilted
- Ctrl and a number from 1 to 9 saves the view you have, and the number alone brings you back to it. Ctrl+G goes to a spot when you know its X, Y and Z, and Copy This Spot in the right-click menu gives you those of any place
- The models have the game's textures, from Low to Fade Touched or none at all. The ground and the mountains load much faster now, and the map stays smoother meanwhile. Drawing the map and reading the rooms take about a third less time than in build 28.1
- Resizing the window with the map open is smoother, and the map shows up a little sooner. It also asks less of the graphics card, most of all when you look at the castle from far away
- Click a thing to pick it, then drag it (a floor or a wall with Ctrl held down) or press Move It. It stays on the floor or the ground under it, or keeps its height with Stick to Floor off, and W, A, S, D take it along while you fly. Small things also land on tables and shelves, which you can turn off in the same list
- With Shift held down it goes up and down instead, Ctrl with the mouse wheel turns it, and F puts it on the floor. A box shows these controls while you drag
- The picked thing has arrows, rings and squares to move, turn and resize it, and the keys are the ones of the Unreal editor. The button beside them says World when the arrows follow the map and Local when they follow the thing itself
- If you like the basic controls better, click Perspective on top of the map and untick Unreal Controls. They are here to stay
- Shift+F brings the picked thing to the floor in front of you. Home and End take it up or down to the next floor, or exactly 4 m when Stick to Floor is off. The right-click menu has all of that too
- A box on the map lists what the keys and the mouse do
- A right click opens a menu that also lists everything under the mouse and can add a new piece right there
- A small table on the map shows how fast it is drawn, and SceneryEditorSpeed.log in the Editor's folder keeps those numbers
- After each export of a mod with changes in Skyhold there is a report in the Editor's Logs folder. It lists what you hid, moved and added, which file it's in and whether it's really in the mod, and a message tells you when something is missing. Help > Scenery Editor Report makes one without an export. When something doesn't look right in the game, send it to whoever helps you

DAV:
- Editor: Reshape Cloth Simulation in the mesh import window: a mesh that would fold or overstretch the cloth in a few spots no longer stops the whole reshape. Those spots are evened out with the cloth around them, and the log says how many and by how much. A mesh joined with another one, like a hair with a second hair added, is followed too, as long as at least half of the game's mesh is still in it, with its vertices in the game's order. If you added a copy of one of the mesh's own parts, the import can't always tell which one is the game's and may leave the simulation alone
- Editor: mesh export and import warn when the skeleton you picked isn't the one the game uses for that mesh, and name the right one. Most player hair is on WRAP_skeleton and companion hair and human bodies are on RGZ_skeleton. With the wrong one the bones in the FBX have the wrong names, and joining that mesh with one from another skeleton can pull parts of it into long spikes in game. The import also says when parts of the FBX follow bones the game doesn't have for that mesh, and stops when the FBX uses a bone the picked skeleton doesn't have. After a single export the warning also comes up in a message, which Show Export Warnings (Options > Mesh Options) turns off (thanks to flowersforthemachines for the project that showed it)
- Editor: voice files that closed the Editor when opened now open and play

Bug Fixes:
- Editor: an exported mod could have the values of some assets in the wrong places. It happened by chance and depended on what was open before. In Dragon Age: Inquisition, Skyhold lost most of its walls that way. A project saved with the fault is fine, but the mod has to be exported again
- Editor: opening a file that isn't a Frosty project, or one that is badly damaged, froze the Editor. A message says so now, and what you had open stays
- Editor: exported and played sounds no longer miss 24 thousandths of a second right after their start. Voice lines and music in Dragon Age: Inquisition and Veilguard had that gap
- Editor: very loud effects no longer crackle in their loudest spots when played or exported
- Editor: 24-bit .wav files, and others with the newer kind of header, can be imported as sounds
- Editor (Dead Space): atlas textures, such as the flames and flares, open, export, import and duplicate. They failed with "Object reference not set". Light cookies need a BC6H DDS to import, the others DXT5 (import untested in game)
- Editor: textures without any alpha open with the A button off. They looked empty, as if they didn't open
- Editor (Dead Space): 13 textures with rare pixel formats, such as SplatMatte_01 and the VAT ones of some effects, show and export. They failed with "The parameter is incorrect"
- Editor (Dead Space): the 3D view shows models with their real colors. Most used to be gray or had light and dark patches. Walls, floors and props get their paint too. Decals on top of them, dirt and wear are not drawn, and eyelashes and the clear layer over the eyes start hidden (turn them on in the Mesh tab)
- Editor: importing a mod keeps the assets this Editor can't read, like ones with a type the game's SDK doesn't have or a text table saved by a plugin that isn't loaded for the game. They are locked: you can't edit them, opening one of the game's assets shows the game's own version, read-only, and exporting your mod writes the imported mod's version back unchanged. Revert it to edit the game's version instead. An asset stays locked until you revert it or import the mod again, also after an SDK update. Asset edits a plugin saved in its own mod format (localization tables of some games) are still left out. Before, the first one stopped the whole import (Dead Space RE-ENGINEERED). Other Editors open the project without its locked assets, and saving it there drops them. Importing a project still leaves out assets it can't read, with a line in the log
- Editor (Veilguard, Dead Space, NFS Unbound): importing a mod right after starting the Editor no longer fails with "Object reference not set"
- Editor (Veilguard, Dead Space, NFS Unbound): an asset with an empty text stored as 0, the way some mod tools write it, is read completely. The reader stopped at it, so the rest of that object kept default values (23 assets of Dead Space RE-ENGINEERED)
- Editor (Veilguard, Dead Space, NFS Unbound): a type value that means "list of numbers" stays a list when the asset is saved. It turned into a single number before, for example in the player health and stasis meters of Dead Space
- Editor: saving a mod no longer fails with "Value cannot be null" when the project holds an edit that only a plugin can save and this game doesn't load that plugin, like the text table of Dead Space RE-ENGINEERED. The edit is left out with a warning
- Editor: importing or opening a mod that wasn't downloaded completely could freeze the Editor or bring in empty data. A message now says the file is damaged, and nothing is imported
- Editor: File > Open on a mod that can't be imported (damaged, or for another game) closed the open project first. It stays open now
- Editor: autosave settings changed in Options (on or off, minutes, folder) only counted after a restart, so autosave could be off while the box was ticked. They apply right away now and the Log window says what autosave does
- Editor: autosave failed every time for a project with { or } in its name or autosave folder
- Mod Manager and Editor: on the Original theme the tick beside the picked entry of a menu was too dark to see
- Mod Manager and Editor: a maximized window left an empty strip as high as the taskbar on a second monitor with its own taskbar. It fills the screen now, like on the main monitor
- Editor: exporting an asset as BIN no longer crashes when only another asset linked to it was edited
- Editor: an asset duplicated as another type can be exported as XML and YAML now
- Editor: changes to localized strings (BioWare games) made after saving or opening a project count as unsaved again. The Editor used to close without asking, and they were lost
- Editor: a project that needs a plugin you don't have still can't be opened, but the message names the asset and the plugin instead of "Value cannot be null"
- Editor: removing an entry from a list in an asset removes the one you clicked. It used to remove the first entry with the same value
- Editor: Compile in a compiled Lua script keeps the text you typed when there is a mistake in it. It put the old code back
- Editor: deleting an instance that is still linked no longer closes the Editor. A message names what uses it. Instances that only link to each other can go together
- Editor: in a read-only tab (Open Unmodified), View Instances no longer lets you delete, rename or duplicate instances. That replaced your own edits of the asset
- Editor: Duplicate no longer accepts the name of an asset that already exists. A duplicate that fails leaves nothing half-made in the project, and the Log says why
- Editor: Duplicate with Change Type can turn a texture, mesh, SVG image or sound into another kind of asset. Sounds with a language that isn't installed can be duplicated too
- Editor: reverting a duplicated level no longer throws away your edits to the original. Levels you duplicated with an earlier Editor still do that
- Editor: a DDS in a pixel format the game doesn't have is refused instead of leaving a broken texture. The Log lists the formats you can use
- Editor (Inquisition): a DXT1 texture imported onto a normal map is saved with the right format
- Editor: textures in the BC2 and D16 formats export as a DDS that other programs can open
- Editor: opening an asset that is already open always goes to its tab. Sometimes a second tab opened, and the two overwrote each other's edits
- Editor: Revert closes every tab of the asset, and importing a .bin or a legacy file closes its open tab, so the old values in the tab can't undo it
- Editor: an error in a mesh, texture or atlas preview no longer closes the Editor without a message. Only that preview stops, and the Log says why
- Editor: a mesh still shows up when you switch to another tab while it loads. The preview used to stay empty until you opened the asset again
- Editor: Additional Meshes stay in the mesh preview, and in its export, after you import the main mesh. They used to vanish while the list still showed them
- Editor: the first model you open after a start is lit like every later one. It used to be much too dark, with black shadows
- Editor: an error in background work shows the crash window and saves a copy of your project. The Editor used to just close
- Editor: a sound import that fails no longer throws away your earlier changes to that sound, or a sound you duplicated
- Editor: the 3D view of a model is no longer white on the light themes
- Editor: a model shows the textures you imported when you go back to its tab. It kept the old ones until you closed the tab and opened it again
- Editor: an sRGB texture imported over one that isn't sRGB shows with the right brightness at once. It was too dark until you opened the texture again
- Editor: switching quickly between tabs with a model no longer crashes the Editor
- Editor: the first model opened after a start no longer shows an empty 3D view now and then
- Editor: reverting a change in a saved project counts as unsaved, so closing the Editor asks to save. The same for localized texts
- Editor: importing a Binary File checks the file first. A damaged file or one that isn't an asset is refused, and a file of another type asks before it goes in
- Editor: an asset, resource, chunk or sound that can't be read shows a message instead of closing the Editor
- Editor: opening a model or texture whose data is missing no longer closes the Editor. It opens with only its values, and a message says so
- Editor: a model with variations that your project adds no longer closes the Editor when you had another project open before
- Editor (Battlefront II): an object variation whose model or shader blocks are missing no longer closes the Editor
- Editor: importing a mod in the format of Frosty 1.0.6, which all Inquisition and Andromeda mods have, brings in its new models and textures whole. Only their values came in, and opening one closed the Editor. If your project has a mod like that already, import the mod again with "Replace my edits with the imported ones" ticked
- Editor: Manage ModData no longer closes the program when a file can't be deleted
- Editor: typing "guid" or "type" in the View Instances filter no longer closes the Editor
- Editor: Refresh MeshVariations and Refresh Root Instance Entries really rebuild their cache, so they take longer now
- Editor: the Bundles tab shows the selected asset the first time it is opened
- Editor: Type Explorer selects with the first click and keeps its filter
- Editor: a bookmark's right-click menu works, and Ctrl+D closes all documents
- Editor: plugin windows and icons follow the light themes
- Editor: Extract Materials writes a file other programs can read
- Editor: Export EBX to XML works on a PC with 1 or 2 processor threads
- Editor: if a project was closed right after a revert, the old change may still be in it. Revert it again and save
- Editor: opening several textures or meshes quickly one after the other no longer closes the Editor
- Editor: Highlight in the Mesh tab marks the section you picked, also when parts of the mesh are hidden or other meshes are shown with it
- Editor: removing assets from a bundle counts as a change, so closing the project asks to save
- Editor: a project you only opened no longer says it has changes to save
- Editor: InitFS Viewer: letters with accents stay as they are when you save a file, Revert shows the game's text again right away, and closing the project after a Revert asks to save
- Editor: a project with InitFS changes opens again
- Editor: Ctrl+Z in the BioWare string editor and the InitFS Viewer no longer brings back the text of the line or file you had picked before
- Editor: BioWare string editor: Find opens one window and not a new one with each click
- Editor: Localized String Editor: a text you typed without pressing Update is still there when you come back from another tab
- Editor: a value you were still typing when you closed the asset's tab counts too
- Editor: rows of a list show the right numbers after Insert or Remove
- Editor: a bookmark folder with | or $ in its name no longer empties your bookmarks at the next start
- Editor: changing the theme keeps the object whose properties you were looking at
- Editor: messages in the corner show all of a long text
- Editor: the type picker reacts to the first click after a search

v1.8.3 - 2026.12.30.2
--------
The Editor was not released in this version.

v1.8.2 - 2026.12.28.2
--------
The Editor was not released in this version.

v1.8.1 - 2026.12.27.2
--------
The Editor was not released in this version.

v1.8 - 2026.12.23.2
--------
The Editor was not released in this version. The changes below will be in the first Editor release.

Thanks:
- Editor (Veilguard): a huge thank you to flowersforthemachines and ɱετλτίκί. Cloth meshes no longer explode after a mesh import and modded meshes ghost far less in motion because the two of them reported the problems, sent their projects, logs and videos and tested one build after another in game

New:
- Editor: batch export for Dragon Age: Inquisition. Right-click a folder in the Data Explorer and pick Export Folder... to export its meshes and textures, each in its game folder; the window has a folder tree with tick boxes to add or leave out more folders, and Tools > Batch Export... opens it with nothing ticked. Right-clicking the top of the tree exports the whole game, after a warning with the counts and size. In the list, Export Selected... exports several assets at once (Ctrl or Shift click to pick them), and Export With Textures... exports meshes with every texture they use, also from other folders. One set of choices for the whole batch: formats (FBX and PNG to start), mesh settings, only what the search shows, skip or overwrite files already there. Skeletons are picked from each mesh name, and textures that use alpha are saved as TGA. Textures are converted on several threads (CPU Threads in Options) with one thread writing the files, and up to four meshes are read and prepared at once; a Slow storage box, ticked by itself for hard drives, does one asset at a time. A Faster mesh export box leaves out the compression inside the FBX files: meshes export quicker and the files come out about 3 times bigger. The window shows a rough size and the drive's free space, the export can be cancelled, and a log in the export folder lists what was skipped or failed and why. Other games and EBX come later
- Editor (Veilguard): new Reshape Cloth Simulation tick box in the mesh import window, off by default and still being tested. Until now a garment's cloth simulation kept the game's shape, so a cape or skirt you made longer, shorter or wider was pulled back toward the old shape in game. With the box ticked the simulation is moved along with the cloth part of your mesh on import. It goes by the game's vertices that you moved, so vertices you only added don't change it. It works on the game's own meshes, best when the FBX keeps their vertices and only moves them, and the part where the cloth is attached to the body should keep its shape. If the log says the simulation is also used by another garment, duplicate the Cloth asset, set Cloth in the ClothEntityData of the blueprint the log names to the copy and import again. The log says what was reshaped or why the simulation was left alone. Reverting the mesh reverts the reshaped simulation too (first in-game tests by flowersforthemachines)
- Editor: new Help > Guides menu with how-to guides, grouped under the loaded game, All Games and Editor. A guide opens in its own window that scrolls and stays open while you work. The first guide is for Veilguard and covers editing cloth meshes: what the Editor does on import, taking parts out of the cloth, reshaping the cloth, working on a copy of a garment and fixing ghosting in motion. The second is Naerys's guide to making a custom swap library for Veilguard, with her screenshots (click one to see it full size), used with her permission. The menu also links to two online guides that open in your browser: Maze's in-depth guide to library mods and bundles, and Gabett's beginner's guide to the Editor
- Editor: mods in the old Frosty format can be imported and opened too. These are the .fbmods that come with an _01.archive file, made by early Frosty Editors or converted from a .daimod by the Mod Manager. Keep the .archive file in the same folder as the .fbmod. A converted .daimod comes in with the settings that were picked when it was installed
- Editor: XML import. Export an asset as XML (right-click > Export, file type XML File), edit the file in any text editor, then right-click the asset > Import and pick XML File (from Export) as the file type. Only values that differ are changed, so a file cut down to the objects you edited works too, and objects the file adds are added. The whole file is checked first: if a value can't be read, a message gives its line and nothing changes. Once the asset was changed in another way, a cut-down file is refused and you need a fresh export (a full export still imports). XML files from older Frosty versions, decimal commas included, import as full files

UI:
- Editor: has its own icon now, the winter moon with a pencil badge, so it's easy to tell apart from the Mod Manager on the taskbar. The title bar logo gets the badge too, in your theme's colors

QoL:
- Editor: Data Explorer search is easier. A Types button next to the filter lists the game's asset types; type "mesh" to narrow it and tick as many as you like. Ticked types show as tags under the filter, each with an × to remove it. A new "Name contains" box takes plain words (hawke hf) with no filter syntax. AND, OR and NOT now work in any case, two terms with nothing between them both have to match, and the ? button lists every filter word
- Editor: after a search the tree opens its folders down to every match, instead of only showing the top folder. Big results open only part of the way, with a note, so the Editor stays responsive. Turn it off with "Open folders to matches" next to "Show only modified". New Expand all and Collapse all buttons next to Find Opened Asset
- Editor: mesh export starts on Meters instead of Centimeters, the scale most Blender tutorials use. A scale you picked before is kept

DAI:
- Editor: a model from an imported .daimod (hair, for example) goes back onto the game's own chunks, the way the Editor's own mesh import writes it. It no longer freezes the game at the Black Emporium
- Editor: Import Project shows a "Show on All Mesh Quality" box next to hair from a mod that only replaces LOD0, the most detailed version. Ticked, every detail level gets LOD0, so the hair no longer vanishes below Mesh Quality Ultra. Experimental, only tested with a few hair mods so far, so feedback helps

Bug Fixes:
- Editor: exporting a 3D or array texture as PNG, TGA or HDR could overrun memory and crash the Editor, then or a bit later. Every slice of it is exported now
- Editor: exporting a texture the converter can't read (Enlighten lighting data and a few others) as PNG, TGA or HDR closed the Editor with "Value cannot be null" and left an empty file. Now a message says the format can't be converted and to export it as DDS; batch export saves those as DDS, lists them in its log and puts a warning with the count in the Log window
- Editor: Check for Updates no longer offers Mod Manager releases. It only counts releases with Editor in their title
- Editor: the Mod Settings and Export Mod windows showed a project's category (Gameplay, for example) as Custom with the name typed in the box after the project was reopened. They now pick it from the list (found by AdamRaichu)
- Editor: exporting a mod no longer crashes when an asset a plugin normally saves (a weapon difficulty table, for example) was edited in an early project or an imported mod. It goes into the mod whole and the log names it
- Editor: outside Dragon Age: Inquisition, the Import Project tooltip no longer mentions .daimod files
- Editor: replacing a sound with a longer one no longer crashes with 'Array dimensions exceeded supported range'. Importing into one of several sounds that share a file also keeps the other sounds and the right start point, and a sound too long to import is cut with a warning in the log instead of silently. A track that shares its audio with another track is refused with a message in the log
- Editor: an imported sound now takes the channels and sample rate of the track it replaces. A stereo file going into a mono voice line is mixed down and a file at another rate is resampled. The new track is also written in small blocks like the sound's own and its length is updated. The changed sound data is now stored uncompressed, the way the games ship it. Before, it was stored compressed and the game couldn't reach the lines after a replaced one, so the rest of the conversation went silent. Tested in Dragon Age: Inquisition, Dragon Age: The Veilguard and Mass Effect: Andromeda, untested in other games. A sound imported with an older build has to be imported again. A sound with more than two channels needs a file with the same number of channels, except in Veilguard, where a mono or stereo file works too. Help > Guides has a new guide for this under All Games, Replacing Sounds and Voice Lines. It is only listed for games the import works on, so not for Dead Space or other newer games
- Editor: a save that hits an error no longer closes the Editor with nothing saved. A message names the asset that could not be saved, your edits stay open and still count as unsaved, and the project file already on disk is kept
- Editor: autosave no longer stops for the rest of the session after one failed autosave. The error goes in the Log window and it tries again at the next autosave. It also waits while an import, export or save is running
- Editor: answering Yes to "save changes?" and then cancelling Save As, or a save that fails, now stops New Project, Open, Recent Projects and closing the Editor, instead of carrying on and losing the changes
- Editor: opening a recent project with unsaved changes no longer crashes right after saving
- Editor: an error during an import, export or another task with a progress window no longer closes the Editor. The error shows, goes in the Log window and a crash log, and a failed texture import is no longer logged as a success. Check what the task was changing before you save
- Editor: the crash copy of a project goes to your custom autosave folder when one is set, and a crash copy that fails no longer hides the crash window
- Editor: a mesh import that fails partway (a bone missing from the skeleton, missing UVs, too few LODs) no longer leaves half an import in the project. Nothing is changed, an earlier import of that mesh is kept and Revert still works on it, and other edits to the mesh asset are no longer thrown away
- Editor: an export or import that stops with an error (texture, mesh, sound, atlas texture, SVG image, res, chunk, localized strings, custom texts, EBX to XML) no longer also says it worked, and a batch export stopped by an error says so instead of "cancelled". The error window now names the task that failed and says the Editor is still open
- Editor (Veilguard): importing a mesh straight back from an FBX the Editor exported no longer fails with "Mesh must be exported with at least one UV channel". When merging the mesh parts for the shadow would lose their UVs, the shadow is built from the parts themselves. Meshes edited in Blender import as before
- Editor: meshes that keep the tangent in the same value as the binormal sign (some Veilguard outfits) export with their tangents now. The FBX used to come out with none, so a mesh imported straight back from it was black in the Editor and sparkled in game. Meshes exported from Blender get their tangents from Blender and were never affected. If you imported such a mesh straight from an Editor-exported FBX before, revert it, export it again and import the new FBX
- Editor (Veilguard): importing a mesh now recalculates the bounding boxes of the mesh and of each of its parts. They used to stay as the game's own mesh had them, which no longer fits once the shape changes. Meshes imported before keep their old boxes until you import them again
- Editor (Veilguard): cloth meshes (capes, skirts, hair with physics) no longer explode in game after an import that adds, removes or reorders vertices. The mesh's cloth wrapping is rebuilt on every import, and the cloth region and blend values an FBX can't hold are put back. To fix a mesh broken by an older import, import its FBX again, or export the mesh from the project and import that FBX. The cloth simulation itself is not changed, so parts moved far from the original cloth follow its nearest part. If the log says the wrapping is also used by another blueprint, duplicate the wrapping asset and point the blueprint the log names at the copy (reported and tested by flowersforthemachines and ɱετλτίκί)
- Editor (Veilguard): a part of a cloth mesh can be taken out of the cloth. Paint its BlendWeights vertex colours black in Blender (vertex paint, not weight paint) and it follows the bones only, also when a whole material is painted. Do that for parts hidden inside the body, which otherwise keep moving with the cloth. The log names materials that sit far from the cloth they follow (tested by flowersforthemachines)
- Editor (Veilguard): a duplicated cloth mesh can take a mesh import without its cloth breaking. A copy has no game original to rebuild the cloth wrapping from, so when the copy's own mesh and wrapping don't match, the Editor takes the wrapping from the game mesh the copy was made from. To set a copy up, duplicate the mesh, the wrapping asset and the cloth blueprint. Then open the copied blueprint and in its ClothEntityData set Mesh to the mesh copy and ClothWrapping to the wrapping copy. Leave Cloth as it is. The log warning about a wrapping used by two meshes now names the blueprint to change (reported by flowersforthemachines and ɱετλτίκί)
- Editor (Veilguard): the depth and shadow copy of each mesh part now goes to the slot of that part's own material, as in the game's own meshes. The slots used to be filled in order, which could swap them between parts. A part whose material has no slot of its own goes to the shared slot without UVs, as in the game's meshes, so it keeps its shadow. Don't Fix Stretched Shadows still puts everything in one slot. Meshes imported before stay as they were until you import them again
- Editor (Veilguard): meshes changed in the Editor no longer blur or smear in motion with FSR upscaling or frame generation on. Each part's depth copy goes to the slot of its own material, and the skin's goes to the shared slot without UVs. To get this for a mesh from an older import, import its FBX again and leave Don't Fix Stretched Shadows unticked. The jewelry, thin parts and body paint that were still fading needed the next fix as well (found by ɱετλτίκί, tested by ɱετλτίκί and flowersforthemachines)
- Editor (Veilguard): an outfit's depth copies follow the shaders its materials are linked to, so repaired and reshadered outfits stop blurring, smearing and fading in motion. The game only draws a mesh's depth copy when it ships the shader that material is linked to together with that exact kind of copy, and Replace Shaders changes the link in the mesh variation database but used to leave the copies as they were, so jewelry, thin parts, bare skin and body paint quietly dropped out of the depth pass and the upscaler had nothing to place them by. The import now rebuilds each copy to match the links, with the new 'Depth Copies Follow The Shader Links' box in the Veilguard import window ticked by default, and Export Mod and Launch check every mesh in the project and repair the ones that need it, so a project made months ago is put right by exporting it again with nothing else to do. Copies that hold nothing are filled, which brings back a shadow a mesh lost. A mesh that already draws the way the game does is left byte for byte as it is, and the Log says what was repaired and why a mesh was left alone. 'Kill Depth Sections' still empties the copies and the repair then leaves them empty, with a warning when you tick it that the outfit casts no shadow. Help > Guides has a new Veilguard guide, Fixing Blurry Outfits, with the steps for players and creators. Checked against all 8,929 Veilguard meshes: nothing the game ships is changed (found by ɱετλτίκί, tested by ɱετλτίκί and flowersforthemachines)
- Editor: on Windows 11 24H2 and later, a bug in Windows' taskbar code (explorerframe.dll) could close the Editor with no message when its taskbar button was set up. The Editor now shows its progress on the taskbar without that call, like the Mod Manager
- Editor: the Autodesk FBX SDK is updated from 2020.3.9 to 2020.3.12, which includes Autodesk's security fixes for opening a specially made, harmful FBX file. Exporting and importing meshes works the same as before
- Editor: mesh import reads the LOD from the end of each object name and ignores the .001 that Blender adds to a name already in use. Body_Mat:LOD0.001 and Body_Mat:hmf_arm_nkda_model_mesh_lod0.001 now go into LOD 0; the .001 used to put them in LOD 1 without a word, and .007 to .009 stopped the import with an error. Names like Body_Mat:LOD0 to Body_Mat:LOD4 work alongside the Editor's own Body_Mat:lod.000 and the older ..._lod0 names, and a part named Body_Mat.001 now goes into its Body_Mat section. Blender turns a second Body_Mat:lod.000 into Body_Mat:lod.001, which reads as LOD 1, so when two parts or meshes in one .blend share a name, use the LOD0 to LOD4 names. The log now says when a .001 ending was ignored, when an object names a LOD the mesh doesn't have, and when an object was left out because no section was left for it, and a LOD missing from the FBX gets a message that names it (suggested by Padme4000)
- Editor (Veilguard, Dead Space, NFS Unbound): saving or exporting no longer damages lists of small values, such as the connections in quest graphs, the plugin lists in sound patches, the curves in animation curve files and the binaural sound set. Each list's count was written over the value just before it, so that value changed and some lists came back empty
- Editor (Veilguard, Dead Space, NFS Unbound): function hooks are kept when an asset is saved. The SDK has no field for them, so they were written empty and the game lost the function they call: the status an ability's damage puts on its target, the player's on-hit handler, the damage formula of destructibles, the engine's update passes. A file saved with an older build keeps its empty hook until it is reverted and edited again
- Editor (Veilguard, Dead Space, NFS Unbound): an asset that can't be read completely is no longer saved with the values it couldn't read set to defaults. Opening it shows a warning. A project keeps such an asset exactly as it was saved, or leaves out the changes if it came straight from the game, and a mod or .bin export of it stops with a message that names it
- Editor: text with accents, curly quotes or long dashes (conversation files, the credits, language names) is written back exactly as the game has it, on any PC. Before, those characters turned into question marks or other letters, and on a PC set to UTF-8 or an East Asian language every later text in the file was shifted. This was in every game
- Editor (Veilguard, NFS Unbound): terrain raster files (heightfields, color maps, density and flow maps) no longer get a junk file name. The name is empty in the game, but the Editor read it from 4 bytes too far and saved whatever it found there, usually "IX" or "X" and a letter. They now save exactly like the game's own files
- Editor (Veilguard): class info files (ClassInfoAsset, 3,769 of them) can be saved and exported again. They stopped with "Could not find the type Pointer" because the Editor couldn't write the type that means "any object". They now save exactly like the game's own files
- Editor: XML and YAML export wrote numbers with a decimal comma on PCs set to languages like Swedish or German, and rounded them to 7 digits. Numbers are now always written with a point and in full, and text with special characters keeps the XML file valid (decimal comma reported by sialivi)
- Editor (Veilguard, Dead Space, NFS Unbound): a boxed value (a field that can hold any type) that holds a list or a link is now read and saved the way the game stores it. Lists were read with the wrong item type, so their items were lost or saved empty, and many of these assets couldn't be saved at all ("Could not find the type Pointer"). A link inside a boxed value keeps the asset it points to, and the first edit of an asset with such a link no longer fails. UI function assets, class info assets and some schematics and sound mixers have them
- Editor: a value you have typed but not left yet is taken over before the project is saved, exported, launched or replaced by another one, and before the Editor closes. With Ctrl+S or the File menu the save used to miss it, and it could end up in the next project you opened
- Editor: an asset that was selected when you started a new project or opened one opens again with a double-click. Its row stayed highlighted but nothing happened until you picked something else or restarted the Editor
- Editor: clicking away from a localized string box no longer changes its string id when the text itself reads as a number, such as "12" or "Add"
- Editor (Veilguard): typing another string id into a localized string box works. It ended in an error, because the type has a different name in Veilguard
- Editor: opening a boxed value (a field that can hold any type) that holds a link no longer closes the Editor. The link shows its asset and can be assigned, opened and cleared like any other link, and so can the links in a boxed list. When the file doesn't say which class a link takes (the older games), it is shown but can't be changed. A copied and pasted boxed value is now its own copy: editing one used to change the other too

v1.7.9.1 - 2026.12.10.2
--------
The Editor was not released in this version.

v1.7.9 - 2026.12.10.1
--------
The Editor was not released in this version. The changes below will be in the first Editor release.
DAI outfits with too many bones are split on import.

New:
- Editor: new Import Project and Import Folder (toolbar buttons and File menu) bring the edits of other projects into the one you have open. Pick several projects, or a folder to take every project in it (and in its subfolders, if you turn that on in Options), and they all show in one list before anything changes. Whole folders can be ticked at once. Assets edited in both projects keep your edits unless you tick them, and when two of the imported projects edit the same asset you pick which one is used. Projects saved by early Frosty Editors are converted as they are read, so they can be imported without opening and saving them first. A backup of your project can be saved first, even if it was never saved. If an import fails, your project is left as it was
- Editor: Import Project and Import Folder also take mods (.fbmod, and .daimod when Dragon Age Inquisition is loaded). The mod's edits come into your project as normal edits, so you can change them and export your own mod. The list shows the mod's title and author. Click a column title in the list to sort by it, again to reverse. The Priority column numbers the files, 1 being the one whose copy starts ticked when files edit the same asset. It and the A-Z column put the files themselves in that order, and Fit Columns sizes the columns to what is in them (untick it to get your own widths back). When two files edit the same asset, a note in yellow at the top says how to pick which one is used
- Editor: File > Open opens a mod too. It starts a new project, brings the mod's edits in and fills in its title, author, version, category, description, link, icon and pictures for the export
- Editor: edits a project can't hold are left out of an imported mod and the log names them: removed assets, edits a plugin saved in its own mod format, game files outside the bundles, and .daimod patch deltas
- Editor (DAI and MEA): projects are saved in the format Frosty Editor 1.0.6 opens, and exported mods in the format its Mod Manager reads. Other games save as before
- Editor: new 'Always Save In The Newest Format' (Options > Editor, off by default) saves every game in this Editor's newest format, the way it did before
- Editor (DAI and MEA): the mod page link and edits from plugins Frosty 1.0.6 can't read stay in the project for this Editor. Those plugin edits are left out of the exported mod, and the log names them
- Editor: the log says which project format a save used and which mod format an export used, and which Frosty reads it

UI:
- Frosty Mod Manager is now Universal Frosty Mod Manager and the Frosty Editor is now Universal Frosty Editor, with a new winter moon icon on the program, title bars and taskbar. The program files keep their names, so shortcuts still work
- The logo in the top left of the Editor and its Load Profile window is the new moon too, drawn in your theme's colors
- Editor: the Dragon Age Inquisition settings and wording in the mesh import window only show when Dragon Age Inquisition is loaded. Other games see their own settings as before
- Editor: with 'Set as Default Installation' on, .fbproject files get their own icon, and the registry is only written when something changed
- Options: every group starts folded once, except Launch, so the window is easier to read. After that your folds are remembered as before

QoL:
- Editor (DAI and DAV): 'Single Depth Section' is now called 'Don't Fix Stretched Shadows' in the import window. It works the same, unticked is still the fix
- Editor (DAI and DAV): importing with a 'Don't Fix' box ticked asks first and explains what can happen in game
- Editor: importing a mesh with the wrong skeleton now names the missing bone and says to pick the skeleton it was exported with, instead of 'Index was out of range'
- Editor (DAI): the mesh export and import windows fill in the skeleton from the race code in the mesh's name (hm, hf, em, ef, dm, df, qm, qf, cm). You can still change it. New 'Pick Skeleton From Mesh Name' (Options > Mesh Options, on by default) turns it off
- Editor: number boxes take sums again, as in Frosty 1.0.6.3. Type 2*3+1 or 90/4 and press Enter
- Editor: rotations show as X, Y, Z angles again, as in Frosty 1.0.6.3. Editing a transform no longer changes a rotation that turns on more than one axis
- Editor: new 'Show Rotations As Yaw, Pitch, Roll' (Options > Editor, off by default) shows rotations the way this Editor did before
- Editor: a mod export can be cancelled. A cancelled or failed export no longer leaves a half written mod, and a mod that was already there is kept
- Editor: SubWorldData and Pathfinding assets can be duplicated (from the Frosty 1.0.6.3 Duplication plugin)
- Editor: the localized string list exports as UTF-8, as in Frosty 1.0.6.3, so other programs read it. Import reads the new and the old lists. Pick the UTF-16 file type in the save window for a list older Editors can import
- Editor: opening a .fbproject from Explorer loads the project's own game without asking. If that game is not in the list, a box names the game it needs
- Editor: holding Shift while the Editor starts shows the game list, even with Remember Profile on. Other Frosty Editors share this setting, so one of them could make this Editor start a game it couldn't load

Performance:
- Editor: the first start after a game update no longer sits for many minutes on 'Processing patch results'. Veilguard could take over 20 minutes

General:
- Editor: projects saved by the Dead Space and NFS Unbound Editor open. It uses the same project number as the Veilguard Editor for a different layout, so they read wrong before (not tested with a real project yet)
- Editor: the edits inside a project are read by what they are, not by the project number, so projects from other 1.0.7 based Editors keep their edits (Battle for Neighborville untested)
- Editor: a project that can't be opened is refused before anything changes, and a box says why (saved by a newer Editor, made for another game, damaged). What you had open stays as it was
- Editor: a project with edits from a plugin you don't have still opens. The log names what was left out
- Editor: when a project has edits to assets the game doesn't have (a missing DLC or patch, for example), the log names them. They were left out without a word before

DAI:
- Editor: an outfit section with more than 63 bones is split on import into the game's empty section of the same name, so coat tails and other parts don't shoot out into spikes in game
- Editor for modders: leave the new 'Don't Fix Exploding Outfits' unticked (the default) in the import window so the Editor tries the split. Tick it to keep each part in one piece as before
- Editor: when the game's mesh has no empty section to split into, the import can move the weights of the few least used bones onto the bones next to them, the same last step the Mod Manager uses. It names the bones and asks first
- Editor: when an outfit is left over the limit, a box lists what still uses more than 63 bones, names the bones each part uses least and says what to change in Blender
- Editor: a .daimod with a configuration script (settings you pick when it is installed) is refused with a message, and so is the official patch. Install those with the Mod Manager
- Editor: imported textures keep the game's own chunk and stay whole, the way DAI Mod Manager writes them. Textures in mods made by older Editors are moved back onto the game's chunk when the mod is imported, and textures split by older Editors are written whole when a mod is exported. Projects from older Editors get the same move when they are opened or imported. The log says how many textures moved; save the project to keep it

DAV:
- Editor: property, link and event connections show names such as Vec3Interpolator.Out and Interface.OnFocus again instead of numbers, using the name list from J-Lyt's Editor. Names the list doesn't have still show as numbers. Saving is not changed

MEA:
- Editor: the Bundle Editor no longer crashes on DefaultGeometryModifier and DynamicMorphHeadData assets (untested)

Star Wars Battlefront (2015):
- Editor: opening an UnlockDataCollection asset no longer crashes, the game has no arcade unlock list (untested)

SWBF2:
- Editor: saving a project with edited assets no longer crashes with 'Nullable object must have a value'. The same fix covers the other games of that generation, FIFA 18 to Battlefield V and NFS Heat (untested)

Bug Fixes:
- Editor (Battlefront II, Battlefront 2015, Garden Warfare 2): loading the game a second time no longer crashes with 'Could not find a part of the path ... AssetBankProfiles'
- Editor: a string ID box shows its text again after the asset is reverted
- Editor (games other than the BioWare, FIFA and Madden ones): the text for a string ID typed with lower case letters is found
- Editor: bundles added by one project no longer stay in the list when another project is opened or a new one is started
- Editor for plugin makers: a plugin's bundle whitelist applies to launches from the Editor again, so only edited assets in the listed bundles are built into the test mod
- Editor: sounds made of several segments play right. Each segment was followed by the rest of the file before
- Editor: importing a localized string list no longer doubles the quote marks in the text
- Editor: importing a localized string list only changes the strings that differ from the game. Unchanged strings were all marked as edited before, line breaks were lost, and the log counted them as added
- Editor: the mesh viewer's camera no longer drifts backwards after saving with Ctrl+S while a mesh is open. Holding the left mouse button moves you forward again
- Editor: Add to Bundle and Remove from Bundle in the Bundle Editor no longer crash on cloth assets in DAI and other older games ('does not contain a definition for ClothAssetResource'). The cloth data now goes into the bundle with the asset
- Editor: Duplicate now works on cloth assets in DAI and other older games. Before, it logged 'Failed to duplicate' and left a half-made copy that shared the original's cloth data
- Editor: Duplicate now works on pathfinding assets (PathfindingBlobAsset) in DAI and other older games. Before, it logged 'Failed to duplicate' and left a half-made copy. Each of the asset's blobs gets its own copy
- Editor: exporting a VersionData asset as text no longer crashes in older games that have no data branch id. DAI and MEA have no VersionData asset, so they were never affected (untested)
- Editor: Find & Replace in the mesh variation database no longer crashes on shaders in DAI, MEA and other older games, which have no shader ids there. It now says only namehashes can be replaced
- Editor: Find & Replace in the mesh variation database says 'no namehashes' instead of 'no shaders' when a namehash isn't found

v1.7.8 - 2026.12.02.1
--------
The Editor was not released in this version. The changes below will be in the first Editor release.
The Editor now uses the settings saved in the Mod Manager for everything the two share.

UI:
- Editor: follows the Theme option. Changing the theme in the Mod Manager or the Editor changes both, right away when both are open
- Editor: on the Light and Frosty themes the small white icons are drawn dark so they can be seen
- Editor: the lines between list columns are easy to see in every theme, and easier to grab to resize a column. Turn off the new 'Column Dividers' option (Options > Interface) for the old faint lines. Shared with the Mod Manager
- Editor: four new themes for Dragon Age Day, 'Dragon Age 1' to 'Dragon Age 4', with dragons and class icons in the title bar. From December 1 to December 4 the Editor shows the one picked in the new 'Dragon Age Day Theme' option (Options > Interface). Set it to Off to keep your own theme
- Editor: much less ghosting (text shown twice or jumping) while dragging a window's left or top edge to resize it. If a window flashes black or lags while you resize it, turn off the new 'Smooth Window Resize' option (Options > Interface). Shared with the Mod Manager
- Editor: the top right corner of a window can be grabbed to resize it. The close button used to cover it

QoL:
- Editor: the mesh import window shows a short description of the setting you click
- Editor: a group you fold in Options stays folded the next time you open Options
- Editor: the Filter box in Options also searches the names and descriptions you see
- Editor: Expand All and Collapse All buttons beside the Filter box in Options

General:
- Editor: Options now has the Mod Manager's Launch, Mods & ModData, Logging, Interface, Performance and Updates settings, and they are shared. Change one in either program and both use it
- Editor: the game pages (Dragon Age Inquisition, Dead Space, Mirror's Edge Catalyst) and the Launch Platform and DatapathFix settings are shared with the Mod Manager the same way
- Editor: launching the game uses the Command Line Arguments option, like the Mod Manager
- Editor: Diagnostic Logging and Automatic Log Cleanup work in the Editor too, with a Logs folder next to its exe
- Editor: turn off the new 'Share Settings With Mod Manager' option (Options > Editor) to give the Editor its own settings again
- Editor: its changes now have their own notes (EDITOR_PATCH_NOTES.md and EDITOR_QUICK_NOTES.md). The Change Log on the start page and the update window list Editor changes only

DAI:
- Editor: imported outfit meshes no longer cast long stretched shadows in game. The shadow is split on import so no piece has more than 63 bones
- Editor for modders: leave 'Single Depth Section' unticked (the default) in the import window to get the split. Tick it for the old one piece shadow
- Editor: the log warns when a piece of the mesh or its shadow still has more than 63 bones. If it does, use fewer bones or more materials
- Editor: a mesh exported by the Editor can be imported straight back (was 'Mesh must be exported with at least one UV channel')
- Editor: textures in mods exported from the Editor, or launched from it, were black with rainbow patches in game. Fixed

Bug Fixes:
- Editor: projects made with the 1.0.6.x Editor that have meshes or textures in them can be opened. They loaded wrong or not at all before
- Editor: a project that can't be read stops with an error in the log and a blank project, it no longer loads forever
- Editor: settings shared with the Mod Manager that you change in an older Frosty Editor are no longer put back when this Editor starts

v1.7.7.2 - 2026.12.01.1
--------
The Editor was not released in this version.

v1.7.7.1 - 2026.11.30.1
--------
The Editor was not released in this version. The changes below will be in the first Editor release.

UI:
- The Options window can be resized in the Mod Manager and Editor and opens at its last size. Its description panel can be resized too and keeps its height
- Discord links are back in the About window and the Editor's start page, for this version (1.7+) and for the original Frosty. The Veilguard modding server link stays hidden

Performance:
- DAI, MEA and SWBF2 (and other games with the same ebx writer): 'Applying Handlers' is much faster with big plugin merges (64 s down to about 1.5 s), and so is saving in the Editor

General:
- Plugins made for Frosty 1.0.6.x load again (some may still fail). For SWBF2, copy Mophead's Swbf2 Gameplay Merger (Swbf2MergerPlugin.dll) from the old Frosty's Plugins folder (limited testing, EA app only, Steam/Epic untested)

SWBF2:
- The Mod Manager no longer asks 'Untested Profile' when the game is picked. The Editor still does (editing SWBF2 is untested)
- Editor: projects saved with Frosty 1.0.6.3 open again

Bug Fixes:
- Editor, DAI, MEA and other older games: saved projects open with their edits again, including projects from Frosty 1.0.6.3
- DAI, MEA and SWBF2: the last value in some lists is no longer zeroed when the Editor saves or exports, or when a plugin like the Gameplay Merger merges mods

v1.7.6 - 2026.11.27.1
--------
The Editor was not released in this version. The changes below will be in the first Editor release.

UI:
- Mod Manager Options are sorted into groups (Launch, Mods & ModData, Logging, Interface, Performance, Updates), and 'Print Log' is now 'ModData Build Log' (Editor too). Saved settings are kept
- The Mod Manager has a new look with five themes (Options > Interface > Theme): Dark (default), Light, Frosty, Dark Frosty and Original (classic greys). The Editor gets the Dark look

QoL:
- Launching while the game is stuck in the background now offers to end it, from the Editor too (anything unsaved in the game is lost). New 'Terminate Stuck Game' option (Options > Launch), on by default

v1.7.5 - 2026.11.26.1
--------
The Editor was not released in this version. The changes below will be in the first Editor release.

UI:
- Applying mods gets a Detailed window like the cache window (always Detailed in the Editor). New 'Progress View' option (Options > Manager) sets both to Detailed (default) or Simple, the old one-line look

Bug Fixes:
- A plugin that fails while a game is launched no longer closes the Mod Manager or the Editor. The error is logged and the launch goes on

v1.7.4 - 2026.11.25.1
--------
The Editor was not released in this version.

v1.7.3 - 2026.11.24.3
--------
The Editor was not released in this version.

v1.7.2 - 2026.11.24.2
--------
The Editor was not released in this version.

v1.7.1 - 2026.11.24.1
--------
The Editor was not released in this version.

v1.7 - 2026.11.21.1
--------
The Editor was not released in this version. The changes below will be in the first Editor release.
Built on J-Lyt's Veilguard Frosty (v1.0.7 - 2026.08.21.0).

General:
- Version is now 1.7, in the Mod Manager and the Editor

v1.0.6.4-dai.1 - 2026.11.19.0
--------
The Editor was not released in this version.

# 2. J-Lyt's Frosty

Frosty for Dragon Age: The Veilguard, built on the original Frosty's unreleased 1.0.7. Every version is v1.0.7 plus a build date. Mod Manager-only changes are in PATCH_NOTES.md. https://github.com/J-Lyt/FrostyToolsuite

v1.0.7 - 2026.08.21.0
--------
Bug Fixes:
- Fixed issue where ProjectReader/Writer did not use RIFF
- Fixed issues with RIFF EBX assets
- Fixed issue where duplicated meshes could cause the game to crash
- Fixed exploding shadows on some meshes
- Fixed issue where LODs would be imported with incorrect weights
- Fixed issue where LODs would be imported with broken skinning

Technical Changes:
- SharedTypeDescriptors is no longer written to 'SharedTypeDescriptors.ebx'
- Use reflection ids from 'SharedTypeDescriptors' when writing RIFF EBX assets

v1.0.7 - 2026.03.25.1
--------
Improvements:
- Added an alternate method of creating symbolic links for ModData (Tools > Options)
- Added additional mesh export and import options

Bug Fixes:
- Fixed issue where the Editor would hang when reverting an added asset
- Fixed issue where binary data was not used when importing .bin file
- Fixed issue where depth sections for certain meshes would be created incorrectly (Exploding Shadows)
- Fixed issue where width for 'FrostyImportExportBox' would initially cut off text

Technical Changes:
- Removed 'Patch' source from 'DragonAgeTheVeilguard' Profile
- Updated FBX SDK to version '2020.3.9'

v1.0.7 - 2026.02.01.0
--------
Bug Fixes:
- Fixed issue where an asset with the same name but differing in location would fail to open if another asset with the same name was already open

Plugin Changes:
- Added 'MeshVariationDbPlugin' to Frosty Editor

v1.0.7 - 2026.01.30.1
--------
Improvements:
- Added Tooltips to 'Add' and 'Remove' buttons for the Marked Assets/Bundles feature

Bug Fixes:
- Fixed issue where 'Remove' buttons for the Marked Assets/Bundles feature were missing their commands

Misc:
- Changed order of buttons for the Marked Assets/Bundles feature

v1.0.7 - 2026.01.30.0
--------
Improvements:
- Added 'Marked Assets/Bundles' Feature to Bundle Editor
- Added 'Open Unmodified' option to assets

v1.0.7 - 2025.12.13.0
--------
Improvements:
- Added Read and Write Support for Reflection IDs

v1.0.7 - 2025.10.14.0
--------
Improvements:
- Added "Remember Profile" CheckBox to game selection window

Misc:
- Updated Credits
- Added 'App.Title' and replaced instances of "Frosty" and "Frosty Core"
- Icon for Core Windows now change based on MainWindow Icon
- Added Icon and minor style changes for KeyPromptWindow
- When generating the SDK, the 'Finish' button will now restart the Editor/Mod Manager instead of closing it
- Restored 'Select Game' option in 'File' MenuItem

Technical Changes:
- Changed Newtonsoft.Json to NuGet Package
- Cleanup

v1.0.7 - 2025.9.23.0
--------
Improvements:
- Added 'Custom Autosave Directory' option within the Editor
- Added option to modify game path for selected profile

Bug Fixes:
- Fixed issue where Editor would not load correctly if launched via .fbproject
- Fixed issue where ContextMenu for FrostyPropertyGrid had an inconsistent style
- Fixed issue where Editor/Mod Manager would crash if selection without a 'EbxClassMetaAttribute' was copied

Misc:
- If game path can not be found for a profile, the user will now be prompted to either update the game path or remove the profile.
- Modified order for 'Discord RPC' options

v1.0.7 - 2025.9.15.0
--------
Improvements:
- Added 'Unify Assets' plugin that detects and replaces incompatible chunks within assets. (Allows incompatible assets from the Steam or EA version of the game to be compatible with both.)

Misc:
- Corrected DisplayName for 'Dragon Age™: The Veilguard'

Plugin Changes:
- [UnifyAssetsPlugin] Added Plugin

v1.0.7 - 2025.9.7.0
--------
Bug Fixes:
- Fixed issue where Editor/Mod Manager would crash if registry key could not be found

v1.0.7 - 2025.9.6.0
--------
NOTE: Projects created or saved with this update will not be compatible with previous versions of Frosty. It is recommended that you back up your projects.

Bug Fixes:
- Fixed issue where 'UseDefaultProfile' would attempt to load if a profile was present in a config file
- Fixed issue where some assets would fail to duplicate if they had more than one 'TypeInfoGuid' attribute
- Fixed issue where Editor could crash when copying text to clipboard
- Fixed issue where Editor/Mod Manager would crash when retrieving an empty string from a config file

Misc:
- Added MessageBox to alert user if game exe has 'Disable full-screen optimisations' enabled
- Minor changes to descriptions within Options window
- Increased size of 'Check for Updates' window

Technical Changes:
- Added additional invalid characters to validation
- Removed restriction where only 'Dragon Age: The Veilguard' could be loaded
- Changes to Default profile loading functionality

v1.0.7 - 2025.6.22.0
--------
Improvements:
- Config files for the Editor/Mod Manager can now be opened from: 'Open Config' under 'Tools'

Technical Changes:
- 'DragonAgeTheVeilguardSDK.dll' is now the only profile included with the Editor/Mod Manager
- Added try-catch for PrintLog

v1.0.7 - 2025.6.12.0
--------
NOTE: Projects created or saved with this update will not be compatible with previous versions of Frosty. It is recommended that you back up your projects.

Improvements:
- Added a new 'Recent Projects' MenuItem under File, which can store up to 10 recently opened projects.

Bug Fixes:
- Fixed issue where 'DiscordRPCHideAsset', 'DiscordRPCHideProject' and 'PrintLog' would always be enabled if not found in config file
- Fixed issue where the 'Link' would not be read or written when exporting a mod

Technical Changes:
- Fixed an issue where the Config could not save values that are not a convertible or a JToken, i.e. Lists, Arrays, classes, etc.
- Mod export validation clean-up

Plugin Changes:
- [DatapathFixPlugin] Plugin is now disabled by default
- [DatapathFixPlugin] User will only be prompted to enable the plugin if the EA App version of 'Dragon Age: The Veilguard' is launched. (Will always be prompted for other games unless support is added.)

v1.0.7 - 2025.6.3.0
--------
Improvements:
- Added support for importing meshes that need tangent space compression
- When an exception is generated, it will now be translated to English when possible.

Bug Fixes:
- Fixed issue where DiscordRPC would cause the editor to crash when reading the header of a null asset
- Fixed issue where a duplicated mesh asset would be reverted after an invalid mesh import
- Fixed issue where the editor would crash when opening an invalid duplicated asset

Misc:
- Set default skeleton for Dragon Age: The Veilguard
- Added option to allow end-users to print log when creating ModData
- Added MessageBox to alert user if Frosty installation is in OneDrive
- Additional exception information will be added to the output (Type, HResult, message and source)
- The end-users operating system information and which application the exception occurred on will be added to the exception
- Added buttons 'Copy Exception', 'Copy Log' and 'Open Logs Folder' to the exception window

Plugin Changes:
- [TestPlugin] Re-added Plugin (Removed unintentionally from the previous release)

v1.0.7 - 2025.5.15.0
--------
Bug Fixes:
- Fixed issue where incorrect guids were assigned causing the editor to crash when saving certain ebx files

Misc:
- Update window will now only show the changelog for versions newer than the current version

Technical Changes:
- Added 'PathMap' to obscure local path in stacktrace

Plugin Changes:
- [DatapathFixPlugin] Added messagebox when launching game for the first time
- [DatapathFixPlugin] Removed 'Check for Updates' Functionality
- [DatapathFixPlugin] Added 'Dragon Age: The Veilguard' icon to Datapathfix.exe

v1.0.7 - 2025.4.30.0
--------
Misc:
- Various 'Check for Updates' Changes
- Experimental workaround for .fbproject files that are being used by another process

Plugin Changes:
- Added 'DatapathFixPlugin' to Frosty Editor and Mod Manager

v1.0.7 - 2025.4.24.0
--------
Improvements:
- Additional options for DiscordRPC

Bug Fixes:
- Fixed issue where ModData would not be deleted when new game patch is detected.

Misc:
- Removed Frosty Website Link and Added link for 'Frosty DAV Modding' discord.

Technical Changes:
- Changed versioning to build date and revision

Plugin Changes:
- [SoundEditorPlugin] Updated 'System.Drawing.Common' Package to 4.7.2

v1.0.7 - 2025.4.20.0
--------
Bug Fixes:
- Fixed 'Remember Profile Choice' Option

Misc:
- Change geometry data for splash based on app

Technical Changes:
- Added additional versioning information
- Moved AboutWindow to FrostyCore
- Set Default MaxCasFileSize to 1GB


v1.0.7 - 2025.4.13.0
--------
Improvements:
- Validation has been added to the encryption key window to prevent invalid keys from being entered
- Bookmarks will now save and load correctly
- During mesh import, exceptions will be thrown when Vertex Groups are more than eight for any given vertex and when Weights for any given vertex are below 0.002
- Minor QOL Improvements to applying mods

Bug Fixes:
- Fixed issue where temporary editor mods did not get removed
- Fixed various crashing issues
- Fix out of range exception when generating typeinfo.cache

Misc:
- The banner for the 'Dragon Age: The Veilguard' Profile has been changed

Technical Changes:
- Used HashSets instead of Lists
- Moved manage ModData functionality to FrostyCore
- Changed ealayer3.dll to release build
- Fixes writing cat files
- Removed 'BlankPlugin', 'LaunchPlatformPlugin' and 'TestPlugin'


v1.0.7 - 2025.3.1.0
--------
Improvements:
- .Bin Import/Export: Assets export to .bin by default instead of .xml. During import, you now have the option to only import the data, which keeps the original FileGuid and RootInstanceGuid
- TexturePlugin: All supported image formats will be shown when importing textures
- More mod categories have been added for export
- Validation has been added during the mod export process
- During mesh import, exceptions will be thrown if an issue is detected with your .fbx file
- Improved support for plugins that use the 'ToolbarExtension'

Bug Fixes:
- Fixed issue where FirstMip/H32 data was not being stored for chunks
- Fixed various bundle related issues
- Fixed various crashing issues

Options:
- Added an option in the profile selection window to remove game profile

Misc:
- UI Fixes and Changes
- Prevented the user from selecting any profile except Dragon Age: The Veilguard

Plugin Changes:
- Added support for additional assets to the BundleEditorPlugin and DuplicationPlugin
- When duplicating an asset within the editor, you now have the option to add the duplicated asset to the bundles of the original asset

v1.0.7 alpha5v4
-----------------------
New Features:
- Added minor support for Mesh import
- Added support for Localization modding & previewing (Revamped Bioware Localization Plugin)
- Added support for Mesh previewing
- Added support for Texture modding & previewing
- Added minor support for Ebx modding

Improvements:
- Experimental: significantly improved data explorer responsiveness
- Ebx: Added YAML export option
- Ebx: Added option to export debug offsets (Tools->Options)
- Bundle editor: support for extra types & remove from bundle command
- Added relevant display names to the fbx export window

Bug Fixes:
- Fixed some crashing issues due to missing assets when rewriting bundles
- Improved Profile Launch asynchronous logic
- Fixed shader compilation not triggering at launch
- Added crash prevention for registry scan errors
- Added some fallback parameters for the mesh preview
- Fixed a crashing issue related to duplicated meshes
- Fixed default posing issue when importing fem meshes.

Options:
- Added an option in Tools -> Options to disable shader compilation at launch, for faster launching

Misc:
- When importing an ebx as .bin file, bypass the ebx writer entirely as a workaround to ebxwriter limitations

# 3. Original Frosty Toolsuite

The original Frosty Toolsuite by GalaxyMan2015 and the Frosty team. https://github.com/CadeEvs/FrostyToolsuite (1.0.6.4 had no changelog of its own, so its entry below is taken from the repository). Mod Manager-only changes are in PATCH_NOTES.md.

v1.0.6.4
--------
- Added an icon for Steam shortcuts (#330)
- Minor quality of life improvements when applying mods (#328)
- Fixed property grid search crashes (#340)
- Fixed issue when importing over a duplicated Atlas Texture (#334)
- Fixed issue where EnumerateRes ignored added bundles (#331)
- Fixed Remember Profile issue (#329)
- Fixed thread unsafe HashSet when applying mods (#327)
- Plugins are no longer compiled automatically, and fixed an xcopy issue (#337)

v1.0.6.3
--------
- Improved performance of the EbxWriter
- Added ReadOnly Star Wars Squadrons profile (#301)
- Added full Battlefield V profile (#301)
- Added whitelist option for bundles (#275)
- Added Math expressions in number textboxes (#291)
- Fixed launching issues on Steam
- Fixed bundle adding for manifest games
- Fixed crashing issues (#260, #261)
- Fixed small UI inconsistencies (#265, #267, #268)
- Fixed issue where editor mods didnt get removed (#274)
- Changed Rotations from YPR to XYZ (#304)

Plugin Changes
- Added support for more types to the duplication and bundle editor plugins (#276, #277)
- Added importing support for composite meshes (#262)
- Added importing support for raw ealayer3 audio
- Fixed crashing issues when adding meshes to bundles (#313)
- Fixed crashing issue when exporting certain textures

v1.0.6.3 (Beta 2)
--------
- Fixed crashing issues when launching
- Added ReadOnly Star Wars Squadrons profile (#301)
- Added full Battlefield V profile (#301)
- Added Math expressions in number textboxes (#291)

Plugin Changes
- Fixed issue with mesh importing composite meshes
- Fixed crashing issues when adding meshes to bundles (#313)

v1.0.6.3 (Beta 1)
--------
- Fixed crashing issues (#260, #261)
- Fixed small UI inconsistencies (#265, #267, #268)
- Fixed launching issues on Steam
- Fixed bundle adding for manifest games
- Fixed issue where editor mods didnt get removed (#274)
- Improved performance of the EbxWriter
- Changed Rotations from YPR to XYZ (#304)
- Added whitelist option for bundles (#275)

Plugin Changes
- Fixed crashing issue when exporting certain textures
- Added importing support for composite meshes (#262)
- Added support for more types to the duplication and bundle editor plugins (#276, #277)
- Added importing support for raw ealayer3 audio

v1.0.6.2
--------
- Fixed memory issue and writing of cat files
- Fixed issue with bundle editing in older games
- Fixed crashing issues
- Improved Loaded Plugins List in Editor
- Added filter to PointerRef Editor
- Added Recent Projects to Editor

Plugin Changes
- Fixed MeshSetEditor inverted tangets
- Fixed issues with DAI texture edits
- Fixed issue with texture duplication
- Fixed issues with rivals meshes and textures
- Fixed issues with ealayer3 sounds
- Updated BWLocalizationPlugin
- Added CompositeMeshAsset part exporting

v1.0.6.2 (Beta 2)
--------
- Fixed issue with bundle editing in older games (#240, #248)
- Fixed crashing issues (#242)

Plugin Changes
- Fixed crash when the localization chunk doesnt exist but gets modified (#239)
- Fixed issue with texture duplication (#243)
- Fixed crash when loading sounds where one chunk doesnt exist (#245)
- Fixed issues with rivals meshes and textures (#246)
- Moved DifficultyWeaponTableData into its own plugin (#247)

v1.0.6.2 (Beta 1)
--------
- Fixed memory issue and writing of cat files (#222)
- Fixed about menu support link being cut off (#224)
- Changed error text for loading a wrong project (#225)
- Fixed issue with ealayer3 library (#235)

Plugin Changes
- Fixed crash when exporting textures (#223)
- Added bundle box to Chunk/Res Editor (#226)
- Fixed crash in BiowareLocalizationPlugin (#232)
- Fixed issue for importing sounds (#236)

v1.0.6.2 (Alpha 2)
--------
Plugin Changes
- Fixed issue copying over to Mod Manager (#219)

v1.0.6.2 (Alpha 1)
--------
- Improved Loaded Plugins List in Editor (#192)
- Added filter to PointerRef Editor (#161)
- Added Recent Projects to Editor (#174)
- Added CompositeMeshAsset part exporting (#178)
- Fixed cache being written twice (#167)
- Fixed issues with DAI texture edits (#198)

Plugin Changes
- Added LaunchPlatformPlugin option for keeping platform open after game exit (#179)
- Updated BWLocalizationPlugin (#211)
- Fixed LaunchPlatformPlugin failing to launch Steam platform (#179)
- Fixed MeshSetEditor inverted tangets (#155)
- Fixed issue with importing over rigid meshes (#205)

Technical Changes
- Added additional information to update panel during cache writing (#167)
- Fixed issues with CStringControl and FsLocalizationStringDatabase (#172)
- Fixed issues with ealayer3 sounds (#214)

v1.0.6.1
--------
- Fixed NFS: Heat profile being read only
- Temporarily disabled Update Checker

v1.0.6
--------
- Added plugin support
- Added Sound Import functionality
- Added Mesh Import functionality
- Added Bundle Editor
- Added TextureAsset duplication support (For some games)
- Added "Copy Guid" button to PointerRef Property Grid items
- Added cancel button to Mod Applying process
- Added modding categories to Mod Export window
- Added experimental NFS: Heat support
- Added InitFS Viewer
- Added Type Viewer
- Added Localized String Editor
- Added Scan for Games functionality to Prelaunch window
- Added Refresh MeshVariations functionality
- Added MeshVariation caching
- Added TypeInfo caching
- Added warnings for games containing EasyAntiCheat
- Added BoxedValueRef editing functionality
- Added a new Type Editor for Event/Property/Link Connections in the Property Grid
- Moved location of the Editor and Explorer menu items (Moved from Tools to View)
- Moved to json format for Frosty Editor and Mod Manager configs
- Moved config files to local folder under AppData for global access between builds
- Revamped Sound Editor
- Revamped layout for Prelaunch window
- Revamped Home Page
- Redesigned theme

Plugin Changes
- Added TypeEditor extension
- Added Menu extension
- Added Tab extension
- Added Option extension
- Added Data Explorer Context Menu Item extension
- Added Asset Definition extension
- Added Localized String Database extension
- Added ThirdPartyDll extension
- Added Type Override extension
- Added Custom Handler extension
- Added Custom Asset Manager extension
- Added Custom User Shader extension
- Added Custom Type Field extension
- Added Startup Action extension
- Added ExecutionAction extension

v1.0.6 (Beta 5)
--------
- Added "ModDb" support when setting links during mod export process
- Fixed issues with Battlefield 1 mesh importing (#89)
- Updated naming scheme for Flatten Hierarchy

Technical Changes
- Fixed RangeStart calculation for manifest chunks (#94)

v1.0.6 (Beta 4)
--------
- Fixed update checking release versions

v1.0.6 (Beta 3)
--------
- Added version checking functionality
- Added missing SoundEditor plugin

Technical Changes
- Fixed compression loading issue
- Fixed character crash issue (#52)
- Fixed localization issue (#55)

v1.0.6 (Beta 2)
--------
- Improved option descriptions (#42)
- Fixed crashing issue when loading Garden Warfare 1 and 2 (#41)

Technical Changes
- Added missing PVZDeobfuscator to FrostySdk project (#41)
- Improved version logic

v1.0.6 (Beta 1)
--------
- Added caching for type info loading process (#31)
- Added caching to MeshVariationDataBase loading process (#22)
- Added drag and drop functionality for editor tabs in the Editor (#20)
- Added InitFs reading support for Plants vs Zombies: Garden Warfare 1 and 2 (#11)
- Added visual when hovering over tabs in the Editor (#8)
- Added styling for ComboBox (#9)
- Added source code link to convient links section in Editor (#18)
- Revamped styling for cancel functionality during loading process (#37)
- Modified DisplayModuleInId option to be false by default
- Fixed InitFs loading for Need for Speed: Rivals, Need for Speed: Online, and Battlefield 4 (#10)
- Fixed references under reference tab not updating until selection changes (#17)
- Fixed numerous profile banners (#19)
- Fixed ScalableEmitterDocument asset not using the correct icon (#6)
- Fixed hard crashing when config gets corrupted
- Fixed minor inconsistencies with UI

Technical Changes
- Added writing functionality for ulong (#17)
- Added BC1_UNorm extended header for texture arrays (#17)
- Fixed opening certain textures that use SRGB flags (#33)
- Removed the reading and writing of int32 in Texture resource for Star Wars Battlefront II (#2)

Plugin Changes
- Added editor support for Localized Strings (#19)
- Fixed crash when removing all additional meshes in scene (#19)
- Fixed localized string export encoding (#1)
- Fixed escaping of characters in exported localized strings which have both quotes and commas (#1)

v1.0.6 (Alpha 5)
--------
- Config files are now stored in AppData
- Fixed an issue where type overrides weren't appearing in non-categorized property grids
- Fixed an issue where the Lua Editor wasn't open properly

v1.0.6 (Alpha 4)
--------
- Separated "Loading Mods" and "Applying Handlers"
- Added progress bar to "Applying Handlers"

v1.0.6 (Alpha 3)
--------
- Added support for launching games on other platforms (EA Desktop, EpicGames, and Steam)
- Added the ability for the Editor to apply exported mods located in "Mods/<selected_profile/"
- Fixed an issue where an sdk couldn't be created for Battlefield V

Plugin Support
- Added "LaunchPlatformPlugin"
- Added icon support for the Data Explorer Context Menu Item extension
- Modified the CustomEditorExecution extension into ExecutionActions (Example within the TestPlugin project)

v1.0.6 (Alpha 2)
--------
- Added TextureAsset duplication support (For some games)
- Added "Copy Guid" button to PointerRef Property Grid items
- Revamped Home Page
- Revamped InitFs Explorer
- Modified the PointerRefEditor objects list to prioritize objects with custom transient ids when sorting
- Modified the location of the Editor and Explorer menu items (Moved from Tools to  View)
- Modified the StructEditor's text to be a read-only Textbox instead of a TextBlock (Guids can now be selected again)
- Modified SubWorldReferenceObjectData to use a PointerRef  (Bundle) instead of a string (BundleName) apart of TestPlugin
- Modified the "Enter Key" window to specify the developers cannot provide the encryption key
- Fixed an issue where the ModData cas files weren't getting deleted between launches
- Fixed an issue where importing incorrect meshes through the MeshSetEditorPlugin would close the Editor instead of printing into the log
- Fixed an issue where the PropertyGrid couldn't filter non-exportable guids
- Fixed an issue where duplicated assets weren't getting assigned a new root instance guid
- Fixed an issue where Plants Vs Zombies Garden Warfare 1 would crash on startup
- Fixed an issue where assets couldn't be opened in the Legacy Explorer
- Fixed an issue where the Chunk/Res Explorer had an inconsistent style
- Fixed an issue where the Bundle Editor had an inconsistent style
- Fixed an issue where the Legacy Database Editor had an inconsistent style
- Fixed an issue where the Sound Editor's toolbar had an inconsistent style
- Fixed an issue where the Sound Editor's properties panel couldn't be scaled
- Fixed an issue where the Editor had visual artifacts due to an incorrect render edge mode

Plugin Support
- Moved duplication functionality to DuplicationPlugin
- Moved GetUnmodifiedEbx() into GetEbx() as a bool parameter, "getUnmodifiedData", and defaults to false.
- Added Custom Asset Manager extension
- Added Custom User Shader extension
- Added Custom Type Field extension
- Added Startup Action extension
- Added GetEbxByPrimaryInstanceGuid()
- Added "Modification Reason" and "Index" parameters to ItemModifiedEventArgs
- Modified the PluginValidForProfile and PluginNotValidForProfile to now take in the Profile Version instead of the Profile Name
- Modified numerous functions and members to be virtual within DeferredRenderScreen2 (Can now be overridden through plugins)

v1.0.6 (Alpha 1)
--------
- Added plugin support
- Moved all editors to plugin system
- Added Sound Import functionality
- Added Mesh Import functionality
- Added Bundle Editor
- Added cancel button to Mod Applying process
- Added modding categories to Mod Export window
- Added experimental NFS: Heat support
- Added InitFS Viewer
- Added Type Viewer
- Added Scan for Games functionality to Prelaunch window
- Added Refresh MeshVariations functionality
- Added warnings for games containing EasyAntiCheat
- Added BoxedValueRef editing functionality
- Added a new Type Editor for Event/Property/Link Connections in the Property Grid
- Moved to json format for Frosty Editor config
- Revamped Localized String Editor
- Revamped Sound Editor
- Revamped layout for Prelaunch window
- Redesigned theme

Plugin Support
- Added TypeEditor extension
- Added Menu extension
- Added Tab extension
- Added option extension
- Added Data Explorer Context Menu Item extension
- Added Asset Definition extension
- Added Localized String Database extension
- Added ThirdPartyDll extension
- Added Type Override extension
- Added Custom Handler extension

v1.0.5.9
--------
 - Added Battlefield: Hardline profile
 - Fix for FIFA20 launching issues

v1.0.5.8
--------
 - Added Plants vs Zombies: Battle for Neighbourville Read Only profile
 - Added the ability to update a games profile SDK when the game is updated
 - Export settings for meshes will now remember the last skeleton used
 - Added the ability to select the render device the viewport will use (From options)
 - Added the ability to merge ShaderBlockDepot changes from multiple mods
 - Fixed issue with exporting BFV meshes with skeletons

v1.0.5.7
--------
- Added FIFA20 full profile
- Updated SDK for SWBF2
- Updated SDK for BFV
- Updated SDK for Anthem
- Fixed crash when attempting to load meshes in BFV

v1.0.5.6
--------
- Added filtering to the property grid. Can filter by property name or by an internal/external guid
- Fixed an issue where newer format EBX were not rewriting correctly
- Fixed an issue where the editor would crash when trying to display an invalid reference
- Fixed some more reference assigning issues

v1.0.5.5
--------
- Fix for legacy db changes causing game to crash in Madden20
- Fix for crashing when attempting to edit network registry assets
- Small fix for ShaderBlockDepot boolean edits
- Fix for extra / detection in duplicate asset filename

v1.0.5.4
--------
- Added Madden20 full profile
- Added Plants vs Zombies Garden Warfare read only profile
- Added the ability to add and remove new root level instances to an ebx (via the View Instances dialog)
- Added the ability to rename and duplicate instances via same dialog
- Added the ability to copy and paste objects and arrays
- Added the ability to duplicate an asset (and change its type) comes with a long list of caveats
- Modifying mesh materials and object variations in SWBF2 will now update the appropriate ShaderBlockDepot files
- Added more inline classes to SWBF2 profile
- Fixed crash that would result when you saved at the same time an autosave was being performed
- Fixed an issue that would result in the pitch in FIFA19 appearing white (as well as potentially other bundle related issues)
- Fixed a couple of type info generation related issues for Mass Effect
- Fixed an issue where the PointerRef dropdown box would appear cut off, not allowing you to scroll all the way to the bottom
- Fixed setting a shader to null in a mesh material would result in a crash

v1.0.5.3
--------
- Fix to numerous assets not being able to be opened

v1.0.5.1
--------
- Fixed saving project with kit previewer open crashing
- Fixed crash when exporting skinned meshes from Anthem
- Fixed sound continuing to play when using the close all documents command

v1.0.5
------
- Added a reference viewer, allowing the user to see where an asset is referenced and what it references
- Added a bundle reference viewer, allowing the user to see what bundles an asset is in (was previously a right click to log option)
- Added read only profile for Anthem
- Added read only profile for Battlefield V
- Added read only profile for Need for Speed Rivals
- Added an experimental kit previewer for Fifa
- Added the ability to bookmark legacy items
- Added a few legacy asset editors/viewers (DB, DDS, BIG, AST, etc.)
- Added a shader compilation system for the renderer allowing the end user to author their own shaders to use in place of the built in shader
- Added experimental resource explorer, allowing the exporting and importing of raw res and chunk files
- Added experimental localized string viewer with the ability to export all strings and ids to a csv file (no editing)
- Added experimental ebx export to xml (found under tools)
- Added discord RPC functionality
- Added a linear transform editor that shows the position, rotation (as Yaw/Pitch/Roll) and scale
- Added a patch summary window when a game has been updated showing which files have been added/modified/removed
- Added an options window for configuring some basic Frosty options
- Added the ability to view texture and variation db locations for each variation of a mesh material
- Added FIFA19 full profile (editing now enabled)
- Added a new skeleton picker (allows filtering and folders)
- Added a branch tree view for conversations in DAI, MEA and Anthem, allowing the user to access previously inaccessible items
- Exporting a composite mesh will now export any embedded composite part transforms
- Improved start times of the application and apply times for most games
- Moved legacy viewer for Fifa/Madden to the same location as the data explorer with a menu item to switch between the two
- Revamped the property grid, allowing for increased functionality
- Revamped the mesh renderer, better rendering, and more responsive
- Fixed the save on close prompt, will cancel the close request if the user clicks the x instead of Yes or No
- Fixed a crash when exporting uncompressed volume textures as non DDS formats
- Fixed FIFA19 meshes exporting incorrectly
- Updated SDKs to the latest patch version

v1.0.4.5
--------
- Added a Battlefield4 profile
- Added the ability to import/export textures (2d/array/cube) to and from PNG/TGA/HDR and DDS
- Fixed an issue with Windows 10 update 1809 unable to launch modded games
- Updated various SDKs to latest patch version
- And other nice things

v1.0.4.4
--------
 - Added a read-only FIFA19 profile
 - Added Cubemap/Volume and Texture array import support
 - Fixed a crash when viewing specific SWBF2 models
 - Mouse over effects on list/tree controls now more consistent
 - Fixed an issue where PVZ2 changes would cause the game to crash

v1.0.4.3
--------
 - Added Madden NFL 19 profile
 - Added Plants vs Zombies 2 profile
 - Added Battlefield1 profile
 - Fixed numerous frosty window issues and enabled DPI support
 - Fixed crash with NFS16 and DAI when initially loading the data
 - Fixed an issue where legacy file changes in Fifa/Madden were not being applied correctly on project load

v1.0.4.2
--------
 - Fixed the modding process for Star Wars: Battlefront II after the latest patch changed the layout
 - Added taskbar progress to all tasks with a progress bar
 - Fixed issue with new projects with no modifications were being autosaved

v1.0.4.1
--------
 - Can now load other language databases via config using category Init and key Language (some examples include English,Russian,SimplifiedChinese,TraditionalChinese,etc.)
 - If language database for specified language does not exist, editor will not crash
 - Fixed issue with BC5 textures being improperly exported

v1.0.4
------
 - Config selection at launch
 - SVG Preview/Import/Export
 - AtlasTexture Preview/Import/Export
 - DelayLoadBundle explorer for DAI
 - IES Preview
 - NFS Payback support
 - Dialog paths saved to INI
 - New mod export window
 - Mod settings saved to project, mod author can also be set in INI to be used as default using category ModSettings and key Author
 - Various prompts to save project if unsaved
 - Autosave with options settable in INI using category Autosave and keys MaxCount and Period
 - Various UI tweaks
 - Auto hash text entered into int/uint fields and convert from hex if starting with 0x
 - Ebx writing speed improvements per change
 - Using actual Frostbite BRDF's in mesh preview renderer
 - Some classes now have descriptions
 - Saving project will correctly update open tab headers
 - Copy/Paste for property grid for all basic object types
 - Insert and RemoveAll added to list context menu
 - Variation database now only loads when opening a mesh for the first time (speeds up initial loading)
 - Prompt appears when opening an asset, instead of freezing UI on large assets
 - Data is accessible and editable while the game is running
 - “Find in Data Explorer” will now clear the Search Filter
 - You can now double click a class to create it in the Class Selection window
 - Filter auto focused on class selection window open
 - Improvements to texture import logic

v1.0.3.1
--------
- Fixed texture replacement crashing in SWBF2
- Added verification for symbolic link creation, error produced if any failed to create.
- Added the ability to create new VisualUnlockSkin/Part assets and MeshAndVariationPair assets
- Fixed issue with ini file getting corrupted causing a crash, now ini is recreated (user must reselect executable)

v1.0.3final
-----------
- Added Star Wars: Battlefront 2 game profile
- Added Wireframe render mode to mesh preview
- Filtering in data explorer now ignores case
- Fixed bug with Fifa18 meshes crashing on preview
- Updated SDKs for various games
- Set bcrypt.dll to compile without any VC dependencies (may or may not fix peoples issues)

v1.0.3alpha4
------------
- Added bookmark folders
- Added bookmark renaming
- Added Fifa18 game profile
- Added scrollable tab control for the main tab panel (instead of stacking)
- Added custom splash screen banners for each supported game
- Added new task dialog, provides more feedback during import/export activities
- Added new view modes for mesh preview (Base/Specular color, Normals, MaterialAO, Smoothness, Metallic, Reflectance, Reflections and Ambient)
- Changes to mesh materials are now reflected dynamically in render viewport (For tints/colors that have been implemented in the shader)
- Rendering improvements across all games (except NFS). Preview should now reflect game rendering more closely.
- Fixed numerous issues with composite mesh previews and mesh preview state
- Fixed sound preview to disable export/play buttons on unsupported sounds, and correctly reports sound has been exported
- Moved back to v1.0.2b bcrypt.dll until issues can be resolved properly

v1.0.3alpha3
------------
- Fixed bcrypt.dll compilation issues
- Fixed issue with DAI infinite load when a specific bundle was edited
- Fixed issue with DAI and insufficient memory, attempting to load localized texts
- Fixed crash with previewing and exporting meshes in SWBF and Fifa17

v1.0.3alpha2
------------
- Fixed out of date SDK used in MEA
- Disabled non working import button from sounds
- Packaged fifaconfig workaround with editor

v1.0.3alpha
-----------
- Fixed an issue with compressing certain files (Compression Failed error)
- LZ4 compression now used to compress data for games that use it (MEC, SWBF)
- Drastically reduced time and storage capacity it take to apply mods for all games
- Implemented new texture formats for preview and export
- Added Searching/Filtering of assets in the data explorer
- Added the ability to save bookmarks
- Added more advanced asset editing capabilities, including class instantiation, and removing elements from the middle of arrays
- Added mesh 3d preview (import to come)
- Added sound preview and export (import to come)
- Added lua asset editing (with lua compilation if required)
- Added support for DragonAge, NeedForSpeed, Fifa17
- Added rudimentary legacy file editing support for Fifa17

v1.0.2a
-------
 - Fixed certain assets showing a blank properties page

v1.0.2
------
- Array and ref editing added to property grid
- Localized string parser and index editor for property grid added
- Double click now expands property grid entry
- Tabbing through property grid values should be more consistent
- Unreferenced ebx classes can now be selected in the property grid for editing

v1.0.1b
-------
- Relaxed the checks for importing textures as it was flagging even correct 2d textures as not

v1.0.1a
-------
- Hotfix to not try and open a superbundle if it does not exist, but the toc does.

v1.0.1
------
- All ThirdParty DLLs are now unblocked automatically
- Ascii FBX, OBJ, and DAE options added to exporting meshes
- Previewing and exporting 2d array, cubemap, 3d textures now work correctly
- Disabled importing of 2d array, cubemap and 3d textures for now (original implementation would import them incorrectly)
- Can view individual slices of multi dimensional textures using the slices combobox
- Added an exception window for all unhandled global exceptions

v1.0.0 (Public Release)
-----------------------
- First release
