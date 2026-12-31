using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Frosty.Core;
using FrostyCore;

namespace FrostyEditor.Scenery
{
    // the pills over the map and their lists, the panes, the line at the bottom and the right click menu
    public partial class SceneryEditor
    {
        // the colors and styles of this window, also for what opens outside of it
        public static ResourceDictionary Look { get; } = new ResourceDictionary { Source = new Uri("/FrostyEditor;component/Themes/SceneryStyle.xaml", UriKind.Relative) };

        #region -- Options --

        private CheckBox ConnectOption(string part, string option, bool standard, Action<bool> use)
        {
            CheckBox box = Part<CheckBox>(part);
            box.IsChecked = Config.Get(option, standard);
            use(box.IsChecked == true);
            box.Click += (s, e) =>
            {
                use(box.IsChecked == true);
                Save(option, box.IsChecked == true);
            };
            return box;
        }

        private static void Save<T>(string option, T value)
        {
            Config.Add(option, value);
            Config.Save();
        }

        // as if it was clicked
        private static void Turn(CheckBox box)
        {
            box.IsChecked = box.IsChecked != true;
            box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        private void ConnectSteps(string part, string option, int standard, double[] steps, Action<double> use)
        {
            ComboBox box = Part<ComboBox>(part);
            box.SelectedIndex = Math.Max(0, Math.Min(steps.Length - 1, Config.Get(option, standard)));
            use(steps[box.SelectedIndex]);
            box.SelectionChanged += (s, e) =>
            {
                use(steps[box.SelectedIndex]);
                Save(option, box.SelectedIndex);
            };
        }

        private void ConnectSlider(string part, string option, int standard, Func<double, string> use)
        {
            ValueSlider slider = Part<ValueSlider>(part);
            slider.Value = Config.Get(option, standard);
            slider.Text = use(slider.Value);
            slider.ValueChanged += (s, e) =>
            {
                slider.Text = use(slider.Value);
                Save(option, (int)slider.Value);
            };
        }

        private readonly List<Popup> popups = new List<Popup>();

        private void ConnectPopup(string button, string list)
        {
            ToggleButton pill = Part<ToggleButton>(button);
            Popup popup = Part<Popup>(list);
            popups.Add(popup);
            pill.Click += (s, e) => popup.IsOpen = pill.IsChecked == true;
            // a click on the pill closes the list, and must not open it again
            popup.Opened += (s, e) =>
            {
                pill.IsHitTestVisible = false;
                // so that Escape closes it
                map.Focus();
            };
            popup.Closed += (s, e) =>
            {
                pill.IsHitTestVisible = true;
                pill.IsChecked = false;
                // the keys move the map again
                map.Focus();
            };
            // after a click on a box in the list the keys go there
            popup.Child.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape)
                    return;
                popup.IsOpen = false;
                e.Handled = true;
            };
        }

        #endregion

        #region -- View --

