using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Managers;
using Frosty.Core.Windows;
using FrostyEditor.Docking;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    // [Fork] Undo and Redo for the whole project, the Edit menu and the panel with the steps
    public partial class MainWindow
    {
        private HistoryPanel historyPanel;

        // tabs behind the one in front that show values from before an undo, they open again when they are picked
        private readonly HashSet<FrostyTabItem> outdatedTabs = new HashSet<FrostyTabItem>();
        private FrostyTabItem tabToReplace;

        private void StartHistory()
        {
            ProjectHistory.Start();
            ProjectHistory.Current.Moved += History_Moved;
            ProjectHistory.Current.Changed += (s, e) =>
            {
                if (historyPanel?.IsVisible == true)
                    historyPanel.Fill(ProjectHistory.Current);
            };

            RoutedCommand redoCmd = new RoutedCommand();
            redoCmd.InputGestures.Add(new KeyGesture(Key.Z, ModifierKeys.Control | ModifierKeys.Shift));
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, (s, e) => Undo(), History_CanExecute));
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Redo, (s, e) => Redo(), History_CanExecute));
            CommandBindings.Add(new CommandBinding(redoCmd, (s, e) => Redo(), History_CanExecute));
            PreviewKeyDown += History_PreviewKeyDown;
            TabControl.SelectionChanged += History_TabPicked;
        }

        private void Undo() => Move(ProjectHistory.Current.Undo);

        private void Redo() => Move(ProjectHistory.Current.Redo);

        private void Move(Action move)
        {
            CommitTyped();
            LeaveBoxes();
            Mouse.OverrideCursor = Cursors.Wait;
            // an autosave never gets half of it, and one that is running comes to its end first
            bool isAlone = Monitor.TryEnter(m_saveLock, 30000);
            try
            {
                move();
            }
            catch (Exception e)
            {
                App.Logger.LogError("Undo stopped: {0}", e);
                ProjectHistory.Current.Restart();
                Mouse.OverrideCursor = null;
                FrostyMessageBox.Show("Undo stopped because something went wrong, see the log. Part of the step may be done already, so please check the asset before you save.\n\nThe list of steps starts new from here.", "Universal Frosty Editor");
            }
            finally
            {
                Mouse.OverrideCursor = null;
                if (isAlone)
                    Monitor.Exit(m_saveLock);
            }
        }

        // a box with the focus would write its old value again when its row goes away
        private static void LeaveBoxes()
        {
            foreach (Window window in Application.Current.Windows)
            {
                if (!(FocusManager.GetFocusedElement(window) is TextBox box) || Find<FrostyPropertyGrid>(box)?.Asset == null)
                    continue;
                bool hasKeyboard = box.IsKeyboardFocused;
                FocusManager.SetFocusedElement(window, null);
                if (hasKeyboard)
                    window.Focus();
            }
        }

        #region -- Keys --

        // a text box keeps an undo of its own, and view settings aren't part of the project
        private void History_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            DependencyObject focused = Keyboard.FocusedElement as DependencyObject;
            e.CanExecute = !(focused is TextBoxBase) && !(Find<FrostyPropertyGrid>(focused) is FrostyPropertyGrid grid && grid.Asset == null) && Find<FrostyAssetEditor>(focused)?.IsUnfinished != true;
        }

        // in a box of the property grid the keys are for the text first, and for the project once that is as it was
        private void History_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool isUndo = e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control;
            bool isRedo = e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control || e.Key == Key.Z && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift);
            if (!isUndo && !isRedo || !(Keyboard.FocusedElement is TextBox box) || box is FrostyWatermarkTextBox || Find<FrostyPropertyGrid>(box)?.Asset == null)
                return;
            BindingExpression binding = box.GetBindingExpression(TextBox.TextProperty);
            if (binding?.IsDirty != false && (isUndo ? box.CanUndo : box.CanRedo))
                return;
            e.Handled = true;
            if (isUndo)
                Undo();
            else
                Redo();
        }

        private static T Find<T>(DependencyObject element) where T : DependencyObject
        {
            while (element != null && !(element is T))
                element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            return (T)element;
        }

        #endregion

        #region -- After a move --

        private void History_Moved(object sender, HistoryMove move)
        {
            string text = (move.IsBack ? "Undo: " : "Redo: ") + (move.Steps.Count > 1 ? $"{move.Steps.Count:N0} steps, up to {move.Steps[move.Steps.Count - 1].Text}" : move.Steps[0].Text);
            App.Logger.Log("{0}", text);
            App.NotificationManager.ShowLatest(text);

            // the tab of an asset doesn't change with its bundles
            List<HistoryStep> shown = move.Steps.Where(step => !step.HasOnlyBundles).ToList();
            HashSet<AssetEntry> assets = new HashSet<AssetEntry>(shown.SelectMany(step => step.Assets));
            HashSet<AssetEntry> imported = new HashSet<AssetEntry>(shown.Where(step => step.HasData).SelectMany(step => step.Assets));
            List<FrostyTabItem> tabs = OpenTabs.Where(tab => (tab.Content as FrostyAssetEditor)?.AssetEntry is AssetEntry entry && assets.Contains(entry)).ToList();
            foreach (FrostyTabItem gone in tabs.Where(tab => !App.AssetManager.IsListed(((FrostyAssetEditor)tab.Content).AssetEntry)).ToList())
            {
                tabs.Remove(gone);
                CloseTab(gone);
            }
            // text that isn't in the project yet would be lost
            tabs.RemoveAll(tab => ((FrostyAssetEditor)tab.Content).IsReadOnly || IsUnfinished(tab));

            FrostyTabItem front = tabs.FirstOrDefault(tab => tab.IsSelected);
            bool wasInFront = front != null;
            IReadOnlyList<AssetEntry> last = shown.LastOrDefault()?.Assets;
            if (front == null && last?.Count == 1)
                front = tabs.FirstOrDefault(tab => ((FrostyAssetEditor)tab.Content).AssetEntry == last[0]);

            outdatedTabs.RemoveWhere(tab => !TabControl.Items.Contains(tab));
            outdatedTabs.UnionWith(tabs.Where(tab => tab != front));
            if (front != null)
            {
                FrostyAssetEditor editor = (FrostyAssetEditor)front.Content;
                object data = editor.AssetEntry.ModifiedEntry?.DataObject;
                bool isSame = !outdatedTabs.Contains(front) && !imported.Contains(editor.AssetEntry) && (data == null ? move.Untouched.Contains(editor.Asset) : data == editor.Asset);
                front.IsSelected = true;
                if (!isSame)
                    ReopenTab(front);
                else if (wasInFront)
                    ShowRestored(front);
                else
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => ShowRestored(front)));
            }

            if (move.IsListChanged)
                ResetItemsSources();
            dataExplorer.RefreshItems();
            legacyExplorer.RefreshItems();
            bool isData = move.Steps.Any(step => step.HasData || step.HasBundles);
            foreach (FrostyBaseEditor tool in OpenTabs.Select(tab => tab.Content).OfType<FrostyBaseEditor>().Where(tool => isData || tool.ShowsValues).ToList())
            {
                try
                {
                    tool.Reload();
                }
                catch (Exception e)
                {
                    App.Logger.LogError("{0} still shows what was there before the last undo or redo. Close and open it again. {1}", tool.GetType().Name, e);
                }
            }
            RefreshTabs();
            UpdateWindowTitle();
            UpdateDiscordState();
            if (unreal)
                RefreshStatus(true);
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(KeepFocus));
        }

        // a tab that loads anew takes the keyboard focus with it, and the next Ctrl+Z would go nowhere
        private async void KeepFocus()
        {
            while (ComponentDispatcher.IsThreadModal)
                await Task.Delay(100);
            if (Keyboard.FocusedElement == null)
                Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)?.Focus();
        }

        private void ShowRestored(FrostyTabItem tab)
        {
            if (!TabControl.Items.Contains(tab))
                return;
            bool isShown = false;
            try
            {
                isShown = ((FrostyAssetEditor)tab.Content).ShowRestored();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("The tab opens again, it couldn't show the values: {0}", e.Message);
            }
            if (!isShown)
                ReopenTab(tab);
        }

        // the new tab comes first, or the one beside it would load for a moment
        private void ReopenTab(FrostyTabItem tab)
        {
            FrostyAssetEditor editor = (FrostyAssetEditor)tab.Content;
            outdatedTabs.Remove(tab);
            tabToReplace = tab;
            reopenPlace = TabControl.Items.IndexOf(tab);
            try
            {
                OpenAsset(editor.AssetEntry, editor.AssetEntry is EbxAssetEntry);
            }
            finally
            {
                reopenPlace = 0;
                tabToReplace = null;
            }
            ShutdownEditorAndRemoveTab(editor, tab);
        }

        private void History_TabPicked(object sender, SelectionChangedEventArgs e)
        {
            if (e.OriginalSource != TabControl || !(TabControl.SelectedItem is FrostyTabItem picked) || !outdatedTabs.Contains(picked) || isMovingTab)
                return;
            // before it is drawn, but not while the tabs are still being changed
            Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() =>
            {
                if (picked.IsSelected && outdatedTabs.Contains(picked) && TabControl.Items.Contains(picked))
                    ReopenTab(picked);
            }));
        }

        #endregion

        #region -- Menu and panel --

        private void AddHistoryPanel()
        {
            historyPanel = new HistoryPanel { Undo = Undo, Redo = Redo, GoTo = position => Move(() => ProjectHistory.Current.GoTo(position)) };
            historyPanel.IsVisibleChanged += (s, e) =>
            {
                if (((UIElement)s).IsVisible)
                    ((HistoryPanel)s).Fill(ProjectHistory.Current);
            };
            docks.Add(new DockPiece("history", "Undo History", "history", "Every step since you opened the project, a click goes back to one") { Content = historyPanel, Neighbor = "refs", FloatSize = new Size(420, 520) });
        }

        private void FillEditMenu()
        {
            if (unrealMenuItems.OfType<MenuItem>().Any(item => item.Name == "UndoItem"))
                return;

            MenuItem edit = menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.Header as string == "Edit");
            if (edit == null)
            {
                edit = new MenuItem { Header = "Edit" };
                unrealMenuItems.Add(edit);
                menu.Items.Add(edit);
            }
            MenuItem undo = Entry("Undo", "undo-2", Undo, "Ctrl+Z");
            undo.Name = "UndoItem";
            MenuItem redo = Entry("Redo", "redo-2", Redo, "Ctrl+Y");
            List<object> added = new List<object> { undo, redo, new Separator(), Entry("Undo History", "history", () => docks.Show("history")), new Separator(), Entry("Find Anything...", "search", () => OpenFind(this), "Ctrl+P") };
            if (edit.Items.Count > 0)
                added.Add(new Separator());
            for (int i = 0; i < added.Count; i++)
                edit.Items.Insert(i, added[i]);
            unrealMenuItems.AddRange(added);

            edit.SubmenuOpened += (s, e) =>
            {
                if (e.OriginalSource != s)
                    return;
                Show(undo, "Undo", ProjectHistory.Current.NextUndo);
                Show(redo, "Redo", ProjectHistory.Current.NextRedo);
            };

            void Show(MenuItem item, string text, HistoryStep step)
            {
                item.Header = new TextBlock { Text = step == null ? text : text + " " + step.Text, MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis };
                item.IsEnabled = step != null;
            }
        }

        #endregion
    }
}
