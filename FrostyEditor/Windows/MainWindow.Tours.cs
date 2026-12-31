using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using FrostyEditor.Docking;
using FrostyEditor.Scenery;
using FrostyEditor.Tours;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] the guided tours: every stop with its text and the place it shows. The names in FindPart are those of the templates
    public partial class MainWindow
    {
        internal const string EditorTourId = "editor", TourNamesKey = "ToursShowOldNames";

        // examples for someone who has nothing open. Other games show the first one they have
        private static readonly string[] tourModels =
        {
            "da3/factions/greywardens/appearances/uni_hm_warden/models/uni_hf_warden_hvy02a_model_mesh",
            "factions/crows/appearances/a_bdy_crw_spe_03/models/a_bdy_crw_spe_03_garment_cloth.rgz_mesh",
            "game/characters/ambient/amb_c(scorpion)/model/amb_scorpion_model_mesh"
        };
        private static readonly string[] tourTextures =
        {
            "DA3/Actors/Alistair/Appearances/Textures/bdy_hm_alistair01_d",
            "Factions/Crows/Appearances/a_BDY_CRW_MTR_01/Textures/a_BDY_CRW_MTR_01a_BClr",
            "Game/UI/MultiPlayer/Store_Cards/Character/MPStoreCard_TurianSoldierLocked"
        };

        internal List<Tour> GetTours()
        {
            List<Tour> tours = new List<Tour>
            {
                new Tour { Id = EditorTourId, Title = "The Editor", About = "What is where. About a minute.", Stops = unreal ? EditorStops() : OriginalStops() },
                new Tour { Id = "viewer", Title = "3D Viewer", About = "Turning, looks and parts of a model.", Stops = ViewerStops() }
            };
            if (FindMenuItem("Bundle Editor") != null)
                tours.Add(new Tour { Id = "bundles", Title = "Bundle Editor", About = "So the game loads what you add.", Stops = BundleStops() });
            if (FindMenuItem("Scenery Editor") != null)
                tours.Add(new Tour { Id = "scenery", Title = "Scenery Editor", About = "Move things around in Skyhold.", Stops = SceneryStops() });
            if (unreal)
                tours.Add(new Tour { Id = "windows", Title = "Windows and Monitors", About = "Make the screen your own.", Stops = WindowStops() });
            return tours;
        }

        internal void StartTours(IEnumerable<string> ids)
        {
            CommitTyped();
            TourGuide.Start(this, GetTours, ids, unreal && Config.Get(TourNamesKey, true));
        }

        // the windows that get darker
        internal IEnumerable<Window> TourWindows => new Window[] { this }.Concat(unreal ? docks.Windows : new DockWindow[0]);

        private void FillToursMenu()
        {
            toursMenuItem.Items.Clear();
            foreach (Tour tour in GetTours())
            {
                MenuItem item = Entry(tour.Title, null, () => StartTours(new[] { tour.Id }));
                item.ToolTip = tour.About;
                item.Height = 22;
                if (unreal)
                    item.Icon = new FrostyLineIcon { Kind = tour.Id == "viewer" ? "rotate-3d" : tour.Id == "bundles" ? "package" : tour.Id == "scenery" ? "castle" : tour.Id == "windows" ? "monitor" : "layout-dashboard" };
                toursMenuItem.Items.Add(item);
            }
        }

        #region -- The Editor --

        private List<TourStop> EditorStops()
        {
            TourStop browser = PanelStop("cb", "Content Browser", "Every mesh, texture, sound and text of the game. Pick a folder or type a name, then double-click an asset to open it.", "Data Explorer");
            AssetEntry opened = null;
            Action show = browser.Open;
            browser.Open = () =>
            {
                show();
                opened = GetOpenedAssetEntry();
            };
            browser.Try = "open any asset";
            browser.IsTried = () => GetOpenedAssetEntry() is AssetEntry entry && entry != opened;

            void OpenTexture() => OpenExample(tourTextures, "TextureAsset");
            TourStop details = PanelStop("details", "Details", "All values of the open asset. The ones you changed are yellow, and the small arrow at the end of the line puts the game's value back.", "Properties");
            Action showDetails = details.Open;
            details.Seconds = 30;
            details.Open = () =>
            {
                // not every asset has something to show there
                if (!HasPanel("details"))
                    OpenTexture();
                showDetails();
            };

            return new List<TourStop>
            {
                browser,
                new TourStop
                {
                    Title = "Out of the way and back",
                    Text = "This button hides the Content Browser and brings it back where it was. In a layout without it, such as Big View, it slides up from here. Ctrl+Space takes you to its search.",
                    Find = () => new[] { ui.BrowserButton }
                },
                new TourStop
                {
                    Title = "What you opened",
                    Text = "Meshes show in 3D, textures as a picture, sounds with their tracks. Assets you only look at share one tab at the top. Click the pin on that tab to keep it, or middle-click an asset to give it a tab of its own. The back button of your mouse takes you to the one before.",
                    Before = "the tabs in the middle, one for every asset",
                    Open = () =>
                    {
                        if (GetOpenedAssetEntry() == null)
                            OpenTexture();
                    },
                    Find = () => PanelPlace(DockNode.Documents)
                },
                details,
                PanelStop("changes", "My Changes", "Everything your project changes, in one list. Compare shows your version next to the game's, and the arrow after it takes the change back.", null),
                new TourStop
                {
                    Title = "Find Anything",
                    Text = "Can't remember where something is? Press Ctrl+P and type a part of its name. It finds assets, menu entries, options, panels and guides.",
                    Find = () => new[] { ui.FindButton }
                },
                new TourStop
                {
                    Title = "Test it, then share it",
                    Text = "Launch starts the game with your project. Export to Mod makes the file for the Mod Manager.",
                    Before = "Launch, and File > Export to Mod",
                    Find = () => new[] { ui.PlayButton, ui.ExportModButton }
                }
            };
        }

        private List<TourStop> OriginalStops()
        {
            AssetEntry opened = GetOpenedAssetEntry();
            return new List<TourStop>
            {
                new TourStop
                {
                    Title = "Data Explorer",
                    Text = "Every mesh, texture, sound and text of the game. Pick a folder or type a name, then double-click an asset to open it.",
                    Try = "open any asset",
                    IsTried = () => GetOpenedAssetEntry() is AssetEntry entry && entry != opened,
                    Find = () => new FrameworkElement[] { explorerTabControl, explorerTabContent }
                },
                new TourStop
                {
                    Title = "What you opened",
                    Text = "Every asset gets a tab at the top. Meshes show in 3D, textures as a picture, sounds with their tracks, and the values you can change are next to them.",
                    Find = () => new[] { tabContent }
                },
                new TourStop
                {
                    Title = "More about it",
                    Text = "The log, your bookmarks, the bundles the picked asset is in, and what uses it.",
                    Find = () => new FrameworkElement[] { miscTabControl, miscTabContent }
                },
                new TourStop
                {
                    Title = "Test it",
                    Text = "Launch starts the game with your project.",
                    Find = () => new[] { LaunchButton }
                },
                new TourStop
                {
                    Title = "Share it",
                    Text = "File > Export to Mod makes the file for the Mod Manager.",
                    Find = () => new[] { TopMenu("File") }
                },
                new TourStop
                {
                    Title = "Another look",
                    Text = "Every theme, and the Unreal layout with panels you can move to any place. Original brings this one back.",
                    Find = () => new[] { themesMenuItem }
                }
            };
        }

        private MenuItem TopMenu(string header) => menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.Header as string == header);

        // a closed panel opens for its stop and closes again after it
        private TourStop PanelStop(string id, string title, string text, string before)
        {
            bool wasOpen = true, wasDrawer = false, wasLegacyOpen = false;
            return new TourStop
            {
                Title = title,
                Text = text,
                Before = before,
                Open = () =>
                {
                    wasDrawer = drawerOpen;
                    wasOpen = docks.IsOpen(id);
                    wasLegacyOpen = docks.IsOpen("legacy");
                    if (id == "cb")
                        ShowBrowser();
                    else
                        docks.Show(id);
                },
                Leave = () =>
                {
                    if (id == "cb" && drawerOpen && !wasDrawer)
                        CloseDrawer();
                    else if (!wasOpen && docks.IsOpen(id) && id == "cb" && wasLegacyOpen)
                        docks.Close(id);
                    else if (!wasOpen && docks.IsOpen(id))
                        docks.Hide(id);
                },
                Find = () => PanelPlace(id)
            };
        }

        private IEnumerable<FrameworkElement> PanelPlace(string id)
        {
            DockPiece piece = docks.Find(id);
            if (piece == null)
                yield break;
            if (piece.IsBorrowed)
            {
                yield return ui.DrawerHost;
                yield break;
            }
            DockWindow window = docks.WindowOf(id);
            // its tabs are in the title bar
            if (window != null && window.Site.Root?.Groups.Count() == 1)
            {
                yield return TourShade.RootOf(window);
                yield break;
            }
            DependencyObject part = piece.Host;
            while (part != null && !(part is DockTabsView))
                part = VisualTreeHelper.GetParent(part);
            yield return part as FrameworkElement;
        }

        #endregion

        #region -- 3D viewer --

        private List<TourStop> ViewerStops()
        {
            // the drags that turned the model
            FrameworkElement view = null;
            int moves = 0;
            void Count(object sender, MouseEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed)
                    moves++;
            }
            void Release()
            {
                if (view != null)
                    view.PreviewMouseMove -= Count;
                view = null;
            }

            List<TourStop> stops = new List<TourStop>
            {
                new TourStop
                {
                    Title = "Turn the model",
                    Text = "Hold Alt and drag with the left button to turn around it, or drag with the right button to look around. The wheel goes closer, F shows all of it, and Home goes back to the first view.",
                    Before = "walking around it with the keys. They still work while you hold the right button",
                    Try = "turn the model",
                    Seconds = 90,
                    Open = () =>
                    {
                        moves = 0;
                        OpenTourModel();
                    },
                    Find = () =>
                    {
                        FrameworkElement found = FindPart(InFront, "PART_Renderer");
                        if (found != null && found != view)
                        {
                            Release();
                            view = found;
                            view.PreviewMouseMove += Count;
                        }
                        return new[] { found };
                    },
                    IsTried = () => moves > 12,
                    Leave = Release
                }
            };

            if (!unreal)
            {
                stops.Add(ViewerStop("Ways to look at it", "Lit is how it looks with light. The others show only its colors, the normals or the wire frame, for example.", null, "PART_RenderModeComboBox"));
                stops.Add(ViewerStop("Levels of detail", "The simpler versions of the model that the game uses from farther away. LOD 0 is the one up close.", null, "PART_LodComboBox"));
                stops.Add(ViewerStop("Everything about it", "Properties has its values and Variations its other looks. Mesh lists its sections, and Scene sets the light and the background.", null, "PART_MeshTabControl", "PART_MeshTabContent"));
                return stops;
            }

            stops.Add(ViewerStop("Ways to look at it", "Lit is how it looks with light. The others show only its colors, the normals or the wire frame, for example.", "View Mode", "modePill"));
            stops.Add(ViewerStop("What to show", "The ground, the grid, the numbers of the mesh and a list of the camera controls go on and off under Show. LOD next to it has the simpler versions that the game uses from farther away.", "the two grid buttons and Lod", "showPill", "lodPill"));
            TourStop parts = PanelStop("parts", "Parts", "The sections of the mesh. The eye hides one, and the lamp lights it up so you can see which one it is.", "the Mesh tab");
            TourStop looks = PanelStop("variations", "Variations", "The looks of the model that the game uses, as pictures. Click one to see it in the 3D view.", "the list in the Variations tab");
            stops.Add(parts);
            stops.Add(looks);
            TourStop compare = ViewerStop("Compare", "", null, "comparePill");
            compare.Open = () =>
            {
                bool canCompare = FindPart(InFront, "comparePill")?.IsEnabled == true;
                compare.Text = canCompare ? "Your version and the game's in one picture, with a line you can drag between them." : "Your version and the game's in one picture, with a line you can drag between them. The button wakes up as soon as you change the asset.";
                compare.Try = canCompare ? "click Compare" : null;
            };
            compare.IsTried = () => (FindPart(InFront, "comparePill") as ToggleButton)?.IsChecked == true;
            stops.Add(compare);
            return stops;
        }

        private TourStop ViewerStop(string title, string text, string before, params string[] names) => new TourStop
        {
            Title = title,
            Text = text,
            Before = before,
            Find = () => names.Select(name => FindPart(InFront, name))
        };

        private DependencyObject InFront => (TabControl.SelectedItem as FrostyTabItem)?.Content as DependencyObject;

        // one that is open already, else the picked one or one that fits
        private void OpenTourModel()
        {
            bool IsModel(AssetEntry entry) => entry is EbxAssetEntry && !entry.IsLocked && TypeLibrary.IsSubClassOf(entry.Type, "MeshAsset");

            if (IsModel(GetOpenedAssetEntry()))
                return;
            FrostyTabItem open = OpenTabs.LastOrDefault(item => item.Content is FrostyAssetEditor editor && IsModel(editor.AssetEntry));
            if (open != null)
            {
                open.IsSelected = true;
                return;
            }
            if (IsModel(dataExplorer.SelectedAsset))
                OpenAsset(dataExplorer.SelectedAsset);
            else
                OpenExample(tourModels, "SkinnedMeshAsset", "RigidMeshAsset");
        }

        private void OpenExample(string[] names, params string[] types)
        {
            EbxAssetEntry entry = names.Select(name => App.AssetManager.GetEbxEntry(name)).FirstOrDefault(found => found != null)
                ?? types.SelectMany(type => App.AssetManager.EnumerateEbx(type)).FirstOrDefault(found => !found.IsLocked);
            if (entry != null)
                OpenAsset(entry);
        }

        // by its name in a template or a window
        private static FrameworkElement FindPart(DependencyObject root, string name)
        {
            if (root == null)
                return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is FrameworkElement element && element.Name == name)
                    return element;
                if (FindPart(child, name) is FrameworkElement found)
                    return found;
            }
            return null;
        }

        #endregion

        #region -- Bundle Editor --

        private List<TourStop> BundleStops()
        {
            void Open()
            {
                if (InFront?.GetType().Name == "BundleEditor")
                    return;
                FrostyTabItem open = OpenTabs.LastOrDefault(item => item.Content?.GetType().Name == "BundleEditor");
                if (open != null)
                    open.IsSelected = true;
                else
                    RunMenuItem("Bundle Editor");
            }

            TourStop Add(string title, string text, string before, params string[] names) => new TourStop
            {
                Title = title,
                Text = text,
                Before = before,
                Seconds = 60,
                Open = Open,
                Find = () => names.Select(name => FindPart(InFront, name))
            };

            const string Why = "The game loads assets in groups, called bundles. An asset only shows up where one of its bundles is loaded, so a new one has to go into the right ones first.";
            if (!unreal)
            {
                return new List<TourStop>
                {
                    Add("Why bundles matter", Why, null, "usual"),
                    Add("1. Pick the bundle", "Pick the kind of bundle and type a part of its name. Mark Bundle under the list remembers the picked one, so you can fill several at once.", null, "PART_BundleTypeComboBox", "PART_BundleFilterTextBox", "PART_BundlesListBox"),
                    Add("2. See what's in it", "Everything the picked bundle loads. The buttons above add the asset picked in the Data Explorer, or take one out again.", null, "PART_SuperBundleTextBox", "PART_DataExplorer"),
                    Add("3. Fill several at once", "The list at the bottom shows the assets and bundles you marked. Add Marked to Marked Bundles puts every marked asset into every marked bundle.", null, "PART_MarkedComboBox", "PART_MarkedListBox")
                };
            }
            return new List<TourStop>
            {
                Add("Why bundles matter", Why, null, "panes"),
                Add("1. Pick the bundle", "Pick the kind of bundle and type a part of its name. The box at the front of a line marks it, so you can fill several at once.", null, "bundlePane"),
                Add("2. See what's in it", "Everything the picked bundle loads. What your project added is yellow. The buttons below add the asset picked in the Content Browser, or take one out again.", null, "assetPane"),
                Add("3. Fill several at once", "Your marked assets and bundles come together here. One click adds every marked asset to every marked bundle, or takes them out again.", "the buttons between the lists", "markedPane")
            };
        }

        #endregion

        #region -- Scenery Editor --

        private List<TourStop> SceneryStops()
        {
            SceneryEditorWindow Window() => Application.Current.Windows.OfType<SceneryEditorWindow>().FirstOrDefault(window => window.IsVisible);

            TourStop Add(string title, string text, params string[] names)
            {
                TourStop stop = new TourStop { Title = title, Text = text, Find = () => names.Select(name => FindPart(Window(), "PART_" + name)) };
                stop.Open = () =>
                {
                    stop.Seconds = Window() == null ? 120 : 4;
                    if (Window() == null)
                        RunMenuItem("Scenery Editor");
                };
                return stop;
            }

            // the first of them that shows
            TourStop AddEither(string title, string text, string name, string otherText, string otherName)
            {
                TourStop stop = Add(title, text);
                stop.Find = () =>
                {
                    FrameworkElement part = FindPart(Window(), "PART_" + name);
                    bool shows = part?.IsVisible == true;
                    stop.Text = shows ? text : otherText;
                    return new[] { shows ? part : FindPart(Window(), "PART_" + otherName) };
                };
                return stop;
            }

            // its own controls have no tools for that
            TourStop map = Add("The map", "");
            map.Find = () =>
            {
                map.Text = FindPart(Window(), "PART_ToolsBar")?.IsVisible == true
                    ? "Click a thing to pick it. Hold the right button to look around, and fly with W, A, S and D while you do. F takes you to what you picked."
                    : "Click a thing to pick it. Fly with W, A, S and D, slide the map with the left button and turn it with the right one. Shift+F takes you to what you picked.";
                return new[] { FindPart(Window(), "PART_View") };
            };
            const string Catalog = "Double-click a model in the Catalog to put it into the room. Add Piece at the top does the same with a click on the map.";
            return new List<TourStop>
            {
                map,
                Add("Rooms and things", "Every room with all that's in it. The eye at the front hides a thing, and a star means it isn't saved yet.", "Search", "OnlyChanges", "Scene"),
                AddEither("Add something new", Catalog, "CatalogPane", "This opens the Catalog. " + Catalog, "CatalogButton"),
                AddEither("Move, turn, resize", "W moves the picked thing, E turns it and R makes it bigger or smaller. Its numbers are in Transform on the left.", "ToolsBar", "Drag the picked thing to move it, with Shift up and down. Ctrl and the mouse wheel turn it. Its numbers are in Transform on the left.", "View"),
                Add("When it shows", "Skyhold changes with the story. Pick a step here to see it at that point.", "StoryPill")
            };
        }

        #endregion

        #region -- Windows and monitors --

        private List<TourStop> WindowStops()
        {
            // Details hides itself for tabs without values
            TourStop panel = null, details = PanelStop("details", "", "", null), references = PanelStop("refs", "", "", null);
            TourStop move = new TourStop { Title = "Move a panel", Find = () => panel.Find(), Leave = () => panel.Leave() };
            move.Open = () =>
            {
                panel = HasPanel("details") ? details : references;
                panel.Open();
                move.Text = docks.IsApart
                    ? "Drag a panel by its tab. Drop it on another one, and the two share a window. Next to others it lines up, and between two of them it makes room for itself."
                    : "Drag a panel by its tab. Drop it on another one to put it beside that one or into the same tabs, or let go outside to give it a window of its own.";
            };
            return new List<TourStop>
            {
                move,
                new TourStop
                {
                    Title = "Panels that float",
                    Text = "Windows of their own snap to each other while you drag them. With Shift they also take over the size, and with Alt they go anywhere you like. This menu has it under Snap Floating Panels.",
                    Find = () => new[] { TopMenu("Window") }
                },
                new TourStop
                {
                    Title = "All at once",
                    Text = "This menu has ready-made layouts and the ones you saved. It also puts every panel into its own window, over all the monitors you want, or all of them back into one.",
                    Find = () => new[] { ui.LayoutButton }
                },
                new TourStop
                {
                    Title = "Closed something?",
                    Text = "The Window menu lists every panel, with a tick at the open ones. A closed one comes back where it was.",
                    Find = () => new[] { TopMenu("Window") }
                }
            };
        }

        #endregion
    }
}