        private void ConnectView()
        {
            map.Level = level;
            ConnectPopup("SceneOptions", "SceneOptionsList");
            ConnectPopup("SnapPill", "SnapList");
            ConnectPopup("ViewPill", "ViewList");
            ConnectPopup("Show", "ShowList");

            Popup views = Part<Popup>("ViewList");
            void ConnectGo(string part, Action go) => Part<ButtonBase>(part).Click += (s, e) =>
            {
                views.IsOpen = false;
                Try(go);
            };
            ConnectGo("GoThere", GoToPicked);
            ConnectGo("FitMap", () => map.ShowRoom());
            ConnectGo("FitLevel", ShowLevel);
            Part<ButtonBase>("TurnLeft").Click += (s, e) => map.TurnStep(-1);
            Part<ButtonBase>("TurnRight").Click += (s, e) => map.TurnStep(1);

            ValueSlider tilt = Part<ValueSlider>("Tilt");
            void ShowTilt()
            {
                tilt.Maximum = map.MostTilt;
                tilt.Value = map.Tilt;
                tilt.Text = Math.Round(map.Tilt) + "°";
            }
            tilt.ValueChanged += (s, e) =>
            {
                if (map.Tilt != tilt.Value)
                    map.Tilt = tilt.Value;
                tilt.Text = Math.Round(map.Tilt) + "°";
            };
            map.Turned += ShowTilt;

            RadioButton perspective = Part<RadioButton>("Perspective"), fromAbove = Part<RadioButton>("FromAbove");
            TextBlock viewName = Part<TextBlock>("ViewName");
            void ShowPerspective(bool on)
            {
                map.IsPerspective = on;
                viewName.Text = on ? "Perspective" : "From Above (Deprecated)";
                ShowTilt();
            }
            void Look(bool on)
            {
                ShowPerspective(on);
                ShowControls();
            }
            bool isPerspective = Config.Get("SceneryEditorPerspective", true);
            (isPerspective ? perspective : fromAbove).IsChecked = true;
            ShowPerspective(isPerspective);
            perspective.Click += (s, e) => Save("SceneryEditorPerspective", true);
            fromAbove.Click += (s, e) => Save("SceneryEditorPerspective", false);
            perspective.Checked += (s, e) => Look(true);
            fromAbove.Checked += (s, e) => Look(false);
            map.CardFailed += () =>
            {
                perspective.IsEnabled = false;
                fromAbove.IsChecked = true;
            };

            ConnectSlider("FieldOfView", "SceneryEditorFieldOfView", 50, value =>
            {
                map.FieldOfView = value;
                return value + "°";
            });
            // two steps are twice as fast
            ConnectSlider("Speed", "SceneryEditorSpeed", 0, value =>
            {
                map.Speed = Math.Min(10, Math.Pow(2, value / 2));
                return map.Speed.ToString("0.#", CultureInfo.InvariantCulture) + "x";
            });
            ConnectSlider("Climb", "SceneryEditorClimbOffset", 0, value =>
            {
                map.ClimbOffset = value;
                return value.ToString("+0;-0;0", CultureInfo.InvariantCulture) + (value == -5 ? ", stays level" : "");
            });
            ConnectOption("InvertTurn", "SceneryEditorInvertTurn", false, on => map.IsTurnInverted = on);
            ConnectOption("InvertTilt", "SceneryEditorInvertTilt", false, on => map.IsTiltInverted = on);
            ConnectOption("GroundOpen", "SceneryEditorFlyThroughGround", true, on => map.IsGroundOpen = on);

            // the short side in pixels, the castle's walls are strips of 2048 x 8192
            ConnectSteps("Textures", "SceneryEditorTextures", 3, new double[] { 0, 256, 512, 1024, 2048, int.MaxValue }, size => map.SharpestTexture = (int)size);
            ConnectTools();

            ConnectOption("Ground", "SceneryEditorShowGround", true, on =>
            {
                map.ShowsGround = on;
                if (on && isLevelRead && !isGroundRead)
                    Try(() => ReadMap(shownRoom?.Entry));
                map.Outside = ground;
            });
            ConnectOption("Plants", "SceneryEditorShowPlants", true, on => map.ShowsPlants = on);
            ConnectOption("RoomFrame", "SceneryEditorShowRoomFrame", false, on => map.ShowsRoomFrame = on);
            ConnectOption("Dim", "SceneryEditorDimOtherRooms", true, on => map.IsDimmed = on);
            ConnectOption("Compass", "SceneryEditorShowCompass", true, on => map.ShowsCompass = on);
            ConnectOption("DragHelp", "SceneryEditorShowDragHelp", true, on => map.ShowsDragHelp = on);
            ConnectOption("SpeedTable", "SceneryEditorShowSpeed", false, on => map.ShowsSpeed = on);
            CheckBox keyHelp = ConnectOption("KeyHelp", "SceneryEditorShowKeyHelp", true, on => map.ShowsKeyHelp = on);
            map.KeyHelpClosed += () => Turn(keyHelp);

            // the lists that a click opens over the map start under the pills
            FrameworkElement pills = Part<FrameworkElement>("Pills"), pillRow = Part<FrameworkElement>("PillRow");
            pillRow.SizeChanged += (s, e) => map.TopInset = pills.Margin.Top + pillRow.ActualHeight;
        }

