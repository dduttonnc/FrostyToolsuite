using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Navigation;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Commands;
using Frosty.Core.Controls;
using Frosty.Core.Converters;
using Frosty.Core.Interfaces;
using Frosty.Core.IO;
using Frosty.Core.Legacy;
using Frosty.Core.Managers;
using Frosty.Core.Mod;
using Frosty.Core.Windows;
using Frosty.ModSupport;
using FrostyCore;
using FrostyEditor.Docking;
using FrostyEditor.Scenery;
using FrostyEditor.Tours;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using Microsoft.Win32;
using Bookmarks = Frosty.Core.Bookmarks;

namespace FrostyEditor.Windows
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : IEditorWindow
    {
        private static ImageSourceConverter m_imageSourceConverter = new ImageSourceConverter();

        private MenuItem m_clearRecentsMenuItem = new MenuItem
        {
            Header = "Clear Recents",
            Height = 22,
            Icon = new Image
            {
                Source = (ImageSource)m_imageSourceConverter.ConvertFromString("pack://application:,,,/FrostyCore;component/Images/Clear.png"),
            }
        };

        private List<string> m_recentProjects = Config.Get("RecentProjects", new List<string>(), ConfigScope.Game);
        private static readonly DirectoryInfo m_defaultAutoSaveDir = new DirectoryInfo("Autosave");
        private DirectoryInfo m_autoSaveDir = m_defaultAutoSaveDir;

        public FrostyDataExplorer DataExplorer => dataExplorer;
        public FrostyDataExplorer LegacyExplorer => legacyExplorer;
        public FrostyDataExplorer VisibleExplorer => m_currentExplorer;
        public TabControl MiscTabControl => miscTabControl;

        public FrostyProject Project => m_project;
        
        private FrostyProject m_project;
        private System.Timers.Timer m_autoSaveTimer;
        private readonly object m_autoSaveGate = new object();
        private bool m_autoSaveStopped;
        private int m_autoSaveMinutes;
        private readonly object m_saveLock = new object();
        private FrostyDataExplorer m_currentExplorer;

        public ItemDoubleClickCommand BookmarkItemDoubleClickCommand { get; private set; }

        public MainWindow()
        {
            FrostySdk.Attributes.GlobalAttributes.DisplayModuleInClassId = Config.Get<bool>("DisplayModuleInId", false);
            BookmarkItemDoubleClickCommand = new ItemDoubleClickCommand(BookmarkTreeView_MouseDoubleClick);
            Bookmarks.BookmarkDb.LoadDb();
            m_project = new FrostyProject();
            App.EditorWindow = this;

            InitializeComponent();

            explorerTabContent.HeaderControl = explorerTabControl;
            tabContent.HeaderControl = TabControl;
            miscTabContent.HeaderControl = miscTabControl;

            UpdateWindowTitle();
            StartHistory();
            StartLayout();
            PreviewGotKeyboardFocus += KeepPicked;
            PreviewMouseDown += MouseBackOrForward;
            TabControl.SelectionChanged += Places_TabChanged;
            dataExplorer.AssetMiddleClick += OpenInNewTab;
            legacyExplorer.AssetMiddleClick += OpenInNewTab;
            EditorLinks.OpenInNewTab = OpenInNewTab;
            SourceInitialized += (s, e) =>
            {
                RestoreWindowBounds();
                (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(BarWndProc);
                // again once it shows, since a monitor with another scale can resize it or undo the maximizing then
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(RestoreWindowBounds));
            };
            StateChanged += (s, e) => m_wasMaximized = isBar ? m_wasMaximized : WindowState == WindowState.Minimized ? m_wasMaximized : WindowState == WindowState.Maximized;

            RoutedCommand newCmd = new RoutedCommand();
            RoutedCommand openCmd = new RoutedCommand();
            RoutedCommand saveCmd = new RoutedCommand();
            RoutedCommand saveAsCmd = new RoutedCommand();
            RoutedCommand addBookmarkCmd = new RoutedCommand();
            RoutedCommand removeBookmarkCmd = new RoutedCommand();
            RoutedCommand launchGameCmd = new RoutedCommand();
            RoutedCommand focusAssetFilterCmd = new RoutedCommand();
            RoutedCommand closeAllCmd = new RoutedCommand();
            RoutedCommand reopenTabCmd = new RoutedCommand();

            newCmd.InputGestures.Add(new KeyGesture(Key.N, ModifierKeys.Control));
            openCmd.InputGestures.Add(new KeyGesture(Key.O, ModifierKeys.Control));
            saveCmd.InputGestures.Add(new KeyGesture(Key.S, ModifierKeys.Control));
            saveAsCmd.InputGestures.Add(new KeyGesture(Key.S, ModifierKeys.Control | ModifierKeys.Shift));
            addBookmarkCmd.InputGestures.Add(new KeyGesture(Key.B, ModifierKeys.Control));
            removeBookmarkCmd.InputGestures.Add(new KeyGesture(Key.B, ModifierKeys.Control | ModifierKeys.Shift));
            launchGameCmd.InputGestures.Add(new KeyGesture(Key.F5));
            focusAssetFilterCmd.InputGestures.Add(new KeyGesture(Key.F, ModifierKeys.Control));
            closeAllCmd.InputGestures.Add(new KeyGesture(Key.D, ModifierKeys.Control));
            reopenTabCmd.InputGestures.Add(new KeyGesture(Key.T, ModifierKeys.Control | ModifierKeys.Shift));

            CommandBindings.Add(new CommandBinding(newCmd, newModMenuItem_Click));
            CommandBindings.Add(new CommandBinding(openCmd, openModMenuItem_Click));
            CommandBindings.Add(new CommandBinding(saveCmd, saveModMenuItem_Click));
            CommandBindings.Add(new CommandBinding(saveAsCmd, saveAsModMenuItem_Click));
            CommandBindings.Add(new CommandBinding(addBookmarkCmd, BookmarkAddButton_Click));
            CommandBindings.Add(new CommandBinding(removeBookmarkCmd, BookmarkRemoveButton_Click));
            CommandBindings.Add(new CommandBinding(focusAssetFilterCmd, (s, e) => FindInBrowser()));
            CommandBindings.Add(new CommandBinding(closeAllCmd, closeAllDocumentsMenuItem_Click));
            CommandBindings.Add(new CommandBinding(reopenTabCmd, (s, e) => ReopenClosedTab()));
            ConnectTab(HomeTab);

            CommandBindings.Add(new CommandBinding(launchGameCmd, launchButton_Click));

            MenuItem optionsMenuItem = new MenuItem()
            {
                Header = "Options",
                Icon = new Image() { Source = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyCore;component/Images/Settings.png") as ImageSource },
            };
            optionsMenuItem.Click += optionsMenuItem_Click;
            ToolsMenuItem.Items.Add(optionsMenuItem);
            ToolsMenuItem.Items.Add(new Separator());

            Bookmarks.BookmarkDb.ContextChanged += BookmarkDb_ContextChanged;
            BookmarkContextPicker.ItemsSource = Bookmarks.BookmarkDb.Contexts.Values;
            if (Bookmarks.BookmarkDb.CurrentContext != null)
            {
                Bookmarks.BookmarkDb.CurrentContext.TargetAvailable += CurrentBookmarkContext_TargetAvailable;
                Bookmarks.BookmarkDb.CurrentContext.TargetUnavailable += CurrentBookmarkContext_TargetUnavailable;
            }
            BookmarkContextPicker.SelectedItem = Bookmarks.BookmarkDb.CurrentContext;
            TaskbarProgress.For(this);

            m_clearRecentsMenuItem.Click += delegate (object sender, RoutedEventArgs e) {
                m_recentProjects.Clear();
                recentProjectsMenuItem.Items.Clear();
                recentProjectsMenuItem.IsEnabled = false;

                Config.Add("RecentProjects", m_recentProjects, ConfigScope.Game);
                Config.Save();
            };

            RefreshRecentProjects();

            m_currentExplorer = dataExplorer;
        }

        #region PluginExtensions
        private void LoadPluginExtensions()
        {
            InitGameSpecificMenus();

            LoadToolbarExtensions();
            LoadMenuExtensions();
            LoadTabExtensions();
            LoadDataExplorerMenuItemExtensions();

            // [Fork] batch export is only on for the games it was made for
            if (!BatchExporter.IsAvailable)
            {
                dataExplorer.FolderContextMenu = null;
                batchExportMenuItem.Visibility = Visibility.Collapsed;
            }
        }
        
        private void LoadToolbarExtensions()
        {
            IEnumerable<ToolbarItem> toolbarItems = App.PluginManager.ToolbarExtensions.Select(toolbarExtension => new ToolbarItem(toolbarExtension.Name, toolbarExtension.Tooltip, toolbarExtension.Icon, toolbarExtension.ToolbarItemClicked, true, true));
            EditorToolbarItems.ItemsSource = toolbarItems;
        }

        private static IEnumerable<MenuExtension> OwnMenuExtensions
        {
            get
            {
                if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                    yield break;
                yield return new SceneryEditorMenuExtension();
                yield return new SceneryReportMenuExtension();
            }
        }

        private void LoadMenuExtensions()
        {
            // Add menu extensions to Editor
            foreach (MenuExtension menuExtension in App.PluginManager.MenuExtensions.Concat(OwnMenuExtensions))
            {
                // find top level menu if there is one, and create one if not
                MenuItem foundMenuItem = menu.Items.Cast<MenuItem>().FirstOrDefault(menuItem => menuExtension.TopLevelMenuName.Equals(menuItem.Header as string, StringComparison.OrdinalIgnoreCase));
                if (foundMenuItem == null)
                {
                    foundMenuItem = new MenuItem()
                    {
                        Header = menuExtension.TopLevelMenuName,
                        Tag = menuExtension
                    };
                    menu.Items.Add(foundMenuItem);
                }
                
                // find sub level menu if there is one, and create one if not
                if (!string.IsNullOrEmpty(menuExtension.SubLevelMenuName))
                {
                    MenuItem parentMenuItem = null;
                    foreach (object menuItem in foundMenuItem.Items)
                    {
                        if (menuItem is MenuItem item)
                        {
                            if (menuExtension.SubLevelMenuName.Equals(item.Header as string, StringComparison.OrdinalIgnoreCase))
                            {
                                parentMenuItem = foundMenuItem;
                                foundMenuItem = item;
                                break;
                            }
                        }
                    }

                    if (parentMenuItem == null)
                    {
                        parentMenuItem = foundMenuItem;
                        foundMenuItem = new MenuItem
                        {
                            Header = menuExtension.SubLevelMenuName,
                            Tag = menuExtension
                        };
                        parentMenuItem.Items.Add(foundMenuItem);
                    }
                }

                // create and add menu item to top level menu
                MenuItem menuExtItem = new MenuItem
                {
                    Header = menuExtension.MenuItemName,
                    Icon = new Image() { Source = menuExtension.Icon },
                    Command = menuExtension.MenuItemClicked,
                    Tag = menuExtension
                };
                foundMenuItem.Items.Add(menuExtItem);
            }
        }
        private void LoadDataExplorerMenuItemExtensions()
        {
            if (App.PluginManager.DataExplorerContextMenuExtensions.Count() > 0)
            {
                dataExplorer.AssetContextMenu.Items.Add(new Separator());
            }
            
            foreach (DataExplorerContextMenuExtension contextItemExtension in App.PluginManager.DataExplorerContextMenuExtensions)
            {
                MenuItem contextMenuItem = new MenuItem
                {
                    Header = contextItemExtension.ContextItemName,
                    Icon = new Image() { Source = contextItemExtension.Icon },
                    Command = contextItemExtension.ContextItemClicked,
                    Tag = contextItemExtension
                };
                dataExplorer.AssetContextMenu.Items.Add(contextMenuItem);
            }
        }
        private void LoadTabExtensions()
        {
            foreach (TabExtension tabExtension in App.PluginManager.TabExtensions)
            {
                FrostyTabItem tabExtItem = new FrostyTabItem
                {
                    Header = tabExtension.TabItemName,
                    Content = tabExtension.TabContent,
                    Icon = tabExtension.TabItemIcon,
                    CloseButtonVisible = false,
                    Tag = tabExtension
                };
                miscTabControl.Items.Add(tabExtItem);
            }
        }
        #endregion
        
        
        private void tabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateDiscordState();

            FrostyTabItem ti = TabControl.SelectedItem as FrostyTabItem;

            if (!(ti?.Content is FrostyAssetEditor editor))
                return;

            // [Editor fix] the asset may have been changed from another tab, such as the Bundle Editor
            RefreshTabTitle(ti);
            AssetEditorToolbarItems.ItemsSource = editor.RegisterToolbarItems();
        }

        private void UpdateDiscordState()
        {
            string state = "";

            bool enabled = Config.Get<bool>("DiscordRPCHideAsset", false);

            if (TabControl.SelectedItem is FrostyTabItem ti && !enabled)
            {
                string header = ti.Header as string;
                string tabId = ti.TabId;

                if (tabId != null)
                {
                    AssetEntry ebx = App.AssetManager.GetEbxEntry(tabId) ?? App.AssetManager.GetCustomAssetEntry("legacy", tabId);

                    if (ebx != null)
                    {
                        state = "Viewing: " + ebx.Filename;

                        if (ebx.IsDirty && ProfilesLibrary.EnableExecution)
                            state = "Editing: " + ebx.Filename;
                    }
                }
                else
                    state = header;
            }

            App.UpdateDiscordRpc(state);
        }

        private void InitGameSpecificMenus()
        {
            if (ProfilesLibrary.IsLoaded(ProfileVersion.Fifa17, ProfileVersion.Fifa18,
                ProfileVersion.Madden19, ProfileVersion.Fifa19,
                ProfileVersion.Madden20, ProfileVersion.Fifa20,
                ProfileVersion.PlantsVsZombiesBattleforNeighborville, ProfileVersion.Fifa21,
                ProfileVersion.Madden22, ProfileVersion.Fifa22,
                ProfileVersion.Madden23))
            {
                InitFifaMenu();
            }

            // Help > Guides lists the guides for the loaded game, any game and the Editor itself
            if (GuideWindow.FillMenu(guidesMenuItem, 22))
            {
                guidesMenuItem.Visibility = Visibility.Visible;
            }
        }

        private void InitFifaMenu()
        {
            legacyExplorerTabItem.Visibility = Visibility.Visible;
        }

        private void explorerTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            m_currentExplorer = Equals(explorerTabControl.SelectedItem, dataExplorerTabItem) ? dataExplorer : legacyExplorer;
        }

        private void UpdateWindowTitle()
        {
            // the Scenery Editor counts its own builds
            string date = " - " + Frosty.Core.App.BuildVersion;
            string name = "Universal Frosty Editor - " + Frosty.Core.App.Version.Replace(date, " (SE " + SceneryEditorWindow.BuildNumber + ")" + date);
            if (ProfilesLibrary.HasLoadedProfile)
            {
                Title = name + " (" + ProfilesLibrary.DisplayName + ") ";

                if (ProfilesLibrary.EnableExecution)
                    Title += "[" + m_project.DisplayName + "]";
                else
                    Title += "[Read Only]";
            }
            else
            {
                Title = name;
            }
        }

        private void FrostyWindow_Loaded(object sender, EventArgs e)
        {
            (App.Logger as FrostyLogger)?.AddBinding(tb, TextBox.TextProperty);

            ApplyAutosaveOptions();
            // [Editor fix] else the list of a layout with floating panels is only filled once those windows are open, and they stay white meanwhile
            dataExplorer.ApplyTemplate();

            // load profile through the project if it's apart of the launch args, if not choose on startup
            if (App.OpenProject)
            {
                LoadProject(App.LaunchArgs, false);
                
                InitialUILoad();
            }
            else if (ProfilesLibrary.HasLoadedProfile)
            {
                NewProject();

                InitialUILoad();
            }
        }

        private void launchConfigurationWindow_Click(object sender, RoutedEventArgs e)
        {
            if (!SceneryEditorWindow.CommitTyped())
                return;

            Config.Add("UseDefaultProfile2", false);
            Config.Remove("DefaultProfile2");
            StoreWindowBounds();
            Config.Save();

            Process.Start(Assembly.GetExecutingAssembly().Location);
            Close();
        }
        
        private void logTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (tb.IsFocused)
                tb.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
            tb.ScrollToEnd();
        }

        // [Editor fix] also runs when the Options window closes, so a change no longer waits for a restart
        private void ApplyAutosaveOptions()
        {
            bool enabled = Config.Get<bool>("AutosaveEnabled", true);
            // a timer can't wait longer than int.MaxValue milliseconds
            int minutes = enabled ? Math.Max(0, Math.Min(Config.Get<int>("AutosavePeriod", 5), int.MaxValue / 60000)) : 0;
            string customDir = Config.Get<string>("CustomAutosaveDirectory", "");
            DirectoryInfo dir = enabled && Directory.Exists(customDir) ? new DirectoryInfo(customDir) : m_defaultAutoSaveDir;

            if (minutes == m_autoSaveMinutes && dir.FullName == m_autoSaveDir.FullName)
                return;

            m_autoSaveDir = dir;
            if (minutes != m_autoSaveMinutes)
            {
                m_autoSaveMinutes = minutes;
                lock (m_autoSaveGate)
                {
                    m_autoSaveTimer?.Dispose();
                    m_autoSaveTimer = null;
                    if (minutes > 0)
                    {
                        m_autoSaveTimer = new System.Timers.Timer { Interval = minutes * 60000.0, AutoReset = false };
                        m_autoSaveTimer.Elapsed += AutoSaveTimer_Elapsed;
                        if (!m_autoSaveStopped)
                            m_autoSaveTimer.Start();
                    }
                }
            }

            if (minutes > 0)
                App.Logger.Log("Autosave is on: every {0} min in {1}", minutes, dir.FullName);
            else
                App.Logger.Log("Autosave is off");
        }

        private int lastSaveIndex;
        private void AutoSaveTimer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            // [Editor fix] an error no longer stops the autosave for the rest of the session
            string target = null;
            try
            {
                // skipped while a task (import, export, save) may be changing the project
                if (FrostyTaskWindow.IsRunning || !Monitor.TryEnter(m_saveLock))
                    return;
                try
                {
                    if (m_project.IsDirty)
                    {
                        ++lastSaveIndex;
                        if (lastSaveIndex > Config.Get<int>("AutosaveMaxCount", 10))
                            lastSaveIndex = 1;

                        string projectName = m_project.DisplayName.Remove(m_project.DisplayName.Length - 10);
                        FileInfo fi = new FileInfo(m_autoSaveDir.FullName + "\\" + projectName + "_" + lastSaveIndex.ToString("D3") + ".fbproject");
                        target = fi.FullName;

                        App.Logger.Log("Initiated autosave of project to {0}", fi.FullName);

                        // save project but dont update dirty state
                        m_project.Save(overrideFilename: fi.FullName, updateDirtyState: false);
                    }
                }
                finally
                {
                    Monitor.Exit(m_saveLock);
                }
            }
            catch (Exception ex)
            {
                App.Logger.LogError("Autosave{0} failed: {1}. It will try again at the next autosave.", target != null ? " to " + target : "", ex.Message.TrimEnd('.'));
            }
            finally
            {
                lock (m_autoSaveGate)
                {
                    if (!m_autoSaveStopped)
                        m_autoSaveTimer?.Start();
                }
            }
        }

        private void StopAutosave()
        {
            lock (m_autoSaveGate)
            {
                m_autoSaveStopped = true;
                m_autoSaveTimer?.Stop();
            }

            // lets an autosave that already started finish before the project is changed
            if (Monitor.TryEnter(m_saveLock, 30000))
                Monitor.Exit(m_saveLock);
        }

        private void StartAutosave()
        {
            lock (m_autoSaveGate)
            {
                m_autoSaveStopped = false;
                m_autoSaveTimer?.Start();
            }
        }

        // [Editor fix] saves in a progress window and reports an error instead of closing the Editor
        private bool SaveProjectFile()
        {
            string error = null;
            ProjectHistory.Current.Close();
            FrostyTaskWindow.Show("Saving Project", m_project.Filename, (task) =>
            {
                try
                {
                    lock (m_saveLock)
                        m_project.Save();
                }
                catch (Exception e)
                {
                    error = e.Message.TrimEnd('.');
                }
            });

            if (error != null)
            {
                App.Logger.LogError("Project was not saved to {0}: {1}", m_project.Filename, error);
                if (error.Length == 0)
                    error = "unknown error";
                FrostyMessageBox.Show(string.Format("{0} was not saved.\n\n{1}.\n\nYour edits are still open. Fix the problem and save again, or use Save As to save somewhere else.",
                    m_project.DisplayName, char.ToUpper(error[0]) + error.Substring(1)), "Universal Frosty Editor");
                return false;
            }

            if (m_project.saveFailed)
            {
                App.Logger.LogError("Project has failed to save to {0}", m_project.Filename);
                App.Logger.Log("Project copied to {0}", m_project.backupFilename);
            }
            else
            {
                ProjectHistory.Current.Saved();
                App.Logger.Log("Project saved to {0}", m_project.Filename);
            }
            return true;
        }

        // false when the user cancelled Save As or the save failed
        private bool SaveProjectWithDialog(bool forceSaveAs)
        {
            if (!SceneryEditorWindow.CommitTyped())
                return false;

            CommitTyped();
            string oldFilename = m_project.Filename;
            if (!SaveProject(forceSaveAs))
                return false;

            if (SaveProjectFile())
            {
                if (!m_project.saveFailed)
                    return true;

                // the file was in use, so the copy it was saved to is opened and the action stops here
                LoadProject(m_project.backupFilename, false);
                return false;
            }

            m_project.Filename = oldFilename;
            UpdateWindowTitle();
            return false;
        }

        // [Editor fix] a crash copy goes to the autosave folder, and a failed one no longer hides the crash window
        public void SaveCrashCopy()
        {
            try
            {
                if (m_project == null || !m_project.IsDirty)
                    return;

                string name = m_project.DisplayName.Replace(".fbproject", "");
                DateTime timeStamp = DateTime.Now;
                string path = Path.Combine(m_autoSaveDir.FullName, name + "_" + timeStamp.Day.ToString("D2") + timeStamp.Month.ToString("D2") + timeStamp.Year.ToString("D4") + "_" + timeStamp.Hour.ToString("D2") + timeStamp.Minute.ToString("D2") + timeStamp.Second.ToString("D2") + ".fbproject");

                m_project.Save(path, false);
                App.Logger.Log("Crash copy of the project saved to {0}", path);
            }
            catch (Exception e)
            {
                App.Logger.LogError("Could not save a crash copy of the project: {0}", e.Message.TrimEnd('.'));
            }
        }

        private void exitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void launchButton_Click(object sender, RoutedEventArgs e)
        {
            if (!ProfilesLibrary.EnableExecution)
                return;

            CommitTyped();
            if (!SceneryEditorWindow.CommitTyped())
                return;

            // setup ability to cancel the process
            CancellationTokenSource cancelToken = new CancellationTokenSource();

            LaunchButton.IsEnabled = false;

            // get all mods
            List<string> modPaths = new List<string>();

            foreach (string modPath in Directory.EnumerateFiles($"Mods/{ProfilesLibrary.ProfileName}/", "*.fbmod", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(modPath).Contains("EditorMod"))
                {
                    File.Delete(modPath);
                }
                else
                {
                    modPaths.Add(Path.GetFileName(modPath));
                }
            }

            Random r = new Random();
            string editorModName = $"EditorMod_{r.Next(1000, 9999).ToString("D4")}.fbmod";

            // create temporary editor mod
            ModSettings editorSettings = new ModSettings { Title = editorModName, Author = "Frosty Editor", Version = Frosty.Core.App.Version, Category = "Editor" };

            // apply mod
            // [Fork] the same Command Line Arguments option the Mod Manager launches with
            string additionalArgs = Config.Get<string>("CommandLineArgs", "", ConfigScope.Game).Trim();
            FrostyModExecutor executor = new FrostyModExecutor();
            int retCode = -1;

            // Set pack
            App.SelectedPack = "Editor";

            try
            {
                // run mod applying process
                FrostyTaskWindow.Show("Launching", "", (task) => 
                {
                    try
                    {
                        App.PluginManager.RunPreLaunchActions(task.TaskLogger, PluginManagerType.Editor, cancelToken.Token);

                        task.Update("Exporting Mod");
                        ExportMod(editorSettings, $"Mods/{ProfilesLibrary.ProfileName}/{editorModName}", true, cancelToken.Token);
                        modPaths.Add(editorModName);
                        App.Logger.Log("Temporary editor mod saved to {0}", $"Mods/{ProfilesLibrary.ProfileName}/{editorModName}");
                        
                        cancelToken.Token.ThrowIfCancellationRequested();

                        // Remove mods.json
                        task.Update("Removing mods.json");
                        string gamePatchPath = "Patch";
                        if (ProfilesLibrary.DataVersion == (int)ProfileVersion.Fifa17 || ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeInquisition || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield4 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeed || ProfilesLibrary.DataVersion == (int)ProfileVersion.PlantsVsZombiesGardenWarfare2 || ProfilesLibrary.DataVersion == (int)ProfileVersion.NeedForSpeedRivals)
                            gamePatchPath = "Update\\Patch\\Data";
                        else if (ProfilesLibrary.DataVersion == (int)ProfileVersion.PlantsVsZombiesBattleforNeighborville || ProfilesLibrary.DataVersion == (int)ProfileVersion.Battlefield5 || ProfilesLibrary.DataVersion == (int)ProfileVersion.DragonAgeTheVeilguard) //bfn and bfv dont have a patch directory
                            gamePatchPath = "Data";
                        if (File.Exists(App.FileSystem.BasePath + $"\\ModData\\{App.SelectedPack}\\{gamePatchPath}\\mods.json"))
                        {
                            File.Delete(App.FileSystem.BasePath + $"\\ModData\\{App.SelectedPack}\\{gamePatchPath}\\mods.json");
                            App.Logger.Log("Removed mods.json");
                        }
                        task.Update("");
                        retCode = executor.Run(App.FileSystem, cancelToken.Token, task.TaskLogger, $"Mods/{ProfilesLibrary.ProfileName}/", App.SelectedPack, additionalArgs, modPaths.ToArray());

                        // [Fork] nothing was launched, so Launch Platform must not wait for the game
                        if (retCode != 0 && !FrostyModExecutor.IsGameRunning())
                            cancelToken.Cancel();

                        App.PluginManager.RunPostLaunchActions(task.TaskLogger, PluginManagerType.Editor, cancelToken.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        // swollow

                        App.PluginManager.RunPostLaunchActions(task.TaskLogger, PluginManagerType.ModManager, cancelToken.Token);
                    }

                }, showCancelButton: true, cancelCallback: (task) => cancelToken.Cancel());
            }
            catch (OperationCanceledException)
            {
                // process was cancelled
                App.Logger.Log("Launch Cancelled");
                App.NotificationManager.Show("Launch Cancelled");
            }

            // [Fork] Diagnostic Logging: how the game runs and exits
            if (retCode == 0)
                DiagnosticReport.WatchGame();

            // remove editor mod
            FileInfo editorMod = new FileInfo($"Mods/{ProfilesLibrary.ProfileName}/{editorModName}");
            if (editorMod.Exists)
                editorMod.Delete();

            LaunchButton.IsEnabled = true;

            GC.Collect();
        }

        public void ExportMod(ModSettings modSettings, string filename, bool bSilent)
        {
            ExportMod(modSettings, filename, bSilent, CancellationToken.None);
        }

        // [Editor fix] the mod is written to a .part file first, so a cancelled or failed export keeps the mod that was there
        public void ExportMod(ModSettings modSettings, string filename, bool bSilent, CancellationToken cancelToken)
        {
            // [DAV fix] the plugins put right what the project holds before it is written out
            App.PluginManager.RunPreExportActions(App.Logger, PluginManagerType.Editor, cancelToken);

            string partFile = filename + ".part";
            try
            {
                // no autosave while the project holds the light for the mod
                lock (m_saveLock)
                {
                    using (new ModLight(cancelToken))
                        m_project.WriteToMod(partFile, modSettings, bSilent, cancelToken);
                }
                if (File.Exists(filename))
                    File.Delete(filename);
                File.Move(partFile, filename);
            }
            finally
            {
                if (File.Exists(partFile))
                    File.Delete(partFile);
            }

            if (!bSilent)
            {
                App.Logger.Log("Mod saved to {0}", filename);
                App.Logger.Log("{0} uses mod format {1}, the one {2} reads", Path.GetFileName(filename), SaveFormat.Current.ModVersion, SaveFormat.Current.Reader);
                if (modSettings.BlocksImport)
                    App.Logger.Log("{0} can never be imported into this Editor, so keep the project file", Path.GetFileName(filename));
                // the box only counts for this export
                modSettings.NoEditorImport = null;
            }
        }

        private void newModMenuItem_Click(object sender, RoutedEventArgs e)
        {
            NewProject();
        }

        private void InitialUILoad()
        {
            LoadedPluginsList.ItemsSource = App.PluginManager.LoadedPlugins;

            LoadPluginExtensions();
            LoadPanels();

            // [Editor fix] the new project filled them already, and a second time takes as long again
            if (dataExplorer.ItemsSource == null)
                ResetItemsSources();

            if(ProfilesLibrary.EnableExecution)
            {
                LaunchButton.IsEnabled = true;
            }
            
            if (Frosty.Core.App.ShowDiscordLinks)
            {
                generalSupportPanel.Visibility = Visibility.Visible;
                originalFrostyPanel.Visibility = Visibility.Visible;
            }

            if (Environment.CurrentDirectory.Contains("OneDrive"))
            {
                SystemSounds.Exclamation.Play();
                FrostyMessageBox.Show($"Your Frosty Editor installation is located within OneDrive.\n\n{Environment.CurrentDirectory.ToString()}\n\nThis is known to cause issues when creating symbolic links for ModData. Please move your installation to another location.", "Universal Frosty Editor");
            }

            CheckGameFlags();
            Notices.ShowAtStart();
            if (SetupWindow.IsWanted)
                SetupWindow.Open(this);

            // after the boxes, or the update window opens on top of one
            if (Config.Get<bool>("UpdateCheck", true) || Config.Get<bool>("UpdateCheckPrerelease", false))
            {
                App.CheckVersion();
            }

            if (!File.Exists($"{Frosty.Core.App.GlobalSettingsPath}/manager_config.json"))
            {
                openSettingsModManager.IsEnabled = false;
            }
        }

        public void CheckGameFlags()
        {
            string processName = $"{ProfilesLibrary.ProfileName}.exe";
            string exePath = Path.Combine(Config.Get<string>("GamePath", "", ConfigScope.Game), processName);
            string keyName = (string)Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers")?.GetValue(exePath);

            if (keyName != null && keyName.Contains("DISABLEDXMAXIMIZEDWINDOWEDMODE"))
            {
                FrostyMessageBox.Show($"\"Disable full-screen optimisations\" is enabled for '{processName}'\n\nThis is known to cause issues when launching the game with Frosty. Please disable it prior to launch.", "Universal Frosty Editor");
            }
        }

        private void ResetItemsSources()
        {
            if (dataExplorer.ItemsSource != null)
                dataExplorer.ItemsSource = null;
            if (legacyExplorer.ItemsSource != null)
                legacyExplorer.ItemsSource = null;
            dataExplorer.ItemsSource = App.AssetManager.EnumerateEbx();
            legacyExplorer.ItemsSource = App.AssetManager.EnumerateCustomAssets("legacy");
        }

        // false when the user cancelled
        private bool NewProject()
        {
            if (!SceneryEditorWindow.CommitTyped())
                return false;

            StopAutosave();
            CommitTyped();

            if (m_project.IsDirty)
            {
                MessageBoxResult result = FrostyMessageBox.Show("Do you wish to save changes to " + m_project.DisplayName + "?", "Universal Frosty Editor", MessageBoxButton.YesNoCancel);
                if (result == MessageBoxResult.Cancel)
                {
                    StartAutosave();
                    return false;
                }

                if (result == MessageBoxResult.Yes && !SaveProjectWithDialog(false))
                {
                    StartAutosave();
                    return false;
                }
            }

            // close all open tabs
            RemoveAllTabs();

            // clear all modifications
            App.AssetManager.Reset();
            Frosty.Core.App.WhitelistedBundles.Clear();
            ResetItemsSources();

            // create a new blank project
            m_project = new FrostyProject();
            ProjectHistory.Current.Restart();

            App.Logger.Log("New project started");
            App.NotificationManager.Show("New project started");

            UpdateWindowTitle();
            UpdateDiscordState();

            // reset show only modified flag
            dataExplorer.ShowOnlyModified = false;
            legacyExplorer.ShowOnlyModified = false;

            StartAutosave();
            return true;
        }

        // [Editor fix] a mod opens as a new project holding its edits and details
        private void OpenMod(string path)
        {
            if (ProjectImport.IsRefused(path))
            {
                // only shows why, and the open project stays open
                ImportProjects(new List<string> { path });
                return;
            }

            if (!NewProject())
                return;

            ImportProjects(new List<string> { path }, null, import =>
            {
                ModSettings settings = m_project.ModSettings;
                if (!string.IsNullOrEmpty(import.ModTitle))
                    settings.Title = import.ModTitle;
                if (!string.IsNullOrEmpty(import.ModAuthor))
                    settings.Author = import.ModAuthor;
                if (!string.IsNullOrEmpty(import.ModCategory))
                    settings.Category = import.ModCategory;
                if (!string.IsNullOrEmpty(import.ModVersion))
                    settings.Version = import.ModVersion;
                if (!string.IsNullOrEmpty(import.ModDescription))
                    settings.Description = import.ModDescription;
                if (!string.IsNullOrEmpty(import.ModLink))
                    settings.Link = import.ModLink;
                try
                {
                    byte[][] images = import.ReadModImages();
                    if (images.Length != 0)
                        settings.Icon = images[0];
                    for (int i = 1; i < images.Length; i++)
                        settings.SetScreenshot(i - 1, images[i]);
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("The icon and pictures of {0} couldn't be read: {1}", import.DisplayName, e.Message);
                }
                UpdateWindowTitle();
            });
        }

        private void openModMenuItem_Click(object sender, RoutedEventArgs e)
        {
            FrostyOpenFileDialog ofd = new FrostyOpenFileDialog("Open Project or Mod", ImportFilter, "Project");

            if (!ofd.ShowDialog())
                return;

            if (ProjectImport.IsModFile(ofd.FileName))
            {
                Notices.ShowBeforeImport(Frosty.Core.App.WorkWindow);
                OpenMod(ofd.FileName);
                return;
            }

            if (!SceneryEditorWindow.CommitTyped())
                return;

            CommitTyped();

            if (m_project.IsDirty)
            {
                MessageBoxResult result = FrostyMessageBox.Show("Do you wish to save changes to " + m_project.DisplayName + "?", "Universal Frosty Editor", MessageBoxButton.YesNoCancel);
                switch (result)
                {
                    case MessageBoxResult.Cancel:
                        return;
                    case MessageBoxResult.Yes:
                        if (!SaveProjectWithDialog(false))
                            return;
                        break;
                    case MessageBoxResult.None:
                        break;
                    case MessageBoxResult.OK:
                        break;
                    case MessageBoxResult.No:
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }

            LoadProject(ofd.FileName, false);
        }

        private void saveModMenuItem_Click(object sender, RoutedEventArgs e)
        {
            StopAutosave();
            if (SaveProjectWithDialog(false))
            {
                AddRecentProject(m_project.Filename);

                dataExplorer.RefreshItems();
                legacyExplorer.RefreshItems();
                RefreshTabs();

                UpdateWindowTitle();
                UpdateDiscordState();
            }
            StartAutosave();
        }

        private void saveAsModMenuItem_Click(object sender, RoutedEventArgs e)
        {
            StopAutosave();
            if (SaveProjectWithDialog(true))
            {
                AddRecentProject(m_project.Filename);

                dataExplorer.RefreshItems();
                legacyExplorer.RefreshItems();
                RefreshTabs();

                UpdateWindowTitle();
                UpdateDiscordState();
            }
            StartAutosave();
        }

        private void LoadProject(string filename, bool saveProject)
        {
            StopAutosave();

            if (saveProject && !SaveProjectFile())
            {
                StartAutosave();
                return;
            }

            // load project
            FrostyProject newProject = new FrostyProject();
            if (!newProject.Load(filename))
            {
                if (newProject.LoadError != null)
                {
                    App.Logger.LogError("Could not open project {0}: {1}. Nothing was loaded.", filename, newProject.LoadError.TrimEnd('.'));
                    if (newProject.EditsReverted)
                    {
                        // [Fork] the load already reverted every open edit, so continue with a blank project
                        RemoveAllTabs();
                        ResetItemsSources();
                        m_project = new FrostyProject();
                        ProjectHistory.Current.Restart();
                        UpdateWindowTitle();
                        UpdateDiscordState();
                        dataExplorer.ShowOnlyModified = false;
                        legacyExplorer.ShowOnlyModified = false;
                    }

                    string reason = newProject.LoadError.TrimEnd('.');
                    reason = char.ToUpper(reason[0]) + reason.Substring(1);
                    FrostyMessageBox.Show(string.Format("Could not open {0}.\n\n{1}.\n\n{2}", Path.GetFileName(filename), reason,
                        newProject.EditsReverted ? "Nothing was loaded." : "What you had open has not been changed."), "Universal Frosty Editor");
                }
                else if (ProfilesLibrary.DataVersion != newProject.gameVersion) //user loaded project for different game
                {
                    App.Logger.LogWarning("Project {0} is not for {1}.", filename, ProfilesLibrary.DisplayName);
                }
                else //corrupt or not a frosty project
                {
                    App.Logger.LogWarning("Failed to load {0}", filename);
                }

                newProject = null;
            }

            if (newProject != null)
            {
                // close all open tabs
                RemoveAllTabs();
                
                m_project = newProject;

                ResetItemsSources();

                legacyExplorer.ShowOnlyModified = false;
                legacyExplorer.ShowOnlyModified = true;

                dataExplorer.ShowOnlyModified = false;
                dataExplorer.ShowOnlyModified = true;

                // report success
                App.Logger.Log("Loaded {0}", m_project.Filename);
                App.NotificationManager.Show($"Loaded {m_project.Filename}");

                UpdateWindowTitle();
                UpdateDiscordState();

                AddRecentProject(m_project.Filename);
            }

            string repaired = newProject != null ? HideRepair.Run() : null;
            if (newProject != null)
                ProjectHistory.Current.Restart();
            StartAutosave();
            if (repaired != null)
            {
                dataExplorer.RefreshItems();
                UpdateWindowTitle();
                FrostyMessageBox.Show(repaired, "Scenery Editor");
            }
            if (newProject != null && LookRepair.OfferFor(newProject.Filename))
            {
                dataExplorer.RefreshItems();
                UpdateWindowTitle();
            }
        }

        // [Editor fix] brings the edits of other projects into the open one
        private void importProjectMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Notices.ShowBeforeImport(Frosty.Core.App.WorkWindow);

            FrostyOpenFileDialog ofd = new FrostyOpenFileDialog("Import Project or Mod", ImportFilter, "Project") { Multiselect = true };
            if (!ofd.ShowDialog())
                return;

            ImportProjects(ofd.FileNames.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList());
        }

        // [Editor fix] mods import like projects; .daimod is DAI only
        private static bool ImportsDaimods => ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition);
        private static string ImportFilter => ImportsDaimods
            ? "Projects and mods|*.fbproject;*.fbmod;*.daimod|*.fbproject (Frosty Project)|*.fbproject|*.fbmod (Frosty Mod)|*.fbmod|*.daimod (DAI Mod)|*.daimod"
            : "Projects and mods|*.fbproject;*.fbmod|*.fbproject (Frosty Project)|*.fbproject|*.fbmod (Frosty Mod)|*.fbmod";

        private static bool IsImportable(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".fbproject" || ext == ".fbmod" || (ext == ".daimod" && ImportsDaimods);
        }

        // "projects", "mods" or "files" for a mix of both
        private static string ImportKind(IEnumerable<string> paths)
        {
            int mods = paths.Count(ProjectImport.IsModFile);
            return mods == 0 ? "projects" : mods == paths.Count() ? "mods" : "files";
        }

        // [Editor fix] every project in a folder (and its subfolders when the option is on), in one go
        private void importFolderMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Notices.ShowBeforeImport(Frosty.Core.App.WorkWindow);

            bool subfolders = Config.Get("ImportFolderSubfolders", false);
            FrostyOpenFolderDialog dialog = new FrostyOpenFolderDialog(subfolders ? "Import every project and mod in a folder and its subfolders" : "Import every project and mod in a folder", "Project");
            if (!dialog.ShowDialog())
                return;

            List<string> files = new List<string>();
            void Walk(string folder)
            {
                try
                {
                    files.AddRange(Directory.GetFiles(folder).Where(IsImportable).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
                    if (!subfolders)
                        return;
                    foreach (string sub in Directory.GetDirectories(folder).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                        Walk(sub);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    App.Logger.LogWarning("Could not look in {0}: {1}", folder, ex.Message);
                }
            }
            Walk(dialog.SelectedPath);

            if (files.Count == 0)
            {
                FrostyMessageBox.Show(subfolders
                    ? string.Format("There are no projects or mods in {0} or its subfolders.", dialog.SelectedPath)
                    : string.Format("There are no projects or mods in {0}.\n\nThose in its subfolders are left out. To include them, turn on Import Folder Includes Subfolders in Options > Editor.", dialog.SelectedPath), "Universal Frosty Editor");
                return;
            }
            ImportProjects(files, string.Format(subfolders
                ? "Projects and mods from {0} and all its subfolders. To only take the folder itself, untick Import Folder Includes Subfolders in Options > Editor."
                : "Projects and mods from {0} only, its subfolders are left out. To include them, tick Import Folder Includes Subfolders in Options > Editor.", dialog.SelectedPath));
        }

        // imported runs after a successful import of a single project or mod
        private void ImportProjects(List<string> files, string folderNote = null, Action<ProjectImport> imported = null)
        {
            StopAutosave();
            CommitTyped();
            try
            {
                ImportProjectsNow(files, folderNote, imported);
            }
            finally
            {
                StartAutosave();
            }
        }

        private void ImportProjectsNow(List<string> files, string folderNote, Action<ProjectImport> imported)
        {
            List<ProjectImport> imports = new List<ProjectImport>();
            List<KeyValuePair<string, string>> leftOut = new List<KeyValuePair<string, string>>();
            HashSet<string> blocked = new HashSet<string>();

            void OpenAll(Action<string, double> progress)
            {
                for (int i = 0; i < files.Count; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    progress?.Invoke(name, i * 100.0 / files.Count);
                    try
                    {
                        ProjectImport import = ProjectImport.Open(files[i], m_project.Filename);
                        if (import.Missing.Count > 0)
                        {
                            string names = string.Join(", ", import.Missing.Take(10));
                            if (import.Missing.Count > 10)
                                names += string.Format(" and {0} more", import.Missing.Count - 10);
                            App.Logger.LogWarning("{0} has edits to assets that {1} does not have. They can't be imported: {2}", name, ProfilesLibrary.DisplayName, names);
                        }
                        foreach (string reason in import.LeftOut)
                            App.Logger.LogWarning("{0}: left out {1}", name, reason);

                        if (import.Items.Count == 0)
                            leftOut.Add(new KeyValuePair<string, string>(files[i], "It has no edits that can be imported into this project"));
                        else
                            imports.Add(import);
                    }
                    catch (Exception ex)
                    {
                        string reason = ex.Message.TrimEnd('.');
                        if (!(ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException))
                            reason = "it could not be read: " + reason;
                        App.Logger.LogError("Could not import {0}: {1}", files[i], reason);
                        leftOut.Add(new KeyValuePair<string, string>(files[i], char.ToUpper(reason[0]) + reason.Substring(1)));
                        if (ex is ProjectImport.ImportOffException)
                            blocked.Add(files[i]);
                    }
                }
            }

            if (files.Count == 1)
                OpenAll(null);
            else
                FrostyTaskWindow.Show(ImportKind(files) == "mods" ? "Reading Mods" : ImportKind(files) == "files" ? "Reading Files" : "Reading Projects", "", (task) => OpenAll((status, progress) => task.Update(status, progress)));

            // a mod its creator blocked is shown in the import window instead
            if (imports.Count == 0 && blocked.Count == 0)
            {
                string reasons = string.Join("\n", leftOut.Take(12).Select(p => string.Format("{0}: {1}.", Path.GetFileName(p.Key), p.Value)));
                if (leftOut.Count > 12)
                    reasons += string.Format("\n... and {0} more, see the log.", leftOut.Count - 12);
                FrostyMessageBox.Show(string.Format("{0}\n\n{1}\n\nYour project has not been changed.",
                    files.Count == 1 ? "Could not import " + Path.GetFileName(files[0]) + "." : "None of these " + ImportKind(files) + " can be imported.", files.Count == 1 ? leftOut[0].Value + "." : reasons), "Universal Frosty Editor");
                return;
            }

            // with several projects the warning shows on the project's row instead
            if (files.Count == 1 && imports.Count == 1 && imports[0].Warning != null && FrostyMessageBox.Show(imports[0].Warning + "\n\nImport it anyway?", "Universal Frosty Editor", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            bool canBackup = m_project.Filename != "" || m_project.IsDirty;
            string backupText = "Save a backup of my project first";
            string backupTip = "Saves your project as it is now next to it, with '- before import' added to the name, before anything is imported";
            if (m_project.Filename == "" && canBackup)
            {
                backupText += " (it was never saved, so the backup goes in the Autosave folder)";
                backupTip = string.Format("Saves your project as it is now in {0}, before anything is imported", m_autoSaveDir.FullName);
            }
            else if (!canBackup)
            {
                backupText += " (not needed: this new project has no edits yet)";
                backupTip = "A new project with no edits has nothing to back up";
            }

            ImportProjectWindow win = new ImportProjectWindow(imports, leftOut, canBackup, backupText, backupTip, folderNote, blocked);
            if (win.ShowDialog() != true)
                return;

            List<(ProjectImport Import, List<ProjectImport.Item> Items)> parts = imports
                .Select(i => (i, win.Chosen(i).ToList()))
                .Where(p => p.Item2.Count > 0)
                .ToList();
            HashSet<ProjectImport.Item> chosen = new HashSet<ProjectImport.Item>(parts.SelectMany(p => p.Items));

            // an open editor would keep working on the edits the import replaces
            HashSet<string> changed = new HashSet<string>(parts.SelectMany(p => p.Import.ChangedEbx(p.Items)), StringComparer.OrdinalIgnoreCase);
            foreach (FrostyTabItem tab in TabControl.Items.OfType<FrostyTabItem>().ToList())
            {
                if (tab.Content is FrostyAssetEditor editor && editor.AssetEntry != null && changed.Contains(editor.AssetEntry.Name))
                    ShutdownEditorAndRemoveTab(editor, tab);
            }

            string title = parts.Count == 1 ? parts[0].Import.DisplayName : string.Format("{0} {1}", parts.Count, ImportKind(parts.Select(p => p.Import.FilePath)));
            string backup = win.MakeBackup ? GetImportBackupName() : null;
            ProjectImport.Result result = null;
            string error = null;

            FrostyTaskWindow.Show("Importing Project", title, (task) =>
            {
                try
                {
                    if (backup != null)
                    {
                        task.Update("Saving a backup of your project");
                        if (m_project.IsDirty || m_project.Filename == "")
                            m_project.Save(backup, false);
                        else
                            File.Copy(m_project.Filename, backup);
                    }

                    task.Update("Importing project...", 0);
                    ProjectHistory.Name("Import " + title);
                    result = ProjectImport.Apply(parts, (status, progress) => task.Update(status, progress));
                }
                catch (Exception e)
                {
                    error = e.Message.TrimEnd('.');
                }
            });

            if (error != null)
            {
                App.Logger.LogError("Could not import {0}: {1}. Your project has not been changed.", title, error);
                FrostyMessageBox.Show(string.Format("Could not import {0}.\n\n{1}.\n\nYour project has not been changed.", title, char.ToUpper(error[0]) + error.Substring(1)), "Universal Frosty Editor");
                return;
            }

            if (parts.Count == 1)
                imported?.Invoke(parts[0].Import);
            string repaired = HideRepair.Run();

            if (result.AddedAssets)
                ResetItemsSources();
            // [Editor fix] rebuild the folders as opening a project does, so 'Show only modified' lists the imported assets
            foreach (FrostyDataExplorer explorer in new[] { dataExplorer, legacyExplorer })
            {
                if (explorer.ShowOnlyModified)
                {
                    explorer.ShowOnlyModified = false;
                    explorer.ShowOnlyModified = true;
                }
                explorer.RefreshItems();
            }
            RefreshTabs();
            UpdateWindowTitle();
            UpdateDiscordState();

            foreach (string warning in result.Warnings.Concat(result.Unreadable).Concat(result.Locked))
                App.Logger.LogWarning("{0}", warning);

            chosen.IntersectWith(parts.SelectMany(p => p.Items));
            // your own edit is kept when neither its row nor a row of another project that edits it was taken
            int kept = imports.SelectMany(i => i.Items).Count(i => i.Status == ProjectImport.ItemStatus.AlsoEdited && !chosen.Contains(i) && !i.SharedWith.Any(chosen.Contains));
            string summary = string.Format("{0} {1} imported.", result.Imported, result.Imported == 1 ? "item was" : "items were");
            if (kept > 0)
                summary += string.Format(" {0} of your own edits {1} kept.", kept, kept == 1 ? "was" : "were");
            if (leftOut.Count > 0)
                summary += string.Format("\n\n{0} could not be imported, see the log for why.", leftOut.Count == 1 ? Path.GetFileName(leftOut[0].Key) : leftOut.Count + " " + ImportKind(leftOut.Select(p => p.Key)));
            int modLeftOut = parts.Sum(p => p.Import.LeftOut.Count);
            if (modLeftOut > 0)
                summary += string.Format("\n\n{0} of the {1} edits can't be held in a project and {2} left out, see the log.", modLeftOut,
                    parts.Count(p => p.Import.LeftOut.Count > 0) == 1 ? "mod's" : "mods'", modLeftOut == 1 ? "was" : "were");
            if (result.Unreadable.Count > 0)
                summary += string.Format("\n\n{0} {1} can't be read completely and {2} left out, see the log.", result.Unreadable.Count,
                    result.Unreadable.Count == 1 ? "asset" : "assets", result.Unreadable.Count == 1 ? "was" : "were");
            if (result.Locked.Count > 0)
                summary += string.Format("\n\n{0} this Editor can't read, so {1} locked. The mod's own version goes into your mod unchanged, see the log.",
                    result.Locked.Count == 1 ? "1 asset uses data" : result.Locked.Count + " assets use data", result.Locked.Count == 1 ? "it is" : "they are");
            if (repaired != null)
                summary += "\n\n" + repaired;
            if (backup != null)
                summary += string.Format("\n\nA backup of your project from before the import was saved as {0}.", m_project.Filename == "" ? backup : Path.GetFileName(backup));

            foreach ((ProjectImport Import, List<ProjectImport.Item> Items) part in parts)
                App.Logger.Log("Imported {0} items from {1} into {2}", part.Items.Count, part.Import.FilePath, m_project.DisplayName);
            App.Logger.Log("{0}", summary.Replace("\n\n", " "));
            App.NotificationManager.Show(parts.Count == 1 ? string.Format("{0} has been merged", title) : string.Format("{0} have been merged", title));
            FrostyMessageBox.Show(string.Format("{0} successfully.\n\n{1}\n\nSave your project to keep the result.",
                parts.Count == 1 ? title + " has been merged" : title + " have been merged", summary), "Universal Frosty Editor");
            if (LookRepair.OfferFor(changed))
            {
                dataExplorer.RefreshItems();
                UpdateWindowTitle();
            }
        }

        // next to the project, or in the Autosave folder when it was never saved
        private string GetImportBackupName()
        {
            string folder = m_project.Filename != "" ? Path.GetDirectoryName(m_project.Filename) : m_autoSaveDir.FullName;
            Directory.CreateDirectory(folder);
            string baseName = Path.GetFileNameWithoutExtension(m_project.DisplayName) + " - before import";
            string path = Path.Combine(folder, baseName + ".fbproject");
            for (int i = 2; File.Exists(path); i++)
                path = Path.Combine(folder, string.Format("{0} ({1}).fbproject", baseName, i));
            return path;
        }

        private bool SaveProject(bool forceSaveAs)
        {
            if (m_project.Filename == "" || forceSaveAs)
            {
                FrostySaveFileDialog sfd = new FrostySaveFileDialog("Save Project As", "*.fbproject (Frosty Project)|*.fbproject", "Project");
                if (!sfd.ShowDialog())
                    return false;

                m_project.Filename = sfd.FileName;
            }

            return true;
        }

        private void hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            System.Diagnostics.Process.Start(e.Uri.ToString());
        }

        public void OpenEditor(string title, FrostyBaseEditor editor)
        {
            FrostyTabItem ti = new FrostyTabItem();

            RoutedCommand closeCmd = new RoutedCommand();
            closeCmd.InputGestures.Add(new KeyGesture(Key.W, ModifierKeys.Control));

            ti.Header = title;
            ti.Content = editor;
            ti.Icon = editor.Icon;
            ti.CloseButtonVisible = true;
            void Close()
            {
                CommitTyped();
                RemoveTab(ti);
            }
            ti.CloseButtonClick += (o, e2) => Close();
            ti.MiddleMouseButtonClick += (s, o) => Close();
            ti.IsSelected = true;
            editor.CommandBindings.Add(new CommandBinding(closeCmd, (o, e) => Close()));
            ConnectTab(ti);

            AddTab(ti);
        }
        
        public AssetEntry GetOpenedAssetEntry()
        {
            FrostyTabItem firstTabItem = TabControl.SelectedItem as FrostyTabItem;
            if (firstTabItem?.Content is FrostyAssetEditor editor)
            {
                return editor.AssetEntry;
            }

            return null;
        }

        public void OpenAsset(AssetEntry asset, bool shouldCreateDefaultEditor = true, bool openUnmodifiedData = false)
        {
            // [Editor fix] a bookmark can still hold the entry from before the project was opened again
            if (asset is EbxAssetEntry)
                asset = App.AssetManager.GetEbxEntry(asset.Name) ?? asset;

            if (asset == null || asset.Type == "EncryptedAsset" || (openUnmodifiedData && asset.IsAdded))
            {
                return;
            }

            // [Fork] also when its tab was in front already
            if (unreal)
                WhenShown(PickOpened);

            // [Fork] a locked asset can only show the game's own version
            bool isLocked = asset.IsLocked && !openUnmodifiedData;
            if (isLocked)
            {
                if (asset.IsAdded)
                {
                    ShowLocked(asset, "");
                    return;
                }
                openUnmodifiedData = true;
            }

            foreach (FrostyTabItem currentTi in GetAssetTabs(asset).Where(tab => tab != tabToReplace))
            {
                FrostyAssetEditor currentEditor = (FrostyAssetEditor)currentTi.Content;
                if (currentEditor.AssetEntry != asset)
                {
                    // [Editor fix] still shows a removed asset that had the same name
                    ShutdownEditorAndRemoveTab(currentEditor, currentTi);
                }
                else if (currentEditor.IsReadOnly == openUnmodifiedData)
                {
                    RefreshTabTitle(currentTi);
                    currentTi.IsSelected = true;
                    return;
                }
            }

            FrostyTabItem ti = new FrostyTabItem();
            FrostyAssetEditor editor = null;

            AssetDefinition definition = App.PluginManager.GetAssetDefinition(asset.Type);
            if (definition != null)
            {
                editor = definition.GetEditor(App.Logger);
            }
            
            if (editor == null)
            {
                if (!shouldCreateDefaultEditor)
                {
                    return;
                }

                editor = new FrostyBaseAssetEditor(App.Logger);
            }

            try
            {
                editor.SetAsset(asset, openUnmodifiedData);
            }
            catch (Exception ex)
            {
                App.Logger.LogError("Unable to open {0}: {1}", asset.Name, ex.Message.TrimEnd('.'));
                if (isLocked)
                {
                    ShowLocked(asset, "\n\nThe game's own version can't be opened here either.");
                    return;
                }
                FrostyMessageBox.Show("Unable to open asset", "Universal Frosty Editor");
                return;
            }

            // [Editor fix] a missing model or texture closed the Editor
            string notShown = null;
            try
            {
                editor.LoadData();
            }
            catch (Exception ex)
            {
                notShown = ex.Message.Split('\n')[0].TrimEnd('\r', '.');
                App.Logger.LogWarning("{0} opened with only its values: {1}", asset.Name, notShown);
                FrostySdk.DiagnosticLog.Detail("Open " + asset.Name + ": " + ex);
                FrostyAssetEditor valuesOnly = new FrostyBaseAssetEditor(App.Logger);
                valuesOnly.ShareAsset(editor);
                editor = valuesOnly;
            }

            editor.OnAssetModified += (s, o) =>
            {
                // update UI
                KeepTab(ti);
                RefreshTabTitle(ti);
                ti.Icon = new AssetEntryToBitmapSourceConverter().Convert(asset, typeof(ImageSource), null, null) as ImageSource;
                dataExplorer.RefreshItems();
                legacyExplorer.RefreshItems();

                UpdateDiscordState();
            };

            RoutedCommand closeCmd = new RoutedCommand();
            closeCmd.InputGestures.Add(new KeyGesture(Key.W, ModifierKeys.Control));

            ti.Icon = (new AssetEntryToBitmapSourceConverter().Convert(asset, typeof(ImageSource), null, null) as ImageSource);
            ti.Content = editor;
            ti.TabId = asset.Name;
            ti.IsSelected = true;
            ti.CloseButtonVisible = true;
            // [Editor fix] a value that was still being typed counts too
            void Close()
            {
                CommitTyped();
                RememberClosed(ti);
                CloseTab(ti);
            }
            ti.CloseButtonClick += (s, o) => Close();
            ti.MiddleMouseButtonClick += (s, o) => Close();
            editor.CommandBindings.Add(new CommandBinding(closeCmd, (o, e) => Close()));

            editor.IsReadOnly = openUnmodifiedData;
            RefreshTabTitle(ti);
            
            AddAssetTab(ti);

            if (isLocked)
                ShowLocked(asset, "\n\nThe tab shows the game's own version, read-only. Revert the asset if you want to edit that one instead.");
            if (notShown != null)
                FrostyMessageBox.Show(string.Format("{0} opened with only its values.\n\nThe rest can't be shown: {1}.", asset.Filename, notShown), "Universal Frosty Editor");
        }

        private static void ShowLocked(AssetEntry asset, string more)
        {
            FrostyMessageBox.Show(string.Format("{0} is locked. It holds a mod's edit this Editor can't read: {1}.\n\nYour project keeps the mod's version, and it goes into your mod unchanged.{2}",
                asset.Filename, asset.ModifiedEntry.Kept.Reason, more), "Universal Frosty Editor");
        }

        // [Fork] in the Unreal layout the asset in front opens again in the same place after a revert or an import
        private int reopenPlace;

        private int FindPlaceInFront(AssetEntry entry) => unreal && GetOpenedAssetEntry() == entry ? TabControl.SelectedIndex : 0;

        private void OpenAgain(AssetEntry entry, int place, Action putPlacesBack)
        {
            if (place == 0)
                return;
            reopenPlace = place;
            OpenAsset(entry, entry is EbxAssetEntry);
            reopenPlace = 0;
            putPlacesBack();
        }

        private void AddTab(FrostyTabItem ti)
        {
            if (reopenPlace > 0 && reopenPlace < TabControl.Items.Count)
                TabControl.Items.Insert(reopenPlace, ti);
            else
                TabControl.Items.Add(ti);
            FrostyTabItem welcomeTabItem = TabControl.Items[0] as FrostyTabItem;
            welcomeTabItem.Visibility = unreal ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShutdownEditorAndRemoveTab(FrostyAssetEditor editor, FrostyTabItem ti)
        {
            editor.Closed();
            editorPanels.Remove(editor);
            if (previewTab == ti)
                previewTab = null;
            
            // [Editor fix] with a tab like the Bundle Editor in front, the buttons can still be the ones of this asset
            if (ti.IsSelected || !((TabControl.SelectedItem as FrostyTabItem)?.Content is FrostyAssetEditor))
            {
                AssetEditorToolbarItems.ItemsSource = null;
            }
            
            TabControl.Items.Remove(ti);
            if (TabControl.Items.Count == 1)
            {
                FrostyTabItem item = TabControl.Items[0] as FrostyTabItem;

                item.Visibility = Visibility.Visible;
                item.IsSelected = true;
            }
        }

        private void RemoveTab(FrostyTabItem ti)
        {
            // execute closed on FrostyBaseEditor and FrostyAssetEditor
            FrostyBaseEditor editor = ti.Content as FrostyBaseEditor;
            editor?.Closed();
            FrostyAssetEditor assetEditor = ti.Content as FrostyAssetEditor;
            assetEditor?.Closed();

            TabControl.Items.Remove(ti);
            if (TabControl.Items.Count == 1)
            {
                FrostyTabItem item = TabControl.Items[0] as FrostyTabItem;

                item.Visibility = Visibility.Visible;
                item.IsSelected = true;
            }
        }

        private void RemoveAllTabs()
        {
            while (TabControl.Items.Count > 1)
            {
                FrostyTabItem tabItem = TabControl.Items[1] as FrostyTabItem;
                if (tabItem.Content is FrostyAssetEditor editor)
                {
                    ShutdownEditorAndRemoveTab(editor, tabItem);
                }
                else
                {
                    RemoveTab(tabItem);
                }
            }
            places.Clear();
            placeAt = -1;
        }

        private void RefreshTabs()
        {
            foreach (FrostyTabItem item in TabControl.Items)
                RefreshTabTitle(item);
        }

        private void RefreshTabTitle(FrostyTabItem ti)
        {
            // changed by a tool or an import, not in its own tab, or assets don't share a tab any more
            if (ti.IsPreview && (IsChanged(ti) || !EditorOptionsData.GetPreviewTab()))
                KeepTab(ti);
            if (ti.Content is FrostyAssetEditor editor && editor.AssetEntry != null)
                ti.Header = editor.AssetEntry.DisplayName + (editor.IsReadOnly ? " (Read-only)" : "");
            ti.HasPin = EditorOptionsData.GetPreviewTab() && IsUnchangedAsset(ti);
        }

        private void TabItem_MouseMove(object sender, MouseEventArgs e) {
            if (!(e.Source is FrostyTabItem tabItem)) {
                return;
            }

            // [Fork] a press on the pin or the X is no drag
            if (Mouse.PrimaryDevice.LeftButton == MouseButtonState.Pressed && !(Mouse.Captured is ButtonBase)) {
                DragDrop.DoDragDrop(tabItem, tabItem, DragDropEffects.All);
            }
        }

        private bool isMovingTab;

        private void TabItem_Move(object sender, DragEventArgs e)
        {
            if (!(e.Source is FrostyTabItem tabItemTarget) ||
                !(e.Data.GetData(typeof(FrostyTabItem)) is FrostyTabItem tabItemSource) ||
                tabItemTarget.Equals(tabItemSource) || !(tabItemTarget.Parent is FrostyTabControl control))
            {
                return;
            }
            
            int targetIndex = control.Items.IndexOf(tabItemTarget);
            // [Fork] the Home tab stays the first one
            if (control == TabControl && (targetIndex == 0 || tabItemSource == HomeTab))
                return;
            KeepTab(tabItemSource);

            // the moved tab keeps its panels in the Unreal layout
            isMovingTab = true;
            control.Items.Remove(tabItemSource);
            control.Items.Insert(targetIndex, tabItemSource);
            tabItemSource.IsSelected = true;
            isMovingTab = false;
            ShowEditorPanels();
        }

        private void setupMenuItem_Click(object sender, RoutedEventArgs e) => SetupWindow.Open(this);

        private void aboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            AboutWindow win = new AboutWindow();
            win.ShowDialog();
        }

        private void modDataMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ManageModDataWindow win = new ManageModDataWindow();
            win.ShowDialog();
        }

        private void openSettingsModManager_Click(object sender, RoutedEventArgs e)
        {
            OpenConfigFile("manager_config.json");
        }

        private void openSettingsEditor_Click(object sender, RoutedEventArgs e)
        {
            OpenConfigFile("editor_config.json");
        }

        // [Editor fix] a file that is there but has no program to open it was also called "not found"
        private void OpenConfigFile(string name)
        {
            string path = $"{Frosty.Core.App.GlobalSettingsPath}/{name}";
            try
            {
                Process.Start(path);
            }
            catch (Exception ex)
            {
                string reason = File.Exists(path) ? "could not be opened.\n\n" + ex.Message : "could not be found.";
                FrostyMessageBox.Show($"{path} {reason}", "Universal Frosty Editor", MessageBoxButton.OK);
            }
        }

        private void FrostyWindow_Closing(object sender, CancelEventArgs e)
        {
            if (!SceneryEditorWindow.CommitTyped())
            {
                e.Cancel = true;
                return;
            }

            CommitTyped();
            if (m_project.IsDirty)
            {
                MessageBoxResult result = FrostyMessageBox.Show("Do you wish to save changes to " + m_project.DisplayName + "?", "Universal Frosty Editor", MessageBoxButton.YesNo);
                if (result == MessageBoxResult.Yes)
                {
                    if (!SaveProjectWithDialog(false))
                    {
                        e.Cancel = true;
                        return;
                    }
                }
                else if (result == MessageBoxResult.Cancel)
                {
                    // user hit the close button, so presumably wants to cancel the request
                    e.Cancel = true;
                    return;
                }
            }

            // it closes the panels it opened
            TourGuide.End();
            StoreWindowBounds();
            if (layoutTimer?.IsEnabled == true)
                StoreLayout();
            if (ProfilesLibrary.HasLoadedProfile)
            {
                Bookmarks.BookmarkDb.SaveDb();
            }
        }

        private const string BoundsKey = "MainWindowBounds";
        private const string MaximizedKey = "MainWindowMaximized";
        private bool m_wasMaximized;

        // [Editor fix] the window opens where and how big it was last time, kept in screen pixels because monitors can differ in scale
        private void StoreWindowBounds()
        {
            if (!IsLoaded)
                return;
            if (isBar)
            {
                StoreBar();
                return;
            }

            Int32Rect bounds;
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (WindowState == WindowState.Normal)
            {
                // Left and Top can still have the scale of the monitor the window came from
                GetWindowRect(handle, out Int32Rect edges);
                bounds = new Int32Rect(edges.X, edges.Y, edges.Width - edges.X, edges.Height - edges.Y);
            }
            else
            {
                Rect restore = RestoreBounds;
                if (restore.IsEmpty)
                    return;
                restore.Transform(PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity);
                bounds = new Int32Rect((int)Math.Round(restore.X), (int)Math.Round(restore.Y), (int)Math.Round(restore.Width), (int)Math.Round(restore.Height));
            }

            if (m_wasMaximized)
            {
                // a maximized window sent to another monitor can keep its normal place on the old one
                System.Drawing.Rectangle from = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height)).WorkingArea;
                System.Drawing.Rectangle to = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                if (from != to)
                {
                    bounds.X += to.X - from.X;
                    bounds.Y += to.Y - from.Y;
                    bounds = FitInside(bounds, to);
                }
            }

            Config.Add(BoundsKey, BoundsText(bounds));
            Config.Add(MaximizedKey, m_wasMaximized);
        }

        private static string BoundsText(Int32Rect bounds) => string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", bounds.X, bounds.Y, bounds.Width, bounds.Height);

        private void RestoreWindowBounds()
        {
            if (isBar)
            {
                PlaceBar();
                return;
            }

            bool found = LoadWindowBounds(out Int32Rect bounds);
            if (found && WindowState == WindowState.Normal)
            {
                // moving to a monitor with another scale resizes the window, so the second call sets the size again
                IntPtr handle = new WindowInteropHelper(this).Handle;
                for (int i = 0; i < 2; i++)
                    SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOZORDER | SWP_NOACTIVATE);
            }

            if (!found || Config.Get<bool>(MaximizedKey, true))
                WindowState = WindowState.Maximized;
        }

        // false when nothing is saved or the title bar would not be on a screen
        private bool LoadWindowBounds(out Int32Rect bounds)
        {
            if (!TryReadBounds(Config.Get<string>(BoundsKey, ""), out bounds))
                return false;

            System.Drawing.Rectangle titleBar = new System.Drawing.Rectangle(bounds.X, bounds.Y, bounds.Width, 32);
            foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens)
            {
                System.Drawing.Rectangle area = screen.WorkingArea;
                System.Drawing.Rectangle visible = System.Drawing.Rectangle.Intersect(area, titleBar);
                if (visible.Width < 100 || visible.Height < 16)
                    continue;

                // too low to show a panel
                if (unreal && bounds.Height < 400)
                    bounds = FitInside(new Int32Rect(bounds.X, bounds.Y, bounds.Width, area.Height * 3 / 4), area);

                // a smaller screen than last time would leave the close button, the part to drag or the lower part off it
                if (!IsOnScreen(titleBar.Right - 40, titleBar.Y + 16) || !IsOnScreen(titleBar.Right - 300, titleBar.Y + 16) || (bounds.Height > area.Height && !IsOnScreen(titleBar.Right - 40, bounds.Y + bounds.Height - 16)))
                    bounds = FitInside(bounds, area);
                return true;
            }
            return false;
        }

        private static bool TryReadBounds(string text, out Int32Rect bounds)
        {
            bounds = Int32Rect.Empty;
            string[] parts = text.Split(',');
            int[] values = new int[4];
            if (parts.Length != 4)
                return false;
            for (int i = 0; i < 4; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out values[i]))
                    return false;
            }
            if (values[2] < 100 || values[3] < 60)
                return false;

            bounds = new Int32Rect(values[0], values[1], values[2], values[3]);
            return true;
        }

        private static bool IsOnScreen(int x, int y)
        {
            return System.Windows.Forms.Screen.AllScreens.Any(screen => screen.WorkingArea.Contains(x, y));
        }

        private static Int32Rect FitInside(Int32Rect bounds, System.Drawing.Rectangle area)
        {
            int width = Math.Min(bounds.Width, area.Width);
            int height = Math.Min(bounds.Height, area.Height);
            return new Int32Rect(Math.Max(area.Left, Math.Min(bounds.X, area.Right - width)), Math.Max(area.Top, Math.Min(bounds.Y, area.Bottom - height)), width, height);
        }

        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        // the last two are the right and bottom edge
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out Int32Rect edges);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        private void dataExplorer_SelectedAssetDoubleClick(object sender, RoutedEventArgs e)
        {
            AssetEntry entry = m_currentExplorer.SelectedAsset;
            OpenAsset(entry, m_currentExplorer == dataExplorer);
        }

        private void dataExplorer_SelectionChanged(object sender, RoutedEventArgs e)
        {
            EbxAssetEntry entry = dataExplorer.SelectedAsset as EbxAssetEntry;
            App.SelectedAsset = entry;
        }

        #region -- Context Menu Callbacks --

        // context menu callbacks

        private void contextMenuOpen_Click(object sender, RoutedEventArgs e)
        {
            if (m_currentExplorer.SelectedAsset == null)
                return;
            OpenAsset(m_currentExplorer.SelectedAsset, m_currentExplorer == dataExplorer);
        }
        
        private void contextMenuOpenInNewTab_Click(object sender, RoutedEventArgs e)
        {
            if (m_currentExplorer.SelectedAsset != null)
                OpenInNewTab(m_currentExplorer.SelectedAsset);
        }

        private void contextMenuOpenUnmodified_Click(object sender, RoutedEventArgs e)
        {
            if (m_currentExplorer.SelectedAsset == null)
                return;
            OpenAsset(m_currentExplorer.SelectedAsset, m_currentExplorer == dataExplorer, true);
        }

        private void contextMenuRevert_Click(object sender, RoutedEventArgs e)
        {
            RevertAsset(m_currentExplorer.SelectedAsset);
        }

        private void contextMenuImportAsset_Click(object sender, RoutedEventArgs e)
        {
            LegacyFileEntry selectedAsset = legacyExplorer.SelectedAsset as LegacyFileEntry;
            FrostyOpenFileDialog ofd = new FrostyOpenFileDialog("Open Legacy file", "*." + selectedAsset.Type + " (Legacy Files)|*." + selectedAsset.Type, "FifaLegacy");

            if (ofd.ShowDialog())
            {
                bool imported = false;
                FrostyTaskWindow.Show("Importing Legacy Asset", "", (task) =>
                {
                    byte[] buffer;
                    using (NativeReader reader = new NativeReader(new FileStream(ofd.FileName, FileMode.Open, FileAccess.Read)))
                        buffer = reader.ReadToEnd();

                    App.AssetManager.ModifyCustomAsset("legacy", selectedAsset.Name, buffer);
                    imported = true;
                });

                if (imported)
                {
                    CloseAssetTab(selectedAsset);
                    App.Logger.Log("{0} imported to {1}", ofd.FileName, selectedAsset.Name);
                }
                legacyExplorer.RefreshItems();
            }
        }

        private void contextMenuExportAsset_Click(object sender, RoutedEventArgs e)
        {
            if (legacyExplorer.SelectedAssets.Count == 0)
                return;

            LegacyFileEntry selectedAsset = (LegacyFileEntry)legacyExplorer.SelectedAssets[0];
            if (selectedAsset != null)
            {
                SaveFileDialog sfd = new SaveFileDialog
                {
                    Title = "Save Legacy File",
                    Filter = "*." + selectedAsset.Type + " (Legacy Files)|*." + selectedAsset.Type,
                    FileName = selectedAsset.Filename
                };

                if (sfd.ShowDialog() == true)
                {
                    IList<AssetEntry> assets = legacyExplorer.SelectedAssets;
                    FrostyTaskWindow.Show("Exporting Legacy Assets", "", (task) =>
                    {
                        App.AssetManager.SendManagerCommand("legacy", "SetCacheModeEnabled", true);
                        FileInfo fi = new FileInfo(sfd.FileName);

                        int progress = 0;
                        foreach (LegacyFileEntry asset in assets)
                        {
                            task.Update(asset.Name, (progress / (double)assets.Count) * 100.0);
                            progress++;

                            string outFileName = fi.Directory.FullName + "\\" + asset.Filename + "." + asset.Type;
                            using (NativeWriter writer = new NativeWriter(new FileStream(outFileName, FileMode.Create)))
                                writer.Write(new NativeReader(App.AssetManager.GetCustomAsset("legacy", asset)).ReadToEnd());
                        }

                        App.Logger.Log("Legacy files saved to {0}", fi.Directory.FullName);
                        App.AssetManager.SendManagerCommand("legacy", "FlushCache");
                    });
                }
            }
        }

        // [Editor fix] the asset can be open twice, once read-only, and a legacy file can have the name of an ebx
        private List<FrostyTabItem> GetAssetTabs(AssetEntry entry)
        {
            return TabControl.Items.OfType<FrostyTabItem>()
                .Where(ti => ti.Content is FrostyAssetEditor editor && editor.AssetEntry?.AssetType == entry.AssetType
                    && editor.AssetEntry.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        private void CloseAssetTab(AssetEntry entry)
        {
            foreach (FrostyTabItem tabItem in GetAssetTabs(entry))
                ShutdownEditorAndRemoveTab((FrostyAssetEditor)tabItem.Content, tabItem);
        }

        private void contextMenuImportEbx_Click(object sender, RoutedEventArgs e)
        {
            ImportAsset(dataExplorer.SelectedAsset as EbxAssetEntry);
        }

        private void ImportAsset(EbxAssetEntry entry)
        {
            if (entry == null)
                return;
            CommitTyped();

            if (entry.IsLocked)
            {
                ShowLocked(entry, entry.IsAdded ? "" : "\n\nRevert the asset if you want to import something into the game's version instead.");
                return;
            }

            AssetDefinition assetDefinition = App.PluginManager.GetAssetDefinition(entry.Type) ?? new AssetDefinition();

            List<AssetImportType> filters = new List<AssetImportType>();
            assetDefinition.GetSupportedImportTypes(filters);

            string filterString = "";
            foreach (AssetImportType filter in filters)
                filterString += "|" + filter.FilterString;
            filterString = filterString.Trim('|');

            FrostyOpenFileDialog ofd = new FrostyOpenFileDialog("Import Asset", filterString, assetDefinition.GetType().Name);
            if (ofd.ShowDialog())
            {
                AssetImportType importType = filters[ofd.FilterIndex - 1];
                if (assetDefinition.Import(entry, ofd.FileName, importType))
                {
                    // [Editor fix] an open tab still shows the old data, and editing there would undo the import
                    int place = FindPlaceInFront(entry);
                    Action putPlacesBack = HoldPlaces();
                    CloseAssetTab(entry);
                    dataExplorer.RefreshItems();
                    App.Logger.Log("Imported {0} into {1}", ofd.FileName, entry.Name);
                    OpenAgain(entry, place, putPlacesBack);
                }
            }
        }

        private void contextMenuExportEbx_Click(object sender, RoutedEventArgs e)
        {
            ExportAsset((EbxAssetEntry)dataExplorer.SelectedAsset);
        }

        private void ExportAsset(EbxAssetEntry entry)
        {
            if (entry != null && entry.IsLocked)
            {
                FrostySaveFileDialog sfd = new FrostySaveFileDialog("Export the mod's version", "Binary File (*.bin)|*.bin", "LockedAsset", entry.Filename);
                if (sfd.ShowDialog())
                {
                    using (CasReader reader = new CasReader(new MemoryStream(entry.ModifiedEntry.Kept.Data)))
                        File.WriteAllBytes(sfd.FileName, reader.Read());
                    App.Logger.Log("Exported the mod's version of {0} to {1}", entry.Name, sfd.FileName);
                }
            }
            else if (entry != null)
            {
                AssetDefinition assetDefinition = App.PluginManager.GetAssetDefinition(entry.Type) ?? new AssetDefinition();

                List<AssetExportType> filters = new List<AssetExportType>();
                assetDefinition.GetSupportedExportTypes(filters);

                string filterString = "";
                foreach (AssetExportType filter in filters)
                    filterString += "|" + filter.FilterString;
                filterString = filterString.Trim('|');

                FrostySaveFileDialog sfd = new FrostySaveFileDialog("Export Asset", filterString, assetDefinition.GetType().Name, entry.Filename);
                if (sfd.ShowDialog())
                {
                    // [Editor fix] an asset that can't be read closed the Editor
                    try
                    {
                        if (assetDefinition.Export(entry, sfd.FileName, filters[sfd.FilterIndex - 1].Extension))
                        {
                            App.Logger.Log("Exported {0} to {1}", entry.Name, sfd.FileName);
                        }
                    }
                    catch (Exception ex)
                    {
                        App.Logger.LogError("Unable to export {0}: {1}", entry.Name, ex.Message.TrimEnd('.'));
                        FrostyMessageBox.Show("Unable to export asset", "Universal Frosty Editor");
                    }
                }
            }
        }

        // [Fork] batch export
        private void dataExplorerFolderMenu_Opened(object sender, RoutedEventArgs e)
        {
            // the root ("") is the whole game; the window asks before a big export
            contextMenuExportFolder.Header = string.IsNullOrEmpty(dataExplorer.SelectedPath) ? "Export Whole Game..." : "Export Folder...";
        }

        private void dataExplorerAssetMenu_Opened(object sender, RoutedEventArgs e)
        {
            Visibility visibility = BatchExporter.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
            contextMenuExportSelected.Visibility = visibility;
            contextMenuExportWithTextures.Visibility = visibility;
            if (visibility == Visibility.Collapsed)
                return;

            List<AssetEntry> selected = dataExplorer.GetSelectedListAssets();
            contextMenuExportSelected.IsEnabled = selected.Any(BatchExporter.CanExport);
            contextMenuExportWithTextures.IsEnabled = selected.Any(BatchExporter.IsMesh);
        }

        private void contextMenuExportFolder_Click(object sender, RoutedEventArgs e)
        {
            BatchExportWindow.ShowForFolder(dataExplorer.SelectedPath ?? "", dataExplorer.IsShownBySearch, dataExplorer.HasActiveSearch);
        }

        private void batchExportMenuItem_Click(object sender, RoutedEventArgs e)
        {
            BatchExportWindow.ShowForFolder(null, dataExplorer.IsShownBySearch, dataExplorer.HasActiveSearch);
        }

        private void contextMenuExportSelected_Click(object sender, RoutedEventArgs e)
        {
            BatchExportWindow.ShowForSelection(dataExplorer.GetSelectedListAssets(), false);
        }

        private void contextMenuExportWithTextures_Click(object sender, RoutedEventArgs e)
        {
            BatchExportWindow.ShowForSelection(dataExplorer.GetSelectedListAssets(), true);
        }

        private void contextMenuBookmarkItemOpen_Click(object sender, RoutedEventArgs e)
        {
            if (BookmarkTreeView.SelectedItem == null)
                return;
            Bookmarks.BookmarkItem target = BookmarkTreeView.SelectedItem as Bookmarks.BookmarkItem;
            target.Target.NavigateTo(true);
        }

        private void contextMenuBookmarkItemFind_Click(object sender, RoutedEventArgs e)
        {
            if (BookmarkTreeView.SelectedItem == null)
                return;
            Bookmarks.BookmarkItem target = BookmarkTreeView.SelectedItem as Bookmarks.BookmarkItem;
            target.Target.NavigateTo(false);
        }

#endregion

        #region -- Bookmarks --

        private void BookmarkTabItem_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateBookmarkFilters();
        }

        private void BookmarkDb_ContextChanged(object sender, EventArgs e)
        {
            if (Bookmarks.BookmarkDb.CurrentContext != null)
            {
                Bookmarks.BookmarkDb.CurrentContext.TargetAvailable -= CurrentBookmarkContext_TargetAvailable;
                Bookmarks.BookmarkDb.CurrentContext.TargetUnavailable -= CurrentBookmarkContext_TargetUnavailable;
            }
            Bookmarks.BookmarkContext newcxt = sender as Bookmarks.BookmarkContext;
            if (newcxt != null)
            {
                newcxt.TargetAvailable += CurrentBookmarkContext_TargetAvailable;
                newcxt.TargetUnavailable += CurrentBookmarkContext_TargetUnavailable;
            }
            BookmarkContextPicker.SelectedItem = newcxt;
            if (newcxt != null)
                bookmarksPanel?.ShowContext(newcxt);
        }

        private void CurrentBookmarkContext_TargetAvailable(object sender, EventArgs e)
        {
            BookmarkAddButton.IsEnabled = true;
        }

        private void CurrentBookmarkContext_TargetUnavailable(object sender, EventArgs e)
        {
            BookmarkAddButton.IsEnabled = false;
        }

        private void BookmarkContextPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            //Bookmarks.BookmarkDb.CurrentContext = e.AddedItems[0] as Bookmarks.BookmarkContext;
        }

        private void AddSelectedBookmark()
        {
            if (Bookmarks.BookmarkDb.CurrentContext?.AvailableTarget != null)
            {
                Bookmarks.BookmarkTarget target = Bookmarks.BookmarkDb.CurrentContext.AvailableTarget;

                Bookmarks.BookmarkItem newBookmark;
                if (BookmarkTreeView.SelectedItem != null)
                {
                    Bookmarks.BookmarkItem parent = BookmarkTreeView.SelectedItem as Bookmarks.BookmarkItem;
                    // Abort if the selected parent is not a folder
                    if (parent != null && !(parent.Target is Bookmarks.FolderBookmarkTarget))
                    {
                        // Add as a sibling of the selected item
                        parent = parent.Parent;
                        if (parent == null)
                        {
                            newBookmark = new Bookmarks.BookmarkItem(target, null);
                            Bookmarks.BookmarkDb.CurrentContext?.Bookmarks.Add(newBookmark);
                        }
                        else
                        {
                            newBookmark = new Bookmarks.BookmarkItem(target, parent) {Parent = parent};
                            parent.Children.Add(newBookmark);
                            parent.IsExpanded = true;
                        }
                    }
                    else
                    {
                        newBookmark = new Bookmarks.BookmarkItem(target, parent) {Parent = parent};
                        if (parent != null)
                        {
                            parent.Children.Add(newBookmark);
                            parent.IsExpanded = true;
                        }
                    }
                }
                else
                {
                    newBookmark = new Bookmarks.BookmarkItem(target, null);
                    Bookmarks.BookmarkDb.CurrentContext?.Bookmarks.Add(newBookmark);
                }
                TriggerPulseAnimation();
            }
            UpdateBookmarkFilters();
            Bookmarks.BookmarkDb.SaveDb();
        }

        private void RemoveSelectedBookmark()
        {
            if (BookmarkTreeView.SelectedItem != null)
            {
                Bookmarks.BookmarkItem selected = (Bookmarks.BookmarkItem)BookmarkTreeView.SelectedItem;
                if (selected.Parent != null)
                {
                    selected.Parent.Children.Remove(selected);
                }
                else
                {
                    Bookmarks.BookmarkDb.CurrentContext.Bookmarks.Remove(selected);
                }
                UpdateBookmarkFilters();
                Bookmarks.BookmarkDb.SaveDb();
            }
        }

        private void AddBookmarkFolder()
        {
            Bookmarks.BookmarkItem parent = BookmarkTreeView.SelectedItem as Bookmarks.BookmarkItem;
            Bookmarks.BookmarkItem newItem = new Bookmarks.BookmarkItem(new Bookmarks.FolderBookmarkTarget(), null) {Name = "New Folder"};

            if (parent != null)
            {
                if (parent.Target is Bookmarks.FolderBookmarkTarget)
                {
                    parent.Children.Add(newItem);
                    newItem.Parent = parent;
                }
                else
                {
                    if (parent.Parent != null)
                    {
                        parent.Parent.Children.Add(newItem);
                        newItem.Parent = parent.Parent;
                    }
                    else
                        Bookmarks.BookmarkDb.CurrentContext.Bookmarks.Add(newItem);
                }
            }
            else
                Bookmarks.BookmarkDb.CurrentContext.Bookmarks.Add(newItem);

            TriggerPulseAnimation();
            UpdateBookmarkFilters();
            Bookmarks.BookmarkDb.SaveDb();
        }

        private void BookmarkAddButton_Click(object sender, RoutedEventArgs e)
        {
            if (unreal)
                AddPickedBookmarks();
            else
                AddSelectedBookmark();
        }

        private void BookmarkRemoveButton_Click(object sender, RoutedEventArgs e)
        {
            if (unreal)
                RemovePickedBookmarks();
            else
                RemoveSelectedBookmark();
        }

        private void BookmarkAddFolderButton_Click(object sender, RoutedEventArgs e)
        {
            AddBookmarkFolder();
        }

        private void BookmarkEditLabelButton_Click(object sender, RoutedEventArgs e)
        {
            Stack<Bookmarks.BookmarkItem> stack = new Stack<Bookmarks.BookmarkItem>();

            if (!(BookmarkTreeView.SelectedItem is Bookmarks.BookmarkItem item))
                return;

            stack.Push(item);
            // Walk up the tree
            while (item.Parent != null)
            {
                stack.Push(item.Parent);
                item = item.Parent;
            }


            ItemContainerGenerator gen = BookmarkTreeView.ItemContainerGenerator;
            while (stack.Count > 1)
            {
                gen = (gen.ContainerFromItem(stack.Pop()) as TreeViewItem).ItemContainerGenerator;
            }

            FrostyEditableLabel label = FindVisualChild<FrostyEditableLabel>(gen.ContainerFromItem(stack.Pop()));
            label.Text = label.Text ?? "";
            label.BeginEdit();
        }   

        private void BookmarkTreeViewItem_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            TreeViewItem item = sender as TreeViewItem;
            item.IsSelected = true;
        }

        private void BookmarkTreeView_MouseDoubleClick()
        {
            if (BookmarkTreeView.SelectedItem != null)
            {
                Bookmarks.BookmarkItem target = BookmarkTreeView.SelectedItem as Bookmarks.BookmarkItem;
                target.Target.NavigateTo(true);
            }
        }

        private void BookmarkTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            BookmarkRemoveButton.IsEnabled = BookmarkEditLabelButton.IsEnabled = BookmarkTreeView.SelectedItem != null;
        }

        private bool BookmarkFilter(Bookmarks.BookmarkItem target)
        {
            return string.IsNullOrEmpty(BookmarkFilterTextBox.Text) || target.Text.ToLower().Contains(BookmarkFilterTextBox.Text.ToLower()) || (target.Name?.ToLower().Contains(BookmarkFilterTextBox.Text.ToLower()) ?? false);
        }

        private void BookmarkFilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateBookmarkFilters();
        }

        private void ApplyBookmarkFilter(Bookmarks.BookmarkItem item)
        {
            bool self = false; // Track whether any children are visible
            foreach (Bookmarks.BookmarkItem child in item.Children)
            {
                ApplyBookmarkFilter(child);
                self = self || child.IsVisible;
            }

            bool filter = BookmarkFilter(item);
            item.IsVisible = self || filter;
            item.IsFiltered = !filter;
        }

        private int CountBookmarks(Bookmarks.BookmarkItem item, bool visibleOnly)
        {
            if (visibleOnly && !item.IsVisible)
                return 0;

            int result = 0;
            foreach (Bookmarks.BookmarkItem child in item.Children)
                result += CountBookmarks(child, visibleOnly);

            return result + (visibleOnly ? BookmarkFilter(item) ? 1 : 0 : 1);
        }

        private bool refreshing; // For some reason, BookmarkTreeView.Items.Refresh causes recursion here...
        private void UpdateBookmarkFilters()
        {
            if (refreshing)
                return;
            int visible = 0;
            int total = 0;
            if (Bookmarks.BookmarkDb.CurrentContext != null)
            {
                foreach (Bookmarks.BookmarkItem item in Bookmarks.BookmarkDb.CurrentContext.Bookmarks)
                {
                    ApplyBookmarkFilter(item);
                    total += CountBookmarks(item, false);
                    visible += CountBookmarks(item, true);
                }
            }
            refreshing = true;
            BookmarkTreeView.Items.Refresh();
            refreshing = false;
            browserSide?.RefreshBookmarks();
            bookmarksPanel?.Refresh();

            if (string.IsNullOrEmpty(BookmarkFilterTextBox.Text))
            {
                BookmarkFilterInfo.Content = "(no filter)";
            }
            else
            {
                BookmarkFilterInfo.Content = "(" + visible + " / " + total + ")";
            }
        }

        private void FrostyEditableLabel_EditEnded(object sender, EventArgs e)
        {
            UpdateBookmarkFilters();
            Bookmarks.BookmarkDb.SaveDb();
            Focus();
        }

        private static readonly SolidColorBrush NormalBrush = new SolidColorBrush(new Color { R = 140, G = 140, B = 140, A = 255 });
        private void TriggerPulseAnimation()
        {
            BookmarkTabItem.Background = NormalBrush;
            DoubleAnimation lastFadeAnimation = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromSeconds(1.0))) {FillBehavior = FillBehavior.HoldEnd};
            NormalBrush.BeginAnimation(Brush.OpacityProperty, lastFadeAnimation);
        }

        #endregion

        private void optionsMenuItem_Click(object sender, RoutedEventArgs e) => ShowOptions(null);

        private void ShowOptions(OptionsWindow.Setting start)
        {
            // the Original layout has the same Options window
            Action<FrostyDockableWindow> look = FrostyDockableWindow.Created;
            FrostyDockableWindow.Created = WindowLook.Dress;
            OptionsWindow win = new OptionsWindow { Start = start };
            FrostyDockableWindow.Created = look;
            bool hadPictures = EditorOptionsData.GetTilePictures();
            win.ShowDialog();
            ApplyAutosaveOptions();
            ApplyLayout();
            RefreshTabs();
            if (EditorOptionsData.GetTilePictures() != hadPictures)
                dataExplorer.RefreshItems();
        }

        private void MiscTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
        }

        private static T FindVisualChild<T>(DependencyObject depObj) where T : DependencyObject
        {
            if (depObj != null)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
                {
                    DependencyObject child = VisualTreeHelper.GetChild(depObj, i);
                    if (child is T dObj)
                    {
                        return dObj;
                    }

                    T childItem = FindVisualChild<T>(child);
                    if (childItem != null) return childItem;
                }
            }
            return null;
        }

        private void closeAllDocumentsMenuItem_Click(object sender, RoutedEventArgs e)
        {
            CloseTabs(tab => true);
        }

        private void BookmarkTreeView_MouseDown(object sender, MouseButtonEventArgs e) {
            // [Editor fix] the right-click menu works on the selected bookmark
            if (e.ChangedButton == MouseButton.Right)
                return;
            TreeViewItem treeItem = (TreeViewItem)BookmarkTreeView.ItemContainerGenerator.ContainerFromItem(BookmarkTreeView.SelectedItem);
            if (treeItem != null) treeItem.IsSelected = false;
        }

        /// <summary>
        /// Adds a specified project path to the list of recent projects.
        /// </summary>
        /// <param name="path">The *.fbproject path to be used.</param>
        public void AddRecentProject(string path)
        {
            // check if the collection of recent projects already contains the loaded project
            if (m_recentProjects.Contains(path))
            {
                // remove the project from the list temporarily, as this will allow for it to be moved to the top
                m_recentProjects.Remove(path);
            }

            m_recentProjects.Insert(0, path);

            if (m_recentProjects.Count > 10)
            {
                // remove the last project from the list of recent projects, accommodating for the new project
                m_recentProjects.Remove(m_recentProjects.Last());
            }

            Config.Add("RecentProjects", m_recentProjects, ConfigScope.Game);
            Config.Save();
            RefreshRecentProjects();
        }

        /// <summary>
        /// If the project is modified, asks the user if they would like to save it. This is ideal for scenarios in which the project will be automatically switched or unloaded.
        /// </summary>
        /// <param name="isSilent">An optional bool determining whether or not the save should be made silently.</param>
        /// <returns>A <see cref="MessageBoxResult"/> representing the user's choice.</returns>
        public MessageBoxResult AskIfShouldSaveProject(bool isSilent = false)
        {
            if (!SceneryEditorWindow.CommitTyped())
                return MessageBoxResult.Cancel;

            CommitTyped();

            // check if the project is modified, which determines whether or not execution should proceed
            if (!m_project.IsDirty)
            {
                return MessageBoxResult.None;
            }

            MessageBoxResult saveQuestionResult = FrostyMessageBox.Show("Do you wish to save changes to " + m_project.DisplayName + "?", "Universal Frosty Editor", MessageBoxButton.YesNoCancel);

            // check if the user wishes to save the project
            if (saveQuestionResult == MessageBoxResult.Yes)
            {
                // [Editor fix] a cancelled Save As or a failed save cancels the switch
                if (!SaveProjectWithDialog(forceSaveAs: false))
                    return MessageBoxResult.Cancel;

                // the recent list is a menu, so it's updated here on the UI thread
                AddRecentProject(m_project.Filename);
            }

            return saveQuestionResult;
        }

        /// <summary>
        /// Ensures the <see cref="recentProjectsMenuItem"/> and its associated list of recent projects in the config are up-to-date.
        /// </summary>
        public void RefreshRecentProjects()
        {
            recentProjectsMenuItem.Items.Clear();

            // check if there are no recent projects to display
            if (m_recentProjects.Count == 0)
            {
                recentProjectsMenuItem.IsEnabled = false;
                return;
            }

            MenuItem currentMenuItem;
            int projectIndex = 1;

            // create a new list containing the current recent projects and iterate over that, which avoids any "collection modified" exceptions
            foreach (string recentProject in new List<string>(m_recentProjects))
            {
                // check if the current project does not exist
                if (!File.Exists(recentProject))
                {
                    m_recentProjects.Remove(recentProject);

                    // save the modified list of recent projects to the config
                    Config.Add("RecentProjects", m_recentProjects, ConfigScope.Game);
                    Config.Save();

                    continue;
                }

                currentMenuItem = new MenuItem
                {
                    Header = string.Format("{0}: {1}...\\{2}", new object[]
                    {
                        projectIndex,
                        Path.GetPathRoot(recentProject),
                        Path.GetFileName(recentProject)
                    }),
                    Height = 22
                };

                currentMenuItem.Click += delegate (object sender, RoutedEventArgs e) {
                    // check if the recent project no longer exists
                    if (!File.Exists(recentProject))
                    {
                        FrostyMessageBox.Show("The selected project does not exist.", "Universal Frosty Editor");

                        // refresh the displayed recent projects to accommodate for the missing project
                        RefreshRecentProjects();
                        return;
                    }

                    // check if the user does not wish to load the selected recent project
                    if (AskIfShouldSaveProject() == MessageBoxResult.Cancel)
                    {
                        return;
                    }

                    // load the recent project
                    LoadProject(recentProject, false);
                };

                recentProjectsMenuItem.Items.Add(currentMenuItem);
                projectIndex++;
            }

            // check if all recent projects did not exist by checking if the quantity of projects is zero
            if (m_recentProjects.Count == 0)
            {
                // execute RefreshRecentProjects within itself to handle the lack of projects
                RefreshRecentProjects();
                return;
            }

            recentProjectsMenuItem.Items.Add(new Separator());
            recentProjectsMenuItem.Items.Add(m_clearRecentsMenuItem);
            recentProjectsMenuItem.IsEnabled = true;
        }
    }
}
