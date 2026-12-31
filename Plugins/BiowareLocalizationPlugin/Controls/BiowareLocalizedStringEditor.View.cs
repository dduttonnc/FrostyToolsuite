using BiowareLocalizationPlugin.LocalizedResources;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace BiowareLocalizationPlugin.Controls
{
    // [Fork] one text or adjective of the list
    public class TextRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public TextID Id { get; }
        public string IdText { get; }
        public string Text { get; private set; }
        public bool IsModified { get; private set; }

        public string Entry => IdText + " - " + Text;
        public string OneLine => string.Join(" ", Text.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));

        public TextRow(TextID id, string text, bool isModified)
        {
            Id = id;
            IdText = id.ToString();
            Text = text ?? "";
            IsModified = isModified;
        }

        public void Set(string text, bool isModified)
        {
            Text = text ?? "";
            IsModified = isModified;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }

        public override string ToString() => Entry;
    }

    // [Fork] the list of texts, and what only the Unreal layout shows: the filter, typing in the text itself, the game's text and the resources
    partial class BiowareLocalizedStringEditor
    {
        private List<TextRow> m_allRows = new List<TextRow>();
        private ObservableCollection<TextRow> m_rows = new ObservableCollection<TextRow>();
        private string m_filter = "";

        private TextID m_shownId = new TextID(0);
        private string m_shownText;

        private FrostyWatermarkTextBox m_filterBox;
        private DispatcherTimer m_filterTimer;
        private TextBlock m_countText;
        private TextBlock m_emptyText;
        private TextBlock m_titleText;
        private FrameworkElement m_gameTextPanel;
        private TextBox m_gameTextBox;
        private FrameworkElement m_resourcesPanel;
        private ItemsControl m_resourcesList;

        private bool IsUnreal => m_filterBox != null;

        private void ConnectView()
        {
            if (m_filterBox != null)
                m_filterBox.TextChanged -= FilterBox_TextChanged;

            m_filterBox = GetTemplateChild("PART_FilterBox") as FrostyWatermarkTextBox;
            m_countText = GetTemplateChild("PART_CountText") as TextBlock;
            m_emptyText = GetTemplateChild("PART_EmptyText") as TextBlock;
            m_titleText = GetTemplateChild("PART_TitleText") as TextBlock;
            m_gameTextPanel = GetTemplateChild("PART_GameTextPanel") as FrameworkElement;
            m_gameTextBox = GetTemplateChild("PART_GameText") as TextBox;
            m_resourcesPanel = GetTemplateChild("PART_ResourcesPanel") as FrameworkElement;
            m_resourcesList = GetTemplateChild("PART_ResourcesList") as ItemsControl;

            if (IsUnreal)
            {
                m_filterBox.Text = m_filter;
                m_filterBox.TextChanged += FilterBox_TextChanged;
                m_localizedStringTb.LostFocus += (o, e) => SaveTypedText();
            }
            else
            {
                m_filter = "";
            }
        }

        private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (m_filterTimer == null)
            {
                m_filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                m_filterTimer.Tick += (o, a) =>
                {
                    m_filterTimer.Stop();
                    if (!IsUnreal || m_filter == m_filterBox.Text)
                        return;
                    m_filter = m_filterBox.Text;
                    ShowRows();
                };
            }
            m_filterTimer.Stop();
            m_filterTimer.Start();
        }

        private void ClearFilter()
        {
            m_filter = "";
            if (IsUnreal)
                m_filterBox.Text = "";
            ShowRows();
        }

        // a part of the text, a part of a hexadecimal ID, or a whole decimal ID
        private Func<TextRow, bool> MakeFilter()
        {
            string filter = m_filter.Trim();
            if (filter.Length == 0)
                return null;

            string id = filter.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? filter.Substring(2) : filter;
            bool isId = id.Length > 0 && id.All(Uri.IsHexDigit);
            bool isNumber = uint.TryParse(filter, NumberStyles.None, CultureInfo.InvariantCulture, out uint number);
            return row => row.Text.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0
                || (isId && row.IdText.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0)
                || (isNumber && row.Id.Id == number);
        }

        private void ShowRows()
        {
            TextRow picked = m_stringIdListBox.SelectedItem as TextRow;
            Func<TextRow, bool> filter = MakeFilter();
            m_rows = new ObservableCollection<TextRow>(filter == null ? m_allRows : m_allRows.Where(filter));
            m_stringIdListBox.ItemsSource = m_rows;
            if (picked != null && m_rows.Contains(picked))
            {
                m_stringIdListBox.SelectedItem = picked;
                ScrollToPicked();
            }
            else if (m_rows.Count > 0)
            {
                m_stringIdListBox.ScrollIntoView(m_rows[0]);
            }
            ShowCount();
        }

        private void ScrollToPicked()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (m_stringIdListBox.SelectedItem != null)
                    m_stringIdListBox.ScrollIntoView(m_stringIdListBox.SelectedItem);
            }));
        }

        private void ShowCount()
        {
            if (!IsUnreal)
                return;

            string name = m_displayType == DisplayType.SHOW_TEXTS ? "text" : "adjective";
            string count = $"{m_allRows.Count:N0} {name}{(m_allRows.Count == 1 ? "" : "s")}";
            m_countText.Text = m_rows.Count == m_allRows.Count ? count : $"{m_rows.Count:N0} of {count}";
            m_emptyText.Text = m_rows.Count > 0 ? "" : m_allRows.Count > 0 ? $"No {name} matches" : m_modifiedOnlyCB.IsChecked == true ? $"You haven't changed a{(name == "text" ? " text" : "n adjective")} in this language yet" : "";
        }

        private int IndexOf(TextID id)
        {
            for (int i = 0; i < m_rows.Count; i++)
            {
                if (m_rows[i].Id.Id == id.Id)
                    return i;
            }
            return -1;
        }

        private bool IsModified(TextID id)
        {
            if (m_displayType == DisplayType.SHOW_DECLINATED_ADJECTIVES)
                return m_textDB.GetModifiedDeclinatedAdjectiveIdsFromResource(m_selectedLanguageFormat, m_selectedResource).Contains(id.Id);
            return m_textDB.GetAllLocalizedStringResourcesForTextId(m_selectedLanguageFormat, id.Id).Any(resource => resource.GetAllModifiedTextsIds().Contains(id.Id));
        }

        // a changed or a new text
        private void SetRow(TextID id, string text, bool isShown = true)
        {
            TextRow row = m_allRows.FirstOrDefault(r => r.Id.Id == id.Id);
            if (row != null)
            {
                row.Set(text, IsModified(id));
                if (!isShown)
                    return;
            }
            else
            {
                row = new TextRow(id, text, IsModified(id));
                m_allRows.Add(row);
            }
            if (!m_rows.Contains(row))
                m_rows.Add(row);
            ShowCount();
        }

        private void RemoveRow(TextID id)
        {
            m_allRows.RemoveAll(row => row.Id.Id == id.Id);
            int index = IndexOf(id);
            if (index >= 0)
                m_rows.RemoveAt(index);
            ShowCount();
        }

        // what was typed in the text box of the Unreal layout goes to every resource that has the text
        private void SaveTypedText()
        {
            if (m_shownText == null || m_localizedStringTb.IsReadOnly || m_localizedStringTb.Text == m_shownText)
                return;

            TextID id = m_shownId;
            string text = m_localizedStringTb.Text;
            m_shownText = text;
            List<string> resources = m_textDB.GetAllLocalizedStringResourcesForTextId(m_selectedLanguageFormat, id.Id).Select(resource => resource.Name).ToList();
            m_textDB.SetText(m_selectedLanguageFormat, resources, id.Id, text);
            // a filter may have hidden it meanwhile
            SetRow(id, text, false);
            ShowTextDetails(id);
        }

        public override void Reload()
        {
            if (!IsUnreal || m_isFirstTimeInitialization)
                return;
            TextID id = m_shownId;
            ReLoadStrings(this, null);
            PopulateLocalizedString(new TextID(0));
            if (id.Id != 0)
                SearchTextId(id);
        }

        private bool m_startsModifiedOnly;

        public override void ShowFile(AssetEntry entry)
        {
            if (m_modifiedOnlyCB == null)
                m_startsModifiedOnly = true;
            else if (m_modifiedOnlyCB.IsChecked != true)
            {
                m_modifiedOnlyCB.IsChecked = true;
                ReLoadStrings(this, null);
            }
        }

        private void ShowTextDetails(TextID id)
        {
            m_shownId = id;
            m_shownText = m_localizedStringTb.Text;
            if (!IsUnreal)
                return;

            bool isText = m_displayType == DisplayType.SHOW_TEXTS;
            bool isPicked = id.Id != 0;
            m_localizedStringTb.IsReadOnly = !isPicked || !isText;
            m_titleText.Text = !isPicked ? (isText ? "Pick a text" : "Pick an adjective") : (isText ? "Text " : "Adjective ") + id;

            List<LocalizedStringResource> resources = isPicked && isText ? m_textDB.GetAllLocalizedStringResourcesForTextId(m_selectedLanguageFormat, id.Id).ToList() : new List<LocalizedStringResource>();
            m_resourcesPanel.Visibility = isText ? Visibility.Visible : Visibility.Collapsed;
            m_resourcesList.ItemsSource = resources.Select(resource => resource.Name).OrderBy(name => name).ToList();

            bool isModified = isPicked && IsModified(id);
            m_removeButton.IsEnabled = isModified;
            m_gameTextPanel.Visibility = isModified && isText ? Visibility.Visible : Visibility.Collapsed;
            if (isModified && isText)
                m_gameTextBox.Text = resources.Select(resource => resource.GetDefaultText(id.Id)).FirstOrDefault(text => text != null) ?? "(a new text, the game has none with this ID)";
        }

        public ICommand EditCommand => new RelayCommand(o => ShowAddEditWindow(null, null));
        public ICommand RevertCommand => new RelayCommand(o => Remove(null, null), o => m_removeButton?.IsEnabled == true);
        public ICommand InfoCommand => new RelayCommand(o => ShowTextInfo(null, null), o => m_textInfoBt?.IsEnabled == true);
        public ICommand CopyTextCommand => new RelayCommand(o => FrostyClipboard.Current.SetText(((TextRow)m_stringIdListBox.SelectedItem).Text), o => m_stringIdListBox?.SelectedItem != null);
        public ICommand CopyIdCommand => new RelayCommand(o => FrostyClipboard.Current.SetText(((TextRow)m_stringIdListBox.SelectedItem).IdText), o => m_stringIdListBox?.SelectedItem != null);
    }
}
