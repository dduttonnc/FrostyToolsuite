using Frosty.Controls;
using Frosty.Core.Controls;
using Frosty.Core.Controls.Editors;
using Frosty.Core.IO;
using Frosty.Core.Misc;
using FrostySdk.Attributes;
using FrostySdk.Ebx;
using FrostySdk.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Data;
using FrostySdk;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using FrostySdk.Managers.Entries;

namespace Frosty.Core.Windows
{
    public class OptionsDisplayNameToStringConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            Type valueType = value.GetType();
            var attr = valueType.GetCustomAttribute<DisplayNameAttribute>();
            if (attr != null)
                return attr.Name;
            return valueType.Name;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class FrostyLocalizationLanguageDataEditor : FrostyCustomComboDataEditor<string, string>
    {
    }

    public class FrostyCustomPathEditor : FrostyFolderPathEditor
    {
    }

    // [Fork] the Input Mod Folders list refuses Frosty's own Mods folder
    public class FrostyInputModFoldersEditor : FrostyFolderListEditor
    {
        protected override void CustomizeEditor(FrostyFolderPathControl editor, FrostyPropertyGridItemData item)
        {
            base.CustomizeEditor(editor, item);
            editor.FolderCheck = folder => ModManagerOptionsData.InputFolderProblem(folder, Config.Get("UseCustomModsDirectory", false), Config.Get("CustomModsDirectory", ""));
        }
    }