        private void ConnectTools()
        {
            RadioButton[] tools = Part<Panel>("Tools").Children.OfType<RadioButton>().ToArray();
            for (int i = 0; i < tools.Length; i++)
            {
                MapTool tool = (MapTool)i;
                tools[i].IsChecked = map.Tool == tool;
                tools[i].Checked += (s, e) => map.Tool = tool;
                tools[i].Click += (s, e) => map.Focus();
            }
            map.ToolChanged += tool => tools[(int)tool].IsChecked = true;
            ConnectOption("UnrealControls", "SceneryEditorUnrealControls", true, on => ShowControls());
            CheckBox ownAxes = Part<CheckBox>("OwnAxes");
            void ShowAxes()
            {
                // a thing can only be bigger along itself
                ownAxes.IsEnabled = map.Tool != MapTool.Resize;
                ownAxes.Content = map.UsesOwnAxes || !ownAxes.IsEnabled ? "Local" : "World";
            }
            ConnectOption("OwnAxes", "SceneryEditorOwnAxes", false, on =>
            {
                map.UsesOwnAxes = on;
                ShowAxes();
            });
            ownAxes.Click += (s, e) => map.Focus();
            map.ToolChanged += tool => ShowAxes();
            map.AxesAsked += () => Turn(ownAxes);
            CheckBox snap = ConnectOption("Snap", "SceneryEditorSnap", false, on =>
            {
                map.IsSnapping = on;
                ShowSnap();
            });
            map.SnapAsked += () => Turn(snap);
            Slider speed = Part<Slider>("Speed");
            map.SpeedAsked += steps => speed.Value += steps;
            ConnectSteps("MoveSnap", "SceneryEditorMoveSnap", 2, new[] { 0.01, 0.05, 0.1, 0.25, 0.5, 1, 2, 4 }, step =>
            {
                map.MoveSnap = step;
                ShowSnap();
            });
            ConnectSteps("TurnSnap", "SceneryEditorTurnSnap", 2, new double[] { 1, 5, 10, 15, 30, 45, 90 }, step => map.TurnSnap = step);
            ConnectSteps("SizeSnap", "SceneryEditorSizeSnap", 1, new[] { 0.1, 0.25, 0.5 }, step => map.SizeSnap = step);
            ConnectOption("UseTables", "SceneryEditorUseTables", true, on => map.UsesTables = on);
            ConnectOption("StickToFloor", "SceneryEditorStickToFloor", true, on => map.SticksToFloor = on);
        }

