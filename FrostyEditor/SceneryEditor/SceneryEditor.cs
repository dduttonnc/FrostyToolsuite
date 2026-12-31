using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Controls.Editors;
using Frosty.Core.Mod;
using Frosty.Core.Windows;
using FrostyEditor.Windows;
using FrostySdk;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // the lists, the details and the changes. The map's pills and the panes are in SceneryPanes.cs
    public partial class SceneryEditor : FrostyBaseEditor
    {
        private const string MessageTitle = "Scenery Editor";
        private const string Legend = "Orange: added pieces.   Red: the picked one.   Dark: cut away or empty.   Without textures: grey walls, green plants, sand for the rest, brown ground.";

        // the menu, and the buttons on both sides of the editor's own
        public static readonly DependencyProperty FileBarProperty = DependencyProperty.Register("FileBar", typeof(object), typeof(SceneryEditor));
        public object FileBar
        {
            get => GetValue(FileBarProperty);
            set => SetValue(FileBarProperty, value);
        }

        public static readonly DependencyProperty ModBarProperty = DependencyProperty.Register("ModBar", typeof(object), typeof(SceneryEditor));
        public object ModBar
        {
            get => GetValue(ModBarProperty);
            set => SetValue(ModBarProperty, value);
        }

        private readonly Level level = Level.Skyhold;
        private TextBox searchBox;
        private SceneTree scene;
        private TextBlock title;
        private TextBlock note;
        private Catalog catalog;
        private bool showsOnlyChanges;
        private bool filtersRooms = true;
        private bool filtersThings = true;
        private ButtonBase addButton;
        private ButtonBase undoButton;
        private ButtonBase redoButton;
        private Button moveButton;
        private Button dropButton;
        private Button copyButton;
        private Button hideButton;
        private Button putBackButton;
        private Button removeButton;
        private UIElement roomPanel;
        private UIElement form;
        private SceneIcon formIcon;
        private TextBlock formTitle;
        private TextBlock formState;
        private TextBox modelBox;
        private ButtonBase chooseButton;
        private ButtonBase openButton;
        private TextBox[] numbers;
        private UIElement turnLabel;
        private UIElement sizeLabel;
        private ComboBox shownBox;
        private ComboBox stepBox;
        private TextBlock stepNote;
        private CheckBox shadowBox;
        private CheckBox lookBox;
        private EbxAssetEntry finish;
        private TextBlock thingNote;
        private TextBlock pickedText;
        private TextBlock spotNote;
        private RoomMap map;
        private TextBlock limitsNote;

        // what the form was filled with
        private Piece editing;
        // where it was clicked on the map, when it is one of the game's things
        private MapItem thing;
        // a new piece whose place is still to be clicked
        private Guid waiting;
        private string modelPath;
        // a number is typed that isn't in the project yet
        private bool isEdited;
        private bool isFilling;
        private bool canAdd;

        static SceneryEditor()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(SceneryEditor), new FrameworkPropertyMetadata(typeof(SceneryEditor)));
        }

        private T Part<T>(string name) where T : class => (T)(object)GetTemplateChild("PART_" + name);

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            map = Part<RoomMap>("Map");
            title = Part<TextBlock>("Title");
            note = Part<TextBlock>("Note");
            limitsNote = Part<TextBlock>("Limits");
            roomPanel = Part<UIElement>("RoomPanel");
            form = Part<UIElement>("Form");
            pickedText = Part<TextBlock>("Picked");
            ConnectScene();
            ConnectForm();
            ConnectButtons();
            ConnectView();
            ConnectStory();
            ConnectCamera();
            ConnectFloors();
            ConnectPanes();
            ConnectMap();

            // the window shows first, and no message can come up while it is being laid out
            Dispatcher.BeginInvoke(new Action(LoadRooms));
        }

        private void ConnectScene()
        {
            scene = new SceneTree(Part<ListBox>("Scene"), level) { ListsRoom = IsListed, ListsThing = IsListed };
            scene.LevelClicked += () =>
            {
                if (shownRoom == null || LetGoOfRoom())
                    Try(ShowLevel);
            };
            scene.RoomClicked += PickRoom;
            scene.RoomLetGo += () => LetGoOfRoom();
            // after the map has the room
            scene.RoomDoubleClicked += () => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => map.ShowRoom(true)));
            scene.PieceClicked += PickPiece;
            scene.PieceLetGo += () => LetGoOfPiece();
            scene.PieceDoubleClicked += () => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(GoToPicked));
            scene.EyeClicked += piece => OnMap(() => UseEye(piece));
            scene.MenuAsked += piece => Try(() => ShowMenu(thing ?? map.Find(piece.Id), new List<MapItem>(), null));

            searchBox = Part<TextBox>("Search");
            WhenTyped(searchBox, () =>
            {
                Search();
                if (scene.Piece != null || scene.Room != null)
                    scene.Reveal(scene.Piece ?? (SceneRow)scene.Room);
                else
                    scene.ScrollToTop();
            });
            searchLater.Tick += (s, e) => Search();
            void ConnectFilter(string part, string option, bool standard, Action<bool> use) => ConnectOption(part, option, standard, on =>
            {
                use(on);
                scene.Refresh();
                ShowNote();
            });
            ConnectFilter("ChangesInRooms", "SceneryEditorFilterRooms", true, on => filtersRooms = on);
            ConnectFilter("ChangesInThings", "SceneryEditorFilterThings", true, on => filtersThings = on);
            ConnectFilter("OnlyChanges", "SceneryEditorOnlyChanges", Config.Get("SceneryEditorOnlyChangedRooms", false), on => showsOnlyChanges = on);
            ConnectOption("GoesToRoom", "SceneryEditorGoToRoom", true, on => goesToRoom = on);
            ConnectOption("FollowsCamera", "SceneryEditorFollowCamera", true, on => followsCamera = on);
            ConnectOption("ClicksGoToLevel", "SceneryEditorClicksGoToLevel", false, on => goesToLevel = on);
            ConnectOption("FitsLight", ModLight.Option, true, on => { });
        }

        private void ConnectForm()
        {
            formIcon = Part<SceneIcon>("FormIcon");
            formTitle = Part<TextBlock>("FormTitle");
            formState = Part<TextBlock>("FormState");
            thingNote = Part<TextBlock>("ThingNote");
            spotNote = Part<TextBlock>("SpotNote");
            modelBox = Part<TextBox>("Model");
            numbers = Part<Panel>("Numbers").Children.OfType<TextBox>().ToArray();
            turnLabel = Part<UIElement>("TurnLabel");
            sizeLabel = Part<UIElement>("SizeLabel");
            shownBox = Part<ComboBox>("Shown");
            stepBox = Part<ComboBox>("Step");
            stepNote = Part<TextBlock>("StepNote");
            shadowBox = Part<CheckBox>("Shadow");
            lookBox = Part<CheckBox>("Look");
            chooseButton = Part<ButtonBase>("ChooseModel");
            chooseButton.Click += (s, e) => Try(PickModel);
            openButton = Part<ButtonBase>("OpenModel");
            openButton.Click += (s, e) => Try(OpenModel);

            foreach (TextBox box in numbers)
            {
                box.TextChanged += (s, e) =>
                {
                    MarkWrong(box);
                    if (isFilling || editing == null)
                        return;
                    isEdited = true;
                    ShowSpot();
                };
                box.LostKeyboardFocus += (s, e) => CommitNumbers();
                box.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter)
                        CommitNumbers();
                };
                box.GotKeyboardFocus += (s, e) => box.SelectAll();
                box.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    // the first click picks the whole number, the next one places the cursor
                    if (!box.IsKeyboardFocusWithin)
                    {
                        box.Focus();
                        e.Handled = true;
                    }
                };
            }
            shadowBox.Click += (s, e) => Commit();
            lookBox.Click += (s, e) => Try(ChangeLook);
            stepBox.SelectionChanged += (s, e) => Commit();
            shownBox.SelectionChanged += (s, e) =>
            {
                if (isFilling)
                    return;
                isFilling = true;
                stepBox.IsEnabled = HasStep((PieceShown)shownBox.SelectedIndex);
                if (stepBox.IsEnabled && stepBox.SelectedIndex == -1)
                    stepBox.SelectedItem = EditStep ?? StoryStep.Known[0];
                isFilling = false;
                Commit();
            };
            // the names of the steps are longer than the box
            stepBox.DropDownOpened += (s, e) =>
            {
                if (stepBox.Template.FindName("dropDownBorder", stepBox) is Border list)
                {
                    list.Width = double.NaN;
                    list.MinWidth = stepBox.ActualWidth;
                }
            };
            foreach (ComboBox box in new[] { shownBox, stepBox })
            {
                // scrolling over a closed one would change the piece
                box.PreviewMouseWheel += (s, e) => e.Handled = !box.IsDropDownOpen;
                box.DropDownOpened += (s, e) => KeepInWindow(box);
            }
        }

        // WPF lets the list of a box near the lower edge open behind the taskbar
        private static void KeepInWindow(ComboBox box)
        {
            if (!(box.Template.FindName("PART_Popup", box) is Popup popup) || popup.Placement == PlacementMode.Custom)
                return;
            popup.CustomPopupPlacementCallback = (list, target, offset) =>
            {
                CustomPopupPlacement below = new CustomPopupPlacement(new Point(0, target.Height), PopupPrimaryAxis.Horizontal);
                CustomPopupPlacement above = new CustomPopupPlacement(new Point(0, -list.Height), PopupPrimaryAxis.Horizontal);
                FrameworkElement window = Window.GetWindow(box)?.Content as FrameworkElement;
                bool fits = window == null || box.PointToScreen(new Point(0, box.ActualHeight)).Y + list.Height <= window.PointToScreen(new Point(0, window.ActualHeight)).Y;
                return fits ? new[] { below, above } : new[] { above, below };
            };
            popup.Placement = PlacementMode.Custom;
        }

        private void ConnectButtons()
        {
            Part<ButtonBase>("Refresh").Click += (s, e) =>
            {
                if (!CommitTyped())
                    return;
                LoadRooms();
                ReadTexturesAgain();
            };
            addButton = Part<ButtonBase>("Add");
            addButton.Click += (s, e) => Try(StartNew);
            undoButton = Part<ButtonBase>("Undo");
            undoButton.Click += (s, e) => Try(() => TakeStep(true));
            redoButton = Part<ButtonBase>("Redo");
            redoButton.Click += (s, e) => Try(() => TakeStep(false));
            ConnectUndoList();
            ConnectCheck();

            moveButton = Part<Button>("Move");
            moveButton.Click += (s, e) =>
            {
                if (map.IsPlacing)
                {
                    Try(StopPlacing);
                    return;
                }
                waiting = Guid.Empty;
                SetPlacing(true);
            };
            dropButton = Part<Button>("Drop");
            dropButton.Click += (s, e) => map.DropToFloor();
            copyButton = Part<Button>("Copy");
            copyButton.Click += (s, e) => Try(Copy);
            hideButton = Part<Button>("Hide");
            hideButton.Click += (s, e) => Try(TurnOnOrOff);
            // a double click would hide it and bring it right back
            hideButton.PreviewMouseLeftButtonDown += (s, e) => e.Handled = e.ClickCount > 1;
            putBackButton = Part<Button>("PutBack");
            putBackButton.Click += (s, e) => Try(PutBack);
            removeButton = Part<Button>("Remove");
            removeButton.Click += (s, e) => Try(RemovePiece);
        }

        private void ConnectMap()
        {
            map.SpotPicked += (x, z, floor) => OnMap(() => MoveTo(x, z, floor));
            map.Raising += ShowRaise;
            map.Dropped += (spot, spin) => OnMap(() => PutAt(new Triple((float)spot.X, (float)spot.Y, (float)spot.Z), spin));
            map.ThingPicked += item => OnMap(() => PickThing(item));
            map.Reshaped += (change, copies) => OnMap(() =>
            {
                if (copies)
                    Copy(change);
                else
                    PutAt(change);
            });
            map.RemoveAsked += () => OnMap(RemovePicked);
            map.MenuAsked += (item, all, spot) => Try(() => ShowMenu(item, all, spot));
            map.DragRefused += () => map.Say(WhyNoMove() ?? "Hold Ctrl to drag a floor or a wall, so that none slips by accident.");
            map.MouseOver += ShowUnderMouse;

            DispatcherTimer look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            look.Tick += (s, e) => Try(FollowCamera);
            Loaded += (s, e) => look.Start();
            Unloaded += (s, e) => look.Stop();
            if (IsLoaded)
                look.Start();
        }

        // reads the rooms again when the project changed elsewhere, but never throws away what is typed in the form
        public bool Reload()
        {
            if (scene == null || IsEdited)
                return false;
            Try(() =>
            {
                // a tab changes its file in place
                fresh = null;
                Surroundings.ForgetChanged();
                if (!ProjectState().SequenceEqual(readState) || OpenTabs().Any(t => FileTypes.Contains(App.AssetManager.GetEbxEntry(t)?.Type)))
                    LoadRooms();
                if (!ChangedLooks().SequenceEqual(readLooks))
                    ReadTexturesAgain();
            });
            return true;
        }

        // rooms and their layers
        private static readonly string[] FileTypes = { "SubWorldData", "WorldPartData" };
        private List<object> readState = new List<object>();

        private static List<object> ProjectState()
        {
            return FileTypes.SelectMany(t => App.AssetManager.EnumerateEbx(t, true)).SelectMany(e => new[] { e, e.ModifiedEntry?.DataObject }).ToList();
        }

        // an import changes these without touching a room
        private List<object> readLooks = new List<object>();

        private static List<object> ChangedLooks()
        {
            return new[] { ResourceType.Texture, ResourceType.MeshSet }.SelectMany(t => App.AssetManager.EnumerateRes((uint)t, true)).SelectMany(e => new[] { e, (object)e.ModifiedEntry?.Data }).ToList();
        }

        private void ReadTexturesAgain()
        {
            readLooks = ChangedLooks();
            map.ReadTexturesAgain();
        }

        public void ShowNewProject()
        {
            CloseFindings();
            if (scene == null)
                return;
            isRoomLetGo = false;
            LoadRooms();
            ReadTexturesAgain();
        }

        private bool IsEdited => isEdited || map?.IsRaising == true;

        // puts a typed number or height into the project, before something else happens. False when that didn't work
        public bool CommitTyped()
        {
            if (!CommitNumbers())
                return false;
            if (IsCopyWaiting && copied == Done.LastDone)
                StopPlacing();
            return true;
        }

        // before the project is saved, exported or closed. A new one that still goes along with the mouse stays where it waits then
        public bool FinishChanges()
        {
            if (!CommitTyped())
                return false;
            if (IsNewWaiting)
            {
                waiting = Guid.Empty;
                SetPlacing(false);
            }
            return true;
        }

        // before something else gets picked. A new one that was never put down goes away then
        private bool LeavePiece()
        {
            if (!CommitTyped())
                return false;
            if (IsNewWaiting && started == Done.LastDone)
                StopPlacing();
            return true;
        }

        private bool CommitNumbers()
        {
            map?.FinishRaise();
            return !isEdited || Commit();
        }

        // the project can be saved while this window is closed
        public static void NoteSaved()
        {
            if (OpenProject?.IsDirty == false)
                Done.MarkSaved();
        }

        // takes the marks away once the project is saved
        public void CheckSaved()
        {
            NoteSaved();
            if (scene == null || Done.SavedPieces().Count != 0 || !Rows.Any(r => r.IsUnsaved))
                return;
            foreach (RoomRow row in Rows.Where(r => r.IsUnsaved))
            {
                row.Unsaved.Clear();
                row.Tell();
            }
            foreach (Piece piece in scene.Things.Concat(projectPieces).Where(p => p.IsUnsaved))
            {
                piece.IsUnsaved = false;
                piece.Tell();
            }
            map.MarkUnsaved(new Guid[0]);
            ShowStatus();
            ShowSteps();
            if (editing == null || isEdited)
                return;
            editing.IsUnsaved = false;
            FillForm(editing, thing);
        }

        private static FrostyProject OpenProject => ((MainWindow)Application.Current.MainWindow).Project;
        private static History Done => History.Of(OpenProject);

        #region -- Rooms --

        private List<RoomRow> Rows => scene.Rooms;
        private RoomRow shownRoom;
        private bool isRoomLetGo;

        private void LoadRooms()
        {
            Surroundings.ForgetChanged();
            Models.ForgetVariations();
            fresh = null;
            Try(ReadRooms);
        }

        private void ReadRooms()
        {
            string selected = scene.Room?.Name;
            Guid piece = scene.Piece?.Id ?? editing?.Id ?? Guid.Empty;
            isEdited = false;
            List<EbxAssetEntry> rooms = level.Rooms().ToList();
            HashSet<EbxAssetEntry> changed = new HashSet<EbxAssetEntry>(Room.Changed(rooms));
            foreach (Change saved in Done.SavedPieces().Values)
            {
                changed.Add(saved.Room);
                if (saved.Before?.Room != null)
                    changed.Add(saved.Before.Room);
            }
            List<RoomRow> rows = rooms.Select(e => new RoomRow { Entry = e }).ToList();
            foreach (RoomRow row in rows.Where(r => changed.Contains(r.Entry)))
                Count(row);
            scene.SetRooms(rows.OrderByDescending(r => r.HasPieces));
            scene.Room = rows.FirstOrDefault(r => r.Name == selected) ?? rows.FirstOrDefault(r => r.HasPieces && !isRoomLetGo);
            isRoomChosen &= selected != null;
            readState = ProjectState();
            ShowRoom(piece);
        }

        private class Reading
        {
            public RoomRow Row;
            public List<Piece> Pieces;
            public bool CanAdd;
        }

        // from counting the pieces after a change, so that the room isn't read twice
        private Reading fresh;

        private void Count(RoomRow row)
        {
            fresh = null;
            try
            {
                Room room = new Room(level, row.Entry);
                List<Piece> pieces = room.Pieces();
                fresh = new Reading { Row = row, Pieces = pieces, CanAdd = room.CanAdd };
                row.PieceCount = pieces.Count;
                row.Guests = pieces.Where(p => p.From != null && p.From.Room != row.Entry).ToList();
                List<Piece> all = pieces.Concat(pieces.Select(p => p.From).Where(p => p?.Room == row.Entry)).ToList();
                List<Change> unsaved = Done.SavedPieces().Values.Where(s => !Piece.AreSame(s.Before?.Room == row.Entry ? s.Before : null, all.FirstOrDefault(p => p.Id == s.Id))).ToList();
                row.Unsaved = unsaved.Select(s => s.Id).ToList();
                row.Behind = unsaved.SelectMany(s => new[] { s.Before?.From, all.FirstOrDefault(p => p.Id == s.Id)?.From }).Where(p => p != null).Select(p => p.Id).ToList();
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: {0} can't be read: {1}", row.Name, e);
            }
        }

        // showing what was found takes longer than a key press, so that waits until the typing stops
        private static void WhenTyped(TextBox box, Action search)
        {
            DispatcherTimer pause = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            pause.Tick += (s, e) =>
            {
                pause.Stop();
                search();
            };
            box.TextChanged += (s, e) =>
            {
                pause.Stop();
                if (box.IsKeyboardFocused)
                    pause.Start();
                else
                    search();
            };
        }

        // the rows stay where they are until a double click is over
        private readonly DispatcherTimer searchLater = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        private string[] words = new string[0];

        // all things in the level
        private ILookup<EbxAssetEntry, MapItem> roomThings;

        private void Search()
        {
            searchLater.Stop();
            words = WordsIn(searchBox.Text);
            foreach (RoomRow row in Rows)
            {
                int found = words.Length == 0 || roomThings == null || IsNamed(row) ? 0 : roomThings[row.Entry].Count(i => HasWords(words, i.Name, row.Name, row.FriendlyName));
                if (found == row.Found)
                    continue;
                row.Found = found;
                row.Tell();
            }
            scene.Refresh();
        }

        // the picked room and the picked thing always stay in the list
        private bool IsListed(RoomRow row)
        {
            return row == scene.Room || (row.Found != 0 || IsNamed(row)) && (!showsOnlyChanges || !filtersRooms || row.HasPieces || row.IsUnsaved || Done.DraftsIn(row.Entry).Any());
        }

        private bool IsListed(Piece row)
        {
            return row == scene.Piece || row.Id == editing?.Id || row.IsDraft
                || !(showsOnlyChanges && filtersThings && row.IsUntouched) && (words.Length == 0 || HasWords(words, row.Model, row.ShownText, scene.Room.Name, scene.Room.FriendlyName));
        }

        private bool IsNamed(RoomRow row) => HasWords(words, row.Name, row.FriendlyName);

        private void KnowThings(List<MapItem> items)
        {
            roomThings = items.Where(i => i.Room != null && !i.IsGround && !Surroundings.IsEffect(i)).ToLookup(i => i.Room);
            searchLater.Start();
            if (catalog.IsFilled)
                catalog.Know(roomThings.SelectMany(r => r));
            else if (isCatalogOpen)
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => Try(FillCatalog)));
        }

        // to one of the things the catalog lists, in whatever room it is
        private void GoTo(MapItem item)
        {
            if (!LeavePiece())
                return;
            bool isOther = shownRoom?.Entry != item.Room;
            if (isOther)
            {
                map.KeepsView = true;
                PickRow(item.Room);
                ShowRoom(Guid.Empty);
            }
            // after the map has the other room
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Try(() =>
            {
                if (shownRoom?.Entry != item.Room)
                    return;
                ShowPicked(RowOf(item), map.Find(item.Id) ?? item);
                map.LookAtCurrent();
            })));
        }

        private void AddFound(EbxAssetEntry model)
        {
            if (CommitTyped() && FindRoomFor(null))
                Add(model);
        }

        private static string[] WordsIn(string text) => text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        // each word in one of the texts
        private static bool HasWords(string[] words, params string[] texts) => words.All(w => texts.Any(t => Contains(t, w)));

        private static bool Contains(string text, string words) => text.IndexOf(words, StringComparison.OrdinalIgnoreCase) != -1;

        // a click in the lists takes the map there, or only a double click
        private bool goesToRoom;

        private bool followsCamera;
        private bool isFollowing;
        private EbxAssetEntry cameraRoom;
        private Point3D? lastSpot;

        // a room picked by hand stays until the camera is in another one
        private bool keepsRoom;

        // clicked in the list, not picked by the camera
        private bool isRoomChosen;
        private bool isAsking;

        private EbxAssetEntry RoomAt(Point3D? spot) => spot != null && roomThings != null ? Surroundings.RoomAt(roomThings, spot.Value) : null;

        private EbxAssetEntry RoomOfCamera() => RoomAt(map.CameraSpot) ?? RoomAt(map.SeenSpot);

        private void FollowCamera()
        {
            if (!followsCamera || map.IsMoving || roomThings == null || editing != null && !keepsRoom || isEdited || isAsking || map.IsPlacing)
                return;
            Point3D? spot = map.CameraSpot;
            bool isResting = spot == lastSpot;
            lastSpot = spot;
            if (!isResting)
                return;
            EbxAssetEntry room = RoomOfCamera();
            keepsRoom |= !map.IsViewPicked;
            bool isOther = room != null && room != cameraRoom && !keepsRoom;
            if (keepsRoom || isOther)
                cameraRoom = room;
            keepsRoom = false;
            if (isOther)
                PickAround(room);
        }

        // the map stays as it is
        private void PickAround(EbxAssetEntry room)
        {
            RoomRow row = Rows.FirstOrDefault(r => r.Entry == room);
            if (row == null || row == shownRoom)
                return;
            isRoomChosen = false;
            map.KeepsView = isFollowing = true;
            scene.Room = row;
            ShowRoom(Guid.Empty);
            isFollowing = false;
        }

        private void PickRoom(RoomRow row)
        {
            LeavePiece();
            isRoomChosen = true;
            map.KeepsView = !goesToRoom;
            scene.Room = row;
            ShowRoom(Guid.Empty);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.Escape && !e.Handled)
            {
                Popup open = popups.FirstOrDefault(p => p.IsOpen);
                if (open != null)
                {
                    open.IsOpen = false;
                    e.Handled = true;
                    return;
                }
                if (map.CancelMove())
                {
                    e.Handled = true;
                    return;
                }
                if (map.IsPlacing && editing?.IsDraft != true)
                    Try(StopPlacing);
                else if (isEdited)
                    FillForm(editing, thing);
                else if (editing != null)
                    LetGoOfPiece();
                else
                    LetGoOfRoom();
                e.Handled = true;
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            // typed text has its own undo
            // the list has the keyboard right after a click in it
            if (map.IsMouseOver && !map.IsKeyboardFocused && !(e.OriginalSource is TextBox) && map.UseKey(e.Key, e.IsRepeat))
            {
                e.Handled = true;
                map.Focus();
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.Control || e.Key != Key.Z && e.Key != Key.Y || isEdited || searchBox.IsKeyboardFocused || catalog.IsKeyboardFocusWithin && e.OriginalSource is TextBox)
                return;
            e.Handled = true;
            if (!map.IsMouseCaptured)
                Try(() => TakeStep(e.Key == Key.Z));
        }

        private void LetGoOfPiece()
        {
            LeavePiece();
            scene.Piece = null;
            FillForm(null);
        }

        // false when the project couldn't take what was typed
        private bool LetGoOfRoom()
        {
            if (shownRoom == null || !LeavePiece())
                return false;
            isRoomLetGo = true;
            scene.Room = null;
            ShowRoom(Guid.Empty);
            if (goesToRoom)
                Try(ShowLevel);
            return true;
        }

        private string HowTo => map.HasUnrealControls ? "Click a thing in the list or on the map to pick it, then drag its arrows, rings or squares, or press Delete to hide it. Escape lets go of it. A star means it isn't saved yet."
            : "Click a thing in the list or on the map to pick it, then hide it or press Move It and click where it goes. You can also drag it, a floor or a wall with Ctrl held down, with Shift held down it goes up and down instead, and Ctrl with the mouse wheel turns it. Click it again, or press Escape, to let go of it. A star means it isn't saved yet.";

        // what the project does in the picked room
        private string roomNote = "";

        private void ShowNote()
        {
            title.Text = shownRoom?.BestName ?? level.Name;
            note.Text = shownRoom != null ? roomNote + "\n\n" + HowTo : Rows.Count != 0 && !scene.HasRooms && words.Length == 0 ? "Your project changes no room yet. Untick Changes only to see all rooms, or click one of the game's things on the map to hide or move it."
                : "Pick a room in the list, or click one of the game's things on the map to hide or move it.";
        }

        private void ShowRoom(Guid piece)
        {
            canAdd = false;
            Stopwatch clock = Stopwatch.StartNew();
            RoomRow row = scene.Room;
            bool isOther = row != shownRoom;
            keepsRoom |= !isFollowing && row != shownRoom;
            map.IsRoomFollowed = isFollowing || map.IsRoomFollowed && row == shownRoom;
            shownRoom = row;
            catalog.GoIn(row?.Entry, row?.Name);
            isRoomLetGo &= row == null;
            isEdited = false;
            ShowSteps();
            if (row == null)
            {
                fresh = null;
                addButton.IsEnabled = true;
                scene.Things = new List<Piece>();
                scene.Refresh();
                ShowNote();
                FillForm(null);
                ClearMap();
                return;
            }

            List<Piece> pieces;
            try
            {
                if (fresh?.Row != row)
                    Count(row);
                Reading read = fresh ?? throw new PieceException("Nothing was read.");
                fresh = null;
                pieces = Done.DraftsIn(row.Entry).Concat(read.Pieces).OrderByDescending(p => p.IsDraft).ThenBy(p => p.IsGames).ThenBy(p => p.Model, StringComparer.OrdinalIgnoreCase).ToList();
                canAdd = read.CanAdd;
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: {0} can't be read: {1}", row.Name, e);
                addButton.IsEnabled = false;
                roomNote = "This room can't be read. The log tells why.";
                ShowNote();
                scene.Things = new List<Piece>();
                scene.Refresh(row);
                FillForm(null);
                ClearMap();
                return;
            }
            addButton.IsEnabled = canAdd;
            foreach (Piece shown in pieces)
            {
                shown.IsUnsaved = row.Unsaved.Contains(shown.Id);
                shown.Copy = shown.IsGames ? CopyElsewhere(shown.Id) : null;
            }
            int broken = pieces.Count(p => p.IsBroken);
            int hidden = pieces.Count(p => p.IsGames && !p.IsMoved && !p.IsBroken && p.Copy == null || p.IsInPlace), moved = pieces.Count(p => p.IsMoved || p.Copy != null || p.From != null && !p.IsInPlace), added = pieces.Count(p => !p.IsGames && !p.IsDraft && p.From == null);
            roomNote = !canAdd ? "Nothing can be added here: Frosty can't read this room's files completely." : added == 0 ? hidden + moved + broken == 0 ? "This project changes nothing in this room yet." : "" : added == 1 ? "1 added piece." : added + " added pieces.";
            roomNote += hidden == 0 ? "" : hidden == 1 ? " It hides 1 of the game's things." : " It hides " + hidden + " of the game's things.";
            roomNote += moved == 0 ? "" : moved == 1 ? " It moves 1 of the game's things." : " It moves " + moved + " of the game's things.";
            int unseen = pieces.Count(p => p.IsUnseen);
            roomNote += unseen == 0 ? "" : (unseen == 1 ? " 1 of them stands" : " " + unseen + " of them stand") + " where the game doesn't have this room loaded, so " + (unseen == 1 ? "it" : "they") + " won't show in the game.";
            roomNote += broken == 0 ? "" : " " + (broken == 1 ? "1 thing has" : broken + " things have") + " lost what hides " + (broken == 1 ? "it" : "them") + ": a file of this room is missing in the project, maybe after an import. Hide " + (broken == 1 ? "it" : "them") + " again or press Put It Back.";
            roomNote = roomNote.TrimStart();
            ShowNote();
            double readAfter = clock.Elapsed.TotalMilliseconds;
            projectPieces = pieces;
            if (thingsOf != row.Entry)
                CollectThings(row.Entry, roomThings?[row.Entry] ?? new MapItem[0]);
            // an undone or removed piece is still on the old map
            things.RemoveAll(t => t.Thing.IsNew);
            ListPieces(isOther ? row : null);
            Select(RowOf(piece));
            ShowRow(scene.Piece);
            if (isOther && scene.Piece == null)
                scene.Reveal(row);
            double listedAfter = clock.Elapsed.TotalMilliseconds;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                Try(() => LoadMap(row, pieces));
                double mappedAfter = clock.Elapsed.TotalMilliseconds;
                if (isOther)
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => DrawSpeed.LogRoom(row.Name, scene.Things.Count, readAfter, listedAfter, mappedAfter, clock.Elapsed.TotalMilliseconds)));
            }));
        }

        // what the project changes in the room, and the game's own things in it as soon as the map has read them
        private List<Piece> projectPieces = new List<Piece>();
        private readonly List<Piece> things = new List<Piece>();
        private EbxAssetEntry thingsOf;

        private void CollectThings(EbxAssetEntry room, IEnumerable<MapItem> items)
        {
            thingsOf = room;
            things.Clear();
            HashSet<Guid> ids = new HashSet<Guid>();
            things.AddRange(items.Select(i => new Piece
            {
                Id = i.Id,
                Thing = i,
                GameRoom = room,
                Member = i.Member,
                Instance = i.Instance,
                ModelPath = i.Name,
                Transform = new PieceTransform { Position = new Triple((float)i.Place.OffsetX, (float)i.Place.OffsetY, (float)i.Place.OffsetZ) }
            }).Where(p => ids.Add(p.Id)).OrderBy(p => !p.Thing.IsNew).ThenBy(p => p.Model, StringComparer.OrdinalIgnoreCase));
        }

        private void ListThings(EbxAssetEntry room)
        {
            CollectThings(room, map.InRoom);
            if (thing != null)
                thing = things.FirstOrDefault(t => t.Id == editing.Id)?.Thing ?? thing;
            else if (editing?.IsMoved == true)
                FillForm(editing);
            Guid picked = scene.Piece?.Id ?? editing?.Id ?? Guid.Empty;
            ListPieces(null);
            Select(RowOf(picked));
        }

        // some have no id of their own, those are never meant
        private Piece RowOf(Guid id) => id == Guid.Empty ? null : scene.Things.FirstOrDefault(p => p.Id == id);

        private Piece RowOf(MapItem item)
        {
            if (item.Id != Guid.Empty)
                return scene.Things.FirstOrDefault(p => p.Id == item.Id || p.From?.Id == item.Id);
            return scene.Things.FirstOrDefault(p => p.Id == Guid.Empty && p.Model == item.Name && Math.Abs(p.Transform.Position.X - item.Place.OffsetX) + Math.Abs(p.Transform.Position.Y - item.Place.OffsetY) + Math.Abs(p.Transform.Position.Z - item.Place.OffsetZ) < 0.01);
        }

        private Piece CopyElsewhere(Guid id) => Rows.SelectMany(r => r.Guests).FirstOrDefault(p => p.From.Id == id);

        private void Select(Piece row)
        {
            bool isNew = row != scene.Piece;
            scene.Piece = row;
            if (row != null && !scene.IsShown(row))
                scene.Refresh();
            if (isNew)
                scene.Reveal(row);
        }

        // rows that stay the same are kept, new ones take long to show
        private void ListPieces(RoomRow stays)
        {
            HashSet<Guid> changed = new HashSet<Guid>(projectPieces.Concat(projectPieces.Select(p => p.From).Where(p => p != null)).Select(p => p.Id));
            ILookup<Guid, Piece> before = scene.Things.ToLookup(p => p.Id);
            List<Piece> pieces = new List<Piece>();
            foreach (Piece piece in projectPieces.Concat(things.Where(t => !changed.Contains(t.Id))))
            {
                Piece old = piece.Id == Guid.Empty ? null : before[piece.Id].FirstOrDefault();
                bool isSame = old != null && (old == piece || (old.Thing == null) == (piece.Thing == null) && IsSameRow(old, piece));
                if (isSame)
                    old.Thing = piece.Thing;
                pieces.Add(isSame ? old : piece);
            }
            scene.Things = pieces;
            scene.Refresh(stays);
        }

        private static bool IsSameRow(Piece a, Piece b) => a.IsGames == b.IsGames && a.NameText == b.NameText && a.ShownText == b.ShownText && a.IsSame(b);

        #endregion

        #region -- Form --

        // a click in the list
        private void PickPiece()
        {
            Piece picked = scene.Piece;
            if (picked == null ? editing == null : picked == editing || picked.Id != Guid.Empty && picked.Id == editing?.Id)
                return;
            if (!isOnMap)
                pickedOnMap = Guid.Empty;
            LeavePiece();
            // a raised thing that went into the project was picked again
            if (scene.Piece != picked)
                Select(picked = RowOf(picked?.Id ?? Guid.Empty));
            Try(() => ShowRow(picked));
            if (!isOnMap && goesToRoom)
                GoToPicked();
        }

        // hides it, or shows it again
        private void UseEye(Piece piece)
        {
            if (editing?.Id != piece.Id)
            {
                scene.Piece = piece;
                PickPiece();
            }
            if (editing?.Id != piece.Id)
                return;
            if (hideButton.Visibility == Visibility.Visible && hideButton.IsEnabled)
                TurnOnOrOff();
            else
                map.Say(editing.Problem ?? hideButton.ToolTip as string);
        }

        // the picked room stays, whatever room the camera ends up in
        private void GoToPicked()
        {
            keepsRoom = true;
            map.LookAtCurrent();
        }

        // the list only knows the name and the place of the game's own things
        private void ShowRow(Piece row)
        {
            if (row?.Thing == null)
            {
                FillForm(row);
                return;
            }
            ShowThing(row.Thing);
            GoToLevelOf(row.Transform.Position);
        }

        // a click on the map leaves its level alone, also in another room
        private bool goesToLevel;
        private Change copied, started;
        private bool isOnMap;
        private Guid pickedOnMap;

        private void OnMap(Action action)
        {
            isOnMap = true;
            Try(action);
            isOnMap = false;
            pickedOnMap = editing?.Id ?? Guid.Empty;
        }

        private void GoToLevelOf(Triple spot)
        {
            if (goesToLevel || !isOnMap && (editing == null || editing.Id != pickedOnMap))
                map.ShowLayerOf(spot.X, spot.Y, spot.Z);
        }

        // another one like the picked one in the same spot. The next click on the map says where it goes
        private void Copy() => Copy(null);

        // with a change it is already where it goes
        private void Copy(Func<PieceTransform, PieceTransform> change)
        {
            if (change != null && IsCopyWaiting)
            {
                PutAt(change);
                return;
            }
            if (!CommitTyped() || editing == null)
                return;
            Piece like = editing.IsGames ? editing : ReadForm();
            StoryStep step = IsPlant(like) ? null : EditStep;
            if (change != null && !like.IsGames)
                like.Transform = change(like.Transform);
            if (step != null && !like.IsGames)
                like.StartAt(step);
            if (!Store(like.GameRoom ?? shownRoom.Entry, Guid.Empty, room => like.IsGames ? room.Copy(like.Member, like.Instance, change, step) : room.Add(like), out Piece copy))
                return;
            if (pickedOnMap == like.Id)
                pickedOnMap = copy.Id;
            if (change == null)
            {
                waiting = copy.Id;
                copied = Done.LastDone;
            }
            ShowStored(copy);
            SayWhere(like.GameRoom ?? like.Room, copy);
            if (like.Finish != null && copy.Finish == null)
                map.Say("The copy will look a little different, walls for example get moss. The clean look doesn't work in this room.");
            else if (step == null && EditStep != null)
                map.Say(NoStepForPlants + " The copy is there in the whole story.");
        }

        // a copy that went nowhere would stay unseen in the same spot as what it was made from
        private bool IsCopyWaiting => copied != null && copied.Id == waiting && Done.IsDone(copied);

        // a new one goes along with the mouse, and Escape takes it away again
        private bool IsNewWaiting => started != null && started.Id == waiting && Done.IsDone(started);

        private void StopPlacing()
        {
            Change first = IsCopyWaiting ? copied : IsNewWaiting ? started : null;
            waiting = Guid.Empty;
            if (first != null)
            {
                map.CancelMove();
                isEdited = false;
            }
            SetPlacing(false);
            // with everything that was changed on it since
            for (Change last = null; first != null && Done.IsDone(first) && Done.LastDone != last;)
            {
                last = Done.LastDone;
                TakeStep(true);
            }
        }

        // a row that waits for a model
        private void StartNew()
        {
            if (CommitTyped() && FindRoomFor(shownRoom == null ? RoomOfCamera() : null) && AskForModel("") is EbxAssetEntry model)
                Add(model);
        }

        // the room a new piece goes into, null for the picked one
        private bool FindRoomFor(EbxAssetEntry room)
        {
            if (room != null)
                PickAround(room);
            if (shownRoom == null)
                map.Say("Fly into a room first, or pick one in the Scene list.");
            else if (!canAdd)
                map.Say("Nothing can be added to " + shownRoom.Name + ", Frosty can't read its files completely.");
            return canAdd;
        }

        // right where the map was clicked
        private void AddHere(Point3D spot)
        {
            if (CommitTyped() && FindRoomFor(shownRoom == null || followsCamera && !isRoomChosen ? RoomAt(spot) : null) && AskForModel("") is EbxAssetEntry model)
                Add(model, spot);
        }

        // without a spot it waits in front of the camera and goes along with the mouse
        private void Add(EbxAssetEntry model, Point3D? spot = null)
        {
            // the last one was never put down
            if (IsNewWaiting)
                StopPlacing();
            bool isPlacing = spot == null;
            MapItem item = Surroundings.Describe(shownRoom.Entry, Guid.Empty, model, Matrix3D.Identity, 0);
            Point3D? place = isPlacing ? map.PlaceInFront(item, true) : RoomMap.PlaceAt(item, spot.Value);
            Piece piece = new Piece { Id = Guid.NewGuid(), IsDraft = true, ModelPath = "", Transform = new PieceTransform { Position = place is Point3D at ? new Triple((float)at.X, (float)at.Y, (float)at.Z) : scene.Piece?.Transform.Position ?? MiddleOfRoom() } };
            if (EditStep is StoryStep step)
                piece.StartAt(step);
            Done.DraftsIn(shownRoom.Entry).Add(piece);
            waiting = isPlacing ? piece.Id : Guid.Empty;
            ShowRoom(piece.Id);
            UseModel(model);
            if (isPlacing)
                map.Focus();
        }

        private void FillForm(Piece piece, MapItem clicked = null)
        {
            isFilling = true;
            if (editing?.Id != piece?.Id)
                map.Say(null);
            editing = piece;
            thing = clicked ?? (piece?.IsMoved == true ? map.Find(piece.Id) : null);
            isEdited = false;
            form.Visibility = piece != null ? Visibility.Visible : Visibility.Collapsed;
            roomPanel.Visibility = piece != null ? Visibility.Collapsed : Visibility.Visible;
            if (piece == null || piece.Id != waiting)
                waiting = Guid.Empty;

            if (piece != null)
            {
                bool isPlant = IsPlant(piece), isSwitchable = piece.Problem == null && piece.Switch != PieceSwitch.Other && piece.Copy == null;
                formIcon.Kind = Piece.KindOf(piece.ModelPath);
                formIcon.SetResourceReference(SceneIcon.ForegroundProperty, "Scenery" + formIcon.Kind);
                formTitle.Text = piece.IsDraft ? "New piece" : piece.NameText;
                formState.Text = piece.IsDraft ? "Choose a model to put it into the room" : piece.ShownText;
                shadowBox.Visibility = chooseButton.Visibility = piece.IsGames ? Visibility.Collapsed : Visibility.Visible;
                turnLabel.Visibility = sizeLabel.Visibility = shadowBox.Visibility;
                modelPath = piece.ModelPath;
                modelBox.Text = piece.Model;
                modelBox.ToolTip = piece.ModelPath;
                chooseButton.IsEnabled = piece.IsModel;
                openButton.IsEnabled = App.AssetManager.GetEbxEntry(modelPath) != null;
                float[] values = (piece.Transform ?? new PieceTransform()).Values;
                for (int i = 0; i < numbers.Length; i++)
                {
                    numbers[i].IsReadOnly = piece.IsGames;
                    if (i >= 3)
                        numbers[i].Visibility = shadowBox.Visibility;
                    numbers[i].Text = ToText(values[i]);
                    MarkWrong(numbers[i]);
                }

                shownBox.SelectedIndex = (int)piece.Shown;
                shownBox.IsEnabled = isSwitchable && (piece.IsGames || !isPlant);
                for (int i = 1; i < 3; i++)
                    ((ComboBoxItem)shownBox.Items[i]).IsEnabled = !isPlant;
                stepBox.ItemsSource = piece.Step == null || StoryStep.Known.Contains(piece.Step) ? StoryStep.Known : StoryStep.Known.Concat(new[] { piece.Step }).ToList();
                stepBox.SelectedItem = piece.Step;
                stepBox.IsEnabled = shownBox.IsEnabled && HasStep(piece.Shown);
                stepNote.Text = isPlant ? NoStepForPlants : piece.HasMoreChecks ? "This project has its own wiring here. It also depends on other choices in the story, like a romance. Picking something else replaces that." : "";
                stepNote.Visibility = stepNote.Text != "" ? Visibility.Visible : Visibility.Collapsed;
                shadowBox.IsChecked = piece.CastsSunShadow;
                finish = piece.Finish;
                lookBox.IsChecked = finish != null;
                lookBox.Visibility = !piece.IsGames && (finish != null || piece.Problem == null && piece.CanFinish && FinishAt(piece.Transform, true) != null) ? Visibility.Visible : Visibility.Collapsed;
            }
            isFilling = false;
            ShowButtons();
            SetPlacing(piece != null && (piece.IsDraft || piece.Id == waiting));
            map.CanDrag = piece != null && (piece.IsDraft || CanMove(piece));
            map.CanCopy = copyButton.Visibility == Visibility.Visible;
            ShowSpot();
        }

        // what can be done with the picked one, and what Hide does at the step the map shows
        private void ShowButtons()
        {
            Piece piece = editing;
            if (piece == null)
                return;
            void Show(Button button, bool isOffered) => button.Visibility = isOffered ? Visibility.Visible : Visibility.Collapsed;
            bool isFree = piece.Problem == null && !piece.IsDraft, isOn = IsOnNow(piece);
            Show(moveButton, isFree && CanMove(piece));
            Show(dropButton, isFree && CanMove(piece));
            Show(copyButton, !piece.IsDraft && (piece.IsGames ? thing == null || thing.IsGames : canAdd && piece.CanCopy));
            Show(hideButton, isFree && piece.Copy == null && piece.Switch != PieceSwitch.Other);
            Show(putBackButton, isFree && (piece.From != null || piece.IsMoved || piece.Copy != null || piece.IsBroken || CanPutBack(piece)));
            Show(removeButton, !piece.IsGames && piece.From == null && piece.Problem == null || piece.IsLeft);
            string from = EditStep != null ? " from “" + EditStep.Name + "” on" : " in the whole story";
            hideButton.IsEnabled = piece.IsGames || !IsPlant(piece);
            hideButton.Content = isOn ? "Hide" : "Bring It Back";
            hideButton.Tag = isOn ? "EyeOff" : "Eye";
            hideButton.ToolTip = !hideButton.IsEnabled ? "Trees and bushes stay in the game even when they are switched off. Remove takes this one out" : (isOn ? "Hides it" : "Shows it") + from;
            putBackButton.ToolTip = piece.IsBroken ? "Takes out what is left of the switch" : piece.From != null || piece.IsMoved || piece.Copy != null ? "Puts it back where the game has it" : "Takes back everything changed on it here since the project was saved";
            if (EditStep != null)
                putBackButton.ToolTip += ". This counts for the whole story, whatever step the map shows";
        }

        private bool IsPicked(MapItem item) => editing != null && editing.Id == item.Id && item.Id != Guid.Empty;

        // a click on the map that hit something, added or the game's
        private void PickThing(MapItem item)
        {
            // one that is moved at a story step is still on the map at its old place
            Guid id = item.Id;
            Piece row = RowOf(item);
            if (IsPicked(item))
            {
                LetGoOfPiece();
            }
            else if (item.IsNew && item.Member < 0 && item.Room != shownRoom?.Entry)
            {
                // only its own room can change it
                if (!LeavePiece())
                    return;
                map.KeepsView = true;
                PickRow(item.Room);
                ShowRoom(id);
            }
            else if (LeavePiece())
            {
                ShowPicked(RowOf(item), item);
            }
        }

        // in the list and under Details. The list only knows the picked room's things
        private void ShowPicked(Piece row, MapItem item)
        {
            if (row != null && row.Thing == null)
                FillForm(row);
            else
                ShowThing(item);
            Select(row);
            if (row != null && row.Thing == null)
                GoToLevelOf(row.Transform.Position);
        }

        private void ShowThing(MapItem item)
        {
            // nothing stays picked when it can't be read
            FillForm(null);
            Room room = item.IsGames ? new Room(level, item.Room) : null;
            Piece piece = room != null ? room.GamePiece(item.Member, item.Instance) : new Piece
            {
                Id = item.Id,
                GameRoom = item.Room,
                ModelPath = item.Name,
                Transform = new PieceTransform { Position = new Triple((float)item.Place.OffsetX, (float)item.Place.OffsetY, (float)item.Place.OffsetZ) },
                Problem = "This project added it. Pick that room in the list to change it."
            };
            if (piece.Shown != PieceShown.Always && room?.Pieces().Any(p => p.From?.Id == piece.Id) == true)
                piece.Problem = "This project moves it. Pick that room in the list to change it.";
            else if (CopyElsewhere(piece.Id) is Piece copy)
                piece.Problem = "It stands in " + copy.Room.Filename + " now. Pick that room in the list to change it.";
            FillForm(piece, item);
        }

        private const string GameNote = "Hidden or moved, it isn't solid here any more, so leave the floor you walk on. A dark spot can stay where it stood.";

        private bool CanMove(Piece piece) => piece.Problem == null && (!piece.IsGames ? !piece.IsDraft : piece.Shown == PieceShown.Always && thing != null);

        private string WhyNoMove() => editing == null || editing.IsDraft || CanMove(editing) ? null : editing.Problem ?? (editing.Copy != null ? "It stands in " + editing.Copy.Room.Filename + " now, move it there." : null) ?? (editing.IsBroken ? "It lost the switch your project hides it with. Press Put It Back first, then it can be moved." : "Your project hides this one. Choose Bring It Back first, then it can be moved.");

        // the next click on the map says where it goes
        private void SetPlacing(bool isPlacing)
        {
            map.IsPlacing = isPlacing;
            map.IsFollowing = isPlacing && editing != null && editing.Id == waiting && IsNewWaiting;
            moveButton.Content = isPlacing ? "Cancel" : "Move It";
            moveButton.Tag = isPlacing ? "Close" : "Move";
            pickedText.Text = editing == null || !isPlacing ? "" : map.IsFollowing && map.IsPerspective ? "Click where " + editing.Model + " goes, Escape takes it away" : "Click where " + (editing.IsDraft && editing.Model == "" ? "the new piece" : editing.Model) + " goes, or drag it there";
            if (editing == null)
                return;
            if (editing.IsUnseen && !isPlacing)
            {
                thingNote.Visibility = Visibility.Visible;
                thingNote.Text = WhyUnseen(editing);
                return;
            }
            thingNote.Visibility = editing.IsGames || isPlacing && !editing.IsDraft ? Visibility.Visible : Visibility.Collapsed;
            thingNote.Text = (editing.IsGames ? "From " + editing.GameRoom.Filename + (editing.Copy != null ? ", stands in " + editing.Copy.Room.Filename + " now. " : ". ") : "") + (!isPlacing || editing.Problem != null ? editing.Problem ?? (MapItem.IsHelperModel(editing.ModelPath) ? "A plain box, most likely a helper for the game's light. The map leaves it out. " : MapItem.IsMistModel(editing.ModelPath) ? "A soft ball of mist in the game. The map leaves it out. " : "") + (editing.StaysSolid ? "This project only hides its look, so it stays solid here." : GameNote) + (editing.CanBreak ? " The game can break or open this one, which may not work any more once it is moved." : "")
                : "Now click on the map where it goes.");
        }

        private void PlaceThing(Func<PieceTransform, PieceTransform> change)
        {
            Piece moved = editing;
            StoryStep step = moved.IsMoved || IsPlant(moved) ? null : EditStep;
            SetPlacing(false);
            if (!Store(moved.GameRoom, moved.IsMoved ? moved.Id : Guid.Empty, room => room.Move(moved.Member, moved.Instance, change, step), out Piece stored))
                return;
            // null when it is back at the game's own place
            ShowStored(stored ?? moved);
            SayWhere(moved.GameRoom, stored);
            if (EditStep != null && (step == null || stored?.Step == null))
                map.Say((IsPlant(moved) ? NoStepForPlants : "This one can't have a story step.") + " It is moved for the whole story.");
        }

        private void ShowStored(Piece piece)
        {
            EbxAssetEntry room = piece.Room ?? piece.GameRoom;
            map.KeepsView = shownRoom?.Entry != room;
            PickRow(room);
            ShowRoom(piece.Id);
        }

        // the game only has some rooms loaded at a spot, so a thing can't stay in every room's files
        private void SayWhere(EbxAssetEntry from, Piece now)
        {
            if (now?.IsUnseen == true)
                map.Say(WhyUnseen(now));
            else if (from != null && now?.Room != null && now.Room != from)
                map.Say("It belongs to " + now.Room.Filename + " now, because the game doesn't always have " + from.Filename + " loaded there.");
        }

        internal static string WhyUnseen(Piece piece)
        {
            return "The game doesn't have " + piece.Room.Filename + " loaded where this stands, so it won't show in the game. "
                + (piece.IsMoved || !piece.CanCopy ? "It can't go into another room, so it has to stay closer to its old place." : "If moving it once more doesn't help, no room there has its model.");
        }

        private void PickRow(EbxAssetEntry room)
        {
            RoomRow row = Rows.FirstOrDefault(r => r.Entry == room);
            if (row == null || row == shownRoom)
                return;
            scene.Room = row;
        }

        private static string ToText(float value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        private static bool TryRead(string text, out float value)
        {
            return float.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool TryReadBox(TextBox box, bool isSize, out float value) => TryRead(box.Text, out value) && !(isSize && value == 0);

        // red while the text isn't a number, the project keeps the old one then
        private void MarkWrong(TextBox box)
        {
            bool isSize = Array.IndexOf(numbers, box) >= 6;
            if (TryReadBox(box, isSize, out _))
            {
                box.ClearValue(BorderBrushProperty);
                box.ClearValue(ForegroundProperty);
                box.ClearValue(ToolTipProperty);
                return;
            }
            box.SetResourceReference(BorderBrushProperty, "ErrorBrush");
            box.SetResourceReference(ForegroundProperty, "ErrorBrush");
            box.ToolTip = (isSize && TryRead(box.Text, out _) ? "The size can't be 0, 1 is the model's normal size." : "This isn't a number.") + " The project keeps the old one.";
        }

        private Piece ReadForm()
        {
            float[] values = editing.Transform.Values;
            for (int i = 0; i < numbers.Length; i++)
            {
                // a number nobody touched keeps the digits the box doesn't show
                if (numbers[i].Text != ToText(values[i]) && TryReadBox(numbers[i], i >= 6, out float typed))
                    values[i] = typed;
            }

            PieceShown shown = (PieceShown)shownBox.SelectedIndex;
            return new Piece
            {
                Id = editing.Id,
                ModelPath = modelPath,
                IsDraft = editing.IsDraft,
                Room = editing.Room,
                GameRoom = editing.GameRoom,
                From = editing.From,
                Copy = editing.Copy,
                IsUnseen = editing.IsUnseen,
                IsMoved = editing.IsMoved,
                Variation = modelPath == editing.ModelPath ? editing.Variation : null,
                Member = editing.Member,
                Instance = editing.Instance,
                Transform = PieceTransform.Of(values),
                Shown = shown,
                Step = HasStep(shown) ? stepBox.SelectedItem as StoryStep : null,
                CastsSunShadow = shadowBox.IsChecked == true,
                Finish = finish
            };
        }

        private EbxAssetEntry FinishAt(PieceTransform spot, bool isWanted = false)
        {
            EbxAssetEntry model = App.AssetManager.GetEbxEntry(modelPath ?? "");
            return model != null && spot != null && !MapItem.IsTreeModel(model.Filename) ? Finishes.Near(level, editing.Room ?? shownRoom.Entry, model, spot.Position, isWanted) : null;
        }

        private void ChangeLook()
        {
            finish = lookBox.IsChecked == true ? FinishAt(ReadForm().Transform, true) : null;
            Commit();
        }

        private void PickModel()
        {
            if (AskForModel(modelPath) is EbxAssetEntry model)
                UseModel(model);
        }

        private EbxAssetEntry AskForModel(string selected)
        {
            ModelWindow window = new ModelWindow(Models.For(level, shownRoom.Entry), selected, shownRoom.BestName) { Owner = Window.GetWindow(this) };
            // the room stays while this is open
            isAsking = true;
            try
            {
                return window.ShowDialog() == true ? window.Model : null;
            }
            finally
            {
                isAsking = false;
            }
        }

        private void UseModel(EbxAssetEntry model)
        {
            modelPath = model.Name;
            modelBox.Text = model.Filename;
            modelBox.ToolTip = modelPath;
            if (modelPath != editing.ModelPath)
                finish = FinishAt(ReadForm().Transform);
            ModelWindow.Remember(model);
            if (editing.IsDraft && MapItem.IsTreeModel(model.Filename) && HasStep((PieceShown)shownBox.SelectedIndex))
            {
                isFilling = true;
                shownBox.SelectedIndex = (int)PieceShown.Always;
                isFilling = false;
                map.Say(NoStepForPlants + " It is there in the whole story.");
            }
            Commit();
        }

        private void OpenModel() => ViewModel(App.AssetManager.GetEbxEntry(modelPath));

        private void ViewModel(EbxAssetEntry model)
        {
            if (model != null)
            {
                Frosty.Core.App.EditorWindow.OpenAsset(Models.ShownMeshOf(model) ?? model);
                SceneryEditorWindow.BringToFront(Application.Current.MainWindow);
            }
        }

        #endregion

        #region -- Map --

        private static bool isLevelRead;
        private static bool isGroundRead;
        private static Terrain ground;
        private RoomRow mapRoom;

        private void LoadMap(RoomRow row, List<Piece> pieces)
        {
            // another room was picked in the meantime, or the window is closed
            if (row != shownRoom || PresentationSource.FromVisual(this) == null)
                return;

            List<MapItem> items = ReadMap(row.Entry);
            KnowThings(items);
            mapRoom = row;
            map.Show(row.Entry, items, pieces.Where(p => !p.IsGames).Select(p => p.Id));
            map.MarkUnsaved(Rows.SelectMany(r => r.Unsaved));
            Rect3D limits = map.Limits;
            int changing = map.InRoom.Count(i => i.Times != null && i.Times.Any(t => t != i.Times[0]));
            limitsNote.Text = (limits.IsEmpty ? "Nothing with a known size stands in this room."
                : "This room: " + Range("X", limits.X, limits.SizeX) + ",   " + Range("Y", limits.Y, limits.SizeY) + ",   " + Range("Z", limits.Z, limits.SizeZ))
                + "\nStory: " + (changing == 0 ? "nothing the map knows of comes or goes here." : changing == 1 ? "1 thing in this room comes or goes." : changing + " things in this room come or go.") + "\n" + Legend;

            ListThings(row.Entry);
            ShowSpot();
        }

        private List<MapItem> ReadMap(EbxAssetEntry room)
        {
            List<MapItem> items = null;
            Exception error = null;
            void Read()
            {
                try
                {
                    items = Surroundings.Around(level, room);
                    if (map.ShowsGround && !isGroundRead)
                        ReadGround(items);
                }
                catch (Exception e)
                {
                    error = e;
                }
            }
            if (isLevelRead && (isGroundRead || !map.ShowsGround))
                Read();
            else
                FrostyTaskWindow.Show(Window.GetWindow(this), "Reading " + level.Name + " for the map", "", task => Read());
            if (error != null)
                throw error;
            isLevelRead = true;
            map.Outside = ground;
            return items;
        }

        // the map works without it too
        private void ReadGround(List<MapItem> items)
        {
            isGroundRead = true;
            try
            {
                Rect built = Rect.Empty;
                foreach (MapItem item in RoomMap.Castle(items))
                    built.Union(new Rect(item.Bounds.X, item.Bounds.Z, item.Bounds.SizeX, item.Bounds.SizeZ));
                ground = Terrain.Read(level, built);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: the ground is missing on the map: {0}", e.GetBaseException().Message);
            }
        }

        private void ShowLevel()
        {
            // the map reads the project as it is now, so the list of rooms has to be as new
            if (!isEdited && editing == null && !ProjectState().SequenceEqual(readState))
            {
                isRoomLetGo |= shownRoom == null;
                LoadRooms();
            }
            if (mapRoom == null && !map.IsLevelOnly)
                ReadLevel();
            map.ShowLevel();
        }

        private void ReadLevel()
        {
            List<MapItem> items = ReadMap(null);
            KnowThings(items);
            map.Show(null, items, new Guid[0]);
            map.MarkUnsaved(Rows.SelectMany(r => r.Unsaved));
            limitsNote.Text = "All of " + level.Name + ".\n" + Legend;
        }

        private void ClearMap()
        {
            bool staysThere = !goesToRoom && mapRoom != null;
            mapRoom = null;
            if (shownRoom == null)
            {
                map.KeepsView = staysThere;
                Try(ReadLevel);
                return;
            }
            map.Show(null, new List<MapItem>(), new Guid[0]);
            limitsNote.Text = underMouse.Text = "";
        }

        private static string Range(string axis, double from, double size)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} {1:0} to {2:0}", axis, Math.Floor(from), Math.Ceiling(from + size));
        }

        private Triple MiddleOfRoom()
        {
            Rect3D limits = map.Limits;
            if (limits.IsEmpty)
                return new Triple();
            double x = Math.Round(limits.X + limits.SizeX / 2, 1), z = Math.Round(limits.Z + limits.SizeZ / 2, 1);
            return new Triple((float)x, (float)Math.Round(map.StartHeight(x, z), 2), (float)z);
        }

        // the piece in the form on the map, and whether there is a floor under it
        private void ShowSpot(bool goThere = true)
        {
            if (isFilling)
                return;
            spotNote.Visibility = Visibility.Collapsed;
            if (editing?.IsGames == true)
            {
                map.ShowCurrent(map.Find(editing.Id) ?? thing, true);
                if (goThere && (thing == null || editing.IsMoved))
                    GoToLevelOf(editing.Transform.Position);
                return;
            }
            if (editing == null || mapRoom == null || mapRoom != shownRoom)
            {
                map.ShowCurrent(null);
                return;
            }

            PieceTransform spot = ReadForm().Transform;
            float[] values = spot.Values;
            object transform = TypeLibrary.CreateObject("LinearTransform");
            spot.Write(transform);
            Matrix3D place = Surroundings.ToMatrix(transform);
            EbxAssetEntry model = App.AssetManager.GetEbxEntry(modelPath ?? "");
            map.ShowCurrent(Surroundings.Describe(shownRoom.Entry, editing.Id, model, place, modelPath == editing.ModelPath ? Models.HashOf(editing.Variation) : 0, finish) ?? new MapItem(modelBox.Text, editing.Id, shownRoom.Entry, place, new Rect3D(-0.25, 0, -0.25, 0.5, 0.5, 0.5)), from: editing.From?.Transform);

            double x = values[0], y = values[1], z = values[2];
            double floor = map.FloorOfCurrent(x, y, z);
            if (goThere)
                GoToLevelOf(spot.Position);
            bool isOutside = map.IsOutside(x, y, z);
            string height = double.IsNaN(floor) ? "The map knows no floor under this spot."
                : string.Format(CultureInfo.InvariantCulture, Math.Abs(y - floor) < 0.1 ? "On the floor ({0:0.0#})." : y > floor ? "{1:0.0} m above the floor ({0:0.0#})." : "{1:0.0} m under the floor ({0:0.0#}).", floor, Math.Abs(y - floor));
            spotNote.Visibility = Visibility.Visible;
            spotNote.Text = (isOutside ? "This spot is outside the room.\n" : "") + height;
            spotNote.Foreground = isOutside || double.IsNaN(floor) ? Brushes.Orange : (Brush)FindResource("FontColor");
        }

        // a click on the map after Move it: the piece goes there and stays as far from the floor as it was
        private void MoveTo(double x, double z, double floor)
        {
            double y;
            if (editing.IsGames)
            {
                y = map.HeightFor(thing, floor);
            }
            else
            {
                Triple old = ReadForm().Transform.Position;
                double over = map.OverFloor(old.X, old.Y, old.Z);
                if (double.IsNaN(floor))
                    floor = map.IsAll ? old.Y - over : map.FloorHeight;
                y = floor + (Math.Abs(over) > 0.02 ? over : 0);
            }
            PutAt(new Triple((float)Math.Round(x, 2), (float)Math.Round(y, 3), (float)Math.Round(z, 2)));
        }

        private void PutAt(Triple spot, double spin = 0) => PutAt(t => (spin != 0 ? t.SpunBy(spin) : t).At(spot));

        private void PutAt(Func<PieceTransform, PieceTransform> change)
        {
            if (editing.IsGames)
            {
                PlaceThing(change);
                return;
            }
            bool isWaiting = waiting == editing.Id, isCopy = IsCopyWaiting;
            waiting = Guid.Empty;
            SetPlacing(false);

            // all at once, or the map goes to a spot that is only half set
            isFilling = true;
            PieceTransform old = ReadForm().Transform;
            float[] values = change(old).Values;
            for (int i = 0; i < numbers.Length; i++)
            {
                if (values[i] != old.Values[i] || !TryReadBox(numbers[i], i >= 6, out _))
                    numbers[i].Text = ToText(values[i]);
            }
            isFilling = false;
            // a new one looks like those around the place it goes to
            if (isWaiting && !isCopy && finish == FinishAt(old))
                finish = FinishAt(ReadForm().Transform);
            ShowSpot();
            Commit(isWaiting);
        }

        private void ShowRaise(double by, double spin)
        {
            if (by == 0 && spin == 0 || editing == null)
                SetPlacing(map.IsPlacing);
            else
                pickedText.Text = editing.Model + (by == 0 ? "" : string.Format(CultureInfo.InvariantCulture, "   {0:+0.00;-0.00} m, Y {1:0.00}", by, by + (thing?.Place.OffsetY ?? editing.Transform.Position.Y)))
                    + (spin == 0 ? "" : string.Format(CultureInfo.InvariantCulture, "   turned {0:+0;-0} degrees", spin));
        }

        #endregion

        #region -- Changing --

        // what the form says goes into the project right away. False when that didn't work, the form shows the old values again then
        private bool Commit(bool wasWaiting = false)
        {
            if (isFilling || editing == null || editing.Problem != null)
                return true;
            wasWaiting |= waiting == editing.Id;
            // it may still be on its way to the floor
            if (editing.IsGames)
                map.CancelMove();
            else
                map.FinishRaise();
            isEdited = false;
            Piece of = editing, values = ReadForm();
            if (!of.IsDraft && of.IsSame(values))
            {
                // wrong text stays red until the piece is let go of or changed
                isEdited = !numbers.Select((n, i) => TryReadBox(n, i >= 6, out _)).All(ok => ok);
                return true;
            }

            // a typed place is the place, no click has to follow
            if (!of.Transform.Values.Take(3).SequenceEqual(values.Transform.Values.Take(3)))
                waiting = Guid.Empty;

            if (of.IsDraft && values.ModelPath == "")
            {
                List<Piece> drafts = Done.DraftsIn(shownRoom.Entry);
                drafts[drafts.FindIndex(d => d.Id == of.Id)] = editing = values;
                Refresh(shownRoom);
                return true;
            }

            RoomRow row = shownRoom;
            // from the step the map shows on, or for as long as it is there
            bool isSameStory = !of.IsDraft && !of.IsGames && of.Shown == values.Shown && of.Step == values.Step;
            StoryStep step = isSameStory && of.Shown == PieceShown.Always && of.From == null && of.CanCopy && !IsPlant(of) && !IsPlant(values) ? EditStep : null;
            // one that never had a place yet only starts there
            if (step != null && wasWaiting)
                values.StartAt(step);
            string counts = !isSameStory || EditStep == null || step != null || of.Shown == PieceShown.FromStep && of.Step.IsSame(EditStep) ? null
                : IsPlant(of) ? NoStepForPlants + " So this counts for the whole story." : of.Shown == PieceShown.Always ? "It has no story step, so this counts for the whole story."
                : "It has a story step already, so this counts for as long as it is there.";
            bool isStored = Store(of.GameRoom ?? row.Entry, of.IsDraft ? Guid.Empty : of.Id, room => Put(room, of, values, null, wasWaiting ? null : step), out Piece stored);
            if (isStored && of.IsDraft)
            {
                Done.DraftsIn(row.Entry).RemoveAll(d => d.Id == of.Id);
                if (waiting == of.Id && stored != null)
                {
                    waiting = stored.Id;
                    started = Done.LastDone;
                }
            }
            else if (of.IsDraft)
            {
                // the model can't go into this room
                Done.DraftsIn(row.Entry).RemoveAll(d => d.Id == of.Id);
                waiting = Guid.Empty;
                SetPlacing(false);
            }
            // a thing the game shows again isn't in the project any more
            editing = isStored ? stored ?? of.From ?? values : of.IsDraft ? null : of;
            Refresh(row, isStored && !of.IsGames ? of.Room ?? row.Entry : null, isStored ? counts : null);
            return isStored;
        }

        private static Guid Put(Room room, Piece old, Piece values, EbxAssetEntry into = null, StoryStep step = null)
        {
            if (old.IsGames)
                return room.SetGamePiece(old.Member, old.Instance, values.Shown, values.Step);
            if (old.IsDraft)
                return room.Add(values);
            Piece now = room.AddedPieces().FirstOrDefault(p => p.Id == old.Id);
            if (now != null && !now.IsSame(old))
                throw new PieceException(now.Model + " was changed somewhere else in the Editor in the meantime. Press Refresh to see it as it is now.");
            if (step != null)
                return room.ChangeFrom(old.Id, values, step);
            // always at its old place is how the game has it
            if (old.From?.Member < 0 && values.Shown == PieceShown.Always && values.IsLike(old.From))
                return room.PutBack(old);
            return room.Change(old.Id, values, into);
        }

        // the lists again after a change. Later, since the click that ended the typing may still be on its way to a row
        private void Refresh(RoomRow of, EbxAssetEntry wasIn = null, string counts = null)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (isEdited || shownRoom != of)
                    return;
                MapItem clicked = thing;
                // it is in another room now, or a copy in its own room stands for it, and only that one can change it
                if (editing?.IsGames == false && editing.Room is EbxAssetEntry room && room != of?.Entry)
                {
                    map.KeepsView = true;
                    PickRow(room);
                }
                Try(() => ShowRoom(editing?.Id ?? Guid.Empty));
                if (clicked != null && editing == null)
                    Try(() => ShowThing(map.Find(clicked.Id) ?? clicked));
                if (wasIn != null)
                    SayWhere(wasIn, editing);
                if (counts != null)
                    map.Say(counts);
            }));
        }

        private static bool CanPutBack(Piece piece) => piece.IsUnsaved && Done.SavedPieces().TryGetValue(piece.Id, out Change saved) && saved.Before != null;

        private void PutBack()
        {
            if (editing.IsBroken)
            {
                Piece broken = editing;
                if (CommitTyped() && Store(broken.GameRoom, broken.Id, room => room.SetGamePiece(broken.Member, broken.Instance, PieceShown.Always, null), out _))
                    ShowRoom(Guid.Empty);
                return;
            }
            if (editing.From != null || editing.IsMoved || editing.Copy != null)
            {
                Piece moved = editing.Copy ?? editing;
                if (CommitTyped() && Store(moved.Room ?? shownRoom.Entry, moved.Id, room => room.PutBack(moved), out _))
                    ShowRoom(Guid.Empty);
                return;
            }
            if (!CommitTyped() || editing == null || !Done.SavedPieces().TryGetValue(editing.Id, out Change saved) || saved.Before == null)
                return;
            Piece old = editing;
            if (Store(old.Room, old.Id, room => Put(room, old, saved.Before, saved.Before.Room), out Piece stored))
                ShowStored(stored ?? saved.Before);
        }

        // at a step it only goes from there on
        private void RemovePiece()
        {
            if (editing?.IsLeft == true)
            {
                Piece left = editing;
                if ((EditStep == null || Ask("Take it out for the whole story?")) && Store(left.GameRoom, left.Id, room => room.RemoveLeft(left.Member, left.Instance), out _))
                    ShowRoom(Guid.Empty);
                return;
            }
            if (editing == null || editing.IsGames || shownRoom == null || !CommitTyped() || editing == null)
                return;
            // it can be in another room now
            Piece piece = editing;
            StoryStep step = EditStep;
            if (piece.IsDraft)
            {
                Done.DraftsIn(shownRoom.Entry).RemoveAll(d => d.Id == piece.Id);
            }
            else
            {
                if (step != null && piece.Shown == PieceShown.Always && piece.Switch != PieceSwitch.Other && !IsPlant(piece))
                {
                    if (SetStory(PieceShown.UntilStep, step))
                        map.Say("It goes at “" + step.Name + "” now. To take it out for the whole story, pick All steps at once in the Story list first.");
                    return;
                }
                bool isWhole = step == null || piece.Shown == PieceShown.FromStep && piece.Step.IsSame(step);
                if (!isWhole && !Ask((IsPlant(piece) ? NoStepForPlants + " " : "") + "Take it out for the whole story?"))
                    return;
                if (!Store(piece.Room ?? shownRoom.Entry, piece.Id, room => { room.Remove(piece.Id); return piece.Id; }, out _))
                    return;
            }
            ShowRoom(Guid.Empty);
        }

        // Delete on the map: what the project added goes, the game's own is only hidden
        private void RemovePicked()
        {
            if (editing == null || editing.Problem != null && !editing.IsLeft)
                return;
            map.CancelMove();
            if (editing.IsLeft || !editing.IsGames && editing.From == null)
                RemovePiece();
            else if (hideButton.Visibility == Visibility.Visible && IsOnNow(editing))
                TurnOnOrOff();
        }

        #endregion

        #region -- Story steps --

        private const string NoStepForPlants = "Trees and bushes can't have a story step, the game keeps them even when they are switched off.";

        // the step that changes start at, null when they count for the whole story
        private StoryStep EditStep => editsStep && map.Moment > 0 ? StoryStep.Known[map.Moment] : null;

        private static bool IsPlant(Piece piece) => MapItem.IsTreeModel(piece.Model) && piece.Switch != PieceSwitch.Streaming;

        private static bool HasStep(PieceShown shown) => shown == PieceShown.FromStep || shown == PieceShown.UntilStep;

        // at the step changes start at, or else in the whole story
        private bool IsOnNow(Piece piece)
        {
            if (EditStep == null)
                return piece.IsGames || piece.IsInPlace ? piece.Shown == PieceShown.Always : piece.Shown != PieceShown.Never;
            return piece.IsShownAt(StoryMoment.All[map.Moment]);
        }

        private static bool Ask(string question) => FrostyMessageBox.Show(question, MessageTitle, MessageBoxButton.YesNo) == MessageBoxResult.Yes;

        // Hide and Bring It Back. A thing can only come or go once in the story
        private void TurnOnOrOff()
        {
            if (editing == null || !CommitTyped() || editing == null)
                return;
            Piece piece = editing;
            StoryStep step = EditStep, own = piece.Step;
            bool isOn = IsOnNow(piece);
            PieceShown whole = isOn ? PieceShown.Never : PieceShown.Always, fromHere = isOn ? PieceShown.UntilStep : PieceShown.FromStep;
            if (step == null)
                SetStory(whole, null);
            else if (IsPlant(piece))
                SetStoryIf(NoStepForPlants + (isOn ? " Hide it" : " Bring it back") + " for the whole story?", whole, null);
            else if ((isOn || piece.Shown == PieceShown.Never) && !piece.IsInPlace && piece.From?.Member >= 0)
                SetStoryIf(isOn ? "The game's own one would be back at its old place from “" + step.Name + "” on. Hide it for the whole story instead?"
                    : "The game's own one would be at its old place before “" + step.Name + "”. Bring this one back for the whole story instead?", whole, null);
            else if (!HasStep(piece.Shown))
                SetStory(fromHere, step);
            else if (own.IsSame(step))
                SetStory(whole, null);
            else if (piece.Shown != fromHere)
                SetStoryIf((isOn ? "It comes at “" : "It goes at “") + own.Name + "”, and a thing can only have one story step. " + (isOn ? "Hide it" : "Bring it back") + " for the whole story?", whole, null);
            else if (own.Flags.Intersect(step.Flags).Count() == step.Flags.Count)
                SetStory(fromHere, step);
            else
                SetStoryIf((isOn ? "It goes at “" : "It comes at “") + own.Name + "”, and a thing can only have one story step. Change that to “" + step.Name + "”?", fromHere, step);
        }

        private void SetStoryIf(string question, PieceShown shown, StoryStep step)
        {
            if (Ask(question))
                SetStory(shown, step);
        }

        private bool SetStory(PieceShown shown, StoryStep step)
        {
            isFilling = true;
            shownBox.SelectedIndex = (int)shown;
            stepBox.SelectedItem = step;
            isFilling = false;
            return Commit();
        }

        #endregion

        #region -- Project --

        private void ShowSteps()
        {
            Change last = Done.LastDone, next = Done.NextUndone;
            undoButton.IsEnabled = last != null;
            redoButton.IsEnabled = next != null;
            Part<ToggleButton>("Steps").IsEnabled = last != null || next != null;
            undoButton.ToolTip = last != null ? "Takes back the last change: " + last.Text + " (Ctrl+Z)" : "Nothing to take back";
            ShowStatus();
            redoButton.ToolTip = next != null ? "Makes the change again: " + next.Text + " (Ctrl+Y)" : "Nothing to make again";
        }

        private void TakeStep(bool back) => TakeSteps(back, 1);

        private void TakeSteps(bool back, int count)
        {
            if (!CommitNumbers())
                return;
            List<Change> steps = (back ? Done.Changes.Take(Done.Position).Reverse() : Done.Changes.Skip(Done.Position)).Take(count).ToList();
            if (steps.Count == 0)
                return;
            // each one has to fit what the one before it left
            bool Fits(Change step) => step.Files.All(f => f.CanGo(back));
            int taken = 0;
            void Take()
            {
                foreach (Change step in steps.TakeWhile(Fits))
                {
                    try
                    {
                        Go(step.Files, back);
                    }
                    catch (Exception e) when (taken != 0)
                    {
                        App.Logger.LogError("Scenery Editor: {0}", e);
                        return;
                    }
                    Done.Move(back);
                    taken++;
                }
            }

            // without it there, the game's thing it stood for
            Piece LeftBy(Change step) => (back ? step.Before : step.After) ?? (back ? step.After : step.Before)?.From;
            EbxAssetEntry RoomAfter(Change step) => LeftBy(step)?.Room ?? step.Room;
            if (Fits(steps[0]) && !PutIntoProject(RoomAfter(steps.Last()), steps.SelectMany(s => s.Files).ToList(), Take))
                return;
            if (taken != 0)
            {
                Change last = steps[taken - 1];
                MapItem clicked = thing?.Id == last.Id ? thing : null;
                if (shownRoom != null)
                {
                    map.KeepsView = shownRoom.Entry != RoomAfter(last);
                    PickRow(RoomAfter(last));
                }
                ShowRoom(LeftBy(last)?.Id ?? last.Id);
                if (clicked != null && editing == null)
                    ShowThing(map.Find(clicked.Id) ?? clicked);
            }
            if (taken < steps.Count)
            {
                Done.DropSteps();
                ShowSteps();
                FrostyMessageBox.Show(steps[taken].Room.Filename + " was changed somewhere else in the Editor in the meantime, so the steps " + (back ? "before that can't be taken back." : "after that can't be done again."), MessageTitle);
            }
        }

        private static void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: {0}", e);
                FrostyMessageBox.Show("Something went wrong.\n\n" + e.Message, MessageTitle);
            }
        }

        // a file that went back to the game's own doesn't count as unsaved, so removing the last piece wouldn't be asked about on closing
        private static void MarkProjectChanged()
        {
            ModSettings settings = OpenProject.ModSettings;
            string title = settings.Title;
            settings.Title = title + " ";
            settings.Title = title;
        }

        // gives back the piece as it is now, null when it is gone
        private bool Store(EbxAssetEntry entry, Guid id, Func<Room, Guid> change, out Piece stored)
        {
            stored = null;
            Piece after = null;
            bool isStored = false;
            try
            {
                Room room = new Room(level, entry, true);
                List<Piece> was = room.Pieces();
                Piece before = was.FirstOrDefault(p => p.Id == id) ?? (editing?.IsLeft == true && editing.Id == id ? editing : null);
                Guid changed = change(room);
                after = room.Find(changed, true);
                EbxAssetEntry into = after?.Room ?? entry;
                // one that stays behind until a story step
                Piece other = room.Pieces().FirstOrDefault(p => p.Id != changed && !Piece.AreSame(was.FirstOrDefault(w => w.Id == p.Id), p));
                Change step = new Change { Room = into, Id = changed, Before = before, After = after, Files = room.Prepare() };
                if (other != null)
                    step.Also = new Change { Room = entry, Id = other.Id, Before = was.FirstOrDefault(p => p.Id == other.Id), After = other };
                isStored = PutIntoProject(into, step.Files, () =>
                {
                    Go(step.Files, false);
                    Done.Add(step);
                });
            }
            catch (PieceException e)
            {
                FrostyMessageBox.Show(e.Message, MessageTitle);
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: {0}", e);
                FrostyMessageBox.Show("Something went wrong and the room was left as it was.\n\n" + e.Message, MessageTitle);
            }
            stored = after;
            return isStored;
        }

        // all of them or none
        internal static void Go(List<FileChange> files, bool back)
        {
            int done = 0;
            try
            {
                for (; done < files.Count; done++)
                    files[done].Go(back);
            }
            catch
            {
                foreach (FileChange file in files.Take(done))
                    file.Go(!back);
                throw;
            }
        }

        // the room that shows next is counted last
        private bool PutIntoProject(EbxAssetEntry next, List<FileChange> files, Action put)
        {
            string open = OpenTabs().Intersect(files.Select(f => f.Entry.Name)).FirstOrDefault();
            if (open != null)
            {
                FrostyMessageBox.Show(open + " is open in a tab, and that tab would write its own copy of the file back later. Close the tab, then try again.", MessageTitle);
                return false;
            }
            // before the first change marks the project, or a save in the main window would count for it
            CheckSaved();
            bool isUpToDate = ProjectState().SequenceEqual(readState);
            put();
            try
            {
                MarkProjectChanged();
                Frosty.Core.App.EditorWindow.DataExplorer.RefreshItems();
                foreach (RoomRow row in Rows.Where(r => r.Entry == next || files.Any(f => f.Entry == r.Entry || f.Entry.Name.StartsWith(r.Entry.Name + "/", StringComparison.OrdinalIgnoreCase))).OrderBy(r => r.Entry == next).ToList())
                {
                    Count(row);
                    row.Tell();
                }
                if (isUpToDate)
                    readState = ProjectState();
                ShowStatus();
            }
            catch (Exception e)
            {
                App.Logger.LogError("Scenery Editor: {0}", e);
                FrostyMessageBox.Show("The change is in the project, but the list couldn't be refreshed.\n\n" + e.Message, MessageTitle);
            }
            return true;
        }

        internal static IEnumerable<string> OpenTabs()
        {
            return TabsIn(Application.Current.MainWindow).Where(t => t.Content is FrostyAssetEditor editor && !editor.IsReadOnly).Select(t => t.TabId);
        }

        private static IEnumerable<FrostyTabItem> TabsIn(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                foreach (FrostyTabItem tab in child is FrostyTabControl tabs ? tabs.Items.OfType<FrostyTabItem>() : TabsIn(child))
                    yield return tab;
            }
        }

        #endregion
    }
}
