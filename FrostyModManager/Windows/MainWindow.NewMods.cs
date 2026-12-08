using Frosty.Core;
using Frosty.Core.Mod;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace FrostyModManager
{
    // [DAI fix] Highlight New Mods: a category with a mod installed but not clicked yet is bold, with * after its count
    public partial class MainWindow
    {
        internal const string HighlightNewModsKey = "HighlightNewMods";
        private const string NewModsKey = "NewMods";

        private bool selectingForCode;

        private void LoadNewMods()
        {
            NewMods.Current.Load(Config.Get<bool>(HighlightNewModsKey, true), Config.Get<string>(NewModsKey, "", ConfigScope.Game), availableMods);
        }

        private void SaveNewMods()
        {
            Config.Add(NewModsKey, NewMods.Current.Save(), ConfigScope.Game);
            Config.Save();
        }

        // mods InstallMods added (a reinstalled mod counts as new too)
        private void MarkNewMods(HashSet<IFrostyMod> before)
        {
            if (!NewMods.Current.Enabled)
                return;

            List<IFrostyMod> added = availableMods.Where(mod => !before.Contains(mod)).ToList();
            if (added.Count == 0)
                return;

            NewMods.Current.Add(added);
            SaveNewMods();
            RefreshV2Categories();
        }

        private void ClearNewMods(IEnumerable<IFrostyMod> mods)
        {
            if (!NewMods.Current.Remove(mods))
                return;

            SaveNewMods();
            RefreshV2Categories();
        }

        private void SelectForCode(object mod)
        {
            selectingForCode = true;
            try
            {
                availableModsList.SelectedItem = mod;
            }
            finally
            {
                selectingForCode = false;
            }
        }

        // keyboard moves; clicks are handled on mouse down, and list refreshes don't count
        private void NewModsSelectionChanged(SelectionChangedEventArgs e)
        {
            if (!selectingForCode && availableModsList.IsKeyboardFocusWithin && InputManager.Current.MostRecentInputDevice is KeyboardDevice)
                ClearNewMods(e.AddedItems.OfType<IFrostyMod>());
        }

        // a click on a mod that is already selected changes no selection
        private void availableModsList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if ((ItemsControl.ContainerFromElement(availableModsList, e.OriginalSource as DependencyObject) as ListViewItem)?.DataContext is IFrostyMod mod)
                ClearNewMods(new[] { mod });
        }

        // after Options
        private void ApplyHighlightNewMods()
        {
            bool enabled = Config.Get<bool>(HighlightNewModsKey, true);
            if (enabled == NewMods.Current.Enabled)
                return;

            NewMods.Current.Enabled = enabled;
            if (!enabled)
                SaveNewMods();
            RefreshV2Categories();
        }
    }

    public class NewMods : INotifyPropertyChanged
    {
        public static NewMods Current { get; } = new NewMods();

        public event PropertyChangedEventHandler PropertyChanged;

        // bindings watch this to show changes
        public int Version { get; private set; }

        private bool enabled;
        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                if (!value)
                    names.Clear();
                Changed();
            }
        }

        private readonly HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool IsNew(object mod) => enabled && mod is IFrostyMod frostyMod && frostyMod.Filename != null && names.Contains(frostyMod.Filename);

        public bool AnyNew => enabled && names.Count > 0;

        // names of mods no longer installed are dropped
        internal void Load(bool on, string saved, IEnumerable<IFrostyMod> installed)
        {
            enabled = on;
            names.Clear();
            if (on)
            {
                HashSet<string> files = new HashSet<string>(installed.Select(mod => mod.Filename).Where(name => name != null), StringComparer.OrdinalIgnoreCase);
                names.UnionWith(saved.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Where(files.Contains));
            }
            Changed();
        }

        public string Save() => string.Join("|", names);

        internal void Add(IEnumerable<IFrostyMod> mods)
        {
            names.UnionWith(mods.Select(mod => mod.Filename).Where(name => name != null));
            Changed();
        }

        // Clear New: every mod at once
        internal bool Clear()
        {
            if (names.Count == 0)
                return false;

            names.Clear();
            Changed();
            return true;
        }

        internal bool Remove(IEnumerable<IFrostyMod> mods)
        {
            if (!enabled || names.Count == 0)
                return false;

            bool changed = false;
            foreach (IFrostyMod mod in mods)
                changed |= mod?.Filename != null && names.Remove(mod.Filename);
            if (changed)
                Changed();
            return changed;
        }

        private void Changed()
        {
            Version++;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Version)));
        }
    }

    // the New badge on a mod row
    public class NewModVisibilityConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            return values.Length > 0 && NewMods.Current.IsNew(values[0]) ? Visibility.Visible : Visibility.Collapsed;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => null;
    }

    // Available Mods group headers: "new" when the category or one inside it has a new mod
    public class NewModGroupConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            return values.Length > 0 && values[0] is CollectionViewGroup group && HasNew(group, values.Length > 1 ? values[1] as ItemCollection : null) ? "new" : null;
        }

        public static bool HasNew(CollectionViewGroup group, ItemCollection items)
        {
            if (!NewMods.Current.AnyNew || !(group.Name is string path) || path == InputMods.Category)
                return false;
            if (group.Items.Any(NewMods.Current.IsNew))
                return true;
            if (!ModCategoryGrouping.Nested || items?.Groups == null)
                return false;

            return items.Groups.OfType<CollectionViewGroup>()
                .Where(other => other != group && ModCategoryGrouping.IsSameOrInside(other.Name as string, path))
                .Any(other => other.Items.Any(NewMods.Current.IsNew));
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => null;
    }
}