    // [Fork] the settings on this class are used by both tools; SharedConfig keeps them the same in the Mod Manager and the Editor
    public abstract class BaseOptionsData : OptionsExtension
    {
        [Category("Updates")]
        [DisplayName("Check for Updates")]
        [Description("Check GitHub for Frosty updates on startup")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool UpdateCheck { get; set; } = true;

        //[Category("Update Checking")]
        //[DisplayName("Check for Prerelease Updates")]
        //[Description("Check GitHub for Frosty Alpha and Beta updates on startup")]
        //[EbxFieldMeta(EbxFieldType.Boolean)]
        //public bool UpdateCheckPrerelease { get; set; } = false;

        [Category("Mods & ModData")]
        [DisplayName("CAS Max File Size")]
        [Description("Change the maximum size of written cas files when applying mods.\r\n\r\nHigher Values decrease system stability but ensure mod compatibility.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> MaxCasFileSize { get; set; }

        // [Fork] Off gives the old behaviour: the build only stops once the drive is full
        [Category("Mods & ModData")]
        [DisplayName("Keep Free Space on the Drive")]
        [Description("Applying mods stops when the game's drive would have less free space than this. The unfinished ModData is removed and your game files aren't changed. Big mods need several GB each. When off, Frosty only stops once the drive is full.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> MinFreeSpace { get; set; }

        [Category("Launch")]
        [DisplayName("Disable Launch Process Check")]
        [Description("Disable the functionality to check if a process is already running when trying to launch")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool DisableLaunchProcessCheck { get; set; } = false;

        [Category("Launch")]
        [DisplayName("Disable Shader Compilation At Launch")]
        [Description("Disables the shader compilation/verification done by the game at launch")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool DisableShaderCacheSymLink { get; set; } = false;

        [Category("Launch")]
        [DisplayName("Launch Game Using Steam Protocol")]
        [Description("An alternate launch method that uses the Steam Protocol for launching the game with mods")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool UseSteamProtocol { get; set; } = false;

        [Category("Logging")]
        [DisplayName("ModData Build Log")]
        [Description("Each time ModData is built, saves a file to the Logs folder next to the exe (ModDataBuild_ with the date and time) listing the superbundles, bundles and chunks the mods added or changed, by name and ID.\r\n\r\nMeant for mod authors. Diagnostic Logging covers troubleshooting. Automatic Log Cleanup deletes old files.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool PrintLog { get; set; } = false;
        
        [Category("Mods & ModData")]
        [DisplayName("Alternate SymLink Method")]
        [Description("An alternate method of creating Symbolic Links for ModData")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool UseAltSymLink { get; set; } = false;

        [Category("Launch")]
        [DisplayName("Command Line Arguments")]
        [Description("Command line arguments to run on launch.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public string CommandLineArgs { get; set; } = "";

        // [Fork] off gives the old behaviour: refuse to launch while the game is running
        [Category("Launch")]
        [DisplayName("Terminate Stuck Game")]
        [Description("If the game is still running in the background when you launch, Frosty offers to end it and launch it again, or only end it. Anything not saved in the game is lost. When off, Frosty asks whether to turn this on and end the game. Not used while Disable Launch Process Check is on.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool TerminateStuckGame { get; set; } = true;

        // [Fork] one setting for the cache window and the apply window
        [Category("Interface")]
        [DisplayName("Progress View")]
        [Description("How much the progress windows show while Frosty builds its cache and applies mods.\r\n\r\nDetailed (the default) shows a taller window with each step, how long it took, and what each CPU thread is working on. Simple shows only the current step on one line.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> ProgressView { get; set; }

        private static readonly List<string> progressViewNames = new List<string>() { "Detailed", "Simple" };

        // a method, since the options page would list a static property as a setting
        public static bool IsDetailedProgressView() => Config.Get<string>("ProgressView", "Detailed") != "Simple";

        // [Fork] color theme for Frosty's windows, applied as soon as the options are saved
        [Category("Interface")]
        [DisplayName("Theme")]
        [Description("Only changes the colors of Frosty's windows. Where things are is picked under Layout. The themes are Dark (the default), Light, Frosty, Dark Frosty, Original (the classic Frosty greys), Workbench (slate greys with a steel blue), Unreal (near-black greys with blue) or Dragon Age 1 to 4. The new theme shows as soon as the options are saved.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> Theme { get; set; }

        // [Fork] the theme for the Dragon Age Day event, the saved Theme is left alone and comes back after it
        [Category("Interface")]
        [DisplayName("Dragon Age Day Theme")]
        [Description("From December 1 to Dragon Age Day (December 4) Frosty shows this theme, then goes back to your own theme. Pick Off to keep your own theme on those days. These themes can also be picked under Theme at any time.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> DragonAgeDayTheme { get; set; }

        protected const string DragonAgeDayOff = "Off";

        // [Fork] the Editor's Unreal layout has a theme of its own, so the Original layout and the Mod Manager keep theirs
        protected static string ThemeKey => App.PluginManager?.ManagerType == PluginManagerType.Editor && EditorOptionsData.GetLayout() == EditorOptionsData.UnrealLayout ? "EditorUnrealTheme" : "Theme";

        protected static string GetTheme() => Config.Get<string>(ThemeKey, ThemeKey == "Theme" ? FrostyThemeManager.DefaultTheme : "Unreal");

        public static void ApplyTheme()
        {
            string theme = GetTheme();
            string dayTheme = Config.Get<string>("DragonAgeDayTheme", FrostyThemeManager.DragonAgeDayDefaultTheme);
            if (FrostyThemeManager.IsDragonAgeDayEvent && Array.IndexOf(FrostyThemeManager.DragonAgeDayThemes, dayTheme) >= 0)
                theme = dayTheme;
            FrostyThemeManager.Apply(theme);
        }

        // [Fork] off gives the old faint lines between list columns
        [Category("Interface")]
        [DisplayName("Column Dividers")]
        [Description("Shows a clear line between the columns in list headers, such as Title, Version and Applied in Available Mods, so they are easy to find and drag to resize a column. When off, the lines are faint like earlier versions.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ColumnDividers { get; set; } = true;

        public static void ApplyColumnDividers()
        {
            if (Application.Current != null)
                Application.Current.Resources["ColumnDividerOpacity"] = Config.Get<bool>("ColumnDividers", true) ? 1.0 : 0.0;
        }

        // [Fork] off resizes windows the way earlier versions did
        [Category("Interface")]
        [DisplayName("Smooth Window Resize")]
        [Description("Stops the ghosting (text and art shown twice or jumping) while you drag a window's left or top edge. Turn this off if a window flashes black or lags while you resize it. Dragging the right or bottom edge is not changed.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool SmoothResize { get; set; } = true;

        public static void ApplySmoothResize()
        {
            FrostyWindow.SmoothResize = Config.Get<bool>("SmoothResize", true);
        }

        // [Fork] for troubleshooting someone else's PC; off by default so normal logs stay the same
        [Category("Logging")]
        [DisplayName("Diagnostic Logging")]
        [Description("Adds extra detail to the Log tab for troubleshooting: the game's version and platform, paths, cache, plugins and settings, each mod being applied and where its data is written, how the game is launched, and how it exits.\r\n\r\nThe log with this extra detail is saved as a Diagnostics file in the Logs folder next to the exe (Tools > Open Log Folder in the Mod Manager) so it can be sent to whoever is helping. Leave it off normally.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool DiagnosticLogging { get; set; } = false;

        [Category("Logging")]
        [DisplayName("Automatic Log Cleanup")]
        [Description("Deletes log files in the Logs folder (Log, Diagnostics and ModData Build Log) that are older than the age chosen below, each time Frosty starts and when these options are saved. Only those Frosty files are deleted. On by default.\r\n\r\nWhen off, every file is kept.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool AutoLogCleanup { get; set; } = true;

        [Category("Logging")]
        [DisplayName("Delete Logs Older Than")]
        [Description("How old a log file must be before Automatic Log Cleanup deletes it.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        [DependsOn("AutoLogCleanup")]
        public CustomComboData<string, string> LogCleanupDays { get; set; }

        private static readonly List<string> logCleanupDayValues = new List<string>() { "14", "30", "60", "90" };
        private const string DefaultLogCleanupDays = "14";

        public static void ApplyLogCleanup()
        {
            if (!Config.Get<bool>("AutoLogCleanup", true))
                return;

            string days = Config.Get<string>("LogCleanupDays", DefaultLogCleanupDays);
            if (!logCleanupDayValues.Contains(days))
                days = DefaultLogCleanupDays;

            int deleted = DiagnosticLog.DeleteOldFiles(DiagnosticLog.LogsFolder, int.Parse(days));
            if (deleted > 0)
                App.Logger?.Log("Automatic Log Cleanup deleted {0} log file(s) older than {1} days.", deleted, days);
        }

        public static void ApplyDiagnosticSetting()
        {
            if (!Config.Get<bool>("DiagnosticLogging", false))
            {
                DiagnosticLog.Stop();
                return;
            }
            if (DiagnosticLog.Enabled)
                return;

            DiagnosticLog.Start(App.Logger, DiagnosticLog.LogsFolder, (App.Logger as FrostyCore.FrostyLogger)?.LogText);
            DiagnosticReport.LogProfile();
        }

        // [Fork] limits for Frosty's worker threads (cache build and applying mods)
        [Category("Performance")]
        [DisplayName("CPU Threads")]
        [Description("How many CPU threads (logical processors in Task Manager) Frosty uses when it builds its cache, applies mods and batch exports in the Editor.\r\n\r\nThe default uses all of them. Lower it if your PC gets slow or unstable while Frosty works.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> WorkerThreads { get; set; }

        [Category("Performance")]
        [DisplayName("CPU Priority")]
        [Description("Priority of that work compared with other programs. Low (the default) lets everything else go first, so the PC stays usable; the game launched afterwards is not affected.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> WorkerPriority { get; set; }

        private static readonly List<string> priorityNames = new List<string>() { "Low", "Below Normal", "Normal", "Above Normal", "High" };
        private static readonly System.Threading.ThreadPriority[] priorityValues =
        {
            System.Threading.ThreadPriority.Lowest, System.Threading.ThreadPriority.BelowNormal, System.Threading.ThreadPriority.Normal,
            System.Threading.ThreadPriority.AboveNormal, System.Threading.ThreadPriority.Highest
        };

        public static void ApplyPerformanceSettings()
        {
            if (!int.TryParse(Config.Get<string>("WorkerThreads", ""), out int threads))
                threads = WorkerPool.DefaultThreads;

            int priority = priorityNames.IndexOf(Config.Get<string>("WorkerPriority", "Low"));
            WorkerPool.Configure(threads, priorityValues[(priority < 0) ? 0 : priority]);
        }

        // the shared settings that take effect while Frosty runs; used when the other tool changed them
        public static void ApplySharedSettings()
        {
            ApplyPerformanceSettings();
            ApplyDiagnosticSetting();
            ApplyTheme();
            ApplyColumnDividers();
            ApplySmoothResize();
        }

        public override void Load()
        {
            base.Load();
            
            UpdateCheck = Config.Get<bool>("UpdateCheck", true);
            //UpdateCheckPrerelease = Config.Get<bool>("UpdateCheckPrerelease", false);

            List<string> sizes = new List<string>() { "1GB", "512MB", "256MB" };
            MaxCasFileSize = new CustomComboData<string, string>(sizes, sizes);
            MaxCasFileSize.SelectedIndex = sizes.IndexOf(Config.Get<string>("MaxCasFileSize", "1GB"));

            List<string> spaceValues = new List<string>() { "20", "10", "5", "2", "1", "0" };
            MinFreeSpace = new CustomComboData<string, string>(spaceValues, spaceValues.Select(v => v == "0" ? "Off" : v + " GB").ToList());
            MinFreeSpace.SelectedIndex = Math.Max(0, spaceValues.IndexOf(Config.Get<string>("MinFreeSpaceGB", "10")));

            DisableLaunchProcessCheck = Config.Get<bool>("DisableLaunchProcessCheck", false);
            DisableShaderCacheSymLink = Config.Get<bool>("DisableShaderCacheSymLink", false);
            UseSteamProtocol = Config.Get<bool>("UseSteamProtocol", false);
            PrintLog = Config.Get<bool>("PrintLog", false);
            UseAltSymLink = Config.Get<bool>("UseAltSymLink", false);

            CommandLineArgs = ProfilesLibrary.HasLoadedProfile ? Config.Get<string>("CommandLineArgs", "", ConfigScope.Game) : "";
            TerminateStuckGame = Config.Get<bool>("TerminateStuckGame", true);
            DiagnosticLogging = Config.Get<bool>("DiagnosticLogging", false);
            AutoLogCleanup = Config.Get<bool>("AutoLogCleanup", true);
            ColumnDividers = Config.Get<bool>("ColumnDividers", true);
            SmoothResize = Config.Get<bool>("SmoothResize", true);

            List<string> threadValues = new List<string>();
            List<string> threadNames = new List<string>();
            for (int i = 1; i <= Environment.ProcessorCount; i++)
            {
                threadValues.Add(i.ToString());
                threadNames.Add((i == WorkerPool.DefaultThreads) ? i + " (default)" : i.ToString());
            }
            WorkerThreads = new CustomComboData<string, string>(threadValues, threadNames);
            WorkerThreads.SelectedIndex = Math.Max(0, Math.Min(WorkerPool.MaxThreads, threadValues.Count) - 1);

            WorkerPriority = new CustomComboData<string, string>(priorityNames, priorityNames);
            WorkerPriority.SelectedIndex = Math.Max(0, priorityNames.IndexOf(Config.Get<string>("WorkerPriority", "Low")));

            ProgressView = new CustomComboData<string, string>(progressViewNames, progressViewNames);
            ProgressView.SelectedIndex = IsDetailedProgressView() ? 0 : 1;

            List<string> themeNames = FrostyThemeManager.ThemeNames.ToList();
            Theme = new CustomComboData<string, string>(themeNames, themeNames.Select((t, i) => FrostyThemeManager.ThemeDisplayNames[i] + ((t == FrostyThemeManager.DefaultTheme) ? " (default)" : "")).ToList());
            Theme.SelectedIndex = Math.Max(0, themeNames.IndexOf(GetTheme()));

            List<string> dayThemes = FrostyThemeManager.DragonAgeDayThemes.ToList();
            List<string> dayThemeNames = dayThemes.Select((t, i) => FrostyThemeManager.ThemeDisplayNames[themeNames.IndexOf(t)] + ((t == FrostyThemeManager.DragonAgeDayDefaultTheme) ? " (default)" : "")).ToList();
            dayThemes.Add(DragonAgeDayOff);
            dayThemeNames.Add(DragonAgeDayOff);
            DragonAgeDayTheme = new CustomComboData<string, string>(dayThemes, dayThemeNames);
            DragonAgeDayTheme.SelectedIndex = Math.Max(0, dayThemes.IndexOf(Config.Get<string>("DragonAgeDayTheme", FrostyThemeManager.DragonAgeDayDefaultTheme)));

            LogCleanupDays = new CustomComboData<string, string>(logCleanupDayValues, logCleanupDayValues.Select(d => (d == DefaultLogCleanupDays) ? d + " days (default)" : d + " days").ToList());
            int dayIndex = logCleanupDayValues.IndexOf(Config.Get<string>("LogCleanupDays", DefaultLogCleanupDays));
            LogCleanupDays.SelectedIndex = (dayIndex < 0) ? logCleanupDayValues.IndexOf(DefaultLogCleanupDays) : dayIndex;
        }

        public override void Save()
        {
            base.Save();
            
            Config.Add("UpdateCheck", UpdateCheck);
            //Config.Add("UpdateCheckPrerelease", UpdateCheckPrerelease);
            
            // [Fork] applying mods uses the Performance options; drop the old separate setting
            Config.Remove("ApplyingThreadCount");
            Config.Add("MaxCasFileSize", MaxCasFileSize.SelectedName);
            Config.Add("MinFreeSpaceGB", MinFreeSpace.SelectedValue);

            Config.Add("DisableLaunchProcessCheck", DisableLaunchProcessCheck);
            Config.Add("DisableShaderCacheSymLink", DisableShaderCacheSymLink);
            Config.Add("UseSteamProtocol", UseSteamProtocol);
            Config.Add("PrintLog", PrintLog);
            Config.Add("UseAltSymLink", UseAltSymLink);

            if (ProfilesLibrary.HasLoadedProfile)
                Config.Add("CommandLineArgs", CommandLineArgs, ConfigScope.Game);
            Config.Add("TerminateStuckGame", TerminateStuckGame);
            Config.Add("WorkerThreads", WorkerThreads.SelectedValue);
            Config.Add("WorkerPriority", WorkerPriority.SelectedValue);
            Config.Add("ProgressView", ProgressView.SelectedValue);
            Config.Add(ThemeKey, Theme.SelectedValue);
            Config.Add("DragonAgeDayTheme", DragonAgeDayTheme.SelectedValue);
            Config.Add("ColumnDividers", ColumnDividers);
            Config.Add("SmoothResize", SmoothResize);
            Config.Add("DiagnosticLogging", DiagnosticLogging);
            Config.Add("AutoLogCleanup", AutoLogCleanup);
            Config.Add("LogCleanupDays", LogCleanupDays.SelectedValue);

            ApplyPerformanceSettings();
            ApplyLogCleanup();
            ApplyDiagnosticSetting();
            ApplyTheme();
            ApplyColumnDividers();
            ApplySmoothResize();
        }
    }
    
    [DisplayName("Editor Options")]
    public class EditorOptionsData : BaseOptionsData, IPropertyGridLayout
    {
        // [Fork] the Editor's own groups first, then the groups shared with the Mod Manager in the same order as its page
        private static readonly string[][] categoryLayout =
        {
            new[] { "Editor", nameof(Language), nameof(AssetDisplayModuleInId), nameof(RememberChoice), nameof(DefaultInstallation), nameof(ShareSettings), nameof(AlwaysSaveNewestFormat), nameof(ImportFolderSubfolders), nameof(RotationsAsYawPitchRoll) },
            new[] { "Autosave", nameof(AutosaveEnabled), nameof(AutosavePeriod), nameof(AutosaveMaxSaves), nameof(CustomAutosaveDirectory) },
            new[] { "Mod Settings", nameof(ModSettingsAuthor), nameof(ExportModsNoImport) },
            new[] { "Text Editor", nameof(TextEditorTabSize), nameof(TextEditorIndentOnEnter) },
            new[] { "Export to XML", nameof(ExportTabSize), nameof(ExportWithOffsets) },
            new[] { "Discord RPC", nameof(DiscordEnabled), nameof(DiscordHideProject), nameof(DiscordHideAsset) },
            new[] { "Launch", nameof(UseSteamProtocol), nameof(DisableShaderCacheSymLink), nameof(DisableLaunchProcessCheck), nameof(TerminateStuckGame), nameof(CommandLineArgs) },
            new[] { "Mods & ModData", nameof(MinFreeSpace), nameof(MaxCasFileSize), nameof(UseAltSymLink) },
            new[] { "Logging", nameof(PrintLog), nameof(DiagnosticLogging), nameof(AutoLogCleanup), nameof(LogCleanupDays) },
            new[] { "Interface", nameof(Layout), nameof(StartWith), nameof(Snapping), nameof(TilePictures), nameof(PreviewTab), nameof(Theme), nameof(DragonAgeDayTheme), nameof(ColumnDividers), nameof(SmoothResize), nameof(ProgressView) },
            new[] { "Performance", nameof(WorkerPriority), nameof(WorkerThreads) },
            new[] { "Updates", nameof(UpdateCheck) },
        };

        public string[][] GetCategoryLayout() => categoryLayout;

        // [Fork] how the main window is laid out, changed as soon as the options are saved
        [Category("Interface")]
        [DisplayName("Layout")]
        [Description("How the Editor's main window is laid out. Original (default) is the window as it always was. Unreal has a Content Browser along the bottom, a big view of the open asset and panels you can drag to any place, into tabs or out into windows of their own on other monitors. Each layout remembers its own theme. The change shows as soon as the options are saved, and open assets stay open.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> Layout { get; set; }

        [Category("Interface")]
        [DisplayName("Start With")]
        [Description("Where the panels of the Unreal layout are when the Editor starts. The way it was left (default) brings everything back where it was when you closed the Editor. Pick one of your saved layouts to start with that one every time, with all of its windows and monitors. You save them in the Layout menu at the bottom right. A layout that gets deleted counts as the way it was left.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> StartWith { get; set; }

        [Category("Interface")]
        [DisplayName("Snap Floating Panels")]
        [Description("How panels in windows of their own line up while you drag them. Snap (default) pulls them to the edges of other panels and of the monitor, and they keep their size. Snap and match the size also gives a panel the height of the one it lands beside, or the width of the one it lands above or below. A blue outline shows where it will land. Take a panel to the edge of the monitor or between two others and they make room for it. Panels side by side also share their border when you pull it. Hold Alt to place or resize a panel freely, or Shift to match the size just this once. With Off, Windows does its own snapping.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> Snapping { get; set; }

        public const string SnapOff = "Off";
        public const string SnapOnly = "Snap";
        public const string SnapAndMatch = "Match";
        private const string SnappingKey = "EditorSnapping";
        private static readonly List<string> snappingValues = new List<string>() { SnapOff, SnapOnly, SnapAndMatch };

        public static string GetSnapping()
        {
            string snapping = Config.Get<string>(SnappingKey, SnapOnly);
            return snappingValues.Contains(snapping) ? snapping : SnapOnly;
        }

        public static void SetSnapping(string snapping) => Config.Add(SnappingKey, snapping);

        [Category("Interface")]
        [DisplayName("Pictures on the Tiles")]
        [Description("The tiles of the Content Browser show the textures themselves (default). They are read while you scroll, so turn it off when the game is on a slow drive. Only the Unreal layout has tiles.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool TilePictures { get; set; } = true;

        private const string TilePicturesKey = "EditorTilePictures";

        public static bool GetTilePictures() => Config.Get(TilePicturesKey, true);

        [Category("Interface")]
        [DisplayName("One Preview Tab")]
        [Description("Assets you open to look around share one tab, with its name in italics, so the Editor doesn't fill up with tabs. Click the pin on the tab to keep it, or middle-click an asset to open it in a tab of its own. Assets your project changes always get a normal tab. Turn it off to open every asset in a tab of its own. The Unreal layout starts with it on, the Original layout with it off.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool PreviewTab { get; set; } = GetLayout() == UnrealLayout;

        private const string PreviewTabKey = "EditorPreviewTab";

        public static bool GetPreviewTab() => Config.Get(PreviewTabKey, GetLayout() == UnrealLayout);

        // the saved arrangements of the panels. A field, since the options page would list a property as a setting
        public static Func<IEnumerable<string>> SavedLayouts = () => new string[0];

        private const string StartLayoutKey = "EditorStartLayout";

        public static string GetStartLayout() => SavedLayouts().FirstOrDefault(name => name == Config.Get<string>(StartLayoutKey, "")) ?? "";

        public static void SetStartLayout(string name)
        {
            if (string.IsNullOrEmpty(name))
                Config.Remove(StartLayoutKey);
            else
                Config.Add(StartLayoutKey, name);
        }

        public const string OriginalLayout = "Original";
        public const string UnrealLayout = "Unreal";
        private const string LayoutKey = "EditorLayout";
        private static readonly List<string> layoutValues = new List<string>() { OriginalLayout, UnrealLayout };

        public static string GetLayout()
        {
            string layout = Config.Get<string>(LayoutKey, OriginalLayout);
            return layoutValues.Contains(layout) ? layout : OriginalLayout;
        }

        public static void SetLayout(string layout) => Config.Add(LayoutKey, layout);

        public static string GetThemeOf(string layout) => layout == UnrealLayout ? Config.Get<string>("EditorUnrealTheme", "Unreal") : Config.Get<string>("Theme", FrostyThemeManager.DefaultTheme);

        // during Dragon Age Day the event theme would win at the next start, so a pick also sets the event's theme
        public static void SetTheme(string theme)
        {
            Config.Add(ThemeKey, theme);
            if (FrostyThemeManager.IsDragonAgeDayEvent)
                Config.Add("DragonAgeDayTheme", Array.IndexOf(FrostyThemeManager.DragonAgeDayThemes, theme) >= 0 ? theme : DragonAgeDayOff);
            FrostyThemeManager.Apply(theme);
        }

        public static bool OpensProjects() => CheckFileAssociation();

        public static void SetOpensProjects(bool value)
        {
            if (value)
                CreateFileAssociation();
            else
                RemoveFileAssociation();
        }

        // [Fork] off gives the old behaviour: the Editor keeps its own copy of every setting
        [Category("Editor")]
        [DisplayName("Share Settings With Mod Manager")]
        [Description("The Launch, Mods & ModData, Logging, Interface, Performance and Updates settings, the game's own page and the launch plugins use the same values as the Mod Manager, so a change in one changes both. Turn off to give the Editor its own settings again.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ShareSettings { get; set; } = true;

        // off: projects and mods are saved the way the game's usual Frosty reads them
        [Category("Editor")]
        [DisplayName("Always Save In The Newest Format")]
        [Description("Off (default): projects and mods for Dragon Age: Inquisition and Mass Effect: Andromeda are saved in the format Frosty 1.0.6 reads, so they open in the Frosty Editor and Mod Manager most people use for those games. Turn on to save every game in this Editor's newest format, as it did before. Other Frosty versions can't open those files.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool AlwaysSaveNewestFormat { get; set; } = false;

        // [Editor fix] off: Import Folder only takes the projects in the folder picked
        [Category("Editor")]
        [DisplayName("Import Folder Includes Subfolders")]
        [Description("Off (default): Import Folder only lists the projects in the folder you pick. Turn on to also list every project in its subfolders, all the way down.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ImportFolderSubfolders { get; set; } = false;

        // off: the rotation of a transform is shown as X, Y, Z angles, as Frosty 1.0.6.3 does
        [Category("Editor")]
        [DisplayName("Show Rotations As Yaw, Pitch, Roll")]
        [Description("Off (default): the rotation of a transform is shown as X, Y and Z angles, as in Frosty 1.0.6.3. Turn on to show it as Y, P, R the way this Editor did before. Applies to assets opened after the change.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool RotationsAsYawPitchRoll { get; set; } = false;

        [Category("Editor")]
        [Description("Selects which localized language files to read from the game files.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> Language { get; set; }

        [Category("Autosave")]
        [DisplayName("Custom Autosave Directory")]
        [Description("Select directory where projects will be autosaved.")]
        [Editor(typeof(FrostyCustomPathEditor))]
        [DependsOn("AutosaveEnabled")]
        public string CustomAutosaveDirectory { get; set; } = "";

        [Category("Autosave")]
        [DisplayName("Period")]
        [Description("How often to autosave the project. Value is defined in minutes.")]
        [EbxFieldMeta(EbxFieldType.Int32)]
        [DependsOn("AutosaveEnabled")]
        public int AutosavePeriod { get; set; } = 5;

        [Category("Autosave")]
        [DisplayName("Max Saves")]
        [Description("Maximum number of autosave files to generate per project.")]
        [EbxFieldMeta(EbxFieldType.Int32)]
        [DependsOn("AutosaveEnabled")]
        public int AutosaveMaxSaves { get; set; } = 10;

        [Category("Autosave")]
        [DisplayName("Enabled")]
        [Description("Enables autosaving for projects.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool AutosaveEnabled { get; set; } = true;
        
        [Category("Text Editor")]
        [DisplayName("Tab Size")]
        [Description("Size of opened tabs in the Editor.")]
        [EbxFieldMeta(EbxFieldType.Int32)]
        public int TextEditorTabSize { get; set; } = 4;

        [Category("Text Editor")]
        [DisplayName("Indent on Enter")]
        [Description("Indents text upon pressing the Enter key.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool TextEditorIndentOnEnter { get; set; } = false;

        [Category("Export to XML")]
        [DisplayName("Tab Size")]
        [Description("Tab size indentation to use for XML or YAML export and related plugins.")]
        [EbxFieldMeta(EbxFieldType.Int32)]
        public int ExportTabSize { get; set; } = 2;

        [Category("Export to XML")]
        [DisplayName("Export debug offsets")]
        [Description("Adds hexadecimal offset tags to the exported XML or YAML.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ExportWithOffsets { get; set; } = false;

        [Category("Discord RPC")]
        [DisplayName("Hide Project Name")]
        [Description("Hides project name when rich presence for Discord is turned on.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        [DependsOn("DiscordEnabled")]
        public bool DiscordHideProject { get; set; } = false;

        [Category("Discord RPC")]
        [DisplayName("Hide Opened Asset")]
        [Description("Hides opened asset name when rich presence for Discord is turned on.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        [DependsOn("DiscordEnabled")]
        public bool DiscordHideAsset { get; set; } = false;

        [Category("Discord RPC")]
        [DisplayName("Enabled")]
        [Description("Turns on rich presence for Discord.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool DiscordEnabled { get; set; } = false;

        [Category("Mod Settings")]
        [DisplayName("Default Author")]
        [Description("Sets the default author for a mod.")]
        [EbxFieldMeta(EbxFieldType.String)]
        public string ModSettingsAuthor { get; set; } = "";

        // [Editor fix] off gives the old behaviour: exported mods can be imported again
        [Category("Mod Settings")]
        [DisplayName("Don't Let This Editor Import My Mods")]
        [Description("Sets how the \"Don't let this Editor import this mod\" box starts each time you export a mod. Off (default): not ticked. On: ticked, and you can still untick it for a single mod.\r\n\r\nA mod exported with the box ticked can NEVER be imported or opened in this Editor again, by anyone, you included. That can't be undone, so keep your project files. The mod works as normal in the Mod Manager and in the game. It is a request that this Editor follows, not a lock: other programs can still open the mod.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ExportModsNoImport { get; set; } = false;

        [Category("Editor")]
        [DisplayName("Display Module in Class Id")]
        [Description("Determines whether a class's default Id, when viewed in the property grid, is prepended with the module name of that class.\r\n\r\nTrue: Entity.MathEntityData\r\nFalse: MathEntityData")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool AssetDisplayModuleInId { get; set; } = true;

        [Category("Editor")]
        [DisplayName("Remember Profile Choice")]
        [Description("If true, the last chosen profile will be automatically loaded when starting the Editor.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool RememberChoice { get; set; } = false;

        [Category("Editor")]
        [DisplayName("Open .fbproject Files With This Editor")]
        [Description("On: double-clicking a .fbproject file in Windows opens it in this Editor. Windows may ask once the first time: pick this Editor and Always. When you open Options, the box shows what Windows does right now, so it is clear if another program or another copy of Frosty took the files over. Turn off to let Windows ask which program to use.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool DefaultInstallation { get; set; } = false;

        public override void Load()
        {
            base.Load();
            
            if (ProfilesLibrary.HasLoadedProfile)
            {
                List<string> langs = GetLocalizedLanguages();
                Language = new CustomComboData<string, string>(langs, langs) { SelectedIndex = langs.IndexOf(Config.Get<string>("Language", "English", ConfigScope.Game)) };
            }
            else
            {
                List<string> emptyLangs = new List<string>();
                Language = new CustomComboData<string, string>(emptyLangs, emptyLangs);
            }

            Layout = new CustomComboData<string, string>(layoutValues, layoutValues.Select(name => name == OriginalLayout ? name + " (default)" : name).ToList());
            Layout.SelectedIndex = layoutValues.IndexOf(GetLayout());

            List<string> starts = new[] { "" }.Concat(SavedLayouts()).ToList();
            StartWith = new CustomComboData<string, string>(starts, starts.Select(name => name == "" ? "The way it was left (default)" : name).ToList());
            StartWith.SelectedIndex = starts.IndexOf(GetStartLayout());

            Snapping = new CustomComboData<string, string>(snappingValues, new List<string>() { "Off", "Snap (default)", "Snap and match the size" });
            Snapping.SelectedIndex = snappingValues.IndexOf(GetSnapping());
            TilePictures = GetTilePictures();
            PreviewTab = GetPreviewTab();

            AutosaveEnabled = Config.Get<bool>("AutosaveEnabled", true);
            AutosavePeriod = Config.Get<int>("AutosavePeriod", 5);
            AutosaveMaxSaves = Config.Get<int>("AutosaveMaxCount", 10);
            CustomAutosaveDirectory = Config.Get<string>("CustomAutosaveDirectory", "");

            TextEditorTabSize = Config.Get<int>("TextEditorTabSize", 4);
            TextEditorIndentOnEnter = Config.Get<bool>("TextEditorIndentOnEnter", false);

            DiscordEnabled = Config.Get<bool>("DiscordRPCEnabled", false);
            DiscordHideProject = Config.Get<bool>("DiscordRPCHideProject", false);
            DiscordHideAsset = Config.Get<bool>("DiscordRPCHideAsset", false);
            ModSettingsAuthor = Config.Get<string>("ModAuthor", "");
            ExportModsNoImport = Config.Get<bool>(FrostyModWriter.NoImportKey, false);

            ExportTabSize = Config.Get<int>("ExportTabSize", 2);
            ExportWithOffsets = Config.Get<bool>("ExportWithOffsets", false);

            AssetDisplayModuleInId = Config.Get<bool>("DisplayModuleInId", false);
            RememberChoice = Config.Get<bool>("UseDefaultProfile2", false);
            ShareSettings = Config.Get<bool>(SharedConfig.ShareKey, true);
            AlwaysSaveNewestFormat = Config.Get<bool>(SaveFormat.AlwaysNewestKey, false);
            ImportFolderSubfolders = Config.Get<bool>("ImportFolderSubfolders", false);
            RotationsAsYawPitchRoll = Config.Get<bool>(RotationStyle.YawPitchRollKey, false);

            // asks Windows instead of loading from config
            DefaultInstallation = CheckFileAssociation();
            wasDefaultInstallation = DefaultInstallation;
        }

        public override void Save()
        {
            // only a pick is kept, else each layout goes on with its own default
            if (PreviewTab != GetPreviewTab())
                Config.Add(PreviewTabKey, PreviewTab);

            // a theme picked together with the layout goes to the new layout, else each keeps its own
            bool isOtherTheme = Theme.SelectedValue != GetTheme();
            if (Layout.SelectedValue != GetLayout())
            {
                if (!isOtherTheme)
                    Config.Add(ThemeKey, Theme.SelectedValue);
                SetLayout(Layout.SelectedValue);
                if (!isOtherTheme)
                    Theme.SelectedIndex = Math.Max(0, Theme.Values.IndexOf(GetTheme()));
            }
            base.Save();
            
            SetStartLayout(StartWith.SelectedValue);
            SetSnapping(Snapping.SelectedValue);
            Config.Add(TilePicturesKey, TilePictures);
            Config.Add("AutosaveEnabled", AutosaveEnabled);
            Config.Add("AutosavePeriod", AutosavePeriod);
            Config.Add("AutosaveMaxCount", AutosaveMaxSaves);
            Config.Add("CustomAutosaveDirectory", CustomAutosaveDirectory);

            Config.Add("TextEditorTabSize", TextEditorTabSize);
            Config.Add("TextEditorIndentOnEnter", TextEditorIndentOnEnter);

            Config.Add("DiscordRPCEnabled", DiscordEnabled);
            Config.Add("DiscordRPCHideProject", DiscordHideProject);
            Config.Add("DiscordRPCHideAsset", DiscordHideAsset);
            Config.Add("ModAuthor", ModSettingsAuthor);
            Config.Add(FrostyModWriter.NoImportKey, ExportModsNoImport);

            Config.Add("ExportTabSize", ExportTabSize);
            Config.Add("ExportWithOffsets", ExportWithOffsets);

            Config.Add("DisplayModuleInId", AssetDisplayModuleInId);
            Config.Add("UseDefaultProfile2", RememberChoice);
            Config.Add(SharedConfig.ShareKey, ShareSettings);
            Config.Add(SaveFormat.AlwaysNewestKey, AlwaysSaveNewestFormat);
            Config.Add("ImportFolderSubfolders", ImportFolderSubfolders);
            Config.Add(RotationStyle.YawPitchRollKey, RotationsAsYawPitchRoll);

            if (RememberChoice)
                Config.Add("DefaultProfile2", ProfilesLibrary.ProfileName);
            else
                Config.Remove("DefaultProfile2");

            Config.Add("Language", Language.SelectedName, ConfigScope.Game);

            Config.Save();

            LocalizedStringDatabase.Current.Initialize();

            // [Editor fix] the association is only touched when the box was changed
            if (DefaultInstallation != wasDefaultInstallation)
            {
                wasDefaultInstallation = DefaultInstallation;
                if (DefaultInstallation)
                    CreateFileAssociation();
                else
                    RemoveFileAssociation();
            }
        }

        private const string ProjectExtension = ".fbproject";
        private const string ProjectProgId = "frostyproject";
        private const string ClassesKey = "Software\\Classes\\";
        private bool wasDefaultInstallation;

        private static void CreateFileAssociation()
        {
            string OpenWith = Assembly.GetEntryAssembly().Location;
            string FileDescription = "Frosty Project";
            string FileIcon = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Icons", "fbproject.ico");

            try
            {
                using (RegistryKey BaseKey = Registry.CurrentUser.CreateSubKey(ClassesKey + ProjectExtension))
                    BaseKey.SetValue("", ProjectProgId);

                using (RegistryKey OpenMethod = Registry.CurrentUser.CreateSubKey(ClassesKey + ProjectProgId))
                {
                    OpenMethod.SetValue("", FileDescription);
                    OpenMethod.CreateSubKey("DefaultIcon").SetValue("", File.Exists(FileIcon) ? "\"" + FileIcon + "\"" : "\"" + OpenWith + "\",0");
                    using (RegistryKey Shell = OpenMethod.CreateSubKey("shell"))
                    {
                        Shell.CreateSubKey("edit").CreateSubKey("command").SetValue("", "\"" + OpenWith + "\"" + " \"%1\"");
                        Shell.CreateSubKey("open").CreateSubKey("command").SetValue("", "\"" + OpenWith + "\"" + " \"%1\"");
                    }
                }

                ClearExplorerChoice();
            }
            catch (Exception ex)
            {
                App.Logger.LogError("Could not make this Editor the one that opens .fbproject files: {0}", ex.Message);
            }

            if (CheckFileAssociation())
                return;

            if (WineSupport.IsWine)
                App.Logger.LogWarning("Wine can't open .fbproject files with this Editor by itself. Set it as their program in your Linux desktop instead.");
            else // shown after saving, since the pages can reload while a box is open
                Application.Current.Dispatcher.BeginInvoke(new Action(() => FrostyMessageBox.Show("Windows didn't let this Editor take over .fbproject files, so that part is up to you.\n\nRight-click a .fbproject file, pick Open with > Choose another app, pick this Editor and then Always:\n\n" + OpenWith, "Universal Frosty Editor")));
        }

        private static void RemoveFileAssociation()
        {
            try
            {
                bool opensHere = CheckFileAssociation();
                using (RegistryKey BaseKey = Registry.CurrentUser.OpenSubKey(ClassesKey + ProjectExtension, true))
                {
                    // the second name is the one Windows makes when the Editor was picked with Open with
                    foreach (string progId in new[] { ProjectProgId, "fbproject_auto_file" })
                    {
                        // another copy of Frosty may have set the same names to itself since
                        if (!CommandIsThisEditor(ReadOpenCommand(progId)))
                            continue;

                        Registry.CurrentUser.DeleteSubKeyTree(ClassesKey + progId, false);
                        if (BaseKey?.GetValue("") as string == progId)
                            BaseKey.DeleteValue("", false);
                    }
                }

                if (opensHere)
                    ClearExplorerChoice();
                if (CheckFileAssociation())
                    App.Logger.LogWarning("Windows still opens .fbproject files with this Editor. To change it, right-click one and use Open with > Choose another app > Always.");
            }
            catch (Exception ex)
            {
                App.Logger.LogError("Could not stop this Editor from opening .fbproject files: {0}", ex.Message);
            }
        }

        // the program picked in Windows itself (Open with > Always) and the last one used both win over the association
        private static void ClearExplorerChoice()
        {
            using (RegistryKey Choices = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\" + ProjectExtension, true))
            {
                foreach (string name in new[] { "UserChoice", "UserChoiceLatest\\ProgId", "UserChoiceLatest", "OpenWithList" })
                {
                    try
                    {
                        Choices?.DeleteSubKey(name, false);
                    }
                    catch (Exception ex)
                    {
                        App.Logger.LogWarning("Windows kept its {0} setting for .fbproject files: {1}", name, ex.Message);
                    }
                }
            }

            // tell Explorer the association changed
            SHChangeNotify(0x08000000, 0x1000, IntPtr.Zero, IntPtr.Zero);
        }

        // [Editor fix] asks Windows which program opens the files, so a program picked in Windows counts too
        private static bool CheckFileAssociation()
        {
            try
            {
                StringBuilder command = new StringBuilder(4096);
                uint length = (uint)command.Capacity;
                return AssocQueryString(0, 1, ProjectExtension, "open", command, ref length) == 0 && CommandIsThisEditor(command.ToString());
            }
            catch
            {
                return false;
            }
        }

        private static string ReadOpenCommand(string progId)
        {
            using (RegistryKey command = Registry.CurrentUser.OpenSubKey(ClassesKey + progId + "\\shell\\open\\command"))
                return command?.GetValue("") as string;
        }

        private static bool CommandIsThisEditor(string command)
        {
            return command != null && command.IndexOf(Assembly.GetEntryAssembly().Location, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public override bool Validate()
        {
            if (!ExportModsNoImport || Config.Get<bool>(FrostyModWriter.NoImportKey, false))
                return true;

            return FrostyMessageBox.Show("You are turning on \"Don't Let This Editor Import My Mods\".\r\n\r\nMods you export from now on can NEVER be imported or opened in the Universal Frosty Editor again, not even by you. If you lose your project file, you can't get it back from the mod.\r\n\r\nYou can still untick the box for a single mod in the Export Mod window. Turning this option off later doesn't change the mods you already exported.\r\n\r\nTurn it on? No takes you back to the options without saving.", "Universal Frosty Editor", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        }
        
        [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(uint flags, int str, string assoc, string extra, StringBuilder result, ref uint length);

        private List<string> GetLocalizedLanguages()
        {
            List<string> languages = new List<string>();
            foreach (EbxAssetEntry entry in App.AssetManager.EnumerateEbx("LocalizationAsset"))
            {
                // read master localization asset
                dynamic localizationAsset = App.AssetManager.GetEbx(entry).RootObject;

                // iterate through localized texts
                foreach (PointerRef pointer in localizationAsset.LocalizedTexts)
                {
                    EbxAssetEntry textEntry = App.AssetManager.GetEbxEntry(pointer.External.FileGuid);
                    if (textEntry == null)
                        continue;

                    // read localized text asset
                    dynamic localizedText = App.AssetManager.GetEbx(textEntry).RootObject;

                    string lang = localizedText.Language.ToString();
                    lang = lang.Replace("LanguageFormat_", "");

                    languages.Add(lang);
                }
            }

            if (languages.Count == 0)
                languages.Add("English");

            return languages;
        }
    }

    [DisplayName("Mod Manager Options")]
    public class ModManagerOptionsData : BaseOptionsData, IPropertyGridLayout
    {
        // [Fork] groups and order shown on this page; settings keep their config keys
        private static readonly string[][] categoryLayout =
        {
            new[] { "Launch", nameof(UseSteamProtocol), nameof(DisableShaderCacheSymLink), nameof(DisableLaunchProcessCheck), nameof(TerminateStuckGame), nameof(PostLaunchBehavior), nameof(CommandLineArgs) },
            new[] { "Mods & ModData", nameof(ConfirmStopApply), nameof(WarnModConflicts), nameof(ReportOtherGameVersions), nameof(ShowWarningsAgain), nameof(MinFreeSpace), nameof(MaxCasFileSize), nameof(UseAltSymLink) },
            new[] { "Mods & ModData/Mod Folders", nameof(UseCustomModsDirectory), nameof(CustomModsDirectory), nameof(InputModFolders), nameof(InputDuplicates), nameof(KeepDrawerOpen) },
            new[] { "Logging", nameof(PrintLog), nameof(DiagnosticLogging), nameof(AutoLogCleanup), nameof(LogCleanupDays) },
            new[] { "Theme", nameof(Layout), nameof(Theme), nameof(Gamma), nameof(IconSet), nameof(FontSize), nameof(ColumnDividers), nameof(CenterPaneArt) },
            new[] { "Dragon Age Day", nameof(DragonAgeDayTheme), nameof(DragonAgeDaySplash) },
            new[] { "Main Window", nameof(FloatingPanes), nameof(MovePanesTogether), nameof(ToolbarTools), nameof(ShortcutButton), nameof(LogWrap), nameof(SmoothResize) },
            new[] { "Main Window/Mod Lists", nameof(ModTooltips), nameof(FollowSelection), nameof(HighlightNewMods), nameof(FilterAsYouType), nameof(RootDescriptionGroup), nameof(RootDescriptionGroupLast), nameof(ManualCategories) },
            new[] { "Startup and Loading", nameof(RememberChoice), nameof(SingleInstance), nameof(ProfileView), nameof(ProgressView) },
            new[] { "Performance", nameof(WorkerPriority), nameof(WorkerThreads) },
            new[] { "Updates", nameof(UpdateCheck) },
        };

        public string[][] GetCategoryLayout() => categoryLayout;

        [Category("Interface")]
        [DisplayName("Remember Profile Choice")]
        [Description("If true, the last chosen profile will be automatically loaded when starting the Mod Manager. Hold Shift while the Mod Manager starts to pick another game.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool RememberChoice { get; set; } = false;

        // [Fork] off gives the old behaviour: the X stops applying mods without asking
        [Category("Mods & ModData")]
        [DisplayName("Ask Before Stopping an Apply")]
        [Description("Clicking the X (or pressing Esc) while mods are being applied asks before it stops, once ModData is being rewritten. Turn off to stop straight away.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ConfirmStopApply { get; set; } = true;

        // [Fork] off gives the old behaviour: conflicts are only written to the log
        [Category("Mods & ModData")]
        [DisplayName("Warn About Mod Conflicts")]
        [Description("Shows a box when you launch, build ModData or apply a mod and two applied mods change the same meshes or textures, with the winner replacing only part of the other. Turn mods off or ignore the conflict there. Conflicts are always written to the log.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool WarnModConflicts { get; set; } = true;

        // [Fork] on gives the old behaviour: the Installation Report opens for these mods
        [Category("Mods & ModData")]
        [DisplayName("Report Mods Made for Another Game Version")]
        [Description("When you add a mod made for a different version of the game, the Installation Report opens to say so. When off (the default), the mod installs without the report. Either way it keeps the yellow warning triangle, and its description shows which game version it was made for.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ReportOtherGameVersions { get; set; } = false;

        // [Fork] the way back for "Don't warn me again for this game"
        [Category("Mods & ModData")]
        [DisplayName("Show Turned Off Warnings Again")]
        [Description("Tick and save to bring back every warning you turned off with \"Don't warn me again for this game\": the Untested game, anti-cheat, custom swap library and Mirror's Edge Catalyst offline fix warnings, for every game. Also brings back the Delete Everywhere warning and report.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ShowWarningsAgain { get; set; } = false;

        // keys the Mod Manager keeps the turned off warnings in, one list of profiles each
        public static readonly string[] TurnedOffWarningKeys = { "NoWarnUntested", "NoWarnAntiCheat", "NoWarnSwapLibrary", "NoWarnMecOfflineFix", "NoWarnHairLods", "NoWarnDeleteEverywhere", "NoDeleteEverywhereReport" };

        // [Fork] off gives the old behaviour: any number of Mod Managers can run
        [Category("Interface")]
        [DisplayName("Single Instance")]
        [Description("Only one Universal Frosty Mod Manager runs at a time. Starting a second one asks whether to end the one already running. Desktop shortcuts still launch while Frosty is open. Turn off to run several at once.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool SingleInstance { get; set; } = true;

        // [Fork] 'Don't show this again' on the window turns this off
        [Category("Interface")]
        [DisplayName("Dragon Age Day Window")]
        [Description("From December 1 to Dragon Age Day (December 4) Frosty opens with a window that counts down to the day. Turn off to never show it.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool DragonAgeDaySplash { get; set; } = true;

        // [Fork] Minimize is what the Mod Manager always did after a launch
        [Category("Launch")]
        [DisplayName("Post Launch Behavior")]
        [Description("What Frosty does after it launches a game. Desktop shortcuts aren't affected.")]
        [ChoiceDescriptions(
            "Minimize: the window minimizes to the taskbar.",
            "Do Nothing: the window stays open as it is.",
            "Terminate: Frosty closes. When Launch Platform, Diagnostic Logging or Dead Space still need it, it stays hidden and closes after the game does.",
            "Minimize to System Tray: Frosty hides to an icon by the clock. Double-click the icon to bring Frosty back, or right-click it for a menu.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> PostLaunchBehavior { get; set; }

        public const string PostLaunchMinimize = "Minimize";
        public const string PostLaunchNothing = "Nothing";
        public const string PostLaunchTerminate = "Terminate";
        public const string PostLaunchTray = "Tray";

        private static readonly List<string> postLaunchValues = new List<string>() { PostLaunchMinimize, PostLaunchNothing, PostLaunchTerminate, PostLaunchTray };
        private static readonly List<string> postLaunchNames = new List<string>() { "Minimize (default)", "Do Nothing", "Terminate", "Minimize to System Tray" };

        public static string GetPostLaunchBehavior()
        {
            string value = Config.Get<string>("PostLaunchBehavior", PostLaunchMinimize);
            return postLaunchValues.Contains(value) ? value : PostLaunchMinimize;
        }

        [Category("Mods & ModData")]
        [DisplayName("Enable Custom Mods Directory")]
        [Description("Enables custom directory to load mods from.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool UseCustomModsDirectory { get; set; } = false;

        [Category("Mods & ModData")]
        [DisplayName("Custom Mods Directory")]
        [Description("Select directory to load mods from upon startup.")]
        [Editor(typeof(FrostyCustomPathEditor))]
        [DependsOn("UseCustomModsDirectory")]
        public string CustomModsDirectory { get; set; } = "";

        // [Fork] read by the Mod Manager's Not Installed category
        [Category("Mods & ModData")]
        [DisplayName("Input Mod Folders (experimental)")]
        [Description("Folders where you keep mods you've downloaded, like your Downloads folder. Their mods and .zip, .7z and .rar files for this game that aren't installed yet show in a Not Installed category at the bottom of Available Mods. Double-click one, or right-click it and pick Install, to install it.\r\n\r\nThe folders (and the folders in them) are read in the background after Frosty opens, so it never waits for them. Only new or changed files are opened again. The category starts folded each time.\r\n\r\nThe folder button opens the folder list, where you can add, change, remove and reorder folders. The list is in priority order, top first: when the same mod is in more than one folder, the copy in the higher folder is the one shown. The X removes them all. Empty turns it off.")]
        [Editor(typeof(FrostyInputModFoldersEditor))]
        public string InputModFolders { get; set; } = "";

        // [Fork] read by the Mod Manager's Not Installed category
        [Category("Mods & ModData")]
        [DisplayName("Duplicate Mods in Input Folders")]
        [Description("What Not Installed shows when the same mod is in your Input Mod Folders more than once, like a .zip you downloaded and the mod you unpacked from it. Copies count as the same mod when their file name, title and version match, so another version is always listed. A number your browser adds to a repeated download, like Mod (2).fbmod, is ignored, and the newest file is the one shown.\r\n\r\nAfter that, when copies are still left in more than one folder, the one in the folder higher in the Input Mod Folders list is shown.")]
        [ChoiceDescriptions(
            "Show Duplicates: every copy is listed.",
            "Only Show Archived Mods: a loose .fbmod or .daimod is hidden when a .zip, .7z or .rar holds the same mod.",
            "Only Show Unarchived Mods: a .zip, .7z or .rar is hidden when every mod in it is also there as a loose .fbmod or .daimod.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> InputDuplicates { get; set; }

        private static readonly List<string> inputDuplicatesValues = new List<string>() { "All", "Archived", "Unarchived" };
        private static readonly List<string> inputDuplicatesNames = new List<string>() { "Show Duplicates", "Only Show Archived Mods", "Only Show Unarchived Mods (default)" };

        // [Fork] read by the Mod Manager's Not Installed drawer
        [Category("Mods & ModData")]
        [DisplayName("Keep Not Installed Drawer Open")]
        [Description("Keeps the Not Installed drawer open all the time, so the mods in your Input Mod Folders are always shown beside Available Mods. The drawer's X button is hidden while this is on.\r\n\r\nOff (the default): right-click a Not Installed mod or the Not Installed category and pick Open in Drawer to open it when you want it.")]
        public bool KeepDrawerOpen { get; set; } = false;

        // [Fork] Simple brings back the icon grid the Load Profile window had before
        [Category("Interface")]
        [DisplayName("Load Profile View")]
        [Description("How the Load Profile window shows your games.\r\n\r\nDetailed (the default) lists one game per row with its icon, name, platform and folder. Simple shows only the game icons, like earlier versions, with the selected game's name at the top. Takes effect the next time the Load Profile window opens (File > Select Game). That window's View dropdown changes it too.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> ProfileView { get; set; }

        private static readonly List<string> profileViewNames = new List<string>() { "Detailed", "Simple" };

        public static bool IsDetailedProfileView() => Config.Get<string>("ProfileView", "Detailed") != "Simple";

        // [Fork] hover tooltips on the mod lists; read by the Mod Manager through the ModTooltipsEnabled resource
        [Category("Interface")]
        [DisplayName("Mod Description Tooltips")]
        [Description("Shows a mod's file name and the first few lines of its description when the mouse rests on it in the Available Mods or Applied Mods list. Turn it off if the pop-ups get in the way.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ModTooltips { get; set; } = true;

        // [Fork] read by the Mod Manager when the Applied Mods selection changes
        [Category("Interface")]
        [DisplayName("Find Applied Mods in Available Mods")]
        [Description("Clicking a mod in Applied Mods also selects it in Available Mods, opening its category and scrolling to it. Mods hidden by the Filter box are skipped. On by default.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool FollowSelection { get; set; } = true;

        // [Fork] read by the Mod Manager's category headers
        [Category("Interface")]
        [DisplayName("Highlight New Mods")]
        [Description("A category holding a mod you just installed shows in bold with a * after its count, like Armor (7*), until you click or apply that mod. Categories it sits in are highlighted too, so you can follow it down. Clear New next to the Filter box clears them all. On by default.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool HighlightNewMods { get; set; } = true;

        // [Fork] read by the Mod Manager's Filter box; off gives the old Enter to filter
        [Category("Interface")]
        [DisplayName("Filter As You Type")]
        [Description("The Available Mods list is filtered while you type in the Filter box. Esc clears it. Turn off to filter only when you press Enter, as before. On by default.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool FilterAsYouType { get; set; } = true;

        // [DAV fix] read by the Mod Manager's Available Mods grouping
        [Category("Interface")]
        [DisplayName("Needs Custom Swap Library Group")]
        [Description("Veilguard mods that change the root description file are also listed together in their own group at the top of Available Mods, and stay in their categories too. Each works on its own, but two or more together need a custom swap library, or bodies can turn invisible in game. The group only shows when two or more mods like this are installed. Right-click it to rename it. Turn off to hide the group. On by default.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool RootDescriptionGroup { get; set; } = true;

        // [DAV fix] off keeps the group at the top
        [Category("Interface")]
        [DisplayName("Swap Library Group at the Bottom")]
        [Description("Moves the group with your Veilguard swap mods (Swap Mods or Needs Custom Swap Library) from the top of Available Mods to the very bottom, below every other category. Your load order stays the same. Off by default.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        [DependsOn("RootDescriptionGroup")]
        public bool RootDescriptionGroupLast { get; set; } = false;

        public static void ApplyModTooltips()
        {
            if (Application.Current != null)
                Application.Current.Resources["ModTooltipsEnabled"] = Config.Get<bool>("ModTooltips", true);
        }

        // [Fork] the player's own groups in Available Mods; read by the Mod Manager's list
        [Category("Interface")]
        [DisplayName("Manual Mod Categories")]
        [Description("Groups the Available Mods list by categories you make yourself instead of the ones the mod authors set. It starts from the authors' categories. Right-click a mod to move it, right-click a category to rename or delete it, or drag mods onto a category. Saved per game. When off, the authors' categories are used and yours are kept for later.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ManualCategories { get; set; } = false;

        // [Fork] off gives the old toolbar; the same tools stay in the Tools menu
        [Category("Interface")]
        [DisplayName("Build and Advanced Buttons")]
        [Description("Shows the Build/Rebuild ModData and Advanced buttons next to Launch. When off, only the Pack box and Launch are on the toolbar, and the same tools are still in the Tools menu.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ToolbarTools { get; set; } = true;

        public static void ApplyToolbarTools()
        {
            if (Application.Current != null)
                Application.Current.Resources["ToolbarToolsVisibility"] = Config.Get<bool>("ToolbarTools", true) ? Visibility.Visible : Visibility.Collapsed;
        }

        // [Fork] off hides the toolbar button; Tools > Create Desktop Shortcut stays
        [Category("Interface")]
        [DisplayName("Desktop Shortcut Button")]
        [Description("Shows the Create Desktop Shortcut button next to Advanced. When off, it's still in the Tools menu.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ShortcutButton { get; set; } = true;

        public static void ApplyShortcutButton()
        {
            if (Application.Current != null)
                Application.Current.Resources["ShortcutButtonVisibility"] = Config.Get<bool>("ShortcutButton", true) ? Visibility.Visible : Visibility.Collapsed;
        }

        // [Fork] the Dragon Age Day themes' pane art in the middle instead of the corner
        [Category("Interface")]
        [DisplayName("Center Pane Art")]
        [Description("Shows the art of the Dragon Age themes in the middle of the Available Mods and Applied Mods panes instead of the bottom right corner. Changes as soon as the options are saved.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool CenterPaneArt { get; set; } = false;

        public static void ApplyPaneArt()
        {
            if (Application.Current == null)
                return;

            bool center = Config.Get<bool>("CenterPaneArt", false);
            Application.Current.Resources["PaneDecoCornerVisibility"] = center ? Visibility.Collapsed : Visibility.Visible;
            Application.Current.Resources["PaneDecoCenterVisibility"] = center ? Visibility.Visible : Visibility.Collapsed;
        }

        // [Fork] Original gives the icons Frosty had before
        [Category("Interface")]
        [DisplayName("Icons")]
        [Description("The icons on the Mod Manager's buttons, menus and title bars. Changes as soon as the options are saved.")]
        [ChoiceDescriptions(
            "Lucide: line icons from the Lucide set, the same style as the Build ModData and Advanced buttons.",
            "Tabler: thinner line icons from the Tabler set.",
            "Phosphor: bold line icons from the Phosphor set.",
            "Material: solid, rounded icons from Google's Material set.",
            "Ionicons: solid icons with sharp corners from the Ionicons set.",
            "Original: the Windows icons Frosty used before.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> IconSet { get; set; }

        public static void ApplyIconSet()
        {
            FrostyIconSet.Apply(Config.Get<string>("IconSet", FrostyIconSet.Default));
        }

        // [Fork] 100% is the size Frosty always had
        [Category("Interface")]
        [DisplayName("Font Size")]
        [Description("Makes the text in every Mod Manager window larger or smaller. Buttons, lists and icons grow with it so nothing gets cut off. 100% is the normal size. Changes as soon as the options are saved.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> FontSize { get; set; }

        private const string DefaultFontSize = "100";
        private static readonly List<string> fontSizeValues = new List<string>() { "70", "80", "90", "100", "110", "125", "150", "175", "200" };

        public static void ApplyFontSize()
        {
            string value = Config.Get<string>("FontSize", DefaultFontSize);
            if (!fontSizeValues.Contains(value))
                value = DefaultFontSize;
            FrostyFontScale.Apply(int.Parse(value) / 100.0);
        }

        // [Fork] the windows follow while the slider moves, see OptionsWindow.FollowGamma
        [Category("Interface")]
        [DisplayName("Gamma")]
        [Description("Changes the brightness of Frosty's windows, for monitors where the shades of a theme are hard to tell apart. Higher is lighter, lower is darker, and 1.00 is the theme's own colors. Works with every theme and layout. Mod pictures keep their colors.")]
        [EbxFieldMeta(EbxFieldType.Float64)]
        [Editor(typeof(FrostyGammaEditor))]
        public double Gamma { get; set; } = 1;

        private static double GetGamma()
        {
            double value = Config.Get<double>("Gamma", 1);
            return value >= FrostyThemeManager.MinGamma && value <= FrostyThemeManager.MaxGamma ? value : 1;
        }

        public static void ApplyGamma() => FrostyThemeManager.SetGamma(GetGamma());

        // [Fork] off gives the old Log tab: one line per entry with a scroll bar along the bottom
        [Category("Interface")]
        [DisplayName("Wrap Log Text")]
        [Description("Long lines in the Log tab wrap to the width of the panel. When off, each entry stays on one line and the tab scrolls sideways, like earlier versions.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool LogWrap { get; set; } = true;

        public static void ApplyLogWrap()
        {
            if (Application.Current == null)
                return;

            bool wrap = Config.Get<bool>("LogWrap", true);
            Application.Current.Resources["LogTextWrapping"] = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
            Application.Current.Resources["LogScrollBar"] = wrap ? System.Windows.Controls.ScrollBarVisibility.Disabled : System.Windows.Controls.ScrollBarVisibility.Auto;
        }

        // [Fork] UIv1 is the usual window and UIv2 the Defunct one, the saved names stay as they were; the Mod Manager switches when Options closes
        [Category("Interface")]
        [DisplayName("Layout")]
        [Description("How the Mod Manager's main window is laid out. Every layout does the same things. The change shows when Options closes, and Modern Frosty can be picked again at any time.")]
        [ChoiceDescriptions(
            "Original: the look Frosty had before the themes, with every newer feature. It has its own colors, so themes can't be used with it. Your theme comes back when you pick another layout.",
            "Modern Frosty: the usual layout, with Available Mods on the left and Applied Mods on the right.",
            "Workbench: a plain working layout with two tables, your mods on the left and the load order on the right, and the details under the load order. Everything is a click away in one toolbar. It remembers a theme of its own and starts with the Workbench theme.",
            "Unreal: a dark working layout in the style of Unreal Engine 5. The load order is on top, your mods are below it as pictures or as a list, and the details and the log stay open on the right. It remembers a theme of its own and starts with the Unreal theme.",
            "Defunct: the old experimental layout, with a header for the game and pack, the Mod Collection with its categories on the left, the selected pack on the right, and pages for Plugins and the Log.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> Layout { get; set; }

        public const string OriginalLayout = "Original";
        private const string DefaultLayout = "UIv1";
        public const string WorkbenchLayout = "Workbench";
        public const string UnrealLayout = "Unreal";
        public static readonly List<string> LayoutValues = new List<string>() { OriginalLayout, DefaultLayout, WorkbenchLayout, UnrealLayout, "UIv2" };
        public static readonly List<string> LayoutNames = new List<string>() { "Original", "Modern Frosty", "Workbench", "Unreal", "Defunct" };

        public static string GetLayout()
        {
            string layout = Config.Get<string>("UILayout", DefaultLayout);
            return LayoutValues.Contains(layout) ? layout : DefaultLayout;
        }

        // [Fork] off is the single window; the Mod Manager switches when Options closes
        [Category("Interface")]
        [DisplayName("Floating Panes")]
        [Description("Splits the Mod Manager into three windows that can be moved and resized on their own: the top bar, Available Mods and Applied Mods. Their positions are remembered. The change shows when Options closes.\r\n\r\nTools > Floating Panes is the same switch, and closing one of the pane windows puts everything back in a single window. Minimizing a pane window hides only that pane. Its button on the top bar or a click on Frosty's taskbar button brings it back. Minimizing the top bar minimizes all three. In the Workbench layout the two windows are the Mod Collection and the Load Order with the details. In the Unreal layout the second one has the log too. In the Defunct layout they are the Mod Collection and the pack. In all three, the Plugins and Log pages open in the top window.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool FloatingPanes { get; set; } = false;

        [Category("Interface")]
        [DisplayName("Move Panes Together")]
        [Description("With Floating Panes on, dragging the top bar moves the Available Mods and Applied Mods windows along with it. When off, each window moves on its own. The change shows when Options closes.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        [DependsOn("FloatingPanes")]
        public bool MovePanesTogether { get; set; } = false;

        public override void Load()
        {
            base.Load();
            
            RememberChoice = Config.Get<bool>("UseDefaultProfile2", false);
            UseCustomModsDirectory = Config.Get<bool>("UseCustomModsDirectory", false);
            CustomModsDirectory = Config.Get<string>("CustomModsDirectory", "");
            InputModFolders = Config.Get<string>("InputModFolders", "");
            KeepDrawerOpen = Config.Get<bool>("NotInstalledDrawerKeepOpen", false);
            ModTooltips = Config.Get<bool>("ModTooltips", true);
            ManualCategories = Config.Get<bool>("ManualModCategories", false);
            FollowSelection = Config.Get<bool>("AppliedSelectsAvailable", true);
            HighlightNewMods = Config.Get<bool>("HighlightNewMods", true);
            FilterAsYouType = Config.Get<bool>("FilterAsYouType", true);
            RootDescriptionGroup = Config.Get<bool>("RootDescriptionGroup", true);
            RootDescriptionGroupLast = Config.Get<bool>("RootDescriptionGroupLast", false);
            ToolbarTools = Config.Get<bool>("ToolbarTools", true);
            ShortcutButton = Config.Get<bool>("ShortcutButton", true);
            CenterPaneArt = Config.Get<bool>("CenterPaneArt", false);
            SingleInstance = Config.Get<bool>("SingleInstance", true);
            ConfirmStopApply = Config.Get<bool>("ConfirmStopApply", true);
            WarnModConflicts = Config.Get<bool>("WarnModConflicts", true);
            ReportOtherGameVersions = Config.Get<bool>("ReportOtherGameVersions", false);
            DragonAgeDaySplash = Config.Get<bool>("DragonAgeDaySplash", true);
            LogWrap = Config.Get<bool>("LogWrap", true);
            Gamma = GetGamma();
            FloatingPanes = Config.Get<bool>("FloatingPanes", false);
            MovePanesTogether = Config.Get<bool>("FloatingPanesMoveTogether", false);

            Layout = new CustomComboData<string, string>(LayoutValues, LayoutNames.Select((name, i) => LayoutValues[i] == DefaultLayout ? name + " (default)" : name).ToList());
            Layout.SelectedIndex = LayoutValues.IndexOf(GetLayout());

            PostLaunchBehavior = new CustomComboData<string, string>(postLaunchValues, postLaunchNames);
            PostLaunchBehavior.SelectedIndex = postLaunchValues.IndexOf(GetPostLaunchBehavior());

            InputDuplicates = new CustomComboData<string, string>(inputDuplicatesValues, inputDuplicatesNames);
            int duplicatesIndex = inputDuplicatesValues.IndexOf(Config.Get<string>("NotInstalledDuplicates", "Unarchived"));
            InputDuplicates.SelectedIndex = duplicatesIndex < 0 ? inputDuplicatesValues.IndexOf("Unarchived") : duplicatesIndex;

            ProfileView = new CustomComboData<string, string>(profileViewNames, profileViewNames);
            ProfileView.SelectedIndex = IsDetailedProfileView() ? 0 : 1;

            List<string> iconSets = FrostyIconSet.Names.ToList();
            IconSet = new CustomComboData<string, string>(iconSets, iconSets.Select(n => (n == FrostyIconSet.Default) ? n + " (default)" : n).ToList());
            IconSet.SelectedIndex = Math.Max(0, iconSets.IndexOf(Config.Get<string>("IconSet", FrostyIconSet.Default)));

            FontSize = new CustomComboData<string, string>(fontSizeValues, fontSizeValues.Select(v => (v == DefaultFontSize) ? v + "% (default)" : v + "%").ToList());
            int sizeIndex = fontSizeValues.IndexOf(Config.Get<string>("FontSize", DefaultFontSize));
            FontSize.SelectedIndex = (sizeIndex < 0) ? fontSizeValues.IndexOf(DefaultFontSize) : sizeIndex;
        }

        public override void Save()
        {
            base.Save();
            
            Config.Add("UseDefaultProfile2", RememberChoice);
            Config.Add("PostLaunchBehavior", PostLaunchBehavior.SelectedValue);
            
            Config.Add("UseCustomModsDirectory", UseCustomModsDirectory);
            Config.Add("CustomModsDirectory", CustomModsDirectory);
            Config.Add("InputModFolders", InputModFolders ?? "");
            Config.Add("NotInstalledDuplicates", InputDuplicates.SelectedValue);
            Config.Add("NotInstalledDrawerKeepOpen", KeepDrawerOpen);

            Config.Add("ProfileView", ProfileView.SelectedValue);
            Config.Add("ModTooltips", ModTooltips);
            Config.Add("ManualModCategories", ManualCategories);
            Config.Add("AppliedSelectsAvailable", FollowSelection);
            Config.Add("HighlightNewMods", HighlightNewMods);
            Config.Add("FilterAsYouType", FilterAsYouType);
            Config.Add("RootDescriptionGroup", RootDescriptionGroup);
            Config.Add("RootDescriptionGroupLast", RootDescriptionGroupLast);
            Config.Add("ToolbarTools", ToolbarTools);
            Config.Add("ShortcutButton", ShortcutButton);
            Config.Add("CenterPaneArt", CenterPaneArt);
            Config.Add("SingleInstance", SingleInstance);
            Config.Add("ConfirmStopApply", ConfirmStopApply);
            Config.Add("WarnModConflicts", WarnModConflicts);
            Config.Add("ReportOtherGameVersions", ReportOtherGameVersions);
            if (ShowWarningsAgain)
            {
                foreach (string key in TurnedOffWarningKeys)
                    Config.Add(key, "");
                ShowWarningsAgain = false;
            }
            Config.Add("DragonAgeDaySplash", DragonAgeDaySplash);
            Config.Add("LogWrap", LogWrap);
            Config.Add("FloatingPanes", FloatingPanes);
            Config.Add("FloatingPanesMoveTogether", MovePanesTogether);
            Config.Add("UILayout", Layout.SelectedValue);
            Config.Add("IconSet", IconSet.SelectedValue);
            Config.Add("FontSize", FontSize.SelectedValue);
            Config.Add("Gamma", Gamma);
            ApplyGamma();
            ApplyIconSet();
            ApplyFontSize();
            ApplyModTooltips();
            ApplyToolbarTools();
            ApplyShortcutButton();
            ApplyPaneArt();
            ApplyLogWrap();

            if (RememberChoice)
                Config.Add("DefaultProfile2", ProfilesLibrary.ProfileName);
            else
                Config.Remove("DefaultProfile2");

            Config.Save();
        }

        public override bool Validate()
        {
            // Custom Mods Directory
            if (UseCustomModsDirectory)
            {
                string[] folders = CustomModsDirectory.Split('\\');

                foreach (var folder in folders)
                {
                    if (ProfilesLibrary.HasProfile(folder))
                    {
                        FrostyMessageBox.Show($"Path cannot contain '{folder}'", "Custom Mods Directory");
                        return false;
                    }
                }
            }

            foreach (string folder in (InputModFolders ?? "").Split(';').Select(folder => folder.Trim()).Where(folder => folder != ""))
            {
                string problem = InputFolderProblem(folder, UseCustomModsDirectory, CustomModsDirectory);
                if (problem != null)
                {
                    FrostyMessageBox.Show(problem, "Input Mod Folders");
                    return false;
                }
            }

            return true;
        }

        // [Fork] mods in Frosty's Mods folder are already installed, so it can't be an Input Mod Folder
        public static string InputFolderProblem(string folder, bool useCustomMods, string customMods)
        {
            try
            {
                string mods = Path.GetFullPath(useCustomMods && Directory.Exists(customMods) ? customMods : "Mods").TrimEnd('\\', '/');
                string full = Path.GetFullPath(folder).TrimEnd('\\', '/');
                if (full.Equals(mods, StringComparison.OrdinalIgnoreCase) || full.StartsWith(mods + "\\", StringComparison.OrdinalIgnoreCase))
                    return $"Frosty's Mods folder, or a folder in it, can't be an Input Mod Folder. The mods there are already installed and show in Available Mods.\r\n\r\n{full}";
            }
            catch
            {
                // a path Windows can't read is left to the folder scan, which skips it
            }
            return null;
        }
    }

    // [DAI fix] picks the patch version ModData reports, so saves made with DAI Mod Manager load
    [DisplayName("Dragon Age Inquisition")]
    public class DaiPatchVersionOptionsData : OptionsExtension
    {
        public const string ShadowRepairKey = "DaiShadowRepair";
        public const string HairLodKey = "DaiHairLodFix";
        public const string CombineBundleEditsKey = "DaiCombineBundleEdits";

        [Category("Saves")]
        [DisplayName("Patch Version Reported to the Game")]
        [Description("Saves made with DAI Mod Manager record a patch one higher than the game's real patch, and won't load at the real patch. Pick the patch those saves need.\r\n\r\nSaves made while a higher patch is picked only load when the game is launched through Frosty. Takes effect on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> PatchVersion { get; set; }

        [Category("Saves")]
        [DisplayName("Ask When Saves Need a Higher Patch")]
        [Description("When launching from the Mod Manager, ask whether to report a higher patch if some saves need one.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool AskForHigherPatch { get; set; } = true;

        [Category("Mods")]
        [DisplayName("Fix Stretched Mod Outfits")]
        [Description("Some outfit mods made with Frosty Editor cast long, stretched shadows, or their coat tails and other loose parts shoot out into long spikes. When on, Frosty fixes those meshes while applying mods. The mod files are not changed.\r\n\r\nWhen off, meshes are applied as the mod has them, as before. Changing this rebuilds ModData on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool ShadowRepair { get; set; } = true;

        [Category("Mods")]
        [DisplayName("Fix Hair Mods That Need Ultra (Experimental)")]
        [Description("Most hair mods only replace the most detailed version of the hair, so the game's own hair shows when Mesh Quality is below Ultra, and on characters further from the camera. When on, Frosty copies the mod's hair into every detail level while applying mods. This doesn't repair the mod files: they stay as they are, and the change is only made in the game's ModData.\r\n\r\nModData takes a little longer to build, and those hairs take a little more to draw. When off, hair mods are applied as they are, as before. Changing this rebuilds ModData on the next launch.\r\n\r\nExperimental: only tested with a few hair mods so far. Feedback helps.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool HairLodFix { get; set; } = false;

        [Category("Mods")]
        [DisplayName("Combine Bundle Edits (Experimental)")]
        [Description("Many character and outfit mods come with a bundle edit, which changes the list of bundles an area of the game loads. When several applied mods change the same area, this uses all their bundle edits together. When off, only the edit of the mod that wins the load order counts, and characters from the other mods can lose their body, hair or clothes.\r\n\r\nYou still need the bundle edit files that come with your mods, so keep them applied. This option only combines them. It doesn't find or create missing ones.\r\n\r\nThe mod files aren't changed, and two mods that change the same character or outfit still follow the load order. Changing this rebuilds ModData on the next launch.\r\n\r\nExperimental: may not work with all mods. If something is missing or an area won't load, turn this off to compare.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool CombineBundleEdits { get; set; } = true;

        private int gamePatch;
        private int loadedVersion;

        public override void Load()
        {
            base.Load();

            gamePatch = DaiPatchVersion.GetGamePatchVersion(Config.Get<string>("GamePath", "", ConfigScope.Game));
            loadedVersion = DaiPatchVersion.GetChosenVersion(gamePatch);

            // the same list as the dropdown on the Load Profile window
            List<KeyValuePair<int, string>> choices = DaiPatchVersion.GetChoices(gamePatch, loadedVersion, DaiPatchVersion.ScanSaves());
            List<string> values = choices.Select(c => c.Key.ToString()).ToList();
            List<string> names = choices.Select(c => c.Value).ToList();

            PatchVersion = new CustomComboData<string, string>(values, names);
            PatchVersion.SelectedIndex = Math.Max(0, values.IndexOf((loadedVersion > gamePatch) ? loadedVersion.ToString() : "0"));
            AskForHigherPatch = Config.Get<bool>(DaiPatchVersion.AskKey, true, ConfigScope.Game);
            ShadowRepair = Config.Get<bool>(ShadowRepairKey, true, ConfigScope.Game);
            HairLodFix = Config.Get<bool>(HairLodKey, false, ConfigScope.Game);
            CombineBundleEdits = Config.Get<bool>(CombineBundleEditsKey, true, ConfigScope.Game);
        }

        public override bool Validate()
        {
            int picked = Math.Max(gamePatch, int.Parse(PatchVersion.SelectedValue));
            if (gamePatch < 0 || picked >= loadedVersion)
                return true;

            return FrostyMessageBox.Show(DaiPatchVersion.LoweringWarning(loadedVersion, picked), "Dragon Age Inquisition", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        }

        public override void Save()
        {
            base.Save();

            Config.Add(DaiPatchVersion.VersionKey, int.Parse(PatchVersion.SelectedValue), ConfigScope.Game);
            Config.Add(DaiPatchVersion.AskKey, AskForHigherPatch, ConfigScope.Game);
            Config.Add(ShadowRepairKey, ShadowRepair, ConfigScope.Game);
            Config.Add(HairLodKey, HairLodFix, ConfigScope.Game);
            Config.Add(CombineBundleEditsKey, CombineBundleEdits, ConfigScope.Game);

            // after Apply the window stays open, so the next check compares with this save
            loadedVersion = DaiPatchVersion.GetChosenVersion(gamePatch);
        }
    }

    // [SWBF2 fix] room for big character packs
    [DisplayName("Star Wars Battlefront II")]
    public class BattlefrontOptionsData : OptionsExtension
    {
        public const string ModelMemoryKey = "BattlefrontMoreModelMemory";

        [Category("Mods")]
        [DisplayName("More Model Memory")]
        [Description("Battlefront II only sets aside a fixed amount of graphics memory for models. Very big packs, like the Battlefront Expanded collections, need more. Without it the game can freeze on its loading screen, or characters can be invisible.\r\n\r\nWhen on, the game may use up to about 1 GB for models instead of about 300 MB. Leave it off if you don't have such packs, or if your graphics card has little memory.\r\n\r\nThis only ever raises the limit. If a mod or your own game file sets a higher one, that one stays. The game's own files aren't changed. Changing this rebuilds ModData on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool MoreModelMemory { get; set; } = false;

        public override void Load()
        {
            base.Load();
            MoreModelMemory = Config.Get<bool>(ModelMemoryKey, false, ConfigScope.Game);
        }

        public override void Save()
        {
            base.Save();
            Config.Add(ModelMemoryKey, MoreModelMemory, ConfigScope.Game);
        }
    }

    // [DS fix] Dead Space runs from ModData, so add-ons in the game folder are linked there
    [DisplayName("Dead Space")]
    public class DeadSpaceOptionsData : OptionsExtension
    {
        public const string AddOnsKey = "DeadSpaceGameFolderAddOns";
        public const string SaveFilesKey = "DeadSpaceSaveAddOnFiles";
        public const string SteamFirstKey = "DeadSpaceSteamFirst";
        public const string SteamWaitKey = "DeadSpaceSteamWait";
        public const string FirstStartMessageKey = "DeadSpaceFirstStartMessage";

        [Category("Launch")]
        [DisplayName("Use Add-ons From the Game Folder")]
        [Description("Frosty starts Dead Space from its ModData folder. When on, add-ons installed in the game folder (ReShade, OptiScaler, an ASI loader and its plugins, and so on) are linked into ModData on every launch, so they load in modded games and come back on their own after ModData is rebuilt or deleted. Install or remove them in the game folder as usual.\r\n\r\nWhen off, only the game's exe and DLLs are linked into ModData, as before.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool GameFolderAddOns { get; set; } = true;

        [Category("Launch")]
        [DisplayName("Save Add-on Files to the Game Folder")]
        [Description("Screenshots, new presets, logs and other files that add-ons create in ModData while you play are moved to the game folder when the game closes (or on the next launch if Frosty was closed), and linked back into ModData. Deleting or rebuilding ModData then doesn't lose them. Program files (.dll, .asi, .exe) are never moved, a file already in the game folder is never replaced, and files you put in ModData yourself stay there.\r\n\r\nOnly used while Use Add-ons From the Game Folder is on. When off, those files stay in ModData only, as before.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        [DependsOn("GameFolderAddOns")]
        public bool SaveAddOnFiles { get; set; } = true;

        [Category("Launch")]
        [DisplayName("Show the First Start Message")]
        [Description("The first start of a new pack takes longer, because Dead Space has to prepare its shaders again. The screen can stay black for a minute or longer. When on, Frosty tells you before that start, so it doesn't look like the game locked up. The message comes back if that start was cut short.\r\n\r\nTicking \"Don't ask again\" on the message turns this off.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool FirstStartMessage { get; set; } = true;

        [Category("Steam")]
        [DisplayName("Launch Steam First")]
        [Description("Steam copies only. Without Steam running, Dead Space stops with \"Unable to initialize SteamAPI\". When on, Frosty starts Steam if it's closed and waits until it's signed in before it launches the game. If Steam is already running and signed in, there is no wait.\r\n\r\nWhen off, the game is launched right away, as before, so start Steam yourself first. Not used on Linux.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool SteamFirst { get; set; } = true;

        [Category("Steam")]
        [DisplayName("Longest Wait for Steam (Seconds)")]
        [Description("How long Frosty waits for Steam to start and sign in, from 5 to 600 seconds. The game launches as soon as Steam is ready, so a higher number doesn't slow down a normal launch. After this time the game is launched anyway.\r\n\r\nRaise it if Steam takes long to start on this PC.")]
        [EbxFieldMeta(EbxFieldType.Int32)]
        [DependsOn("SteamFirst")]
        public int SteamWait { get; set; } = Core.SteamFirst.DefaultWaitSeconds;

        [Category("Other Frosty Versions")]
        [DisplayName("Check for Other Frosty Versions' Files")]
        [Description("When Dead Space loads, Frosty looks for files that other Frosty versions for Dead Space leave behind: a dpapi.dll or ASI loader setup that loads mods in a normal launch, and game files that still have mods in them. It offers to move those files to a backup folder and never links them into ModData. Turning this back on also brings back any of its questions you chose not to see again.\r\n\r\nWhen off, nothing is checked and those files are linked into ModData like any add-on, as before.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool CheckOtherFrosty { get; set; } = true;

        private bool checkWasOn;

        public override void Load()
        {
            base.Load();
            GameFolderAddOns = Config.Get<bool>(AddOnsKey, true, ConfigScope.Game);
            SaveAddOnFiles = Config.Get<bool>(SaveFilesKey, true, ConfigScope.Game);
            FirstStartMessage = Config.Get<bool>(FirstStartMessageKey, true, ConfigScope.Game);
            SteamFirst = Config.Get<bool>(SteamFirstKey, true, ConfigScope.Game);
            SteamWait = Core.SteamFirst.ClampWait(Config.Get<int>(SteamWaitKey, Core.SteamFirst.DefaultWaitSeconds, ConfigScope.Game));
            CheckOtherFrosty = checkWasOn = Config.Get<bool>(DeadSpaceOtherFrosty.CheckKey, true, ConfigScope.Game);
        }

        public override void Save()
        {
            base.Save();
            Config.Add(AddOnsKey, GameFolderAddOns, ConfigScope.Game);
            Config.Add(SaveFilesKey, SaveAddOnFiles, ConfigScope.Game);
            Config.Add(FirstStartMessageKey, FirstStartMessage, ConfigScope.Game);
            Config.Add(SteamFirstKey, SteamFirst, ConfigScope.Game);
            Config.Add(SteamWaitKey, Core.SteamFirst.ClampWait(SteamWait), ConfigScope.Game);
            Config.Add(DeadSpaceOtherFrosty.CheckKey, CheckOtherFrosty, ConfigScope.Game);
            if (CheckOtherFrosty && !checkWasOn)
            {
                Config.Remove(DeadSpaceOtherFrosty.FilesNoAskKey, ConfigScope.Game);
                Config.Remove(DeadSpaceOtherFrosty.DataNoAskKey, ConfigScope.Game);
            }
            checkWasOn = CheckOtherFrosty;
        }
    }

    // [DAV fix] Veilguard's launch settings, on their own page
    [DisplayName("Dragon Age The Veilguard")]
    public class VeilguardOptionsData : OptionsExtension
    {
        public const string SteamNoRestartKey = "SteamNoRestart";
        public const string SteamNoRestartAskKey = "SteamNoRestartAsk";
        public const string CombineSwapModsKey = "DavCombineSwapMods";
        public const string DepthRepairKey = "DavDepthRepair";
        public const string FillListIdsKey = "DavFillListIds";
        public const string FillEmptyPartsKey = "DavFillEmptyParts";

        [Category("Launch")]
        [DisplayName("Early Mod Loader")]
        [Description("Loads Frosty's mod support before Veilguard starts, so mods apply reliably. Some Windows setups need this. Turn off to use the previous method.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool EarlyModLoader { get; set; } = true;

        [Category("Steam")]
        [DisplayName("Skip Steam Restart")]
        [Description("Last resort, Steam copies only. Leave it off unless the game closes right after launch with mods and Early Mod Loader didn't help.\r\n\r\nSteam running in Windows compatibility mode passes that mode on to the game when it restarts it, and Frosty's mod support can't load then. This puts a steam_appid.txt file in the game folder so Steam doesn't restart the game. The Steam overlay may not show. The permanent fix is taking Steam out of compatibility mode. Turning this off removes Frosty's file on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool SteamNoRestart { get; set; } = false;

        [Category("Steam")]
        [DisplayName("Ask When Steam Is in Compatibility Mode")]
        [Description("On Launch, if Steam is running in Windows compatibility mode, ask whether to turn on Skip Steam Restart.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool SteamNoRestartAsk { get; set; } = true;

        [Category("Mods")]
        [DisplayName("Repair Blurry Mod Outfits (Experimental)")]
        [Description("Fixes outfit mods that look blurry or smeared with FSR, XeSS or Frame Generation on, and restores shadows some mods lost. The mod files aren't changed.\r\n\r\nMeshes that use their visible parts for depth, like nude bodies and some cloth garments, are left as they are, and so is a mesh whose parts already write depth the way the game does.\r\n\r\nChanging this rebuilds ModData on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Struct)]
        [Editor(typeof(FrostyLocalizationLanguageDataEditor))]
        public CustomComboData<string, string> DepthRepair { get; set; }

        [Category("Mods")]
        [DisplayName("Fill Empty Mesh Parts")]
        [Description("Some outfit and body mods have a mesh part without any triangles, and the game crashes with ray tracing on when it shows one. When on, Frosty gives each of those parts one tiny triangle while applying mods. You won't see it in the game, and the mod files aren't changed.\r\n\r\nChanging this rebuilds ModData on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool FillEmptyParts { get; set; } = true;

        [Category("Mods")]
        [DisplayName("Fill In Missing IDs (Experimental)")]
        [Description("Some older Veilguard mods crash the game unless DAVExtender (DEX) is installed, because their files have no IDs on their lists. When on, Frosty fills in the IDs from the game's own type list while applying mods. Nothing else in the mod is changed or removed, and the mod files stay as they are.\r\n\r\nMods that come with a DEX script still need DEX.\r\n\r\nChanging this rebuilds ModData on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool FillListIds { get; set; } = false;

        [Category("Mods")]
        [DisplayName("Combine Swap Mods (Experimental)")]
        [Description("Swap mods change the root description file to add the bundles they need (most often outfit, hair and character swaps, but also some animation and lighting mods), and normally only the bundles of the mod that wins the load order are used. When on, Frosty adds the bundles of every applied swap mod to the game's own list while applying mods, so you don't need to make a custom swap library. The mod files aren't changed.\r\n\r\nExperimental: may not work with all mods. Some setups need the bundles in a set order, and the winning mod's order is kept. If a mod still doesn't show, turn this off and make a custom swap library (Help > Guides). Changing this rebuilds ModData on the next launch.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool CombineSwapMods { get; set; } = true;

        public override void Load()
        {
            base.Load();
            EarlyModLoader = Config.Get<bool>("EarlyModLoader", true);
            SteamNoRestart = Config.Get<bool>(SteamNoRestartKey, false);
            SteamNoRestartAsk = Config.Get<bool>(SteamNoRestartAskKey, true);
            CombineSwapMods = Config.Get<bool>(CombineSwapModsKey, true);
            FillListIds = Config.Get<bool>(FillListIdsKey, false, ConfigScope.Game);
            FillEmptyParts = Config.Get<bool>(FillEmptyPartsKey, true, ConfigScope.Game);

            // the same list as the dropdown on the Load Profile window
            DepthRepair = new CustomComboData<string, string>(new List<string> { "1", "0" },
                new List<string> { "Yes", "No" });
            DepthRepair.SelectedIndex = DepthRepair.Values.IndexOf(Config.Get<int>(DepthRepairKey, 0, ConfigScope.Game) > 0 ? "1" : "0");
        }

        public override void Save()
        {
            base.Save();
            Config.Add("EarlyModLoader", EarlyModLoader);
            Config.Add(SteamNoRestartKey, SteamNoRestart);
            Config.Add(SteamNoRestartAskKey, SteamNoRestartAsk);
            Config.Add(CombineSwapModsKey, CombineSwapMods);
            Config.Add(DepthRepairKey, int.Parse(DepthRepair.SelectedValue), ConfigScope.Game);
            Config.Add(FillListIdsKey, FillListIds, ConfigScope.Game);
            Config.Add(FillEmptyPartsKey, FillEmptyParts, ConfigScope.Game);
        }
    }

    // [MEC fix] EA shut the game's servers down and it hangs at start without the fix
    [DisplayName("Mirror's Edge Catalyst")]
    public class MirrorsEdgeOptionsData : OptionsExtension
    {
        [Category("Launch")]
        [DisplayName("Offline Server Fix")]
        [Description("EA shut down the game's servers, and the game gets stuck on the server warning when it starts. xpawelsky's offline fix gets it past the warning. Frosty no longer includes it: get it from xpawelsky's GitHub page and install it in the game folder. When on, Launch tells you if it's missing (or installs it, if its dll is in Frosty's ThirdParty\\MecOfflineFix folder). When off, the fix is taken out of the game folder and the game's own file is put back.")]
        [EbxFieldMeta(EbxFieldType.Boolean)]
        public bool OfflineFix { get; set; } = true;

        public override void Load()
        {
            base.Load();
            OfflineFix = MirrorsEdgeOfflineFix.Enabled;
        }

        public override void Save()
        {
            base.Save();
            bool wasOn = MirrorsEdgeOfflineFix.Enabled;
            Config.Add(MirrorsEdgeOfflineFix.EnabledKey, OfflineFix, ConfigScope.Game);
            if (wasOn && !OfflineFix)
                MirrorsEdgeOfflineFix.Remove(App.FileSystemManager.BasePath);
        }
    }

    /// <summary>
    /// Interaction logic for OptionsWindow.xaml
    /// </summary>
    public partial class OptionsWindow
    {
        private List<OptionsExtension> optionDataList = new List<OptionsExtension>();
        private List<KeyValuePair<string, FrostyPropertyGrid>> pages = new List<KeyValuePair<string, FrostyPropertyGrid>>();

        public OptionsWindow()
        {
            FrostyThemeManager.KeepUsualControls(this);
            InitializeComponent();
            SetUpSidebar();
            RestoreSize();

            // no maximize button; a title bar double-click would maximize past the screen edges
            StateChanged += (s, e) =>
            {
                if (WindowState == WindowState.Maximized)
                    WindowState = WindowState.Normal;
            };
        }

        // [Fork] the window is resizable and keeps its size between sessions
        private Size openedSize;

        // [Fork] height of the description at the bottom, shared by every page and kept between sessions
        public static readonly DependencyProperty DescriptionHeightProperty = DependencyProperty.Register(nameof(DescriptionHeight), typeof(double), typeof(OptionsWindow), new PropertyMetadata(80.0));
        public double DescriptionHeight
        {
            get => (double)GetValue(DescriptionHeightProperty);
            set => SetValue(DescriptionHeightProperty, value);
        }
        private int openedDescriptionHeight;

        private void RestoreSize()
        {
            Rect workArea = SystemParameters.WorkArea;
            int width = Config.Get<int>(SizeKey + "Width", 0);
            int height = Config.Get<int>(SizeKey + "Height", 0);

            if (width > 0)
                Width = Math.Max(MinWidth, Math.Min(width, workArea.Width));
            if (height > 0)
                Height = Math.Max(MinHeight, Math.Min(height, workArea.Height));

            openedSize = new Size(Math.Round(Width), Math.Round(Height));

            // kept small enough to leave room for the settings list
            int descriptionHeight = Config.Get<int>("OptionsDescriptionHeight", 0);
            if (descriptionHeight > 0)
                DescriptionHeight = Math.Max(44, Math.Min(descriptionHeight, Math.Round(Height) - 240));
            openedDescriptionHeight = (int)DescriptionHeight;
        }

        private void OptionsWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            bool changed = false;

            // [Fork] saved as it is at 100% Font Size, since the window is scaled when it opens
            double scale = FrostyFontScale.Scale;
            int width = (int)Math.Round(ActualWidth / scale);
            int height = (int)Math.Round(ActualHeight / scale);
            int slack = (scale == 1.0) ? 0 : 1;

            if (WindowState == WindowState.Normal && (Math.Abs(width - openedSize.Width) > slack || Math.Abs(height - openedSize.Height) > slack))
            {
                Config.Add(SizeKey + "Width", width);
                Config.Add(SizeKey + "Height", height);
                changed = true;
            }

            int descriptionHeight = (int)Math.Round(DescriptionHeight);
            if (descriptionHeight != openedDescriptionHeight)
            {
                Config.Add("OptionsDescriptionHeight", descriptionHeight);
                changed = true;
            }

            string foldedGroups = GetFoldedGroups();
            if (foldedGroups != Config.Get<string>(FoldedGroupsKey, ""))
            {
                Config.Add(FoldedGroupsKey, foldedGroups);
                changed = true;
            }

            if (SaveSidebarPage())
                changed = true;

            if (changed)
                Config.Save();

            SharedConfig.Changed -= SharedConfig_Changed;

            // without a save the slider only tried the colors
            if (!isEditor)
                ModManagerOptionsData.ApplyGamma();
        }

        private void OptionsWindow_Loaded(object sender, RoutedEventArgs e)
        {
            LoadPages();
            if (Start != null)
            {
                ReselectSidebar(Start.Page);
                sidebarSearchBox.Text = Start.Name;
            }
            SharedConfig.Changed += SharedConfig_Changed;
        }

        // [Fork] the other tool saved a shared setting while this window was open, so show the new values
        private void SharedConfig_Changed(object sender, EventArgs e)
        {
            string selectedEntry = pickedEntry?.Name;
            Config.Add(FoldedGroupsKey, GetFoldedGroups());
            optionDataList.Clear();
            pages.Clear();
            ClearSidebar();
            LoadPages();
            ReselectSidebar(selectedEntry);
        }

        // [Fork] folded groups are remembered, as "page/group" entries
        private const string FoldedGroupsKey = "OptionsSidebarFoldedGroups";

        private string GetFoldedGroups()
        {
            List<string> folded = new List<string>();
            foreach (var page in pages)
                folded.AddRange(page.Value.GetCollapsedCategories().Select(group => page.Key + "/" + group));
            return string.Join("|", folded);
        }

        private static List<OptionsExtension> CreateOptions()
        {
            List<OptionsExtension> optionDataList = new List<OptionsExtension>();

            // Add default settings
            if (App.PluginManager.IsManagerType(PluginManagerType.Editor))
                optionDataList.Add(new EditorOptionsData());
            else
                optionDataList.Add(new ModManagerOptionsData());

            // [Fork] the game pages change how the game is launched, so the Editor has them too
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                optionDataList.Add(new DaiPatchVersionOptionsData());
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                optionDataList.Add(new DeadSpaceOptionsData());
            if (ProfilesLibrary.IsLoaded(ProfileVersion.MirrorsEdgeCatalyst))
                optionDataList.Add(new MirrorsEdgeOptionsData());
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
                optionDataList.Add(new VeilguardOptionsData());
            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
                optionDataList.Add(new BattlefrontOptionsData());

            // Add plugin settings
            foreach (var optionExtType in App.PluginManager.OptionsExtensions)
                optionDataList.Add((OptionsExtension)Activator.CreateInstance(optionExtType));
            return optionDataList;
        }

        private void LoadPages()
        {
            string[] foldedGroups = Config.Get<string>(FoldedGroupsKey, "").Split('|');
            optionDataList.AddRange(CreateOptions());

            foreach (var optionData in optionDataList)
            {
                optionData.Load();

                FrostyPropertyGrid pg = new FrostyPropertyGrid() { Object = optionData, DescriptionResizable = true, FilterDisplayText = true, FilterBarVisible = false };
                pg.MarkSaved();
                pg.SetBinding(FrostyPropertyGrid.DescriptionHeightProperty, new Binding(nameof(DescriptionHeight)) { Source = this, Mode = BindingMode.TwoWay });

                string header = HeaderOf(optionData);
                string page = header + "/";
                pg.SetCollapsedCategories(foldedGroups.Where(group => group.StartsWith(page)).Select(group => group.Substring(page.Length)).ToList());
                pages.Add(new KeyValuePair<string, FrostyPropertyGrid>(header, pg));

                if (optionData is ModManagerOptionsData)
                {
                    LockThemes(pg);
                    FollowGamma(pg);
                }
                AddSidebarPage(header, pg, optionData);
            }

            ReselectSidebar(Config.Get<string>(SidebarPageKey, ""));
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void saveButton_Click(object sender, RoutedEventArgs e)
        {
            if (SaveOptions())
                Close();
        }

        // [Fork] saves without closing the window
        private void applyButton_Click(object sender, RoutedEventArgs e)
        {
            if (!SaveOptions())
                return;

            foreach (var page in pages)
                page.Value.MarkSaved();
        }

        private bool SaveOptions()
        {
            // [Fork] the pages can reload while a page's question is open, and then the old ones aren't saved
            List<OptionsExtension> options = optionDataList.ToList();
            if (!options.All(o => o.Validate()) || !options.SequenceEqual(optionDataList))
                return false;

            foreach (var optionData in options)
            {
                if (!IsUnchangedDatapathFixPage(optionData))
                    optionData.Save();
            }

            Config.Save();
            App.PluginManager.CleanUpTurnedOffDatapathFix();

            // the Editor's Share Settings With Mod Manager may have changed
            SharedConfig.Refresh(true);
            return true;
        }

        // [Fork] DatapathFix's Save rewrites its exe each time, which Windows Defender can flag, so it's skipped when its page is unchanged
        private static bool IsUnchangedDatapathFixPage(OptionsExtension optionData)
        {
            if (optionData.GetType().FullName != "DatapathFixPlugin.Options.LaunchOptions")
                return false;

            foreach (string name in new[] { "DatapathFixEnabled", "DatapathFixFirstLaunch", "DatapathFixDebugMode" })
            {
                if (!(optionData.GetType().GetProperty(name)?.GetValue(optionData) is bool value)
                    || value != Config.Get(name, name == "DatapathFixFirstLaunch"))
                    return false;
            }
            return true;
        }
    }
}
