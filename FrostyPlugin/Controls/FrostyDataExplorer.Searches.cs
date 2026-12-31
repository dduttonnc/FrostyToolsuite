using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Frosty.Core.Controls
{
    // [Fork] where the Content Browser was before, and the list of the last searches under its search box
    public partial class FrostyDataExplorer
    {
        #region -- Back and forward --

        private const int MostStops = 100;
        // a search that is followed this soon was only half typed
        private const int TypingTime = 2500;

        private class Stop
        {
            public string Folder = "", Text = "", Types = "";
            public bool IsWholeGame;
            public int ShownAt;

            public bool IsSearch => Text != "" || Types != "";

            public bool IsSame(Stop other) => Folder.Equals(other.Folder, StringComparison.OrdinalIgnoreCase) && Text == other.Text && Types == other.Types;
        }

        private readonly List<Stop> history = new List<Stop>();
        private int historyAt = -1;
        private bool isTravelling;

        private void AddStop()
        {
            if (!IsBrowser || isTravelling || isSettingUp)
                return;

            Stop now = new Stop
            {
                Folder = browsed == null || browsed == Everything ? "" : PathKey(browsed), Text = m_prevFilterText.Trim(), Types = string.Join("|", m_appliedTypes.OrderBy(name => name, StringComparer.Ordinal)),
                IsWholeGame = WholeGame, ShownAt = Environment.TickCount
            };
            if (historyAt < 0)
            {
                history.Add(new Stop { ShownAt = now.ShownAt - TypingTime });
                historyAt = 0;
            }

            Stop last = history[historyAt];
            if (last.IsSame(now))
            {
                last.IsWholeGame = now.IsWholeGame;
                return;
            }

            history.RemoveRange(historyAt + 1, history.Count - historyAt - 1);
            if (last.IsSearch && last.Folder == now.Folder && (now.ShownAt - last.ShownAt < TypingTime || LastSearches.IsHalfTyped(last.Text)))
                history.RemoveAt(historyAt);
            else
                LastSearches.Keep(SearchPlace, last.Text);
            if (history.Count == 0 || !history[history.Count - 1].IsSame(now))
                history.Add(now);
            if (history.Count > MostStops)
                history.RemoveAt(0);
            historyAt = history.Count - 1;
            CommandManager.InvalidateRequerySuggested();
        }

        // several changes that are one step back
        private void AsOneStop(Action change)
        {
            isTravelling = true;
            try
            {
                change();
            }
            finally
            {
                isTravelling = false;
            }
            AddStop();
        }

        private void Travel(int step)
        {
            // what was typed a moment ago counts too
            ApplyFilterIfChanged();
            int to = historyAt + step;
            if (to < 0 || to >= history.Count)
                return;
            LastSearches.Keep(SearchPlace, m_prevFilterText);

            Stop stop = history[to];
            isTravelling = true;
            try
            {
                AssetPath folder = stop.Folder != "" && m_assetPathMapping.TryGetValue(stop.Folder, out AssetPath known) ? known : Everything;
                browsed = folder;
                if (stop.IsSearch && WholeGame != stop.IsWholeGame)
                {
                    // the list is made once, below
                    isLoadingOptions = true;
                    WholeGame = stop.IsWholeGame;
                    isLoadingOptions = false;
                    Config.Add(ListKey(WholeGameKey), stop.IsWholeGame);
                }
                m_filterTextBox.Text = stop.Text;
                TickTypes(stop.Types.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
                ApplyFilterIfChanged();
                OpenFolder(folder, false);
            }
            finally
            {
                isTravelling = false;
            }
            historyAt = to;
            CommandManager.InvalidateRequerySuggested();
        }

        private void TickTypes(string[] names)
        {
            m_syncingTypeChoices = true;
            foreach (TypeChoice choice in m_typeChoices)
                choice.SetCheckedSilently(names.Contains(choice.Name));
            m_syncingTypeChoices = false;
            m_pickedTypes.Clear();
            foreach (TypeChoice choice in m_typeChoices.Where(choice => choice.IsChecked))
                m_pickedTypes.Add(choice);
            UpdateTypePickerLabel();
        }

        #endregion

        #region -- Last searches --

        private Popup lastSearches;
        private ListBox lastSearchList;
        private Window lastSearchesWindow;
        private bool wasInBox;

        private string SearchPlace => ListKey("ContentBrowser");

        public bool IsListingSearches => lastSearches?.IsOpen == true;

        private void SetUpLastSearches()
        {
            HideLastSearches();
            lastSearches = GetTemplateChild("PART_LastSearches") as Popup;
            lastSearchList = GetTemplateChild("PART_LastSearchList") as ListBox;
            if (lastSearches == null || lastSearchList == null)
                return;

            m_filterTextBox.PreviewMouseLeftButtonDown += (s, e) => wasInBox = m_filterTextBox.IsKeyboardFocused;
            m_filterTextBox.PreviewMouseLeftButtonUp += LastSearches_BoxClicked;
            m_filterTextBox.PreviewKeyDown += LastSearches_KeyDown;
            m_filterTextBox.TextChanged += (s, e) => HideLastSearches();
            m_filterTextBox.LostKeyboardFocus += (s, e) => HideLastSearches();
            m_filterTextBox.IsVisibleChanged += (s, e) => HideLastSearches();
            lastSearchList.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(lastSearchList, (DependencyObject)e.OriginalSource) is ListBoxItem item)
                    SearchAgain((string)item.Content);
            };
        }

        private void LastSearches_BoxClicked(object sender, MouseButtonEventArgs e)
        {
            // the X at the end of the box
            for (DependencyObject part = e.OriginalSource as DependencyObject; part != null && part != sender; part = System.Windows.Media.VisualTreeHelper.GetParent(part))
            {
                if (part is ButtonBase)
                    return;
            }
            if (lastSearches.IsOpen)
                HideLastSearches();
            else if (!wasInBox || m_filterTextBox.Text == "")
                ShowLastSearches(false);
        }

        private void LastSearches_KeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (!lastSearches.IsOpen)
            {
                if (key == Key.Down)
                    e.Handled = ShowLastSearches(true);
                return;
            }

            int count = lastSearchList.Items.Count;
            if (key == Key.Down || key == Key.Up)
            {
                int at = lastSearchList.SelectedIndex;
                lastSearchList.SelectedIndex = key == Key.Down ? (at + 1) % count : (at <= 0 ? count : at) - 1;
            }
            else if (key == Key.Enter && lastSearchList.SelectedItem is string text)
                SearchAgain(text);
            else if (key == Key.Escape)
                HideLastSearches();
            else
                return;
            e.Handled = true;
        }

        private bool ShowLastSearches(bool isFirstPicked)
        {
            List<string> last = LastSearches.Of(SearchPlace, m_filterTextBox.Text);
            if (last.Count == 0)
                return false;
            lastSearchList.ItemsSource = last;
            lastSearchList.SelectedIndex = isFirstPicked ? 0 : -1;
            lastSearches.IsOpen = true;
            // else its hint covers the list
            ToolTipService.SetIsEnabled(m_filterTextBox, false);

            lastSearchesWindow = Window.GetWindow(this);
            if (lastSearchesWindow != null)
            {
                lastSearchesWindow.PreviewMouseDown += LastSearches_WindowClicked;
                lastSearchesWindow.LocationChanged += LastSearches_WindowMoved;
                lastSearchesWindow.SizeChanged += LastSearches_WindowMoved;
            }
            return true;
        }

        private void LastSearches_WindowMoved(object sender, EventArgs e) => HideLastSearches();

        private void LastSearches_WindowClicked(object sender, MouseButtonEventArgs e)
        {
            if (!m_filterTextBox.IsMouseOver && !lastSearchList.IsMouseOver)
                HideLastSearches();
        }

        private void HideLastSearches()
        {
            if (!IsListingSearches)
                return;
            lastSearches.IsOpen = false;
            ToolTipService.SetIsEnabled(m_filterTextBox, true);
            if (lastSearchesWindow == null)
                return;
            lastSearchesWindow.PreviewMouseDown -= LastSearches_WindowClicked;
            lastSearchesWindow.LocationChanged -= LastSearches_WindowMoved;
            lastSearchesWindow.SizeChanged -= LastSearches_WindowMoved;
            lastSearchesWindow = null;
        }

        private void SearchAgain(string text)
        {
            HideLastSearches();
            m_filterTextBox.Text = text;
            m_filterTextBox.CaretIndex = text.Length;
            ApplyFilterIfChanged();
            LastSearches.Keep(SearchPlace, text);
        }

        #endregion

        // middle click on an asset of the list
        public event Action<AssetEntry> AssetMiddleClick;
    }
}