        // from above there are only the basic ones
        private void ShowControls()
        {
            bool isUnreal = Part<CheckBox>("UnrealControls").IsChecked == true && map.IsPerspective;
            map.HasUnrealControls = isUnreal;
            Part<UIElement>("ToolsBar").Visibility = isUnreal ? Visibility.Visible : Visibility.Collapsed;
            Part<UIElement>("SnapSteps").IsEnabled = isUnreal;
            Part<Button>("GoThere").Tag = isUnreal ? "F" : "";
            dropButton.ToolTip = "Puts it on the floor under it" + (isUnreal ? "" : " (F)");
            ShowSnap();
            ShowNote();
            // the pills are somewhere else now, and an open list only follows when it is told to
            Popup views = Part<Popup>("ViewList");
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                views.HorizontalOffset++;
                views.HorizontalOffset--;
            }));
        }

        private void ShowSnap()
        {
            Part<TextBlock>("SnapName").Text = !map.HasUnrealControls || !map.IsSnapping ? "Snap" : "Snap " + (map.MoveSnap < 1 ? Math.Round(map.MoveSnap * 100) + " cm" : map.MoveSnap + " m");
        }

        #endregion

        #region -- Story --

        private Slider momentSlider;
        private RadioButton anyTimeButton;
        private RadioButton[] momentButtons;
        private Run momentName;
        private TextBlock momentHint;
        private CheckBox editsBox;
        private bool editsStep;

        private void ConnectStory()
        {
            momentSlider = Part<Slider>("Moment");
            momentName = Part<Run>("MomentName");
            momentHint = Part<TextBlock>("MomentHint");
            anyTimeButton = Part<RadioButton>("AnyTime");
            Panel moments = Part<Panel>("Moments");
            momentButtons = StoryMoment.All.Select(m => new RadioButton { Content = m.Name, GroupName = anyTimeButton.GroupName }).ToArray();
            for (int i = 0; i < momentButtons.Length; i++)
            {
                int moment = i;
                momentButtons[i].SetResourceReference(StyleProperty, "SceneryRowRadio");
                momentButtons[i].Click += (s, e) =>
                {
                    momentSlider.Value = moment;
                    ShowMoment(false);
                };
                moments.Children.Add(momentButtons[i]);
            }
            momentSlider.Maximum = StoryMoment.All.Count - 1;
            momentSlider.ValueChanged += (s, e) => ShowMoment(false);
            // the first step too, where the slider already stands
            momentSlider.PreviewMouseLeftButtonDown += (s, e) => ShowMoment(false);
            anyTimeButton.Click += (s, e) => ShowMoment(true);
            ConnectPanel("StoryPill", "StoryList");
            editsBox = ConnectOption("EditsStep", "SceneryEditorChangeAtStep", true, on =>
            {
                editsStep = on;
                ShowStoryMode();
                ShowButtons();
            });
            editsBox.Click += (s, e) => map.Focus();
            ShowMoment(true);

            GameUpgrades built = (GameUpgrades)Config.Get("SceneryEditorUpgrades", 0);
            map.Upgrades = built;
            ConnectUpgrade("CourtyardUpgrade", built, GameUpgrades.Courtyard, GameUpgrades.Infirmary, GameUpgrades.SparringRing);
            ConnectUpgrade("TowerUpgrade", built, GameUpgrades.Tower, GameUpgrades.MageTower, GameUpgrades.TemplarTower);
            ConnectUpgrade("GardenUpgrade", built, GameUpgrades.Garden, GameUpgrades.ChantryGarden, GameUpgrades.HerbGarden);
        }

        // one that stays open next to the map until its pill is clicked again
        private void ConnectPanel(string button, string list)
        {
            Part<ToggleButton>(button).Click += (s, e) => map.Focus();
            // the arrow keys belong to the map again, but a list that just opened has to stay
            Part<UIElement>(list).AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) =>
            {
                if (!(Mouse.Captured is ComboBox) && !(e.Source is ComboBox) && !(e.Source is ComboBoxItem))
                    map.Focus();
            }), true);
        }

        private void ShowMoment(bool isAnyTime)
        {
            int moment = isAnyTime ? RoomMap.AnyTime : (int)Math.Round(momentSlider.Value);
            anyTimeButton.IsChecked = isAnyTime;
            for (int i = 0; i < momentButtons.Length; i++)
                momentButtons[i].IsChecked = i == moment;
            momentName.Text = isAnyTime ? "All steps" : StoryMoment.All[moment].Name;
            map.Moment = moment;
            momentHint.Text = moment != 1 && moment != 2 ? "" : "Adamant and Halamshiral can be done in either order. What you change at one of them doesn't show at the other. "
                + "For whichever comes first, set the thing to “" + StoryStep.Known[0].Name + "” under Details.";
            momentHint.Visibility = momentHint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            editsBox.IsEnabled = moment > 0;
            ShowStoryMode();
            editsBox.ToolTip = moment > 0 ? "Ticked: what you hide, move or add is that way from “" + StoryStep.Known[moment].Name + "” on, and before it stays as it was.\nNot ticked: the story only changes what this map shows, and your changes count for the whole story."
                : "Pick a step after a quest in the Story list to change things from that step on. Now your changes count for the whole story.";
            ShowSpot(false);
            ShowButtons();
        }

        // whether the picked step only shows or also changes something
        private void ShowStoryMode()
        {
            if (editsBox == null)
                return;
            bool isEdit = editsStep && editsBox.IsEnabled;
            Border label = Part<Border>("StoryMode");
            label.Visibility = map.Moment == RoomMap.AnyTime ? Visibility.Collapsed : Visibility.Visible;
            label.SetResourceReference(Border.BackgroundProperty, isEdit ? "WarningBrush" : "SecondaryFontBrush");
            Part<TextBlock>("StoryModeName").Text = isEdit ? "Edit Mode" : "Preview Mode";
            TextBlock hint = Part<TextBlock>("StoryModeHint");
            hint.Visibility = label.Visibility;
            hint.Text = isEdit ? "Edit Mode: what you hide, move or add counts from this step on."
                : "Preview Mode: only shows this step, and your changes count for the whole story." + (editsBox.IsEnabled ? " Tick Change at this step to change things from here on." : "");
        }

        private void ConnectUpgrade(string part, GameUpgrades built, GameUpgrades choice, params GameUpgrades[] options)
        {
            ComboBox box = Part<ComboBox>(part);
            box.SelectedIndex = Array.IndexOf(options, built & choice) + 1;
            box.SelectionChanged += (s, e) =>
            {
                map.Upgrades = map.Upgrades & ~choice | (box.SelectedIndex > 0 ? options[box.SelectedIndex - 1] : GameUpgrades.None);
                Save("SceneryEditorUpgrades", (int)map.Upgrades);
            };
        }

        #endregion

        #region -- Floors --

        private Panel floorRows;
        private Run floorName;
        private ToggleButton floorPill;
        private readonly HashSet<string> foldedFloors = new HashSet<string>();
        private readonly HashSet<string> openFloors = new HashSet<string>();

        private void ConnectFloors()
        {
            floorRows = Part<Panel>("Floors");
            floorName = Part<Run>("FloorName");
            floorPill = Part<ToggleButton>("FloorPill");
            ConnectPanel("FloorPill", "FloorList");
            floorPill.Click += (s, e) => ShowFloors(true);
            map.FloorsChanged += () => ShowFloors(false);
            ConnectOption("AllFloors", "SceneryEditorListAllFloors", false, on => map.ListsAllFloors = on);
            FrameworkElement view = Part<FrameworkElement>("View"), pills = Part<FrameworkElement>("PillRow"), floors = Part<FrameworkElement>("FloorScroller"), story = Part<FrameworkElement>("StoryScroller");
            void Fit(object sender, SizeChangedEventArgs e)
            {
                double left = view.ActualHeight - pills.ActualHeight - 40;
                floors.MaxHeight = Math.Max(80, left - 40);
                story.MaxHeight = Math.Max(80, left);
            }
            view.SizeChanged += Fit;
            pills.SizeChanged += Fit;
        }

        // the list only while it is open
        private void ShowFloors(bool isNew)
        {
            floorName.Text = map.Floors.Count == 0 ? "None" : map.IsAll ? "All" : map.ShownLand?.Name ?? ToFloor(map.FloorHeight);
            if (floorPill.IsChecked != true)
                return;
            floorRows.Children.Clear();
            RadioButton shown = AddFloor("All Floors", map.IsAll, () => map.PickFloor(0, true));
            var floors = map.Floors.Select(f => (Height: f, Land: (LandStep)null)).Concat(map.Land.Select(l => (Height: l.From, Land: l))).OrderByDescending(f => f.Height);
            var groups = floors.GroupBy(f => level.GroupOfFloor(f.Height)).ToList();
            foreach (var group in groups)
            {
                bool hasShown = !map.IsAll && group.Any(f => f.Height == map.FloorHeight && f.Land == map.ShownLand);
                bool isOpen = groups.Count == 1 || openFloors.Contains(group.Key) || !foldedFloors.Contains(group.Key) && (hasShown || group.Any(f => f.Height == map.MainFloor));
                if (groups.Count > 1)
                    AddFloorGroup(group.Key, group.Count(), isOpen);
                if (!isOpen)
                    continue;
                foreach (var (floor, land) in group)
                {
                    bool isShown = hasShown && floor == map.FloorHeight && land == map.ShownLand, isOfPicked = land != null ? land == map.LandOfPicked : floor == map.FloorOfPicked;
                    string note = land == null ? floor == map.MainFloor ? "main floor" : "" : land.Note;
                    RadioButton row = AddFloor((land?.Name ?? ToFloor(floor)) + (note == "" ? "" : "   " + note) + (isOfPicked ? "   picked thing" : ""), isShown, () => map.PickFloor(floor, false, land));
                    if (isShown)
                        shown = row;
                }
            }
            if (isNew)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(shown.BringIntoView));
        }

        private static string ToFloor(double floor) => floor.ToString("0.00", CultureInfo.InvariantCulture);

        private RadioButton AddFloor(string text, bool isShown, Action pick)
        {
            RadioButton row = new RadioButton { Content = text, IsChecked = isShown, GroupName = "SceneryFloors" };
            row.SetResourceReference(StyleProperty, "SceneryRowRadio");
            row.Click += (s, e) => pick();
            floorRows.Children.Add(row);
            return row;
        }

        private void AddFloorGroup(string name, int count, bool isOpen)
        {
            StackPanel text = new StackPanel { Orientation = Orientation.Horizontal };
            text.Children.Add(new SceneIcon { Kind = isOpen ? "Down" : "Right", Width = 13, Height = 13, Margin = new Thickness(-23, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            text.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            Button heading = new Button { Content = text, Tag = count.ToString() };
            heading.SetResourceReference(StyleProperty, "SceneryRowButton");
            heading.Click += (s, e) =>
            {
                (isOpen ? foldedFloors : openFloors).Add(name);
                (isOpen ? openFloors : foldedFloors).Remove(name);
                ShowFloors(false);
            };
            floorRows.Children.Add(heading);
        }

        #endregion

        #region -- Panes --

        // the project may have something to save now
        public event Action Changed;

        private bool isCatalogOpen;
        private TextBlock unsavedText;
        private TextBlock roomName;
        private TextBlock underMouse;

        private void ConnectPanes()
        {
            unsavedText = Part<TextBlock>("Unsaved");
            roomName = Part<TextBlock>("RoomName");
            underMouse = Part<TextBlock>("UnderMouse");
            TextBlock speeds = Part<TextBlock>("Speeds");
            map.SpeedChanged += () => speeds.Text = map.PerSecond;

            ColumnDefinition left = Part<ColumnDefinition>("LeftColumn"), catalogColumn = Part<ColumnDefinition>("CatalogColumn");
            RowDefinition sceneRow = Part<RowDefinition>("SceneRow"), detailsRow = Part<RowDefinition>("DetailsRow");
            int share = Math.Max(10, Math.Min(90, Config.Get("SceneryEditorSceneShare", 55)));
            sceneRow.Height = new GridLength(share, GridUnitType.Star);
            detailsRow.Height = new GridLength(100 - share, GridUnitType.Star);
            Part<Thumb>("LeftSplitter").DragCompleted += (s, e) => Save("SceneryEditorLeftWidth", (int)left.ActualWidth);
            Part<Thumb>("RowSplitter").DragCompleted += (s, e) => Save("SceneryEditorSceneShare", (int)Math.Round(100 * sceneRow.ActualHeight / (sceneRow.ActualHeight + detailsRow.ActualHeight)));

            catalog = Part<Catalog>("Catalog");
            catalog.AddAsked += model => Try(() => AddFound(model));
            catalog.ViewAsked += model => Try(() => ViewModel(model));
            catalog.PlaceAsked += item => Try(() => GoTo(item));
            Thumb catalogSplitter = Part<Thumb>("CatalogSplitter");
            catalogSplitter.DragCompleted += (s, e) => Save("SceneryEditorCatalogWidth", (int)catalogColumn.ActualWidth);
            ToggleButton catalogButton = Part<ToggleButton>("CatalogButton");
            FrameworkElement catalogPane = Part<FrameworkElement>("CatalogPane");
            // the map keeps some room, also in a smaller window than last time
            void FitPanes()
            {
                double most = Math.Max(0, ActualWidth - 270), least = isCatalogOpen ? 200 : 0;
                double width = Math.Max(left.MinWidth, Math.Min(Math.Min(left.MaxWidth, most - least), Config.Get("SceneryEditorLeftWidth", 312)));
                left.Width = new GridLength(width);
                catalogColumn.Width = new GridLength(isCatalogOpen ? Math.Max(least, Math.Min(Math.Min(900, most - width), Config.Get("SceneryEditorCatalogWidth", 264))) : 0);
            }
            SizeChanged += (s, e) => FitPanes();
            void ShowCatalog(bool on)
            {
                isCatalogOpen = on;
                catalogButton.IsChecked = on;
                catalogPane.Visibility = catalogSplitter.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                catalogColumn.MinWidth = on ? 200 : 0;
                FitPanes();
                if (on && !catalog.IsFilled && isLevelRead)
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Try(FillCatalog)));
            }
            ShowCatalog(Config.Get("SceneryEditorCatalogOpen", true));
            void KeepCatalog(bool on)
            {
                ShowCatalog(on);
                Save("SceneryEditorCatalogOpen", on);
            }
            catalogButton.Click += (s, e) => KeepCatalog(catalogButton.IsChecked == true);
            Part<ButtonBase>("CloseCatalog").Click += (s, e) => KeepCatalog(false);

            ToggleButton logButton = Part<ToggleButton>("LogButton");
            FrameworkElement logPane = Part<FrameworkElement>("LogPane");
            TextBox log = Part<TextBox>("LogText");
            log.TextChanged += (s, e) => log.ScrollToEnd();
            logButton.Click += (s, e) =>
            {
                bool on = logButton.IsChecked == true;
                logPane.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (on)
                {
                    (App.Logger as FrostyLogger)?.AddBinding(log, TextBox.TextProperty);
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(log.ScrollToEnd));
                }
                else
                    BindingOperations.ClearBinding(log, TextBox.TextProperty);
            };
        }

        private void FillCatalog()
        {
            if (catalog.IsFilled)
                return;
            if (roomThings == null)
                ReadLevel();
            catalog.Fill(level, roomThings.SelectMany(r => r));
            catalog.GoIn(shownRoom?.Entry, shownRoom?.Name);
        }

        private void ShowStatus()
        {
            int unsaved = Rows.SelectMany(r => r.Unsaved).Except(Rows.SelectMany(r => r.Behind)).Count();
            unsavedText.Text = unsaved == 0 ? "" : unsaved == 1 ? "1 change not saved" : unsaved + " changes not saved";
            roomName.Text = shownRoom?.BestName ?? level.Name;
            Changed?.Invoke();
        }

        private void ShowUnderMouse(double x, double z, double floor, MapItem item)
        {
            underMouse.Text = string.Format(CultureInfo.InvariantCulture, "X {0:0.0}   Z {1:0.0}   {2}", x, z, double.IsNaN(floor) ? "no floor known" : "floor " + floor.ToString("0.0#", CultureInfo.InvariantCulture))
                + (item == null ? "" : "   " + item.Name + (item.Room == shownRoom?.Entry ? "" : ", from " + item.Room.Filename));
        }

        #endregion

        #region -- Menu --

        private void ShowMenu(MapItem item, List<MapItem> all, Point3D? spot)
        {
            bool isFromMap = item != null && (all.Count != 0 || spot != null);
            if (isFromMap && !IsPicked(item))
                OnMap(() => PickThing(item));
            ContextMenu menu = new ContextMenu();
            menu.Resources.MergedDictionaries.Add(Look);
            bool isAboutPicked = editing != null && (item == null ? all.Count == 0 && spot == null : IsPicked(item) || editing.From?.Id == item.Id && item.Id != Guid.Empty);
            if (isAboutPicked)
            {
                menu.Items.Add(HeadingOf(editing.IsDraft ? "New piece" : editing.Model));
                if (WhyNoMove() is string reason)
                    menu.Items.Add(new MenuItem { Header = new TextBlock { Text = reason, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 }, IsHitTestVisible = false, Focusable = false });
            }
            if (spot is Point3D here)
                menu.Items.Add(EntryOf("Add a New Piece Here...", "Add", "", () => OnMap(() => AddHere(here))));
            if (spot is Point3D at)
                menu.Items.Add(EntryOf("Copy This Spot", null, "", () => CopySpot(at)));
            if (isAboutPicked)
            {
                AddLine(menu);
                AddButton(menu, moveButton, "");
                AddButton(menu, copyButton, map.HasUnrealControls ? "Alt+drag" : "");
                AddButton(menu, dropButton, map.HasUnrealControls ? "" : "F");
                if (map.CanDrag)
                {
                    menu.Items.Add(EntryOf("Up a Floor", "FloorUp", "Home", () => map.ChangeFloor(true)));
                    menu.Items.Add(EntryOf("Down a Floor", "FloorDown", "End", () => map.ChangeFloor(false)));
                }
                AddButton(menu, hideButton, "");
                if (hideButton.Visibility == Visibility.Visible)
                    menu.Items.Add(StepsMenu());
                AddButton(menu, putBackButton, "");
                AddButton(menu, removeButton, map.HasUnrealControls ? "Del" : "");
                if (modelPath != "" && App.AssetManager.GetEbxEntry(modelPath) != null)
                    menu.Items.Add(EntryOf("Open the Model", "View", "", OpenModel));
                AddLine(menu);
                menu.Items.Add(EntryOf("Go There", "Camera", map.HasUnrealControls ? "F" : "", GoToPicked));
                MenuItem bring = EntryOf("Bring Here", "Here", "Shift+F", map.BringHere);
                bring.IsEnabled = map.CanDrag;
                menu.Items.Add(bring);
                if (isFromMap && scene.Piece != null)
                    menu.Items.Add(EntryOf("Show in Scene List", "Folder", "", scene.RevealPicked));
            }
            if (all.Count > 1)
            {
                AddLine(menu);
                MenuItem others = new MenuItem { Header = "Everything Under the Mouse" };
                foreach (MapItem other in all.Take(20))
                {
                    MenuItem entry = EntryOf(other.Name + string.Format(CultureInfo.InvariantCulture, "   ({0:0.0})", other.Place.OffsetY), null, "", () => OnMap(() =>
                    {
                        if (!IsPicked(other))
                            PickThing(other);
                    }));
                    entry.IsChecked = other == item;
                    others.Items.Add(entry);
                }
                menu.Items.Add(others);
            }
            if (menu.Items.Count == 0)
                return;
            menu.PlacementTarget = map;
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        private static void AddLine(ItemsControl menu)
        {
            if (menu.Items.Count != 0 && !(menu.Items[menu.Items.Count - 1] is Separator))
                menu.Items.Add(new Separator());
        }

        private void AddButton(ItemsControl menu, Button button, string key)
        {
            if (button.Visibility == Visibility.Visible && button.IsEnabled)
                menu.Items.Add(EntryOf(button.Content.ToString(), (string)button.Tag, key, () => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))));
        }

        private MenuItem StepsMenu()
        {
            MenuItem steps = new MenuItem { Header = "Hide From a Story Step", Icon = new SceneIcon { Kind = "Story" } };
            if (IsPlant(editing))
            {
                steps.Items.Add(new MenuItem { Header = NoStepForPlants, IsHitTestVisible = false, Focusable = false });
                return steps;
            }
            foreach (StoryStep step in StoryStep.Known)
            {
                MenuItem entry = EntryOf(step.Name, null, "", () => SetStory(PieceShown.UntilStep, step));
                entry.IsChecked = editing.Shown == PieceShown.UntilStep && editing.Step.IsSame(step);
                steps.Items.Add(entry);
            }
            return steps;
        }

        private MenuItem EntryOf(string text, string icon, string key, Action use)
        {
            MenuItem entry = new MenuItem { Header = AsHeader(text), InputGestureText = key };
            if (icon != null)
                entry.Icon = new SceneIcon { Kind = icon };
            entry.Click += (s, e) => Try(use);
            return entry;
        }

        // one that is turned off is too dark to read
        private static MenuItem HeadingOf(string text) => new MenuItem { Header = AsHeader(text), FontWeight = FontWeights.Bold, IsHitTestVisible = false, Focusable = false };

        // one underscore alone would mark a key
        private static string AsHeader(string text) => text.Replace("_", "__");

        #endregion
    }
}
