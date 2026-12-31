using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // finds a model without knowing which room it is in
    [TemplatePart(Name = PART_Models, Type = typeof(FrostyDataExplorer))]
    [TemplatePart(Name = PART_OnlyFitting, Type = typeof(CheckBox))]
    [TemplatePart(Name = PART_About, Type = typeof(TextBlock))]
    [TemplatePart(Name = PART_AddModel, Type = typeof(Button))]
    [TemplatePart(Name = PART_Places, Type = typeof(ListBox))]
    public class Catalog : Control
    {
        private const string PART_Models = "PART_Models";
        private const string PART_OnlyFitting = "PART_OnlyFitting";
        private const string PART_About = "PART_About";
        private const string PART_AddModel = "PART_AddModel";
        private const string PART_Places = "PART_Places";

        // one of the places a model stands at
        public class Spot
        {
            public MapItem Item { get; }
            public string Room => Item.Room.Filename;
            public string Position => string.Format(CultureInfo.InvariantCulture, "{0:0.0}  {1:0.0}  {2:0.0}", Item.Place.OffsetX, Item.Place.OffsetY, Item.Place.OffsetZ);

            public Spot(MapItem item)
            {
                Item = item;
            }
        }

        private FrostyDataExplorer models;
        private CheckBox onlyFittingBox;
        private TextBlock about;
        private Button addButton;
        private ListBox places;

        private Dictionary<EbxAssetEntry, Models.Reach> known;
        private ILookup<string, MapItem> things;
        private EbxAssetEntry room;
        private string roomName;
        private bool isFilling;
        private Guid shownPlace;

        public event Action<EbxAssetEntry> AddAsked;
        public event Action<EbxAssetEntry> ViewAsked;
        public event Action<MapItem> PlaceAsked;

        public bool IsFilled => known != null;

        private EbxAssetEntry Picked => models.SelectedAsset as EbxAssetEntry;

        static Catalog()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(Catalog), new FrameworkPropertyMetadata(typeof(Catalog)));
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            models = (FrostyDataExplorer)GetTemplateChild(PART_Models);
            onlyFittingBox = (CheckBox)GetTemplateChild(PART_OnlyFitting);
            about = (TextBlock)GetTemplateChild(PART_About);
            addButton = (Button)GetTemplateChild(PART_AddModel);
            places = (ListBox)GetTemplateChild(PART_Places);

            MenuItem add = new MenuItem { Header = "Add to This Room" }, view = new MenuItem { Header = "View Model" };
            add.Click += (s, e) => Add();
            view.Click += (s, e) => ViewAsked?.Invoke(Picked);
            models.AssetContextMenu = new ContextMenu { ItemsSource = new[] { add, view } };
            models.AssetContextMenu.Opened += (s, e) => add.IsEnabled = addButton.IsEnabled;
            models.SearchFunction = e => onlyFittingBox.IsChecked != true || CanAdd((EbxAssetEntry)e);
            models.SelectionChanged += (s, e) => ShowPicked();
            models.SelectedAssetDoubleClick += (s, e) => Add();
            onlyFittingBox.Click += (s, e) => ListFitting();
            addButton.Click += (s, e) => Add();
            places.SelectionChanged += (s, e) =>
            {
                if (!isFilling)
                    GoTo(places.SelectedItem as Spot);
            };
            places.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(places, (DependencyObject)e.OriginalSource) is ListBoxItem row && row.IsSelected)
                    GoTo(row.Content as Spot);
            };
            if (IsFilled)
                List();
        }

        private void GoTo(Spot spot)
        {
            if (spot == null)
                return;
            shownPlace = spot.Item.Id;
            PlaceAsked?.Invoke(spot.Item);
        }

        // everything that stands in the level, and what else can be added there
        public void Fill(Level level, IEnumerable<MapItem> items)
        {
            Know(items);
            known = Models.In(level);
            HashSet<string> names = new HashSet<string>(known.Keys.Select(m => m.Filename), StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, MapItem> thing in things.Where(t => !names.Contains(t.Key)))
            {
                if (App.AssetManager.GetEbxEntry(thing.First().Mesh?.Name ?? "") is EbxAssetEntry mesh)
                    known[mesh] = new Models.Reach();
            }
            List();
        }

        // after each change of the project
        public void Know(IEnumerable<MapItem> items)
        {
            things = items.ToLookup(i => i.Name, StringComparer.OrdinalIgnoreCase);
            if (IsFilled)
                ShowPicked();
        }

        public void GoIn(EbxAssetEntry inRoom, string name)
        {
            room = inRoom;
            roomName = name;
            if (!IsFilled || models == null)
                return;
            if (onlyFittingBox.IsChecked == true)
                ListFitting();
            ShowPicked();
        }

        // the picked model stays picked if it is still in the list
        private void ListFitting()
        {
            EbxAssetEntry picked = Picked;
            isFilling = true;
            models.RefreshAll(true);
            isFilling = false;
            models.SelectedAsset = picked != null && models.IsShownBySearch(picked) ? picked : null;
            ShowPicked();
        }

        private bool CanAdd(EbxAssetEntry model) => room != null && known.TryGetValue(model, out Models.Reach reach) && reach.Has(room);

        private void Add()
        {
            if (Picked != null && CanAdd(Picked))
                AddAsked?.Invoke(Picked);
        }

        private void List()
        {
            if (models == null)
                return;
            models.ItemsSource = known.Keys.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
            ShowPicked();
        }

        private void ShowPicked()
        {
            if (models == null || isFilling)
                return;
            EbxAssetEntry model = Picked;
            addButton.IsEnabled = model != null && CanAdd(model);
            List<Spot> spots = model == null ? new List<Spot>() : PlacesOf(model).Select(i => new Spot(i)).OrderBy(s => s.Room, StringComparer.OrdinalIgnoreCase).ToList();
            isFilling = true;
            places.ItemsSource = spots;
            places.SelectedItem = spots.FirstOrDefault(s => s.Item.Id == shownPlace);
            isFilling = false;
            about.Text = model == null ? "Search for a model, e.g. candle, and click it to see where it stands."
                : model.Filename + (spots.Count == 0 ? " isn't on the map" : spots.Count == 1 ? " is on the map once" : " is on the map " + spots.Count + " times") + ". " + WhereItFits(model);
        }

        // one that can't be added is listed by its mesh
        private IEnumerable<MapItem> PlacesOf(EbxAssetEntry model) => model.Type == "ObjectBlueprint" ? things[model.Filename] : things.SelectMany(t => t).Where(i => i.Mesh?.Name == model.Name);

        private string WhereItFits(EbxAssetEntry model)
        {
            Models.Reach reach = known[model];
            if (reach.IsEverywhere)
                return "It can be added to any room.";
            if (reach.Rooms.Count == 0)
                return "It can't be added, only moved or hidden.";
            string list = string.Join(", ", reach.Rooms.Take(5).Select(r => r.Filename)) + (reach.Rooms.Count > 5 ? " and " + (reach.Rooms.Count - 5) + " more" : "");
            return room == null || reach.Has(room) ? "It can be added to " + list + "." : "It can't be added to " + roomName + ", the game doesn't load it there, only to " + list + ".";
        }
    }
}
