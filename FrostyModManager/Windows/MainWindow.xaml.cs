using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Frosty.Controls;
using System.IO;
using System.Globalization;
using FrostySdk;
using Microsoft.Win32;
using FrostySdk.IO;
using Frosty.ModSupport;
using FrostyModManager.Controls;
using FrostyModManager.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.ComponentModel;
using Frosty.Hash;
using System.Threading;
using Frosty.Core.Mod;
using Frosty.Core;
using Frosty.Core.Windows;
using Frosty.Core.IO;
using FrostyCore;
using Frosty.Core.Controls;
using System.IO.Compression;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using Newtonsoft.Json;
using System.Linq;
using System.Media;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Reflection;
using GongSolutions.Wpf.DragDrop;

namespace FrostyModManager
{
    public static class Helpers
    {
        public static DependencyObject FindVisualAncestor(this DependencyObject wpfObject, Predicate<DependencyObject> condition)
        {
            while (wpfObject != null)
            {
                if (condition(wpfObject))
                {
                    return wpfObject;
                }

                wpfObject = VisualTreeHelper.GetParent(wpfObject);
            }

            return null;
        }
    }
    
    public class AppliedModsDropHandler : DefaultDropHandler
    {
        public override void DragOver(IDropInfo dropInfo)
        {
            base.DragOver(dropInfo);
            if (dropInfo is AppliedDropInfo applied && applied.LineRow != null && dropInfo.DropTargetAdorner == DropTargetAdorners.Insert)
                dropInfo.DropTargetAdorner = typeof(AppliedInsertionAdorner);
        }

        public override void Drop(IDropInfo dropInfo)
        {
            Window mainWindow = Application.Current.MainWindow;
            // [Fork] a folded category keeps its mods when rows are dragged
            List<List<FrostyAppliedMod>> blocks = (mainWindow as MainWindow)?.AppliedBlocksForDrop();

            base.Drop(dropInfo);

            if (blocks != null)
                (mainWindow as MainWindow)?.AppliedModsDropped(blocks, dropInfo.Data);
            (mainWindow as MainWindow)?.selectedPack.Refresh();
            (mainWindow as MainWindow)?.appliedModsList.Items.Refresh();
        }
    }

    // [Fork] Top wins shows the pack upside down (rows docked from the bottom), so the drop and its line follow the half of the row under the mouse
    public class AppliedDropInfoBuilder : IDropInfoBuilder
    {
        public IDropInfo CreateDropInfo(object sender, DragEventArgs e, IDragInfo dragInfo, EventType eventType) => new AppliedDropInfo(sender, e, dragInfo, eventType);
    }

    public class AppliedDropInfo : DropInfo
    {
        public FrameworkElement LineRow { get; }
        public bool LineAtBottom { get; }

        public AppliedDropInfo(object sender, DragEventArgs e, IDragInfo dragInfo, EventType eventType)
            : base(sender, e, dragInfo, eventType)
        {
            bool after = InsertPosition.HasFlag(RelativeInsertPosition.AfterTargetItem);
            bool before = InsertPosition.HasFlag(RelativeInsertPosition.BeforeTargetItem);
            if (!(sender is ItemsControl list) || VisualTargetOrientation != Orientation.Vertical || (!after && !before))
                return;

            int row = after ? InsertIndex - 1 : InsertIndex;
            if (!(list.ItemContainerGenerator.ContainerFromIndex(row) is FrameworkElement container) || DockPanel.GetDock(container) != Dock.Bottom)
                return;

            bool lowerHalf = e.GetPosition(container).Y > container.ActualHeight / 2;
            InsertIndex = lowerHalf ? row : row + 1;
            InsertPosition = (InsertPosition & RelativeInsertPosition.TargetItemCenter) | (lowerHalf ? RelativeInsertPosition.BeforeTargetItem : RelativeInsertPosition.AfterTargetItem);
            LineRow = container;
            LineAtBottom = lowerHalf;
        }
    }

    public class AppliedInsertionAdorner : DropTargetAdorner
    {
        public AppliedInsertionAdorner(UIElement adornedElement, IDropInfo dropInfo)
            : base(adornedElement, dropInfo)
        {
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (!(DropInfo is AppliedDropInfo info) || info.LineRow == null || !info.LineRow.IsVisible)
                return;

            Point corner = info.LineRow.TranslatePoint(new Point(0, info.LineAtBottom ? info.LineRow.ActualHeight : 0), AdornedElement);
            double width = info.LineRow.ActualWidth;
            if (info.TargetScrollViewer != null && info.TargetScrollViewer.ScrollableWidth != 0)
                width = Math.Min(width, info.TargetScrollViewer.ViewportWidth);

            Point left = new Point(Math.Max(0, corner.X), corner.Y);
            Point right = new Point(corner.X + width, corner.Y);
            drawingContext.DrawLine(Pen, left, right);
            DrawTriangle(drawingContext, left, 0);
            DrawTriangle(drawingContext, right, 180);
        }

        private void DrawTriangle(DrawingContext drawingContext, Point origin, double rotation)
        {
            drawingContext.PushTransform(new TranslateTransform(origin.X, origin.Y));
            drawingContext.PushTransform(new RotateTransform(rotation));
            drawingContext.DrawGeometry(Pen.Brush, null, Triangle);
            drawingContext.Pop();
            drawingContext.Pop();
        }

        private static readonly Geometry Triangle = MakeTriangle();

        private static Geometry MakeTriangle()
        {
            Geometry triangle = Geometry.Parse("M5,0 L0,-5 L0,5 Z");
            triangle.Freeze();
            return triangle;
        }
    }

    // [Fork] closes the dragged row's copy after every drop (gong only does it for drops on its own lists)
    public class ModListDragHandler : DefaultDragHandler
    {
        private static readonly PropertyInfo previewProperty = typeof(GongSolutions.Wpf.DragDrop.DragDrop).GetProperty("DragDropPreview", BindingFlags.NonPublic | BindingFlags.Static);

        public static IDragInfo Current { get; private set; }

        public override void StartDrag(IDragInfo dragInfo)
        {
            base.StartDrag(dragInfo);
            Current = dragInfo;
        }

        public override void DragDropOperationFinished(DragDropEffects operationResult, IDragInfo dragInfo)
        {
            Current = null;
            previewProperty?.SetValue(null, null);
            base.DragDropOperationFinished(operationResult, dragInfo);
        }

        public override void DragCancelled()
        {
            Current = null;
            base.DragCancelled();
        }
    }

    public class ModDescriptionConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // [Fork] warnings are shown in their own box above the description
            return ((IFrostyMod)value).ModDetails.Description;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    // [Fork] the mod's warnings, one per line, for the warning box on the description page and pane
    public class ModWarningsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            IFrostyMod mod = value as IFrostyMod;
            return mod != null && mod.HasWarnings ? string.Join("\n", mod.Warnings) : "";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    // [Fork] every row in the lists has a tooltip, so its text is only built when it opens
    public sealed class ModTooltip : Decorator
    {
        private Func<UIElement> build;

        public ModTooltip(Func<UIElement> inBuild)
        {
            build = inBuild;
        }

        protected override Size MeasureOverride(Size constraint)
        {
            if (build != null)
            {
                Child = build();
                build = null;
            }
            return base.MeasureOverride(constraint);
        }
    }

    // [Fork] hover tooltip with the mod's file name and the start of its description (Mod Description Tooltips option)
    public class ModTooltipConverter : IValueConverter
    {
        private const int MaxLines = 6;
        private const int MaxChars = 400;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            IFrostyMod mod = (value is FrostyAppliedMod appliedMod) ? appliedMod.Mod : value as IFrostyMod;
            NotInstalledMod notInstalled = value as NotInstalledMod;
            FrostyModDetails details = mod?.ModDetails ?? notInstalled?.ModDetails;
            string filename = mod?.Filename ?? notInstalled?.Filename;
            return details == null || notInstalled?.IsPlaceholder == true ? null : new ModTooltip(() => BuildText(details, filename, notInstalled != null));
        }

        private static TextBlock BuildText(FrostyModDetails details, string filename, bool notInstalled)
        {
            TextBlock text = new TextBlock { MaxWidth = 420, TextWrapping = TextWrapping.Wrap };
            text.Inlines.Add(new System.Windows.Documents.Run(details.Title) { FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrEmpty(filename))
            {
                text.Inlines.Add(new System.Windows.Documents.LineBreak());
                System.Windows.Documents.Run file = new System.Windows.Documents.Run("File: " + filename);
                file.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "SecondaryFontBrush");
                text.Inlines.Add(file);
            }
            if (notInstalled)
            {
                text.Inlines.Add(new System.Windows.Documents.LineBreak());
                text.Inlines.Add(new System.Windows.Documents.Run("Not installed. Double-click to install.") { FontStyle = FontStyles.Italic });
            }

            string excerpt = GetExcerpt(details.Description);
            if (excerpt != null)
            {
                text.Inlines.Add(new System.Windows.Documents.LineBreak());
                text.Inlines.Add(new System.Windows.Documents.LineBreak());
                text.Inlines.Add(new System.Windows.Documents.Run(excerpt));
            }
            return text;
        }

        private static string GetExcerpt(string description)
        {
            if (string.IsNullOrWhiteSpace(description))
                return null;

            List<string> lines = new List<string>();
            bool cut = false;
            foreach (string line in description.Replace("\r\n", "\n").Replace('\r', '\n').Trim().Split('\n'))
            {
                string trimmed = line.TrimEnd();
                if (trimmed.Length == 0 && (lines.Count == 0 || lines[lines.Count - 1].Length == 0))
                    continue;
                if (lines.Count == MaxLines)
                {
                    cut = true;
                    break;
                }
                lines.Add(trimmed);
            }

            string excerpt = string.Join("\n", lines).Trim();
            if (excerpt.Length > MaxChars)
            {
                int space = excerpt.LastIndexOf(' ', MaxChars);
                excerpt = excerpt.Substring(0, (space > MaxChars / 2) ? space : MaxChars).TrimEnd();
                cut = true;
            }
            return cut ? excerpt + "\u2026" : excerpt;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class ModPrimaryActionTooltipConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            ModResourceInfo mri = (ModResourceInfo)value;
            List<ModAction> mods = (List<ModAction>)mri.Mods;
            string modName = (string)parameter;

            int index = mods.FindIndex((ModAction a) => a.Name == modName);
            if (index != -1)
            {
                var modAction = mods[index];
                switch (modAction.PrimaryAction)
                {
                    case ModPrimaryActionType.None: return null;
                    case ModPrimaryActionType.Modify: return (index == mri.FirstModToModifyIndex) ? "Resource is initially modified by this mod" : "Resource is replaced by this mod";
                    case ModPrimaryActionType.Add: return (index == mri.FirstModToModifyIndex) ? "Resource is initially added by this mod" : "Resource is replaced by this mod";
                    case ModPrimaryActionType.Merge: return (index == mri.FirstModToModifyIndex) ? "Resource is initially modified by this mod" : "Resource is merged by this mod";
                }
            }

            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class ModSecondaryActionTooltipConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            ModResourceInfo mri = (ModResourceInfo)value;
            List<ModAction> mods = (List<ModAction>)mri.Mods;
            string modName = (string)parameter;

            int index = mods.FindIndex((ModAction a) => a.Name == modName);
            if (index != -1)
            {
                var modAction = mods[index];
                if (modAction.SecondaryAction == ModSecondaryActionType.AddToBundle)
                    return "Resource is added to other bundle(s) by this mod";
            }

            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class ModPrimaryActionConverter : IValueConverter
    {
        private static ImageSource blankSource = null;
        private static ImageSource primaryActionModifySource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyModManager;component/Images/PrimaryActionModify.png") as ImageSource;
        private static ImageSource primaryActionReplaceSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyModManager;component/Images/PrimaryActionReplace.png") as ImageSource;
        private static ImageSource primaryActionAddSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyModManager;component/Images/PrimaryActionAdd.png") as ImageSource;
        private static ImageSource primaryActionMergeSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyModManager;component/Images/PrimaryActionMerge.png") as ImageSource;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            ModResourceInfo mri = (ModResourceInfo)value;
            List<ModAction> mods = (List<ModAction>)mri.Mods;
            string modName = (string)parameter;

            int index = mods.FindIndex((ModAction a) => a.Name == modName);
            if (index != -1)
            {
                var modAction = mods[index];
                switch (modAction.PrimaryAction)
                {
                    case ModPrimaryActionType.None: return blankSource;
                    case ModPrimaryActionType.Modify: return (index == mri.FirstModToModifyIndex) ? primaryActionModifySource : primaryActionReplaceSource;
                    case ModPrimaryActionType.Add: return (index == mri.FirstModToModifyIndex) ? primaryActionAddSource : primaryActionReplaceSource;
                    case ModPrimaryActionType.Merge: return (index == mri.FirstModToModifyIndex) ? primaryActionModifySource : primaryActionMergeSource;
                }
            }

            return blankSource;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class ModSecondaryActionConverter : IValueConverter
    {
        private static readonly ImageSource BlankSource = null;
        private static readonly ImageSource SecondaryActionAddSource = new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyModManager;component/Images/SecondaryActionAdd.png") as ImageSource;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            ModResourceInfo mri = (ModResourceInfo)value;
            List<ModAction> mods = (List<ModAction>)mri.Mods;
            string modName = (string)parameter;

            int index = mods.FindIndex((ModAction a) => a.Name == modName);
            if (index != -1)
            {
                var modAction = mods[index];
                if (modAction.SecondaryAction == ModSecondaryActionType.AddToBundle)
                    return SecondaryActionAddSource;
            }

            return BlankSource;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    // Wraps an ImageSource converter so its image can be used as an OpacityMask
    public class ImageSourceMaskConverter : IValueConverter
    {
        private readonly IValueConverter imageConverter;

        public ImageSourceMaskConverter(IValueConverter inImageConverter)
        {
            imageConverter = inImageConverter;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (imageConverter.Convert(value, typeof(ImageSource), parameter, culture) is ImageSource source)
                return new ImageBrush(source) { Stretch = Stretch.Uniform };

            return Brushes.Transparent;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
    public class ModAppliedConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // [Fork] goes by the file, two mods can have the same title
            return value is IFrostyMod mod && (Application.Current.MainWindow as MainWindow).selectedPack?.Find(mod) != null ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
    public enum ModPrimaryActionType
    {
        None,
        Modify,
        Add,
        Merge
    }
    public enum ModSecondaryActionType
    {
        None,
        AddToBundle
    }

    public class ModAction
    {
        public ModPrimaryActionType PrimaryAction;
        public ModSecondaryActionType SecondaryAction;
        public string Name;
        public string Title;
    }

    public class ModResourceInfo
    {
        public string Name { get; }
        public string Type { get; }

        public IEnumerable<ModAction> Mods => mods;
        public int ModCount => mods.Count;
        public int FirstModToModifyIndex { get; private set; } = -1;

        private readonly int nameHash;
        public int NameHash => nameHash;
        private List<ModAction> mods = new List<ModAction>();
        private List<int> addBundles = new List<int>();

        public ModResourceInfo(string n, string t)
        {
            Name = n;
            Type = t;
            nameHash = Fnv1.HashString(t + "/" + n);
        }

        public void AddMod(string m, string t, ModPrimaryActionType primaryAction, IEnumerable<int> modAddBundles)
        {
            bool isAdded = false;
            if (modAddBundles != null)
            {
                foreach (int addBundle in modAddBundles)
                {
                    if (!addBundles.Contains(addBundle))
                        isAdded = true;
                    addBundles.Add(addBundle);
                }
            }

            mods.Add(new ModAction() { Name = m, Title = t, PrimaryAction = primaryAction, SecondaryAction = (isAdded) ? ModSecondaryActionType.AddToBundle : ModSecondaryActionType.None });
            if (FirstModToModifyIndex == -1)
            {
                if (primaryAction != ModPrimaryActionType.None)
                    FirstModToModifyIndex = mods.Count - 1;
            }
        }

        public override bool Equals(object obj)
        {
            if (obj is string s)
            {
                int hash = Fnv1.HashString(s);
                return hash == nameHash;
            }
            return base.Equals(obj);
        }
    }

    public class PackManifest
    {
        public string name;

        public string managerVersion;
        public int version;
        public List<string> mods;
    }

    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : FrostyWindow
    {
        private List<IFrostyMod> availableMods = new List<IFrostyMod>();
        private List<FrostyPack> packs = new List<FrostyPack>();
        public FrostyPack selectedPack { get; private set; }
        private FileSystemManager fs => Frosty.Core.App.FileSystemManager;
        private DirectoryInfo modsDir = new DirectoryInfo(Path.Combine("Mods", ProfilesLibrary.ProfileName));
        private System.Collections.Concurrent.ConcurrentDictionary<string, string> otherGameMods;

        private static int manifestVersion = 1;

        // [Fork] for Build ModData and the Advanced tools
        private uint startupHead;
        private DateTime lastLaunch = DateTime.MinValue;
        private bool restarting;
        private bool dexInstalled;

        public MainWindow()
        {
            InitializeComponent();
            TaskbarProgress.For(this);

            tabContent.HeaderControl = tabControl;
            availableModsTabContent.HeaderControl = availableModsTabControl;

            InitFloatingPanes();
            LoadColumnWidths();
            InitUIv2();
            InitListTools();
        }

        private void FrostyWindow_FrostyLoaded(object sender, EventArgs e)
        {
            (App.Logger as FrostyLogger).AddBinding(tb, TextBox.TextProperty);

            Config.Save();
            Title = "Universal Frosty Mod Manager - " + Frosty.Core.App.FullVersion.Replace(" - " + Frosty.Core.App.BuildVersion, "") + " (" + ProfilesLibrary.DisplayName + ")";
            startupHead = fs.Head;

            LoadMenuExtensions();

            if (Config.Get<bool>("UseCustomModsDirectory", false) && Directory.Exists(Config.Get<string>("CustomModsDirectory", "")))
            {
                modsDir = new DirectoryInfo(Path.Combine(Config.Get<string>("CustomModsDirectory", ""), ProfilesLibrary.ProfileName));
                App.Logger.Log($"Custom Mods Directory: {modsDir}");
            }
            else if (Config.Get<bool>("UseCustomModsDirectory", false) && !Directory.Exists(Config.Get<string>("CustomModsDirectory", "")))
            {
                App.Logger.LogWarning("Custom Mods Directory is enabled but directory does not exist, using default instead.");
            }

            FrostyTaskWindow.Show("Loading Mods", "", (task) =>
            {
                if (!modsDir.Exists)
                    Directory.CreateDirectory(modsDir.FullName);
                // another Mod Manager may be installing right now
                if (System.Diagnostics.Process.GetProcessesByName("FrostyModManager").Length <= 1)
                    DeleteUnpacked();

                int currentMod = 0;
                int totalMods = modsDir.EnumerateFiles().Count();
                otherGameMods = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();

                // load mods
                Parallel.ForEach(modsDir.EnumerateFiles(), fi =>
                {
                    // [Fork] a file that fails to load is logged and skipped instead of closing the Mod Manager
                    try
                    {
                        if (fi.Extension == ".fbmod")
                        {
                            int retCode = 0;
                            string modProfile;
                            using (FileStream stream = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read))
                                retCode = VerifyMod(stream, out modProfile);

                            if (retCode >= 0)
                            {
                                try
                                {
                                    // all good
                                    AddMod(fi.FullName, (retCode & 0x8000) != 0 ? 1 : 0);
                                }
                                catch (FrostyModLoadException)
                                {
                                    // failed to load for whatever reason
                                    File.Delete(fi.FullName);
                                    File.Delete(fi.FullName.Replace(".fbmod", "_01.archive"));
                                }
                            }
                            else if (retCode == -2)
                            {
                                otherGameMods[fi.FullName] = modProfile;
                            }
                            else if (retCode == -1)
                            {
                                App.Logger.LogError("Could not load {0}: not a Frosty mod, damaged, or made by a newer version of Frosty", fi.Name);
                            }
                            else if (retCode == -3)
                            {
                                // bad mod. delete it
                                File.Delete(fi.FullName);
                                File.Delete(fi.FullName.Replace(".fbmod", "_01.archive"));
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        App.Logger.LogError("Could not load {0}: {1}", fi.Name, ex.GetBaseException().ToString());
                    }
                    task.TaskLogger.Log("progress:" + currentMod++ / (float)totalMods * 100d);
                });
                // load collections
                Parallel.ForEach(modsDir.EnumerateFiles(), fi =>
                {
                    try
                    {
                        if (fi.Extension == ".fbcollection")
                        {
                            AddCollection(fi.FullName, 0);
                        }
                    }
                    catch (Exception ex)
                    {
                        App.Logger.LogError("Could not load {0}: {1}", fi.Name, ex.GetBaseException().ToString());
                    }
                    task.TaskLogger.Log("progress:" + currentMod++ / (float)totalMods * 100d);
                });
            });
            availableMods = availableMods.OrderBy(o => o.Filename).ToList();
            foreach (IFrostyMod mod in availableMods.Where(DaiOfficialPatch.Is))
                ((FrostyMod)mod).AddWarning(DaiOfficialPatch.Warning);
            ModGroupOpenConverter.IsOpen = availableModsList.IsGroupOpen = ModGroupOpen;
            ModGroupVisibilityConverter.IsHidden = availableModsList.IsGroupHidden = ModGroupHidden;
            // [Fork] the Not Installed rows of Input Mod Folders are shown after the mods
            availableModsList.ItemsSource = new AvailableModsSource(() => availableMods, () => notInstalledMods);

            // Re-run filter to update the status bar text.
            RefreshFilter();

            LoadNewMods();
            GroupAvailableMods();

            // [Fork] read once the window is up, so Frosty never waits for it
            Dispatcher.BeginInvoke(new Action(() => { StartInputModScan(); ApplyKeepDrawerOpen(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

            // [Linux fix] again now the window is up, in case Proton started Xalia after Frosty
            string xalia = WineSupport.EndXalia();
            if (xalia != null)
                App.Logger.Log("{0}", xalia);

            List<FrostyPack> daiBlockedPacks = new List<FrostyPack>();
            List<IFrostyMod> daiBlockedMods = new List<IFrostyMod>();
            List<FrostyPack> loadedPacks = new List<FrostyPack>();
            foreach (string packName in Config.EnumerateKeys(ConfigScope.Pack))
            {
                string values = Config.Get(packName, "", ConfigScope.Pack);
                string[] valuesArray = values.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

                FrostyPack pack = new FrostyPack(packName);
                packs.Add(pack);

                for (int i = 0; i < valuesArray.Length; i++)
                {
                    string[] modEnabledPair = valuesArray[i].Split(new char[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
                    string backupFileName = modEnabledPair[0];
                    bool isEnabled = bool.Parse(modEnabledPair[1]);

                    IFrostyMod mod = availableMods.Find((IFrostyMod a) => a.Filename == modEnabledPair[0]);

                    // [DAI fix] an applied Official Patch is taken off the pack, here or after Restore moved it aside
                    if (DaiOfficialPatch.Is(mod) || (mod == null && ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) && DaiOfficialPatch.IsMovedAside(modsDir.FullName, backupFileName)))
                    {
                        if (!daiBlockedPacks.Contains(pack))
                            daiBlockedPacks.Add(pack);
                        if (mod != null && !daiBlockedMods.Contains(mod))
                            daiBlockedMods.Add(mod);
                        continue;
                    }
                    if (mod == null)
                    {
                        List<IFrostyMod> collections = availableMods.FindAll((IFrostyMod a) => a is FrostyModCollection);
                        foreach (FrostyModCollection collection in collections)
                        {
                            mod = collection.Mods.Find((FrostyMod a) => a.Filename == modEnabledPair[0]);
                            if (mod != null)
                                break;
                        }
                    }

                    if (pack.LoadMod(mod, isEnabled, backupFileName) && !loadedPacks.Contains(pack))
                        loadedPacks.Add(pack);
                }
            }

            // [Fork] one config save for all packs, not one per mod
            foreach (FrostyPack pack in loadedPacks)
                pack.WriteToConfig();
            if (loadedPacks.Count > 0)
                Config.Save();

            if (daiBlockedPacks.Count > 0)
                DaiRemoveAppliedOfficialPatch(daiBlockedPacks, daiBlockedMods);

            WrongGameMods.HandleStartup(modsDir, otherGameMods);

            if (packs.Count == 0)
                AddPack("Default");
            packsComboBox.ItemsSource = packs;

            if (App.LaunchGameImmediately)
            {
                int index = packs.FindIndex((FrostyPack a) => a.Name.Equals(App.LaunchProfile, StringComparison.OrdinalIgnoreCase));
                if (index == -1)
                {
                    FrostyMessageBox.Show(string.Format("Unable to find pack with name {0}. Launch request cancelled", App.LaunchProfile), "Universal Frosty Mod Manager");
                    App.LaunchGameImmediately = false;
                }
                else
                {
                    packsComboBox.SelectedIndex = index;
                    launchButton_Click(this, new RoutedEventArgs());
                    return;
                }
            }

            FillAdvancedMenu(advancedMenuItem.Items);

            if (toolsMenuItem.Items.Count != 0)
                toolsMenuItem.Items.Add(new Separator());

            TextBlock optionsIcon = new TextBlock() { Text = "\uE713" };
            optionsIcon.SetResourceReference(FrameworkElement.StyleProperty, "GlyphTextStyle");
            optionsIcon.SetResourceReference(TextBlock.ForegroundProperty, "IconBrush");

            MenuItem optionsMenuItem = new MenuItem()
            {
                Header = "Options",
                Icon = optionsIcon,
            };
            optionsMenuItem.Click += optionsMenuItem_Click;
            toolsMenuItem.Items.Add(optionsMenuItem);

            // [Fork] Help > Guides, the same menu as the Editor's
            if (GuideWindow.FillMenu(guidesMenuItem))
                guidesMenuItem.Visibility = Visibility.Visible;
            if (CommunityLinks.FillMenu(resourcesMenuItem))
                resourcesMenuItem.Visibility = Visibility.Visible;

            string selectedPackName = Config.Get<string>("SelectedPack", "", ConfigScope.Game);
            int selectedIndex = 0;
            if (selectedPackName != null)
            {
                selectedIndex = packs.FindIndex((FrostyPack a) => a.Name == selectedPackName);
                if (selectedIndex == -1)
                    selectedIndex = 0;
            }
            packsComboBox.SelectedIndex = selectedIndex;

            if (Config.Get("CollapseCategories", false))
            {
            }

            // [DAV fix] Veilguard only: d3d11.dll alone (e.g. ReShade) showed the Dex menu and tab for DAI and MEA
            // [Fork] the Dex page shows without Dex too, so players can find where to get it
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard))
            {
                dexInstalled = File.Exists($"{fs.BasePath}d3d11.dll") || File.Exists($"{fs.BasePath}DAVE.asi");
                RefreshDexMods();

                dexTabItem.Visibility = Visibility.Visible;
                v2DexTab.Visibility = Visibility.Visible;
                if (ui != null)
                    ui.DexTab.Visibility = Visibility.Visible;
                if (wb != null)
                    wb.DexTab.Visibility = Visibility.Visible;
                dexHeader.Visibility = Visibility.Visible;

                if (dexInstalled)
                {
                    dexInstall.Header = "Installed";
                    dexInstall.IsEnabled = false;

                    string d3d11 = "d3d11.dll";

                    if (File.Exists($"{fs.BasePath}DAVE.asi"))
                    {
                        d3d11 = "DAVE.asi";
                    }

                    App.Logger.Log($"DAVExtender(Dex) is installed: {fs.BasePath}{d3d11}");
                }
            }

            LoadedPluginsList.ItemsSource = App.PluginManager.LoadedPlugins;

            if (Config.Get("ApplyModOrder", "List") == "List")
            {
                orderComboBox.SelectedIndex = 0;
            }
            else if (Config.Get("ApplyModOrder", "List") == "Priority")
            {
                orderComboBox.SelectedIndex = 1;
            }

            if (Environment.CurrentDirectory.Contains("OneDrive"))
            {
                SystemSounds.Exclamation.Play();
                FrostyMessageBox.Show($"Your Frosty Mod Manager installation is located within OneDrive.\n\n{Environment.CurrentDirectory}\n\nThis is known to cause issues when creating symbolic links for ModData. Please move your installation to another location.", "Universal Frosty Mod Manager");
            }

            CheckGameFlags();

            if (!File.Exists($"{Frosty.Core.App.GlobalSettingsPath}/editor_config.json"))
            {
                openSettingsEditor.IsEnabled = false;
            }
            
            // [Fork] not while launching straight from the Load Profile window: the update window would open over the launch
            if (!App.LaunchAfterLoad && (Config.Get<bool>("UpdateCheck", true) || Config.Get<bool>("UpdateCheckPrerelease", false)))
            {
                App.CheckVersion();
            }

            GC.Collect();

            // [Fork] Launch on the Load Profile window, when ModData had to be built first
            if (App.LaunchAfterLoad)
            {
                App.LaunchAfterLoad = false;
                launchButton_Click(this, new RoutedEventArgs());
            }
        }

        private void RefreshDexMods()
        {
            var activeMods = new List<ActiveMod>();

            // [Fork] the folder name, not the pack name: spaces are left out of it
            string selectedPackName = Config.Get<string>("SelectedPack", "", ConfigScope.Game).CleanPackName();
            string modPath = $"{fs.BasePath}ModData\\{selectedPackName}\\Data\\DAVExtender";

            if (Directory.Exists(modPath))
            {
                dexMods.IsEnabled = true;
                
                string[] modDir = Directory.GetDirectories(modPath);

                foreach (var mod in modDir)
                {
                    string modJsonPath = $"{mod}\\dex.json";

                    if (File.Exists(modJsonPath))
                    {
                        string modJsonString = File.ReadAllText(modJsonPath);
                        ActiveMod modJson = Manifest.FromJson(modJsonString);

                        activeMods.Add(modJson);
                    }
                }
            }
            else
            {
                dexMods.IsEnabled = false;
            }

            LoadedDEXMods.ItemsSource = activeMods;

            if (!dexInstalled)
                dexHintText.Text = "DAVExtender (Dex) isn't installed. Dex mods need it to run. Get it from its Nexus Mods page and follow the install steps there, then restart Frosty.";
            else if (activeMods.Count == 0)
                dexHintText.Text = "No Dex mods in this pack yet. Dex mods show here once they're turned on in the pack and you Launch or Build ModData. Mods with a Dex part have a zip icon under Flags in the mod list.";
            dexHintText.Visibility = !dexInstalled || activeMods.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static void CheckGameFlags()
        {
            string processName = $"{ProfilesLibrary.ProfileName}.exe";
            string exePath = Path.Combine(Config.Get<string>("GamePath", "", ConfigScope.Game), processName);
            string keyName = (string)Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers")?.GetValue(exePath);

            if (keyName != null && keyName.Contains("DISABLEDXMAXIMIZEDWINDOWEDMODE"))
            {
                FrostyMessageBox.Show($"\"Disable full-screen optimisations\" is enabled for '{processName}'\n\nThis is known to cause issues when launching the game with Frosty. Please disable it prior to launch.", "Universal Frosty Mod Manager");
            }
        }

        private void addProfileButton_Click(object sender, RoutedEventArgs e)
        {
            var win = new Windows.AddProfileWindow("Add Pack", "Add", packs);
            win.ShowDialog();

            if (win.DialogResult == true)
            {
                AddPack(win.ProfileName);
            }
        }

        private void packsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            selectedPack = packsComboBox.SelectedItem as FrostyPack;
            appliedModsList.ItemsSource = selectedPack?.AppliedMods;

            // [Fork] the Applied ticks only change when the list refreshes
            if (e.RemovedItems.Count > 0)
                QueueFilterRefresh();

            if (selectedPack == null)
                return;

            selectedPack.AppliedModsUpdated -= SelectedProfile_AppliedModsUpdated;
            selectedPack.AppliedModsUpdated += SelectedProfile_AppliedModsUpdated;
            Config.Add("SelectedPack", selectedPack.Name, ConfigScope.Game);
            selectedPack.Refresh();
        }

        private void removeProfileButton_Click(object sender, RoutedEventArgs e)
        {
            if (packsComboBox.Items.Count == 1)
            {
                FrostyMessageBox.Show("There must be at least one active pack", "Universal Frosty Mod Manager");
                return;
            }

            if (FrostyMessageBox.Show("Are you sure you want to delete this pack?", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                Config.Remove(selectedPack.Name, ConfigScope.Pack);
                packs.Remove(selectedPack);

                // [Fork] the pack's own ModData folder (spaces left out), kept while another pack still uses it
                string folderName = selectedPack.Name.CleanPackName();
                DirectoryInfo di = new DirectoryInfo(fs.BasePath + "ModData\\" + folderName);
                if (di.Exists && !packs.Any(p => string.Equals(p.Name.CleanPackName(), folderName, StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                            FrostyModExecutor.SaveAddOnFiles(fs.BasePath, di.FullName);
                        WineSupport.PrepareDelete(di.FullName);
                        di.Delete(true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        App.Logger.LogWarning("ModData for this pack could not be deleted ({0})", ex.Message);
                        FrostyMessageBox.Show($"The pack was deleted, but its ModData folder could not be removed. Close the game if it's running, then delete it in Tools > Manage ModData.\r\n\r\n{ex.Message}", "Universal Frosty Mod Manager");
                    }
                }


                packsComboBox.Items.Refresh();
                packsComboBox.SelectedIndex = 0;
            }
        }

        private void packRename_Click(object sender, RoutedEventArgs e)
        {

            var win = new Windows.AddProfileWindow("Rename Pack", "Rename", packs, selectedPack.Name);
            win.ShowDialog();

            if (win.DialogResult == true)
            {
                string newPackName = win.ProfileName;
                var oldPack = selectedPack;
                if (newPackName == oldPack.Name)
                    return;

                Config.Rename(oldPack.Name, newPackName, ConfigScope.Pack);

                FrostyPack newPack = new FrostyPack(newPackName);
                foreach (FrostyAppliedMod mod in oldPack.AppliedMods)
                {
                    newPack.AppliedMods.Add(mod);
                }
                
                packs.Add(newPack);
                packs.Remove(oldPack);
                if (enabledAllPack == oldPack)
                    enabledAllPack = newPack;

                packsComboBox.Items.Refresh();
                packsComboBox.SelectedItem = newPack;
            }
        }

        private void packDuplicate_Click(object sender, RoutedEventArgs e)
        {

            var win = new Windows.AddProfileWindow("Duplicate Pack", "Duplicate", packs);
            win.ShowDialog();

            if (win.DialogResult == true)
            {
                string newPackName = win.ProfileName;
                var oldPack = selectedPack;

                Config.Add(newPackName, "", ConfigScope.Pack);

                FrostyPack newPack = new FrostyPack(newPackName);
                foreach (FrostyAppliedMod mod in oldPack.AppliedMods)
                {
                    // [Fork] with the same entries, turning a mod off did it in both packs
                    newPack.LoadMod(mod.Mod, mod.IsEnabled, mod.BackupFileName);
                }
                
                packs.Add(newPack);

                packsComboBox.Items.Refresh();
                packsComboBox.SelectedItem = newPack;
            }
        }
        private void removeButton_Click(object sender, RoutedEventArgs e)
        {
            int selectedIndex = appliedModsList.SelectedIndex;

            selectedPack.RemoveMods(appliedModsList.SelectedItems.Cast<FrostyAppliedMod>().ToList());

            appliedModsList.Items.Refresh();

            appliedModsList.SelectedIndex = selectedIndex;
            updateAppliedModButtons();

            // Re-run filter since we might be filtering on applied mods.
            RefreshFilter();
        }

        private void upButton_Click(object sender, RoutedEventArgs e)
        {
            // [Fork] with a folded category the rows move as shown
            if (MoveAppliedRows(true))
            {
            }
            else if (orderComboBox.SelectedIndex == 0)
            {
                for (int i = 0; i < (Keyboard.IsKeyDown(Key.LeftShift) ? 4 : 1); i++)
                {
                    selectedPack.MoveModsUp(appliedModsList.SelectedItems);
                }

                if (Keyboard.IsKeyDown(Key.LeftShift) && Keyboard.IsKeyDown(Key.LeftCtrl))
                {
                    selectedPack.MoveModsTop(appliedModsList.SelectedItems);
                }
            }
            else if (orderComboBox.SelectedIndex == 1)
            {
                for (int i = 0; i < (Keyboard.IsKeyDown(Key.LeftShift) ? 4 : 1); i++)
                {
                    selectedPack.MoveModsDown(appliedModsList.SelectedItems);
                }

                if (Keyboard.IsKeyDown(Key.LeftShift) && Keyboard.IsKeyDown(Key.LeftCtrl))
                {
                    selectedPack.MoveModsBottom(appliedModsList.SelectedItems);
                }
            }

            appliedModsList.Items.Refresh();

            updateAppliedModButtons();
        }

        private void downButton_Click(object sender, RoutedEventArgs e)
        {
            if (MoveAppliedRows(false))
            {
            }
            else if (orderComboBox.SelectedIndex == 0)
            {
                for (int i = 0; i < (Keyboard.IsKeyDown(Key.LeftShift) ? 4 : 1); i++)
                {
                    selectedPack.MoveModsDown(appliedModsList.SelectedItems);
                }

                if (Keyboard.IsKeyDown(Key.LeftShift) && Keyboard.IsKeyDown(Key.LeftCtrl))
                {
                    selectedPack.MoveModsBottom(appliedModsList.SelectedItems);
                }
            }
            else if (orderComboBox.SelectedIndex == 1)
            {
                for (int i = 0; i < (Keyboard.IsKeyDown(Key.LeftShift) ? 4 : 1); i++)
                {
                    selectedPack.MoveModsUp(appliedModsList.SelectedItems);
                }

                if (Keyboard.IsKeyDown(Key.LeftShift) && Keyboard.IsKeyDown(Key.LeftCtrl))
                {
                    selectedPack.MoveModsTop(appliedModsList.SelectedItems);
                }
            }

            appliedModsList.Items.Refresh();

            updateAppliedModButtons();
        }

        private void launchButton_Click(object sender, RoutedEventArgs e)
        {
            if (!AskDaiSavePatchVersion())
            {
                App.Logger.Log("Launch Cancelled");
                return;
            }
            AskSteamNoRestart();

            if (!CheckAntiCheat("Launch") || !CheckMecOfflineFix("Launch") || !CheckCryptBase("Launch") || !CheckModConflicts("Launch", null, true))
            {
                App.Logger.Log("Launch Cancelled");
                return;
            }

            int retCode = ApplyMods(false, false, out _);

            // [Fork] Diagnostic Logging: how the game runs and exits
            if (retCode == 0)
            {
                DiagnosticReport.WatchGame();
                lastLaunch = DateTime.Now;
            }

            // kill the application if launched from the command line
            if (App.LaunchGameImmediately)
                Close();
            // [Fork] Post Launch Behavior option
            else if (retCode != -1)
                PostLaunch.Apply(this, ProfilesLibrary.ProfileName, () => launchButton_Click(this, new RoutedEventArgs()));

            GC.Collect();
        }

        // the drive is gone, not the mods: keep the ModData or export that's there
        private bool ModsFolderMissing()
        {
            if (Directory.Exists(modsDir.FullName))
                return false;

            FrostyMessageBox.Show($"Frosty can't find its Mods folder:\r\n\r\n{modsDir.FullName}", "Universal Frosty Mod Manager");
            return true;
        }

        // [Fork] shared by Launch and Build ModData; buildOnly stops once ModData is written
        private int ApplyMods(bool buildOnly, bool forceRebuild, out bool built)
        {
            Config.Save();

            // initialize
            Frosty.Core.App.FileSystemManager = new FileSystemManager(Config.Get<string>("GamePath", "", ConfigScope.Game));
            foreach (FileSystemSource source in ProfilesLibrary.Sources)
                Frosty.Core.App.FileSystemManager.AddSource(source.Path, source.SubDirs);
            // [Fork] games with an encrypted initfs need the key here too (reported by shoushou1106)
            Frosty.Core.App.FileSystemManager.Initialize(KeyManager.Instance.GetKey("Key1"));

            built = false;
            if (buildOnly && fs.Head != startupHead)
            {
                if (FrostyMessageBox.Show($"{ProfilesLibrary.DisplayName} was updated after Frosty started, so Frosty needs to restart and update its cache before it can build ModData.\r\n\r\nRestart Frosty now?", "Build/Rebuild ModData", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    RestartIntoThisGame();
                return -1;
            }

            // Set selected pack
            App.SelectedPack = selectedPack.Name.CleanPackName();

            // get all applied mods
            List<string> modPaths = new List<string>();
            foreach (FrostyAppliedMod mod in selectedPack.AppliedMods)
            {
                if (mod.WillApply)
                    modPaths.Add(mod.Mod.Filename);
                else if (mod.IsEnabled && !mod.IsSeparator)
                {
                    if (ModsFolderMissing())
                        return -1;
                    App.Logger.LogWarning("{0} was left out: its files are no longer in the Mods folder", mod.Mod?.Filename ?? mod.BackupFileName);
                }
            }

            // combine stored args with launch args
            string additionalArgs = Config.Get<string>("CommandLineArgs", "", ConfigScope.Game) + " ";
            additionalArgs += App.LaunchArgs;

            // setup ability to cancel the process
            CancellationTokenSource cancelToken = new CancellationTokenSource();

            // launch
            int retCode = 0;
            FrostyModExecutor modExecutor = new FrostyModExecutor { BuildOnly = buildOnly, ForceRebuild = forceRebuild };
            modExecutor.AskDaiHairLodFix = mods => Dispatcher.Invoke(() => AskHairLodFix(mods));

            // [Fork] the Detailed view uses the splash banner, so it looks like the cache window
            SplashHeader header = null;
            if (ModManagerOptionsData.IsDetailedProgressView())
            {
                header = new SplashHeader();
                header.ShowProfile();
            }

            FrostyTaskWindow.ShowWithHeader(buildOnly ? "Building ModData" : "Launching", "", header, (task) =>
            {
                try
                {
                    // [Fork] launch plugins (Launch Platform, DatapathFix) only run when the game is launched
                    if (!buildOnly)
                        App.PluginManager.RunPreLaunchActions(task.TaskLogger, PluginManagerType.ModManager, cancelToken.Token);

                    retCode = modExecutor.Run(fs, cancelToken.Token, task.TaskLogger, modsDir.FullName, App.SelectedPack, additionalArgs.Trim(), modPaths.ToArray());

                    if (modExecutor.EndedGameOnly)
                        lastLaunch = DateTime.MinValue;

                    // [Fork] nothing was launched, so Launch Platform must not wait for the game
                    if (retCode != 0 && !FrostyModExecutor.IsGameRunning())
                        cancelToken.Cancel();

                    if (!buildOnly)
                        App.PluginManager.RunPostLaunchActions(task.TaskLogger, PluginManagerType.ModManager, cancelToken.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException || ex is SymbolicLinkException)
                {
                    retCode = -1;
                    cancelToken.Cancel();

                    if (!buildOnly)
                        App.PluginManager.RunPostLaunchActions(task.TaskLogger, PluginManagerType.ModManager, cancelToken.Token);

                    // process was cancelled
                    App.Logger.Log(buildOnly ? "Build Cancelled" : "Launch Cancelled");

                    string modDataPath = $"{fs.BasePath}ModData\\{App.SelectedPack}";

                    // [Fork] only ModData left half-written is deleted
                    if (modExecutor.ModDataChanging && Directory.Exists(modDataPath))
                    {
                        // [DS fix] keep what add-ons made there
                        if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
                            FrostyModExecutor.SaveAddOnFiles(fs.BasePath, modDataPath);
                        DeleteCancelledModData(modDataPath);
                    }
                    
                    if (ex is SymbolicLinkException symEx)
                    {
                        FrostyMessageBox.Show(symEx.Message, "Failed to Create Symbolic Link");
                        App.Logger.LogError(symEx.Message);
                        App.Logger.LogError($"Link: {symEx.LinkPath} -> Target: {symEx.TargetPath}");

                        if (symEx.InnerException is Win32Exception win32Ex)
                        {
                            App.Logger.LogError($"Win32 error code: {win32Ex.NativeErrorCode}");
                        }
                    }
                }

            }, showCancelButton: true, cancelCallback: (task) =>
            {
                if (!ConfirmStopApply(modExecutor))
                {
                    task.EnableCancel();
                    return;
                }

                task.Update("Cancelling...");
                cancelToken.Cancel();
            });

            RefreshDexMods();

            built = modExecutor.ModDataBuilt;
            return retCode;
        }

        // [Fork] a stray click or Esc threw away a long build; before ModData is touched it stops without asking
        private static bool ConfirmStopApply(FrostyModExecutor modExecutor)
        {
            if (!modExecutor.ModDataChanging || !Config.Get<bool>("ConfirmStopApply", true))
                return true;

            bool dontAsk = false;
            MessageBoxResult result = FrostyMessageBox.Show("Mods are still being applied. Stop now?\r\n\r\nYour game files aren't changed. The unfinished ModData is removed and built again on the next launch.", "Stop Applying Mods", MessageBoxButton.YesNo, ref dontAsk);
            if (dontAsk && result == MessageBoxResult.Yes)
            {
                Config.Add("ConfirmStopApply", false);
                Config.Save();
            }
            return result == MessageBoxResult.Yes;
        }

        // [Fork] a file still in use crashed the Mod Manager; ModData is rebuilt on the next launch either way
        private static void DeleteCancelledModData(string modDataPath)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    WineSupport.PrepareDelete(modDataPath);
                    Directory.Delete(modDataPath, true);
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (attempt == 5)
                    {
                        App.Logger.LogWarning("Could not remove all of the unfinished ModData ({0}). It will be rebuilt on the next launch.", e.Message);
                        return;
                    }
                    Thread.Sleep(500);
                }
            }
        }

        #region -- [Fork] Build ModData and the Advanced tools --

        private void buildModDataButton_Click(object sender, RoutedEventArgs e) => BuildModData(false);

        private void BuildModData(bool force)
        {
            if (!ConfirmIfGameStarting())
                return;

            // a forced rebuild comes from "Rebuild it anyway?", so these were answered moments ago
            if (!force && (!CheckAntiCheat("Build ModData") || !CheckModConflicts("Build ModData", null, true)))
                return;

            Stopwatch watch = Stopwatch.StartNew();
            if (ApplyMods(true, force, out bool built) != 0)
                return;

            string packName = selectedPack.Name;
            if (built)
            {
                string took = (watch.Elapsed.TotalMinutes >= 1) ? $"{(int)watch.Elapsed.TotalMinutes}m {watch.Elapsed.Seconds}s" : $"{watch.Elapsed.Seconds}s";
                FrostyMessageBox.Show($"ModData for pack \"{packName}\" was built in {took}.", "Build/Rebuild ModData");
            }
            else if (FrostyMessageBox.Show($"ModData for pack \"{packName}\" is already up to date.\r\n\r\nRebuild it anyway?", "Build/Rebuild ModData", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                BuildModData(true);
            }
        }

        private void advancedButton_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            advancedButton.ContextMenu.Items.Clear();
            FillAdvancedMenu(advancedButton.ContextMenu.Items);
        }

        private void advancedButton_Click(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = advancedButton.ContextMenu;
            advancedButton_ContextMenuOpening(sender, null);
            menu.PlacementTarget = advancedButton;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void advancedMenuItem_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            if (advancedMenuItem.Items.Count > 0 && advancedMenuItem.Items[0] is MenuItem header)
                header.Header = HeaderLabel("ModData for pack", selectedPack?.Name);
        }

        // a label can't be clicked, but the theme fades disabled items and their text, so opacity and colours are set here
        private static MenuItem HeaderItem(string label, string name = null) => new MenuItem { Header = HeaderLabel(label, name), IsEnabled = false, Opacity = 1 };

        private static TextBlock HeaderLabel(string label, string name = null)
        {
            TextBlock text = new TextBlock { FontWeight = FontWeights.SemiBold, Opacity = 1 };
            text.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
            text.Inlines.Add(new System.Windows.Documents.Run(label.ToUpperInvariant()));
            if (name != null)
            {
                System.Windows.Documents.Run nameRun = new System.Windows.Documents.Run(" " + name) { FontWeight = FontWeights.Bold };
                nameRun.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "FontColor");
                text.Inlines.Add(nameRun);
            }
            return text;
        }

        // the Advanced button and Tools > Advanced show the same tools
        private void FillAdvancedMenu(ItemCollection items)
        {
            items.Add(HeaderItem("ModData for pack", selectedPack?.Name));
            items.Add(CreateToolItem("Build/Rebuild ModData", "LucideBox", buildModDataButton_Click, "without launching"));
            items.Add(CreateToolItem("Delete ModData...", "LucideTrash", deleteModData_Click));
            items.Add(CreateToolItem("Open ModData Folder", "LucideFolder", openModDataFolder_Click));
            items.Add(CreateToolItem("Manage ModData", "LucideList", modDataMenuItem_Click, "all packs"));
            items.Add(new Separator());
            items.Add(HeaderItem("Cache"));
            items.Add(CreateToolItem("Delete Cache for This Game...", "LucideDatabase", deleteGameCache_Click, "restarts Frosty"));
            items.Add(CreateToolItem("Delete Cache for All Games...", "LucideDatabase", deleteAllCaches_Click, "restarts Frosty"));
            items.Add(new Separator());
            items.Add(HeaderItem("Backup and Restore"));
            items.Add(CreateToolItem("Back Up Settings...", "LucideArchive", backUpSettings_Click, "all games"));
            items.Add(CreateToolItem("Back Up Settings and Mods...", "LucideArchive", backUpEverything_Click, "all games"));
            items.Add(CreateToolItem("Restore From Backup...", "LucideArchiveRestore", restoreBackup_Click, "restarts Frosty"));
            items.Add(new Separator());
            items.Add(CreateToolItem("Back Up Keys...", "LucideKey", (s, e) => BackupTools.BackUpKeys(), "decryption keys"));
            items.Add(CreateToolItem("Restore Keys...", "LucideKey", (s, e) => BackupTools.RestoreKeys(), "decryption keys"));
        }

        private static MenuItem CreateToolItem(string header, string iconKey, RoutedEventHandler click, string hint = null)
        {
            System.Windows.Shapes.Path icon = new System.Windows.Shapes.Path();
            icon.SetResourceReference(FrameworkElement.StyleProperty, "LineIconStyle");
            icon.SetResourceReference(System.Windows.Shapes.Path.DataProperty, iconKey);

            MenuItem item = new MenuItem { Header = header, Icon = new Viewbox { Width = 16, Height = 16, Child = icon } };
            if (hint != null)
                item.InputGestureText = hint;
            item.Click += click;
            return item;
        }

        private string SelectedModDataPath => Path.Combine(fs.BasePath, "ModData", selectedPack.Name.CleanPackName());

        private void openModDataFolder_Click(object sender, RoutedEventArgs e)
        {
            string path = SelectedModDataPath;
            if (!Directory.Exists(path))
            {
                FrostyMessageBox.Show($"Pack \"{selectedPack.Name}\" has no ModData yet. Press Build/Rebuild ModData or Launch to make it.", "Open ModData Folder");
                return;
            }
            Process.Start("explorer.exe", $"\"{path}\"");
        }

        private void deleteModData_Click(object sender, RoutedEventArgs e)
        {
            string packName = selectedPack.Name;
            string folderName = packName.CleanPackName();
            if (!Directory.Exists(SelectedModDataPath))
            {
                FrostyMessageBox.Show($"Pack \"{packName}\" has no ModData to delete.", "Delete ModData");
                return;
            }

            string text = $"Delete the ModData for pack \"{packName}\"?\r\n\r\nThis is permanent. Frosty builds it again the next time you launch the game or press Build/Rebuild ModData.";
            List<string> sharing = packs.Where(p => p != selectedPack && string.Equals(p.Name.CleanPackName(), folderName, StringComparison.OrdinalIgnoreCase)).Select(p => $"\"{p.Name}\"").ToList();
            if (sharing.Count > 0)
                text += (sharing.Count == 1)
                    ? $"\r\n\r\nPack {sharing[0]} uses the same ModData folder ({folderName}), so it is deleted for that pack too."
                    : $"\r\n\r\nPacks {string.Join(", ", sharing)} use the same ModData folder ({folderName}), so it is deleted for them too.";
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace))
            {
                text += (Config.Get<bool>(DeadSpaceOptionsData.AddOnsKey, true, ConfigScope.Game) && Config.Get<bool>(DeadSpaceOptionsData.SaveFilesKey, true, ConfigScope.Game))
                    ? "\r\n\r\nNew files your add-ons made there while you played (like ReShade screenshots) are moved to the game folder first."
                    : "\r\n\r\nFiles your add-ons made there (like ReShade screenshots) are deleted too, because 'Save Add-on Files to the Game Folder' or 'Use Add-ons From the Game Folder' is off (Options > Dead Space).";
            }

            if (FrostyMessageBox.Show(text, "Delete ModData", MessageBoxButton.YesNo) != MessageBoxResult.Yes || !ConfirmIfGameStarting())
                return;

            List<string> left = null;
            FrostyTaskWindow.Show("Deleting ModData", "", (task) =>
            {
                FrostyModExecutor executor = new FrostyModExecutor { Logger = task.TaskLogger };
                if (executor.EndRunningGame(false))
                    left = FrostyModExecutor.DeleteModData(fs.BasePath, folderName);
            });
            RefreshDexMods();

            if (left == null)
                return;
            if (left.Count == 0)
            {
                App.Logger.Log("ModData for pack {0} deleted", packName);
                return;
            }

            string shown = string.Join("\r\n", left.Take(5)) + ((left.Count > 5) ? $"\r\n...and {left.Count - 5} more" : "");
            FrostyMessageBox.Show($"Some of the ModData couldn't be deleted. Frosty rebuilds it on the next launch anyway. To remove the rest, close anything using those files (or run Frosty as administrator) and delete it again.\r\n\r\n{shown}", "Delete ModData");
        }

        private void deleteGameCache_Click(object sender, RoutedEventArgs e) => DeleteCache(false);

        private void deleteAllCaches_Click(object sender, RoutedEventArgs e) => DeleteCache(true);

        private void DeleteCache(bool allGames)
        {
            string gameName = ProfilesLibrary.DisplayName;
            string title = allGames ? "Delete Cache for All Games" : "Delete Cache";
            // checked first: a Frosty started by a desktop shortcut can be waiting in the background for the game to close
            if (FrostyModExecutor.IsGameRunning())
            {
                FrostyMessageBox.Show($"Close {gameName} first. Frosty restarts after deleting the cache.", title);
                return;
            }
            string other = CacheTools.OtherFrostyRunning(out bool sameFolder);
            if (other != null)
            {
                FrostyMessageBox.Show(sameFolder
                    ? $"Close {other} first. It runs from the same folder, so it may be using this cache."
                    : $"Close {other} first. Frosty couldn't check which folder it runs from (it may belong to another Windows user), so it may be using this cache.", title);
                return;
            }

            string text = allGames
                ? $"Delete the cache for all games?\r\n\r\nThis is permanent. Frosty will restart and build a new cache for {gameName}. Other games build theirs the next time you load them."
                : $"Delete the cache for {gameName}?\r\n\r\nThis is permanent. Frosty will restart and build a new one.";
            if (FrostyMessageBox.Show(text, title, MessageBoxButton.YesNo) != MessageBoxResult.Yes || !ConfirmIfGameStarting())
                return;

            List<string> failed = allGames ? CacheTools.DeleteAllCaches() : CacheTools.DeleteGameCache(ProfilesLibrary.CacheName);
            if (failed.Count > 0)
            {
                bool restart = !File.Exists(CacheTools.MainCacheFile(ProfilesLibrary.CacheName));
                string files = string.Join("\r\n", failed.Take(5)) + ((failed.Count > 5) ? $"\r\n...and {failed.Count - 5} more" : "");
                FrostyMessageBox.Show(restart
                    ? $"Some cache files couldn't be deleted. Frosty will restart now and build a new cache. If that fails, close anything using these files and start Frosty again.\r\n\r\n{files}"
                    : $"Some cache files couldn't be deleted, so Frosty won't restart. Close anything that might be using these files and try again.\r\n\r\n{files}", title);
                if (!restart)
                    return;
            }

            App.Logger.Log(allGames ? "Cache deleted for all games" : "Cache deleted");
            RestartIntoThisGame();
        }

        // straight back into this game, without the Load Profile window and without changing Remember Profile Choice
        private void RestartIntoThisGame()
        {
            StoreWindowBounds();
            SaveColumnWidths();
            Config.Save();
            Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, $"-profile \"{ProfilesLibrary.ProfileName}\"") { WorkingDirectory = Environment.CurrentDirectory });
            restarting = true;
            Close();
        }

        private void backUpSettings_Click(object sender, RoutedEventArgs e) => BackUp(false);

        private void backUpEverything_Click(object sender, RoutedEventArgs e) => BackUp(true);

        private void BackUp(bool withMods)
        {
            SaveColumnWidths();
            Config.Save();
            BackupTools.BackUp(withMods);
        }

        private void restoreBackup_Click(object sender, RoutedEventArgs e)
        {
            if (FrostyModExecutor.IsGameRunning())
            {
                FrostyMessageBox.Show($"Close {ProfilesLibrary.DisplayName} first. Frosty restarts after restoring a backup.", "Restore From Backup");
                return;
            }
            if (!ConfirmIfGameStarting())
                return;

            // the safety copy and the restore window go by the settings on disk
            StoreWindowBounds();
            SaveColumnWidths();
            Config.Save();

            List<string> games = BackupTools.Restore(out bool modsOnly);
            if (games == null)
                return;

            if (modsOnly)
            {
                RestartIntoThisGame();
                return;
            }

            // back into this game if the backup has it, else the Load Profile window
            BackupTools.Restart(games.Contains(ProfilesLibrary.ProfileName) ? ProfilesLibrary.ProfileName : null);
            restarting = true;
            Close();
        }

        // a game started through Steam or the EA app takes a while to show up as running
        private bool ConfirmIfGameStarting()
        {
            double seconds = (DateTime.Now - lastLaunch).TotalSeconds;
            if (seconds > 90 || FrostyModExecutor.IsGameRunning())
                return true;

            string ago = (seconds < 2) ? "just now" : $"{(int)seconds} seconds ago";
            return FrostyMessageBox.Show($"{ProfilesLibrary.DisplayName} was launched {ago} and may still be starting.\r\n\r\nContinue anyway?", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        }

        #endregion

        // [Fork] the Options checkbox alone decides whether this is asked, so a "No" is asked again next launch
        // false when the player cancelled, so nothing should be launched
        internal static bool AskDaiSavePatchVersion()
        {
            if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) || !Config.Get<bool>(DaiPatchVersion.AskKey, true, ConfigScope.Game))
                return true;

            int gamePatch = DaiPatchVersion.GetGamePatchVersion(Config.Get<string>("GamePath", "", ConfigScope.Game));
            SortedDictionary<int, int> saves = DaiPatchVersion.ScanSaves();
            if (gamePatch < 0 || saves.Count == 0)
                return true;

            int needed = saves.Keys.Last();
            int current = DaiPatchVersion.GetChosenVersion(gamePatch);
            if (needed <= current)
                return true;

            List<int> higher = saves.Keys.Where(v => v > current).ToList();
            int count = higher.Sum(v => saves[v]);
            string made = (higher.Count == 1) ? $"patch {needed}" : $"patches {higher[0]} to {needed}";
            string text = $"{count} of your saves were made with {made} (usually by DAI Mod Manager). Frosty currently reports patch {current} to the game, so they won't load.\r\n\r\n"
                + $"Report patch {needed} to the game so they load?\r\n\r\n"
                + $"Warning: saves you make afterwards record patch {needed} too, and will then only load when the game is launched through Frosty (or DAI Mod Manager), not when it is started normally.\r\n\r\n"
                + $"Back up your saves first. Frosty only reads them and never changes them, but a copy is always good to have. Yes also opens the save folder:\r\n{DaiPatchVersion.SaveFolder}\r\n\r\n"
                + $"No keeps patch {current} and launches. Cancel doesn't launch the game.\r\n\r\n"
                + "Tick 'Don't ask again' to stop this question. It can be turned back on with 'Ask When Saves Need a Higher Patch' under Options > Dragon Age Inquisition, where the patch can also be changed later.";

            // the X counts as Cancel
            bool dontAskAgain = false;
            MessageBoxResult answer = FrostyMessageBox.Show(text, "Universal Frosty Mod Manager", MessageBoxButton.YesNoCancel, ref dontAskAgain);
            if (answer != MessageBoxResult.Yes && answer != MessageBoxResult.No)
                return false;

            if (dontAskAgain)
                Config.Add(DaiPatchVersion.AskKey, false, ConfigScope.Game);

            if (answer == MessageBoxResult.Yes)
            {
                Config.Add(DaiPatchVersion.VersionKey, needed, ConfigScope.Game);
                Process.Start("explorer.exe", $"\"{DaiPatchVersion.SaveFolder}\"");
            }
            return true;
        }

        private static bool askedSteamNoRestart;

        // [DAV fix] a Steam in compatibility mode passes it on to the game it restarts, so offer Skip Steam Restart
        internal static void AskSteamNoRestart()
        {
            // the Steam protocol and Linux start the game through Steam, which the file can't prevent
            if (askedSteamNoRestart
                || !ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeTheVeilguard)
                || Config.Get<bool>(VeilguardOptionsData.SteamNoRestartKey, false)
                || !Config.Get<bool>(VeilguardOptionsData.SteamNoRestartAskKey, true)
                || Config.Get<bool>("UseSteamProtocol", false)
                || WineSupport.IsWine
                || !SteamCompatMode.IsSteamCopy(Config.Get<string>("GamePath", "", ConfigScope.Game), Frosty.Core.App.FileSystemManager?.Head ?? 0))
                return;

            string layer = SteamCompatMode.Find();
            if (layer == null)
                return;

            App.Logger.Log("Steam is running in Windows compatibility mode ({0})", layer);
            string text = $"Steam is running in Windows compatibility mode ({layer}). Steam passes that mode on to Veilguard when it restarts the game, Frosty's mod support can't load, and the game closes right after launch.\r\n\r\n"
                + "Turn on Skip Steam Restart? Frosty puts a steam_appid.txt file in the game folder so Steam doesn't restart the game. The Steam overlay may not show.\r\n\r\n"
                + "To fix this for good, take Steam out of compatibility mode.\r\n\r\n"
                + "No launches the game as before. Tick 'Don't ask again' to stop this question. Both can be changed later under Options > Dragon Age The Veilguard.";

            askedSteamNoRestart = true;
            bool dontAskAgain = false;
            MessageBoxResult answer = FrostyMessageBox.Show(text, "Frosty Mod Manager", MessageBoxButton.YesNo, ref dontAskAgain);
            if (dontAskAgain)
                Config.Add(VeilguardOptionsData.SteamNoRestartAskKey, false);
            if (answer == MessageBoxResult.Yes)
                Config.Add(VeilguardOptionsData.SteamNoRestartKey, true);
            Config.Save();
        }

        private void FrostyWindow_Closing(object sender, CancelEventArgs e)
        {
            FloatingPanesClosing();
            SaveColumnWidths();

            // [Fork] already saved; saving again could clash with the restarted Mod Manager reading it
            if (!restarting)
                Config.Save();
        }

        // [Fork] an imported pack never takes over an existing pack's name and mod list
        private string UniquePackName(string packName)
        {
            string name = string.IsNullOrWhiteSpace(packName) ? "Imported Pack" : packName.Trim();
            string unique = name;
            for (int i = 2; packs.Any(p => string.Equals(p.Name, unique, StringComparison.OrdinalIgnoreCase)); i++)
                unique = $"{name} ({i})";
            return unique;
        }

        private bool AddPack(string packName)
        {
            FrostyPack pack = new FrostyPack(packName);

            packs.Add(pack);
            packsComboBox.Items.Refresh();
            packsComboBox.SelectedItem = pack;

            Config.Add(pack.Name, "", ConfigScope.Pack);

            return true;
        }

        // [Fork] not Checked and Unchecked: those also come when a row is built, and each one saved the settings
        private void enabledCheckBox_Click(object sender, RoutedEventArgs e) => selectedPack.Refresh();

        private void installModButton_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                // [DAI fix] .daimod is only offered for DAI
                Filter = ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition)
                    ? "(All supported formats)|*.fbmod;*.rar;*.zip;*.7z;*.daimod" + "|*.fbmod (Frostbite Mod)|*.fbmod" + "|*.rar (Rar File)|*.rar" + "|*.zip (Zip File)|*.zip" + "|*.7z (7z File)|*.7z" + "|*.daimod (DragonAge Mod)|*.daimod"
                    : "(All supported formats)|*.fbmod;*.rar;*.zip;*.7z" + "|*.fbmod (Frostbite Mod)|*.fbmod" + "|*.rar (Rar File)|*.rar" + "|*.zip (Zip File)|*.zip" + "|*.7z (7z File)|*.7z",
                Title = "Install Mod",
                Multiselect = true
            };

            if (ofd.ShowDialog() == true)
            {
                InstallMods(ofd.FileNames);
            }

            ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            view.Refresh();
        }

        private void uninstallModButton_Click(object sender, RoutedEventArgs e)
        {
            // Copy the selected items into a separate list to avoid modifying the collection while iterating.
            List<IFrostyMod> mods = availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().ToList();
            if (mods.Any(mod => mod is FrostyModCollection))
                AskUninstallMods(mods);
            else
                UninstallMods(mods);
        }

        // [Fork] a collection's mods that go with it: not those installed on their own, listed in a pack or needed by another installed mod
        private List<string> CollectionModsToDelete(List<IFrostyMod> removing)
        {
            if (!Config.Get<bool>("DeleteCollectionMods", true))
                return new List<string>();
            HashSet<string> own = OwnMods();
            HashSet<string> inUse = ModFilesInUse(availableMods.Except(removing));
            return CollectionMods(removing).Where(mod => !own.Contains(mod.Filename)).Select(mod => Path.GetFullPath(mod.Path)).Where(path => !inUse.Contains(path)).ToList();
        }

        // next to the collection only: its list can name files in other folders
        private static List<FrostyMod> CollectionMods(IEnumerable<IFrostyMod> mods)
        {
            return mods.OfType<FrostyModCollection>().SelectMany(c => c.Mods.Where(mod => string.Equals(Path.GetDirectoryName(Path.GetFullPath(mod.Path)), Path.GetDirectoryName(Path.GetFullPath(c.Path)), StringComparison.OrdinalIgnoreCase))).GroupBy(mod => Path.GetFullPath(mod.Path), StringComparer.OrdinalIgnoreCase).Select(same => same.First()).ToList();
        }

        private void UninstallMods(List<IFrostyMod> removing)
        {
            HashSet<string> inUse = ModFilesInUse(availableMods.Except(removing));
            List<string> inside = CollectionModsToDelete(removing);
            List<IFrostyMod> stayed = new List<IFrostyMod>();
            List<string> notDeleted = new List<string>(), forGood = new List<string>();
            IntPtr owner = new WindowInteropHelper(this).Handle;
            BackupTools.ShowTask("Uninstalling Mods", "", (task) =>
            {
                int done = 0;
                foreach (IFrostyMod mod in removing)
                {
                    task.Update(mod.Filename, done++ * 100.0 / (removing.Count + inside.Count));
                    if (!DeleteModFiles(Path.GetFullPath(mod.Path), inUse, owner, notDeleted, forGood))
                        stayed.Add(mod);
                }

                inUse.UnionWith(ModFilesInUse(stayed));
                foreach (string path in inside)
                {
                    task.Update(Path.GetFileName(path), done++ * 100.0 / (removing.Count + inside.Count));
                    DeleteModFiles(path, inUse, owner, notDeleted, forGood);
                }
            });

            List<IFrostyMod> removed = removing.Except(stayed).ToList();
            foreach (IFrostyMod mod in removed)
            {
                // remove from available list
                availableMods.Remove(mod);

                // remove from current pack
                selectedPack.AppliedMods.RemoveAll((FrostyAppliedMod a) => a.Mod != null && SameModFile(a.Mod, mod));
            }
            ListCollectionMods(removed);
            ForgetOwnMods(removed.Select(mod => mod.Path).Concat(inside));

            // [Fork] once after the loop: a full list refresh per mod made big uninstalls slow
            RefreshFilter();

            availableModsList.SelectedItem = null;
            ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
            view.Refresh();

            selectedPack.Refresh();
            appliedModsList.Items.Refresh();
            UpdateNotInstalled();

            Func<List<string>, string> list = files => string.Join("\r\n", files.Take(10)) + (files.Count > 10 ? $"\r\n...and {files.Count - 10} more (see the log)" : "");
            string message = notDeleted.Count == 0 ? "Mod(s) has been successfully uninstalled" : "These files could not be deleted:\r\n" + list(notDeleted);
            if (forGood.Count > 0)
                message += $"\r\n\r\nThe {RecycleBin.Name} couldn't take these files, so they were deleted for good:\r\n" + list(forGood);
            FrostyMessageBox.Show(message, "Universal Frosty Mod Manager");
        }

        // [Fork] the mods a removed collection left behind get their own rows back
        private void ListCollectionMods(IEnumerable<IFrostyMod> removed)
        {
            HashSet<string> listed = ModFilesInUse(availableMods);
            List<FrostyMod> left = CollectionMods(removed).Where(mod => File.Exists(mod.Path) && !listed.Contains(Path.GetFullPath(mod.Path))).ToList();
            foreach (FrostyMod mod in left)
            {
                try
                {
                    AddMod(mod.Path, mod.NewFormat ? 1 : 0);
                }
                catch (Exception e)
                {
                    App.Logger.LogError("Could not load {0}: {1}", mod.Filename, e.Message);
                }
            }
            if (left.Count > 0)
                GroupAvailableMods();
        }

        private const string OwnModsKey = "OwnMods";

        private static IEnumerable<string> SavedOwnMods() => Config.Get<string>(OwnModsKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

        // [Fork] file names a collection never takes along when it's uninstalled
        private HashSet<string> OwnMods()
        {
            IEnumerable<string> inPacks = packs.SelectMany(pack => pack.AppliedMods).Where(applied => !applied.IsSeparator).Select(applied => applied.Mod?.Filename ?? applied.BackupFileName);
            return new HashSet<string>(SavedOwnMods().Concat(inPacks), StringComparer.OrdinalIgnoreCase);
        }

        private static void AddOwnMods(IEnumerable<string> names) => SaveOwnMods(SavedOwnMods().Concat(names));

        private static void ForgetOwnMods(IEnumerable<string> paths)
        {
            HashSet<string> gone = new HashSet<string>(paths.Where(path => !File.Exists(path)).Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
            SaveOwnMods(SavedOwnMods().Where(name => !gone.Contains(name)));
        }

        private static void SaveOwnMods(IEnumerable<string> mods)
        {
            string names = string.Join("|", mods.Distinct(StringComparer.OrdinalIgnoreCase));
            if (names == Config.Get<string>(OwnModsKey, "", ConfigScope.Game))
                return;
            Config.Add(OwnModsKey, names, ConfigScope.Game);
            Config.Save();
        }

        // [Fork] only this mod's own name_NN.archive files, not those of a mod whose name starts the same
        internal static List<string> ModArchives(string modPath)
        {
            string folder = Path.GetDirectoryName(modPath);
            if (!modPath.EndsWith(".fbmod", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(folder))
                return new List<string>();

            string baseName = Path.GetFileNameWithoutExtension(modPath);
            Regex archive = new Regex("^" + Regex.Escape(baseName) + @"_[0-9]+\.archive$", RegexOptions.IgnoreCase);
            return Directory.GetFiles(folder, baseName + "_*.archive").Where(f => archive.IsMatch(Path.GetFileName(f))).ToList();
        }

        internal static HashSet<string> ModFilesInUse(IEnumerable<IFrostyMod> mods)
        {
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (IFrostyMod mod in mods)
            {
                if (!string.IsNullOrEmpty(mod.Path))
                    paths.Add(Path.GetFullPath(mod.Path));
                if (mod is FrostyModCollection collection)
                {
                    foreach (string listed in collection.ListedModPaths)
                        paths.Add(Path.GetFullPath(listed));
                }
            }
            return paths;
        }

        // [Fork] to the Recycle Bin, each file logged; false when the mod's own file is still there
        private bool DeleteModFiles(string modPath, HashSet<string> inUse, IntPtr owner, List<string> notDeleted, List<string> forGood)
        {
            if (inUse.Contains(modPath))
            {
                App.Logger.Log("Kept {0}: another installed mod uses it", Path.GetFileName(modPath));
                return true;
            }

            List<string> files = new List<string> { modPath };
            files.AddRange(ModArchives(modPath));
            // [DAI fix] and the copy kept for Reconfigure
            if (modPath.EndsWith(".fbmod", StringComparison.OrdinalIgnoreCase))
                files.AddRange(new[] { DaiOriginalPath(Path.GetFileNameWithoutExtension(modPath)), DaiSettingsPath(Path.GetFileNameWithoutExtension(modPath)) });

            foreach (string file in files.Where(File.Exists))
            {
                string problem = RecycleBin.Send(file, owner, out bool binCantTakeIt);
                if (problem != null && binCantTakeIt)
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        problem = e.Message;
                    }
                }

                if (!File.Exists(file))
                {
                    App.Logger.Log("Uninstall: {0} {1}", file, problem == null ? "moved to the " + RecycleBin.Name : $"deleted for good ({problem})");
                    if (problem != null)
                        forGood.Add(Path.GetFileName(file));
                    continue;
                }

                App.Logger.LogWarning("Uninstall: {0} could not be deleted: {1}", file, problem);
                notDeleted.Add($"{Path.GetFileName(file)}: {problem}");
                if (file == modPath)
                    return false;
            }
            return true;
        }

        // [Fork] -2 (another game) now also covers new-format mods, and modProfile names that game
        // 0x4000: the end of the file is missing, only looked for when installing
        private int VerifyMod(Stream stream, out string modProfile, bool installing = false)
        {
            modProfile = null;
            try
            {
                return ReadModHeader(stream, out modProfile, installing);
            }
            catch (Exception ex)
            {
                // a web page or a download that was cut off, saved as .fbmod
                if (ex is IOException)
                    App.Logger.LogError("Could not read a mod file: {0}", ex.Message);
                return -1;
            }
        }

        private int ReadModHeader(Stream stream, out string modProfile, bool installing)
        {
            modProfile = null;
            using (OldFrostyModReader reader = new OldFrostyModReader(stream))
            {
                ulong magic = reader.ReadULong();
                if (magic != FrostyMod.Magic)
                {
                    reader.Position = 0;

                    DbObject modObj = reader.ReadDbObject();
                    if (modObj == null)
                        return -1;

                    modProfile = modObj.GetValue<string>("gameProfile");
                    if (modProfile == null)
                        return -1;
                    if (!string.Equals(modProfile, ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase))
                        return -2;

                    if (modObj.GetValue<int>("gameVersion") != fs.Head)
                        return 1;
                }
                else
                {
                    reader.Position = 0;
                    using (FrostyModReader modReader = new FrostyModReader(stream))
                    {
                        modProfile = modReader.ProfileName;
                        if (!modReader.IsValid)
                            return (!string.IsNullOrEmpty(modProfile) && !string.Equals(modProfile, ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase)) ? -2 : -1;

                        int cutOff = 0;
                        if (installing)
                        {
                            modReader.ReadModDetails();
                            modReader.ReadResources();
                            cutOff = modReader.IsCutOff() ? 0x4000 : 0;
                        }

                        return (modReader.GameVersion != fs.Head ? 0x8001 : 0x8000) | cutOff;
                    }
                }
            }

            return 0;
        }

        private FrostyMod AddMod(string modFilename, int format)
        {
            FrostyMod mod = LoadMod(modFilename, format);
            lock (availableMods)
            {
                availableMods.Add(mod);
            }

            return mod;
        }

        // [Fork] shown on the description page and pane instead of the install popup
        private string GameVersionWarning(FrostyMod mod)
        {
            uint modVersion = (uint)mod.GameVersion;
            string yours = DiagnosticLog.DescribeGameVersion(fs.Head);
            if (modVersion == 0)
                return $"This mod may have been made for a different version of the game, so there could be issues. Your game version: {yours}.";

            // [DAV fix] each store has its own version numbers, so they're compared by patch
            int modPatch = GameVersions.VeilguardPatch(mod.GameVersion), yourPatch = GameVersions.VeilguardPatch((int)fs.Head);
            bool byPatch = modPatch >= 0 && yourPatch >= 0;
            string madeFor = byPatch && modPatch == yourPatch ? "another store's copy" : (byPatch ? modPatch < yourPatch : modVersion < fs.Head) ? "an earlier version" : "a newer version";
            return $"This mod was made for {madeFor} of the game, so there could be issues. Made for game version {DiagnosticLog.DescribeGameVersion(modVersion)}, your game version: {yours}.";
        }

        // [DAI fix] shared with Reconfigure
        private FrostyMod LoadMod(string modFilename, int format)
        {
            FrostyMod mod = null;
            if (format == 1)
            {
                mod = new FrostyMod(modFilename);
            }
            else
            {
                DbObject modObj = null;
                using (DbReader reader = new DbReader(new FileStream(modFilename, FileMode.Open, FileAccess.Read), null))
                    modObj = reader.ReadDbObject();

                mod = new FrostyMod(modFilename, modObj);
            }

            if ((uint)mod.GameVersion != fs.Head)
                mod.AddWarning(GameVersionWarning(mod));

            // [Fork] legacy-format mods have no resource list; [DAV fix] the files come from SwapLibraryFiles
            string[] swapLibraryFiles = SwapLibraryFilesForGame();
            foreach (BaseModResource resource in mod.NewFormat && swapLibraryFiles.Length > 0 ? mod.Resources : Enumerable.Empty<BaseModResource>())
            {
                if (resource.Type == ModResourceType.Ebx && swapLibraryFiles.Contains(resource.Name))
                {
                    mod.ModDetails.HasRootResource = true;
                    break;
                }
            }

            return mod;
        }

        private FrostyModCollection AddCollection(string collectionFilename, int format)
        {
            FrostyModCollection collection = null;
            try
            {
                collection = new FrostyModCollection(collectionFilename);
            }
            catch (Exception e)
            {
                // [Fork] this runs on a worker thread, where a message box throws
                App.Logger.LogError("Could not load {0}: {1}", Path.GetFileName(collectionFilename), e.Message);
                return null;
            }

            if (collection.Mods == null)
            {
                App.Logger.LogError("Could not load {0}: not a mod collection", Path.GetFileName(collectionFilename));
                return null;
            }

            foreach (FrostyMod mod in collection.Mods)
            {
                lock (availableMods)
                {
                    int index = availableMods.FindIndex((IFrostyMod a) => string.Equals(a.Filename, mod.Filename, StringComparison.OrdinalIgnoreCase));
                    if (index != -1)
                    {
                        availableMods.RemoveAt(index);
                    }
                }
            }

            lock (availableMods)
            {
                // [Fork] installing a collection again used to list it twice
                availableMods.RemoveAll(a => a is FrostyModCollection && string.Equals(a.Filename, collection.Filename, StringComparison.OrdinalIgnoreCase));
                availableMods.Add(collection);
            }

            return collection;
        }

        private void exitMenuItem_Click(object sender, RoutedEventArgs e)
            => Close();

        private void availableModsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (deselectingHiddenMods)
                return;

            if ((ListView)e.OriginalSource != availableModsList)
            {
                availableModsList.SelectedIndex = -1;
            }
            else
            {
                NewModsSelectionChanged(e);
                if (DeselectHiddenMods())
                    return;
            }

            ShowSelectedMod(((ListView)e.OriginalSource).SelectedItem as IFrostyMod);
        }

        private void ShowSelectedMod(IFrostyMod mod)
        {
            if (HasDetailsPanel)
            {
                uninstallModButton.IsEnabled = addModButton.IsEnabled = mod != null;
                pickedMod = mod;
                UpdateDetails();
                return;
            }

            if (mod == null)
            {
                uninstallModButton.IsEnabled = false;
                addModButton.IsEnabled = false;

                if (tabControl.SelectedIndex == 1)
                    tabControl.SelectedIndex = 0;

                modDescTabItem.Visibility = Visibility.Collapsed;
                modDescTabItem.Content = null;

                return;
            }

            ShowModDescription(mod);

            uninstallModButton.IsEnabled = true;
            addModButton.IsEnabled = true;
        }

        private void ShowModDescription(IFrostyMod mod)
        {
            FrostyModDescription modDescPanel = new FrostyModDescription { Mod = mod };
            modDescPanel.ScreenshotClicked += ModDescPanel_ScreenshotClicked;

            modDescTabItem.Content = modDescPanel;
            modDescTabItem.Visibility = Visibility.Visible;
        }

        private void ModDescPanel_ScreenshotClicked(object sender, ScreenshotButtonEventArgs e)
        {
            imagePanel.Visibility = Visibility.Visible;
            screenshotImage.Source = e.Screenshot;
        }

        private void largeScreenshot_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
                return;

            imagePanel.Visibility = Visibility.Collapsed;
        }

        // [Fork] only mod files can be dropped on the window itself
        private void FrostyWindow_DragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop, true))
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
            }
        }

        // [Fork] the empty space under the last applied mod moves dropped mods to the bottom
        private void appliedModsSpace_DragOver(object sender, DragEventArgs e)
        {
            if (AppliedModsDrag(e) == null)
                return;
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }

        private void appliedModsSpace_Drop(object sender, DragEventArgs e)
        {
            IDragInfo dragInfo = AppliedModsDrag(e);
            if (dragInfo == null)
                return;

            e.Handled = true;
            DropInfo dropInfo = new DropInfo(appliedModsList, e, dragInfo, EventType.Bubbled) { Effects = DragDropEffects.Move };
            GongSolutions.Wpf.DragDrop.DragDrop.GetDropHandler(appliedModsList)?.Drop(dropInfo);
            e.Effects = DragDropEffects.Move;
        }

        private IDragInfo AppliedModsDrag(DragEventArgs e)
        {
            IDragInfo dragInfo = ModListDragHandler.Current;
            return dragInfo?.VisualSource == appliedModsList && e.Data.GetDataPresent(dragInfo.DataFormat.Name) ? dragInfo : null;
        }

        private void FrostyWindow_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop, true) == true)
            {
                string[] filenames = (string[])e.Data.GetData(DataFormats.FileDrop, true);
                InstallMods(filenames);

                ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
                view.Refresh();
            }
        }

        #region -- [DAI fix] .daimod conversion helpers --

        private static string DaiXmlText(System.Xml.XmlElement parent, string childName)
        {
            if (parent == null || parent[childName] == null)
                return "";
            return parent[childName].InnerText;
        }

        private static byte[] DaiHexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0)
                return null;

            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[i]))
                    return null;
            }
            return bytes;
        }

        private static long DaiDecompressedLength(byte[] data)
        {
            try
            {
                using (CasReader reader = new CasReader(new MemoryStream(data)))
                    return reader.Read().Length;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        // chunk meta is a hex string of a DbObject fragment
        private static int DaiParseFirstMip(string metaHex)
        {
            if (string.IsNullOrEmpty(metaHex) || metaHex == "00")
                return -1;

            byte[] meta = DaiHexToBytes(metaHex);
            if (meta == null)
                return -1;

            byte[] key = Encoding.ASCII.GetBytes("firstMip\0");
            for (int i = 0; i + key.Length + 4 <= meta.Length; i++)
            {
                bool match = true;
                for (int k = 0; k < key.Length; k++)
                {
                    if (meta[i + k] != key[k])
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                    return DaiReadMipValue(meta, i + key.Length);
            }

            // not found: the old fixed position (hex char 20 = byte 10), read little-endian
            if (meta.Length >= 14)
                return DaiReadMipValue(meta, 10);

            return -1;
        }

        private class DaiTextureLayout
        {
            public int MipCount;
            public int FirstMip;
            public uint[] MipSizes;
        }

        // the <resource> elements, counted the way the converter and the bundle entry ids count them
        private static List<ScriptResourceEntry> DaiReadScriptEntries(string xml)
        {
            System.Xml.XmlDocument doc = new System.Xml.XmlDocument();
            doc.LoadXml(xml);

            List<ScriptResourceEntry> entries = new List<ScriptResourceEntry>();
            System.Xml.XmlElement resourcesElem = doc["daimod"]?["resources"];
            if (resourcesElem == null)
                return entries;

            foreach (System.Xml.XmlNode node in resourcesElem.ChildNodes)
            {
                if (node is System.Xml.XmlElement elem)
                {
                    int resId;
                    if (!int.TryParse(elem.GetAttribute("resourceId"), out resId))
                        resId = -1;
                    entries.Add(new ScriptResourceEntry { Name = elem.GetAttribute("name"), ResourceId = resId });
                }
            }
            return entries;
        }

        // null entries: no script, everything as in the file
        private static bool DaiEntryEnabled(List<ScriptResourceEntry> entries, int index) => entries == null || index >= entries.Count || entries[index].Enabled;

        // keyed by the chunk id each texture points at
        private static Dictionary<Guid, DaiTextureLayout> DaiReadTextureLayouts(System.Xml.XmlElement resourcesElem, List<byte[]> resources, List<ScriptResourceEntry> scriptEntries)
        {
            const uint TextureResType = 0x5C4954A6;
            Dictionary<Guid, DaiTextureLayout> layouts = new Dictionary<Guid, DaiTextureLayout>();

            int index = -1;
            foreach (System.Xml.XmlNode node in resourcesElem.ChildNodes)
            {
                System.Xml.XmlElement elem = node as System.Xml.XmlElement;
                if (elem == null)
                    continue;
                index++;
                if (elem.GetAttribute("type") != "res" || elem.GetAttribute("action") == "remove" || !DaiEntryEnabled(scriptEntries, index))
                    continue;

                uint resType;
                int resId;
                if (!uint.TryParse(elem.GetAttribute("resType"), out resType) || resType != TextureResType)
                    continue;
                if (!int.TryParse(elem.GetAttribute("resourceId"), out resId))
                    resId = -1;
                if (scriptEntries != null && index < scriptEntries.Count)
                    resId = scriptEntries[index].ResourceId;
                if (resId < 0 || resId >= resources.Count)
                    continue;

                byte[] header;
                try
                {
                    using (CasReader reader = new CasReader(new MemoryStream(resources[resId])))
                        header = reader.Read();
                }
                catch (Exception)
                {
                    continue;
                }

                // DAI texture header: 26 = mipCount, 27 = firstMip, 28 = chunkId, 44 = mipSizes[15]
                if (header == null || header.Length < 104)
                    continue;

                DaiTextureLayout layout = new DaiTextureLayout
                {
                    MipCount = header[26],
                    FirstMip = header[27],
                    MipSizes = new uint[15]
                };
                for (int i = 0; i < 15; i++)
                    layout.MipSizes[i] = BitConverter.ToUInt32(header, 44 + i * 4);

                byte[] guidBytes = new byte[16];
                Array.Copy(header, 28, guidBytes, 0, 16);
                layouts[new Guid(guidBytes)] = layout;
            }

            return layouts;
        }

        // same split as Utils.CompressTexture; false if there is no block boundary at firstMip
        private static bool DaiCalcTextureRange(DaiTextureLayout layout, byte[] chunkData,
            ref int firstMip, ref uint logicalOffset, ref uint logicalSize, ref uint rangeStart, ref uint rangeEnd)
        {
            if (layout.MipCount <= 1 || layout.MipCount > 15 || layout.FirstMip <= 0 || layout.FirstMip >= layout.MipCount)
                return false;

            long total = 0;
            for (int i = 0; i < layout.MipCount; i++)
                total += layout.MipSizes[i];
            if (total <= 0x10000)
                return false;

            // as in Utils.CompressTexture, the range keeps a 0x10000 minimum but the logical offset doesn't
            long first = 0, second = total, newLogicalOffset = 0;
            for (int i = 0; i < layout.FirstMip; i++)
            {
                if (second > 0x10000)
                {
                    first += layout.MipSizes[i];
                    second -= layout.MipSizes[i];
                }
                newLogicalOffset += layout.MipSizes[i];
            }

            // find the block that starts at uncompressed offset "first"
            long compressedPos = 0, uncompressedPos = 0, splitPos = -1;
            while (compressedPos + 8 <= chunkData.Length)
            {
                if (uncompressedPos == first)
                    splitPos = compressedPos;

                int p = (int)compressedPos;
                int decompressedSize = (chunkData[p] << 24) | (chunkData[p + 1] << 16) | (chunkData[p + 2] << 8) | chunkData[p + 3];
                ushort compressCode = (ushort)((chunkData[p + 4] << 8) | chunkData[p + 5]);
                int blockSize = (chunkData[p + 6] << 8) | chunkData[p + 7];

                // DAI block codes: 0x0270 = zlib, 0x0070 = stored
                decompressedSize &= 0x00FFFFFF;
                if ((compressCode >> 8) == 0x00)
                    blockSize = decompressedSize;

                compressedPos += 8 + blockSize;
                uncompressedPos += decompressedSize;
            }

            if (compressedPos != chunkData.Length || uncompressedPos != total || splitPos < 0)
                return false;

            firstMip = layout.FirstMip;
            logicalOffset = (uint)newLogicalOffset;
            logicalSize = (uint)(total - newLogicalOffset);
            rangeStart = (uint)splitPos;
            rangeEnd = (uint)chunkData.Length;
            return true;
        }

        private static int DaiReadMipValue(byte[] buf, int pos)
        {
            // little-endian, but accept big-endian too
            int le = buf[pos] | (buf[pos + 1] << 8) | (buf[pos + 2] << 16) | (buf[pos + 3] << 24);
            if (le >= 0 && le < 16)
                return le;

            int be = (buf[pos] << 24) | (buf[pos + 1] << 16) | (buf[pos + 2] << 8) | buf[pos + 3];
            if (be >= 0 && be < 16)
                return be;

            return -1;
        }

        // the splash screen drops its asset manager, so .daimod imports load one from the cache
        private AssetManager daiAssetManager;
        private bool daiAssetManagerFailed;

        private AssetManager DaiGetAssetManager()
        {
            if (Frosty.Core.App.AssetManager != null)
                return Frosty.Core.App.AssetManager;
            if (daiAssetManager != null || daiAssetManagerFailed || fs == null)
                return daiAssetManager;

            try
            {
                App.Logger.Log("[DAI] Loading game data from the cache to check bundle names");
                ResourceManager rm = new ResourceManager(fs);
                rm.Initialize();
                AssetManager am = new AssetManager(fs, rm);
                am.Initialize(additionalStartup: false);
                daiAssetManager = am;
            }
            catch (Exception e)
            {
                daiAssetManagerFailed = true;
                App.Logger.Log("[DAI] Could not load the game data (" + e.Message + "); using each .daimod's own add/modify flags");
            }
            return daiAssetManager;
        }

        private void DaiReleaseAssetManager()
        {
            daiAssetManager = null;
            daiAssetManagerFailed = false;
            GC.Collect();
        }

        private static Dictionary<string, int> DaiBuildBundleIdMap(AssetManager am)
        {
            if (am == null)
                return null;

            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int bid = 0; ; bid++)
            {
                BundleEntry be = am.GetBundleEntry(bid);
                if (be == null)
                    break;

                if (be.Name != null && !map.ContainsKey(be.Name))
                    map.Add(be.Name, bid);
            }
            return map;
        }

        // Frosty only modifies existing entries and adds listed additions, so the action must match the game data
        private static string DaiResolveBundleAction(AssetManager am, Dictionary<string, int> bundleIds, string type, string resName, Guid chunkGuid, string bundleName, string daimodAction, out bool usedFallback)
        {
            usedFallback = false;

            int bid;
            if (am != null && bundleIds != null && bundleIds.TryGetValue(bundleName, out bid))
            {
                AssetEntry existing = null;
                if (type == "ebx")
                    existing = am.GetEbxEntry(resName);
                else if (type == "res")
                    existing = am.GetResEntry(resName);
                else
                    existing = am.GetChunkEntry(chunkGuid);

                return (existing != null && existing.IsInBundle(bid)) ? "modify" : "add";
            }

            // bundle not in the game data: use the .daimod's flag
            usedFallback = true;
            return (daimodAction == "add") ? "add" : "modify";
        }

        // DAI Mod Manager skipped a file whose game copy was no longer the one the mod was made from
        private static class DaiPatchCheck
        {
            public static List<string> FindChangedFiles(AssetManager am, System.Xml.XmlElement resourcesElem, List<ScriptResourceEntry> scriptEntries, out int checkedFiles, out int uncheckedFiles)
            {
                List<string> changed = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                checkedFiles = 0;
                uncheckedFiles = 0;
                if (am == null || resourcesElem == null)
                    return changed;

                int index = -1;
                foreach (System.Xml.XmlNode node in resourcesElem.ChildNodes)
                {
                    System.Xml.XmlElement elem = node as System.Xml.XmlElement;
                    if (elem == null)
                        continue;
                    index++;
                    string action = elem.GetAttribute("action");
                    string type = elem.GetAttribute("type");
                    if (action == "remove" || (type != "ebx" && type != "res") || !DaiEntryEnabled(scriptEntries, index))
                        continue;

                    string name = elem.GetAttribute("name");
                    bool first = seen.Add(type + ":" + name);
                    AssetEntry entry = (type == "ebx") ? (AssetEntry)am.GetEbxEntry(name) : am.GetResEntry(name);

                    // an add of a file the game already has replaces it unchecked
                    if (action != "modify")
                    {
                        if (entry != null)
                            uncheckedFiles++;
                        continue;
                    }

                    Sha1 original = default;
                    bool hasHash = entry != null && elem.HasAttribute("originalSha1");
                    if (hasHash)
                    {
                        try
                        {
                            original = new Sha1(elem.GetAttribute("originalSha1"));
                        }
                        catch (Exception)
                        {
                            hasHash = false;
                        }
                    }

                    if (!hasHash)
                    {
                        uncheckedFiles++;
                        continue;
                    }

                    if (first)
                        checkedFiles++;
                    if (entry.Sha1 != original && !changed.Contains(name))
                        changed.Add(name);
                }
                return changed;
            }
        }

        #endregion

        #region -- [DAI fix] .daimod import and Reconfigure --

        // originals and settings for Reconfigure; the mod loader ignores this subfolder

        private const string DaiOriginalsFolderName = "DAI originals";
        private const string DaiConvertedPrefix = "(Converted from .daimod)";

        internal sealed class DaiSavedSettings
        {
            public int Format { get; set; } = 1;
            public string SourceFile { get; set; }
            public Dictionary<string, string> Values { get; set; } = new Dictionary<string, string>();
        }

        private string DaiOriginalsDir => Path.Combine(modsDir.FullName, DaiOriginalsFolderName);
        private string DaiOriginalPath(string baseName) => Path.Combine(DaiOriginalsDir, baseName + ".daimod");
        private string DaiSettingsPath(string baseName) => Path.Combine(DaiOriginalsDir, baseName + ".settings.json");

        // most .daimods have no settings, so only offer Reconfigure for ones that do
        private bool DaiCanReconfigure(IFrostyMod mod)
        {
            FrostyMod fm = mod as FrostyMod;
            if (fm == null || fm.NewFormat)
                return false;

            // settings are only saved for mods that have them
            string baseName = Path.GetFileNameWithoutExtension(fm.Filename);
            if (File.Exists(DaiSettingsPath(baseName)))
            {
                Dictionary<string, string> saved = DaiLoadSettings(baseName);
                return saved != null && saved.Count > 0;
            }

            // imported before that: one description line per setting, or a blank line if none
            string desc = (fm.ModDetails.Description ?? "").Replace("\r\n", "\n");
            if (!desc.StartsWith(DaiConvertedPrefix, StringComparison.Ordinal))
                return false;

            return desc.EndsWith("\n", StringComparison.Ordinal) && !desc.EndsWith("\n\n", StringComparison.Ordinal);
        }

        private Dictionary<string, string> DaiLoadSettings(string baseName)
        {
            string path = DaiSettingsPath(baseName);
            if (!File.Exists(path))
                return null;

            try
            {
                DaiSavedSettings saved = JsonConvert.DeserializeObject<DaiSavedSettings>(File.ReadAllText(path));
                return saved?.Values;
            }
            catch (Exception e)
            {
                App.Logger.Log("[DAI] Could not read the saved settings for " + baseName + " (" + e.Message + "); using the mod's defaults");
                return null;
            }
        }

        private void DaiSaveOriginal(string sourcePath, string baseName, Dictionary<string, string> values)
        {
            Directory.CreateDirectory(DaiOriginalsDir);

            string target = DaiOriginalPath(baseName);
            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                File.Copy(sourcePath, target, true);

            DaiSavedSettings saved = new DaiSavedSettings
            {
                SourceFile = Path.GetFileName(sourcePath),
                Values = values ?? new Dictionary<string, string>()
            };
            File.WriteAllText(DaiSettingsPath(baseName), JsonConvert.SerializeObject(saved, Newtonsoft.Json.Formatting.Indented));
        }

        private void DaiDeleteOriginal(IFrostyMod mod)
        {
            if (!(mod is FrostyMod))
                return;

            string baseName = Path.GetFileNameWithoutExtension(mod.Filename);
            try
            {
                if (File.Exists(DaiOriginalPath(baseName)))
                    File.Delete(DaiOriginalPath(baseName));
                if (File.Exists(DaiSettingsPath(baseName)))
                    File.Delete(DaiSettingsPath(baseName));
            }
            catch (Exception e)
            {
                App.Logger.Log("[DAI] Could not remove the kept copy of " + baseName + ".daimod (" + e.Message + ")");
            }
        }

        private static bool DaiReadHeader(string path, out string title, out bool hasScript)
        {
            title = null;
            hasScript = false;

            using (NativeReader reader = new NativeReader(new FileStream(path, FileMode.Open, FileAccess.Read)))
            {
                if (reader.ReadSizedString(8) != "DAIMODV2")
                    return false;

                reader.ReadInt();
                reader.ReadNullTerminatedString();
                string xml = reader.ReadNullTerminatedString();
                string code = reader.ReadNullTerminatedString();
                hasScript = code != "";

                try
                {
                    System.Xml.XmlDocument xmlDoc = new System.Xml.XmlDocument();
                    xmlDoc.LoadXml(xml);
                    title = DaiXmlText(xmlDoc["daimod"]?["details"], "name");
                }
                catch (Exception)
                {
                    // the title is only used for a sanity check
                }
                return true;
            }
        }

        // UI thread only
        private FrostyMod DaiReplaceMod(FrostyMod oldMod, string fbmodPath)
        {
            FrostyMod newMod = LoadMod(fbmodPath, 0);

            lock (availableMods)
            {
                int index = availableMods.IndexOf(oldMod);
                if (index != -1)
                    availableMods[index] = newMod;
                else
                    availableMods.Add(newMod);
            }

            foreach (FrostyPack pack in packs)
                pack.ReplaceMod(oldMod, newMod);

            appliedModsList.Items.Refresh();
            return newMod;
        }

        // re-importing an installed mod starts from its saved settings and replaces it in place
        private FrostyMod DaiImportMod(FileInfo fi, List<ImportErrorInfo> errors)
        {
            string baseName = Path.GetFileNameWithoutExtension(fi.Name);

            FrostyMod existingMod;
            lock (availableMods)
                existingMod = availableMods.Find((IFrostyMod a) => string.Equals(a.Filename, baseName + ".fbmod", StringComparison.OrdinalIgnoreCase)) as FrostyMod;
            if (existingMod != null)
                baseName = Path.GetFileNameWithoutExtension(existingMod.Filename);

            Dictionary<string, string> savedSettings = existingMod != null ? DaiLoadSettings(baseName) : null;

            if (!DaiConvertMod(fi, modsDir.FullName, baseName, savedSettings, null, false, errors, out Dictionary<string, string> chosenValues))
                return null;

            if (chosenValues == null)
            {
                // no longer configurable: drop any stale copy
                if (existingMod != null)
                    DaiDeleteOriginal(existingMod);
            }
            else
            {
                try
                {
                    DaiSaveOriginal(fi.FullName, baseName, chosenValues);
                }
                catch (Exception e)
                {
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "The mod was imported, but a copy could not be kept for Reconfigure: " + e.Message, isWarning = true });
                }
            }

            // caught here: InstallMods' handler would delete fi, which is the user's .daimod
            string fbmodPath = Path.Combine(modsDir.FullName, baseName + ".fbmod");
            try
            {
                if (existingMod == null)
                    return AddMod(fbmodPath, 0);

                FrostyMod newMod = null;
                Dispatcher.Invoke(() => newMod = DaiReplaceMod(existingMod, fbmodPath));
                return newMod;
            }
            catch (FrostyModLoadException e)
            {
                errors.Add(new ImportErrorInfo() { filename = fi.Name, error = e.Message });
                return null;
            }
        }

        // [DAI fix] a converted Official Patch added as a .fbmod is refused like its .daimod
        private FrostyMod DaiRefuseInstalledPatch(FrostyMod mod, List<ImportErrorInfo> errors)
        {
            if (!DaiOfficialPatch.Is(mod))
                return mod;

            lock (availableMods)
                availableMods.Remove(mod);
            DaiOfficialPatch.Delete(mod.Path);
            errors.Add(new ImportErrorInfo() { filename = mod.Filename, error = "Not installed. " + DaiOfficialPatch.Reason });
            return null;
        }

        // true when one of the mods is an Official Patch, after saying why it can't be applied
        private bool DaiRefuseOfficialPatch(IEnumerable<IFrostyMod> mods)
        {
            if (!mods.Any(DaiOfficialPatch.Is))
                return false;

            FrostyMessageBox.Show($"{DaiOfficialPatch.Title} by {DaiOfficialPatch.Author} can't be applied.\r\n\r\n{DaiOfficialPatch.Reason}\r\n\r\nRemove it from Available Mods with Uninstall Mod(s).", "Universal Frosty Mod Manager");
            return true;
        }

        private void DaiRemoveAppliedOfficialPatch(List<FrostyPack> changedPacks, List<IFrostyMod> blockedMods)
        {
            foreach (FrostyPack pack in changedPacks)
                pack.Refresh();

            string folder = DaiOfficialPatch.Folder(modsDir.FullName);
            List<string> failed = new List<string>();
            foreach (IFrostyMod mod in blockedMods)
            {
                availableMods.Remove(mod);
                try
                {
                    DaiOfficialPatch.MoveAside(mod.Path);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    failed.Add(mod.Filename);
                    App.Logger.LogWarning("Could not move {0} to {1}: {2}", mod.Filename, folder, e.Message);
                }
            }
            RefreshFilter();
            GroupAvailableMods();

            string packNames = string.Join(", ", changedPacks.Select(p => p.Name));
            App.Logger.LogWarning("{0} by {1} was taken off the applied mods of pack(s): {2}", DaiOfficialPatch.Title, DaiOfficialPatch.Author, packNames);

            string text = $"{DaiOfficialPatch.Title} by {DaiOfficialPatch.Author} was taken off your applied mods (pack: {packNames}){((blockedMods.Count > 0) ? " and off Available Mods" : "")}.\r\n\r\n{DaiOfficialPatch.Reason}";
            text += (failed.Count > 0)
                ? $"\r\n\r\nIts files couldn't be moved. Close anything using them, or delete them from the Mods folder:\r\n{string.Join("\r\n", failed)}"
                : $"\r\n\r\nIts files are kept in:\r\n{folder}";
            text += "\r\n\r\nIf ModData was built with it, build ModData again.";
            FrostyMessageBox.Show(text, "Universal Frosty Mod Manager");
        }

        private static bool DaiCheckProfile(string displayName, List<ImportErrorInfo> errors)
        {
            if (ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
                return true;

            errors.Add(new ImportErrorInfo() { filename = displayName, error = WrongGameMods.DaiModError() });
            return false;
        }

        // an exception here used to escape the install task and close the Mod Manager
        private FrostyMod DaiTryImportMod(FileInfo fi, string displayName, List<ImportErrorInfo> errors)
        {
            try
            {
                return DaiImportMod(fi, errors);
            }
            catch (Exception e)
            {
                App.Logger.Log("[DAI] Could not import " + displayName + ": " + e);
                errors.Add(new ImportErrorInfo() { filename = displayName, error = "Mod could not be imported: " + e.Message });
                return null;
            }
        }

        // imported as if picked on its own, so Reconfigure keeps its own copy of the extracted file
        private FrostyMod DaiImportFromArchive(SharpSevenZipDecompressor decompressor, List<CompressedFileInfo> daimods, List<string> archiveFbmods, List<ImportErrorInfo> errors)
        {
            FrostyMod lastMod = null;
            string tempDir = Path.Combine(Path.GetTempPath(), "Frosty DAI import " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                foreach (CompressedFileInfo cfi in daimods)
                {
                    if (!DaiCheckProfile(cfi.FullName, errors))
                        continue;

                    string name = DaiArchiveEntryName(cfi, daimods);
                    string fbmodName = Path.GetFileNameWithoutExtension(name) + ".fbmod";
                    if (archiveFbmods.Exists(m => string.Equals(m, fbmodName, StringComparison.OrdinalIgnoreCase)))
                    {
                        errors.Add(new ImportErrorInfo() { filename = cfi.FullName, error = "Not installed: the archive also has a Frosty version of this mod (" + fbmodName + "), which was installed instead.", isWarning = true });
                        continue;
                    }

                    string tempPath = Path.Combine(tempDir, name);
                    try
                    {
                        decompressor.ExtractToFile(cfi, tempPath);
                    }
                    catch (Exception e)
                    {
                        errors.Add(new ImportErrorInfo() { filename = cfi.FullName, error = "Could not be extracted from the archive: " + e.Message });
                        continue;
                    }

                    lastMod = DaiTryImportMod(new FileInfo(tempPath), cfi.FullName, errors) ?? lastMod;
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch (Exception e)
                {
                    App.Logger.Log("[DAI] Could not remove " + tempDir + " (" + e.Message + ")");
                }
            }
            return lastMod;
        }

        // same-named .daimods in different folders of one archive (e.g. variants) would replace each other
        private static string DaiArchiveEntryName(CompressedFileInfo cfi, List<CompressedFileInfo> daimods)
        {
            List<CompressedFileInfo> sameName = daimods.FindAll(d => string.Equals(d.Filename, cfi.Filename, StringComparison.OrdinalIgnoreCase));
            if (sameName.Count == 1 || cfi.DirectoryName == "")
                return cfi.Filename;

            string folder = Path.GetFileName(cfi.DirectoryName);
            if (sameName.Exists(d => d != cfi && string.Equals(Path.GetFileName(d.DirectoryName), folder, StringComparison.OrdinalIgnoreCase)))
                folder = cfi.DirectoryName.Replace("\\", " - ");

            return Path.GetFileNameWithoutExtension(cfi.Filename) + " (" + folder + ").daimod";
        }

        private void DaiReconfigureMod(FrostyMod mod)
        {
            string title = mod.ModDetails.Title;
            string baseName = Path.GetFileNameWithoutExtension(mod.Filename);
            string sourcePath = DaiOriginalPath(baseName);
            string legacyDescription = null;
            Dictionary<string, string> savedSettings = null;

            if (File.Exists(sourcePath))
            {
                savedSettings = DaiLoadSettings(baseName);
            }
            else
            {
                // imported before Reconfigure existed: ask for the original, pre-fill from the description
                if (FrostyMessageBox.Show("Frosty doesn't have a copy of the original .daimod for \"" + title + "\", because it was imported before Reconfigure was added.\r\n\r\n" +
                    "Choose the original .daimod file now? Frosty keeps a copy, so you only need to do this once.", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    return;

                OpenFileDialog ofd = new OpenFileDialog
                {
                    Filter = "*.daimod (DragonAge Mod)|*.daimod",
                    Title = "Choose the original .daimod for " + title
                };
                if (ofd.ShowDialog() != true)
                    return;

                sourcePath = ofd.FileName;
                legacyDescription = mod.ModDetails.Description;
            }

            string daimodTitle;
            bool hasScript;
            try
            {
                if (!DaiReadHeader(sourcePath, out daimodTitle, out hasScript))
                {
                    FrostyMessageBox.Show(Path.GetFileName(sourcePath) + " is not a valid DAI mod.", "Universal Frosty Mod Manager");
                    return;
                }
            }
            catch (Exception e)
            {
                FrostyMessageBox.Show("Could not read " + Path.GetFileName(sourcePath) + ": " + e.Message, "Universal Frosty Mod Manager");
                return;
            }

            if (!hasScript)
            {
                FrostyMessageBox.Show("\"" + title + "\" has no settings to configure.", "Universal Frosty Mod Manager");
                return;
            }

            if (legacyDescription != null && !string.IsNullOrEmpty(daimodTitle) && daimodTitle != title)
            {
                if (FrostyMessageBox.Show("The file you chose is \"" + daimodTitle + "\", not \"" + title + "\". Use it anyway?", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    return;
            }

            // convert into a temp folder so the installed mod is untouched on cancel or failure
            string tempDir = Path.Combine(DaiOriginalsDir, "_reconfigure");
            FileInfo sourceFi = new FileInfo(sourcePath);
            List<ImportErrorInfo> errors = new List<ImportErrorInfo>();
            Dictionary<string, string> chosenValues = null;
            bool converted = false;

            FrostyTaskWindow.Show("Reconfiguring Mod", title, (task) =>
            {
                try
                {
                    Directory.CreateDirectory(tempDir);
                    converted = DaiConvertMod(sourceFi, tempDir, baseName, savedSettings, legacyDescription, true, errors, out chosenValues);
                }
                catch (Exception e)
                {
                    errors.Add(new ImportErrorInfo() { filename = mod.Filename, error = "Reconfigure failed, the mod was left as it was: " + e.Message });
                }
                finally
                {
                    DaiReleaseAssetManager();
                }
            });

            FrostyMod newMod = null;
            if (converted)
            {
                try
                {
                    File.Copy(Path.Combine(tempDir, baseName + "_01.archive"), mod.Path.Replace(".fbmod", "_01.archive"), true);
                    File.Copy(Path.Combine(tempDir, baseName + ".fbmod"), mod.Path, true);
                    newMod = DaiReplaceMod(mod, mod.Path);
                    App.Logger.Log("[DAI] " + title + ": reconfigured");
                }
                catch (Exception e)
                {
                    errors.Add(new ImportErrorInfo() { filename = mod.Filename, error = "Reconfigure failed while replacing the mod's files: " + e.Message });
                }

                try
                {
                    DaiSaveOriginal(sourcePath, baseName, chosenValues);
                }
                catch (Exception e)
                {
                    errors.Add(new ImportErrorInfo() { filename = mod.Filename, error = "The new settings could not be saved for next time: " + e.Message, isWarning = true });
                }
            }

            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
            catch (Exception)
            {
                // left for the next Reconfigure to overwrite
            }

            if (newMod != null)
            {
                ICollectionView view = CollectionViewSource.GetDefaultView(availableModsList.ItemsSource);
                view.Refresh();
                availableModsList.SelectedItem = newMod;
            }

            if (errors.Count > 0)
            {
                InstallErrorsWindow win = new InstallErrorsWindow(errors);
                win.ShowDialog();
            }
            else if (newMod != null)
            {
                FrostyMessageBox.Show("\"" + title + "\" has been reconfigured. Its load order and enabled state are unchanged.", "Universal Frosty Mod Manager");
            }
        }

        private void availableModsList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            IFrostyMod mod = availableModsList.SelectedItems.Count == 1 ? availableModsList.SelectedItem as IFrostyMod : null;
            // [Fork] Input Mod Folders: Not Installed rows can be installed
            List<NotInstalledMod> notInstalled = SelectedNotInstalled();
            bool install = notInstalled.Count > 0;
            bool showFile = HasModFile(mod) || (notInstalled.Count == 1 && availableModsList.SelectedItems.Count == 1);
            bool reconfigure = mod != null && DaiCanReconfigure(mod);
            List<IFrostyMod> selected = SelectedInstalled();
            int installed = selected.Count;
            // greyed out when the pack already has all of them
            int apply = selected.Count(picked => selectedPack.Find(picked) == null);
            availableModsApplyMenuItem.Visibility = installed > 0 && !install ? Visibility.Visible : Visibility.Collapsed;
            availableModsApplyMenuItem.IsEnabled = apply > 0;
            availableModsApplyMenuItem.Header = apply > 1 ? $"Apply {apply} Mods" : "Apply";
            availableModsInstallApplyMenuItem.Visibility = install ? Visibility.Visible : Visibility.Collapsed;
            availableModsInstallApplyMenuItem.Header = InstallApplyHeader(notInstalled.Count + apply);
            availableModsUninstallMenuItem.Visibility = installed > 0 ? Visibility.Visible : Visibility.Collapsed;
            availableModsUninstallMenuItem.Header = installed > 1 ? $"Uninstall {installed} Mods" : "Uninstall";
            SetDeleteMenuItem(availableModsDeleteMenuItem, installed + notInstalled.Count);
            availableModsDeleteSeparator.Visibility = availableModsDeleteMenuItem.Visibility;
            availableModsInstallMenuItem.Visibility = install ? Visibility.Visible : Visibility.Collapsed;
            availableModsInstallMenuItem.Header = notInstalled.Count > 1 ? $"Install {notInstalled.Count} Mods" : "Install";
            availableModsShowInFolderMenuItem.Visibility = showFile ? Visibility.Visible : Visibility.Collapsed;
            availableModsReconfigureMenuItem.Visibility = reconfigure ? Visibility.Visible : Visibility.Collapsed;
            availableModsFileSeparator.Visibility = (install || showFile || reconfigure || installed > 0) ? Visibility.Visible : Visibility.Collapsed;
            // [Fork] Manual categories
            BuildCategoryMenu(e.OriginalSource as DependencyObject);
        }

        private void appliedModsList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            IFrostyMod mod = appliedModsList.SelectedItems.Count == 1 ? (appliedModsList.SelectedItem as FrostyAppliedMod)?.Mod : null;
            bool showFile = HasModFile(mod);
            bool reconfigure = mod != null && DaiCanReconfigure(mod);
            // [Fork] Expand All and Collapse All show when the pack has categories
            bool categories = selectedPack != null && selectedPack.AppliedMods.Any(applied => applied.IsSeparator);
            // [Fork] Unapply does what the X button does
            int unapply = appliedModsList.SelectedItems.OfType<FrostyAppliedMod>().Count(applied => !applied.IsSeparator);
            appliedModsUnapplyMenuItem.Visibility = unapply > 0 ? Visibility.Visible : Visibility.Collapsed;
            appliedModsUnapplyMenuItem.Header = unapply > 1 ? $"Unapply {unapply} Mods" : "Unapply";
            // [Fork] Disable, Uninstall and Delete Everywhere
            List<FrostyAppliedMod> found = appliedModsList.SelectedItems.OfType<FrostyAppliedMod>().Where(applied => applied.IsFound).ToList();
            string toggle = found.Any(applied => applied.IsEnabled) ? "Disable" : "Enable";
            appliedModsDisableMenuItem.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            appliedModsDisableMenuItem.Header = found.Count > 1 ? $"{toggle} {found.Count} Mods" : toggle;
            List<IFrostyMod> mods = SelectedAppliedMods();
            bool uninstall = mods.Count > 0 && mods.All(availableMods.Contains);
            appliedModsUninstallMenuItem.Visibility = uninstall ? Visibility.Visible : Visibility.Collapsed;
            appliedModsUninstallMenuItem.Header = mods.Count > 1 ? $"Uninstall {mods.Count} Mods" : "Uninstall";
            SetDeleteMenuItem(appliedModsDeleteMenuItem, mods.Count);
            appliedModsDeleteSeparator.Visibility = appliedModsDeleteMenuItem.Visibility;
            appliedModsUnapplySeparator.Visibility = (unapply > 0 && (showFile || reconfigure || categories)) ? Visibility.Visible : Visibility.Collapsed;
            appliedModsShowInFolderMenuItem.Visibility = showFile ? Visibility.Visible : Visibility.Collapsed;
            appliedModsReconfigureMenuItem.Visibility = reconfigure ? Visibility.Visible : Visibility.Collapsed;
            appliedModsFoldSeparator.Visibility = ((showFile || reconfigure) && categories) ? Visibility.Visible : Visibility.Collapsed;
            appliedModsExpandAllMenuItem.Visibility = categories ? Visibility.Visible : Visibility.Collapsed;
            appliedModsCollapseAllMenuItem.Visibility = appliedModsExpandAllMenuItem.Visibility;
            if (unapply == 0 && !showFile && !reconfigure && !categories)
                e.Handled = true;
        }

        // [Fork] the Uninstall Mod(s) button from the right-click menu, which asks first
        private void availableModsUninstallMenuItem_Click(object sender, RoutedEventArgs e) => AskUninstallMods(availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().ToList());

        private void AskUninstallMods(List<IFrostyMod> mods)
        {
            if (mods.Count == 0)
                return;

            string question = mods.Count == 1
                ? $"Uninstall {mods[0].ModDetails.Title}?"
                : $"Uninstall these {mods.Count} mods?";
            question += mods.Count == 1
                ? $"\r\n\r\nIts file goes to the {RecycleBin.Name} and it's taken out of the current pack. Copies in your input folders stay."
                : $"\r\n\r\nTheir files go to the {RecycleBin.Name} and they're taken out of the current pack. Copies in your input folders stay.";
            int inside = CollectionModsToDelete(mods).Count;
            int staying = CollectionMods(mods).Count(mod => !mods.Any(other => SameModFile(other, mod))) - inside;
            string collections = mods.Count(m => m is FrostyModCollection) == 1 ? "the collection" : "the collections";
            if (inside > 0)
                question += $"\r\n\r\n{inside} mod{(inside == 1 ? "" : "s")} inside {collections} {(inside == 1 ? "goes" : "go")} too.";
            if (staying > 0)
                question += $"\r\n\r\n{staying} mod{(staying == 1 ? "" : "s")} inside {collections} {(staying == 1 ? "stays" : "stay")} installed"
                    + (Config.Get<bool>("DeleteCollectionMods", true) ? ": installed before the collection, listed in a pack, or needed by another collection." : ".");
            question += $"\r\n\r\nA file the {RecycleBin.Name} can't take is deleted for good.";
            if (FrostyMessageBox.Show(question, "Uninstall Mod(s)", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                UninstallMods(mods);
        }

        private void availableModsReconfigureMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (availableModsList.SelectedItem is FrostyMod mod)
                DaiReconfigureMod(mod);
        }

        private void appliedModsReconfigureMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if ((appliedModsList.SelectedItem as FrostyAppliedMod)?.Mod is FrostyMod mod)
                DaiReconfigureMod(mod);
        }

        // chosenValues is null without a script; on failure or cancel nothing is written
        private bool DaiConvertMod(FileInfo fi, string outputDir, string outputBaseName, Dictionary<string, string> savedSettings, string legacyDescription, bool reconfiguring, List<ImportErrorInfo> errors, out Dictionary<string, string> chosenValues)
        {
            chosenValues = null;

            // [DAI fix] read-only
            using (NativeReader reader = new NativeReader(new FileStream(fi.FullName, FileMode.Open, FileAccess.Read)))
            {
                string magic = reader.ReadSizedString(8);
                if (magic != "DAIMODV2")
                {
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "File is not a valid DAI Mod." });
                    return false;
                }

                int unk = reader.ReadInt();
                string name = reader.ReadNullTerminatedString();
                string xml = reader.ReadNullTerminatedString();
                string code = reader.ReadNullTerminatedString();

                int resCount = reader.ReadInt();
                List<byte[]> resources = new List<byte[]>();

                for (int i = 0; i < resCount; i++)
                    resources.Add(reader.ReadBytes(reader.ReadInt()));

                // [DAI fix] to spot resources the script replaced
                byte[][] originalResources = resources.ToArray();

                // [DAI fix] what the script can turn off or repoint, per resource entry as in DAI Mod Manager
                List<ScriptResourceEntry> scriptEntries = code != "" ? DaiReadScriptEntries(xml) : null;

                string configValues = "";
                Dictionary<string, string> chosenSettings = null;
                string configError = null;
                bool configCancelled = false;
                if (code != "")
                {
                    Dispatcher.Invoke(() =>
                    {
                        // [DAI fix] script errors used to crash the import, and closing with X imported it unconfigured
                        try
                        {
                            ConfigWindow win = new ConfigWindow(code, resources, scriptEntries, savedSettings, legacyDescription);
                            if (!string.IsNullOrEmpty(name))
                                win.Title = "Mod Configuration - " + name;
                            win.ShowDialog();

                            if (win.ScriptError != null)
                                configError = win.ScriptError;
                            else if (!win.ScriptApplied)
                                configCancelled = true;
                            else
                            {
                                configValues = win.GetConfigValues();
                                chosenSettings = win.GetSettingValues();
                            }
                        }
                        catch (Exception ex)
                        {
                            configError = "The mod's configuration script could not be loaded: " + ex.Message;
                        }
                    });
                }

                if (configError != null)
                {
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = configError });
                    return false;
                }
                if (configCancelled)
                {
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = (reconfiguring ? "Reconfigure cancelled, the mod was left as it was" : "Import cancelled") + ": the configuration window was closed without pressing Save.", isWarning = true });
                    return false;
                }

                System.Xml.XmlDocument xmlDoc = new System.Xml.XmlDocument();
                xmlDoc.LoadXml(xml);

                System.Xml.XmlElement rootElem = xmlDoc["daimod"];
                System.Xml.XmlElement elem = rootElem["details"];

                // [DAI fix] DAI Mod Manager's Patch.daimod is its copy of the official patch, not a mod
                if (DaiXmlText(elem, "name") == "Official Patch" && DaiXmlText(elem, "author") == "Bioware")
                {
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Not installed: this is DAI Mod Manager's copy of the official game patch, not a mod. Frosty reads the patch from the game folder and doesn't need it." });
                    return false;
                }

                string newDesc = DaiConvertedPrefix + "\r\n\r\n" + DaiXmlText(elem, "description") + "\r\n\r\n" + configValues;

                DbObject modObject = new DbObject();
                modObject.AddValue("magic", "FBMODV3");
                modObject.AddValue("gameProfile", ProfilesLibrary.ProfileName);
                modObject.AddValue("gameVersion", 0);

                modObject.AddValue("title", DaiXmlText(elem, "name"));
                modObject.AddValue("author", DaiXmlText(elem, "author"));
                modObject.AddValue("category", "DAI Mods");
                modObject.AddValue("version", DaiXmlText(elem, "version"));
                modObject.AddValue("description", newDesc);

                DbObject resourcesList = new DbObject(false);
                DbObject actionsList = new DbObject(false);
                DbObject screenshotList = new DbObject(false);

                // without a script every data block is written, as before; with one, only those an enabled entry uses
                bool[] shouldWrite = new bool[resources.Count];
                for (int i = 0; i < shouldWrite.Length; i++)
                    shouldWrite[i] = scriptEntries == null;
                if (scriptEntries != null)
                {
                    foreach (ScriptResourceEntry entry in scriptEntries)
                    {
                        if (entry.Enabled && entry.ResourceId >= 0 && entry.ResourceId < shouldWrite.Length)
                            shouldWrite[entry.ResourceId] = true;
                    }
                }

                // [DAI fix] offsets in resource-id order, which is how the archive is written (was XML order)
                long[] archiveOffsets = new long[resources.Count];
                long runningOffset = 0;
                for (int i = 0; i < resources.Count; i++)
                {
                    archiveOffsets[i] = runningOffset;
                    if (shouldWrite[i])
                        runningOffset += resources[i].Length;
                }

                // XML resource index -> bundle names
                Dictionary<int, List<string>> bundleMap = new Dictionary<int, List<string>>();
                System.Xml.XmlElement bundlesElem = rootElem["bundles"];
                if (bundlesElem != null)
                {
                    foreach (System.Xml.XmlNode bundleNode in bundlesElem.ChildNodes)
                    {
                        System.Xml.XmlElement bundleElem = bundleNode as System.Xml.XmlElement;
                        if (bundleElem == null || bundleElem["entries"] == null)
                            continue;

                        string bundleName = bundleElem.GetAttribute("name");
                        foreach (System.Xml.XmlNode entryNode in bundleElem["entries"].ChildNodes)
                        {
                            System.Xml.XmlElement entryElem = entryNode as System.Xml.XmlElement;
                            if (entryElem == null)
                                continue;

                            int id;
                            if (!int.TryParse(entryElem.GetAttribute("id"), out id))
                                continue;

                            List<string> list;
                            if (!bundleMap.TryGetValue(id, out list))
                            {
                                list = new List<string>();
                                bundleMap.Add(id, list);
                            }
                            list.Add(bundleName);
                        }
                    }
                }

                // [DAI fix] add vs modify per bundle from the game data; additions used to be dropped
                AssetManager am = DaiGetAssetManager();
                Dictionary<string, int> bundleIds = DaiBuildBundleIdMap(am);

                int numAdded = 0, numModified = 0, numRemoved = 0, numFallback = 0, numTexFixed = 0, numDelta = 0;
                string firstMissingBundle = null;
                int index = -1;

                System.Xml.XmlElement resourcesElem = rootElem["resources"];
                if (resourcesElem == null)
                {
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "DAI Mod does not contain a resource list." });
                    return false;
                }

                // [DAI fix] the texture header's firstMip wins; a wrong 0 gave black/rainbow textures at a distance
                Dictionary<Guid, DaiTextureLayout> textureLayouts = DaiReadTextureLayouts(resourcesElem, resources, scriptEntries);

                // [DAI fix] files a game patch changed after the mod was made
                List<string> changedFiles = DaiPatchCheck.FindChangedFiles(am, resourcesElem, scriptEntries, out int checkedFiles, out int uncheckedFiles);

                foreach (System.Xml.XmlNode resNode in resourcesElem.ChildNodes)
                {
                    System.Xml.XmlElement subElem = resNode as System.Xml.XmlElement;
                    if (subElem == null)
                        continue;

                    index++;

                    ScriptResourceEntry scriptEntry = scriptEntries != null && index < scriptEntries.Count ? scriptEntries[index] : null;
                    if (scriptEntry != null && !scriptEntry.Enabled)
                        continue;

                    string type = subElem.GetAttribute("type");
                    string resAction = subElem.GetAttribute("action");
                    string resName = subElem.GetAttribute("name");
                    Guid chunkGuid = Guid.Empty;

                    if (type != "ebx" && type != "res")
                    {
                        byte[] chunkidBytes = DaiHexToBytes(resName);
                        if (chunkidBytes == null || chunkidBytes.Length != 16)
                        {
                            errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Skipped a chunk with an invalid id: " + resName, isWarning = true });
                            continue;
                        }
                        chunkGuid = new Guid(chunkidBytes);
                        resName = chunkGuid.ToString();
                    }

                    List<string> targetBundles;
                    if (!bundleMap.TryGetValue(index, out targetBundles))
                        targetBundles = new List<string>();

                    int thisResourceId = resourcesList.Count;

                    if (resAction == "remove")
                    {
                        // [DAI fix] removals used to be ignored
                        if (targetBundles.Count == 0)
                            continue;

                        DbObject removal = new DbObject();
                        removal.AddValue("name", resName);
                        removal.AddValue("type", type);
                        removal.AddValue("isRemoval", true); // executor skips loading data for these

                        foreach (string bundleName in targetBundles)
                        {
                            DbObject action = new DbObject();
                            action.AddValue("resourceId", thisResourceId);
                            action.AddValue("type", "remove");
                            action.AddValue("bundle", bundleName);
                            actionsList.Add(action);
                            numRemoved++;
                        }

                        resourcesList.Add(removal);
                        continue;
                    }

                    // [DAI fix] patch="2" means the game's base data plus a patch delta, so the mod carries no data for it
                    if (subElem.GetAttribute("patch") == "2")
                    {
                        numDelta++;
                        continue;
                    }

                    int resId;
                    if (!int.TryParse(subElem.GetAttribute("resourceId"), out resId))
                        resId = -1;
                    int fileResId = resId;
                    if (scriptEntry != null)
                        resId = scriptEntry.ResourceId;
                    if (resId < 0 || resId >= resources.Count)
                    {
                        errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Skipped " + resName + ": it points at a resource that is not in the file.", isWarning = true });
                        continue;
                    }

                    byte[] data = resources[resId];
                    bool scriptModified = resId != fileResId || !ReferenceEquals(data, originalResources[resId]);

                    DbObject resource = new DbObject();
                    resource.AddValue("name", resName);
                    resource.AddValue("type", type);

                    // [DAI fix] the XML hash is stale if the script replaced the data
                    resource.AddValue("sha1", FrostySdk.Utils.GenerateSha1(data));
                    resource.AddValue("originalSize", 0);
                    resource.AddValue("compressedSize", data.Length);
                    resource.AddValue("archiveIndex", 1);
                    resource.AddValue("archiveOffset", archiveOffsets[resId]);
                    resource.AddValue("shouldInline", false);

                    if (type == "ebx" || type == "res")
                    {
                        // [DAI fix] recalculate if the script replaced the data
                        long uncompressedSize;
                        if (scriptModified || !long.TryParse(subElem.GetAttribute("originalSize"), out uncompressedSize))
                        {
                            uncompressedSize = DaiDecompressedLength(data);
                            if (uncompressedSize < 0)
                            {
                                errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Skipped " + resName + ": its data could not be read.", isWarning = true });
                                continue;
                            }
                        }
                        resource.AddValue("uncompressedSize", uncompressedSize);

                        if (resAction != "add" && subElem.HasAttribute("originalSha1"))
                            resource.AddValue("originalSha1", new Sha1(subElem.GetAttribute("originalSha1")));

                        if (type == "res")
                        {
                            // [DAI fix] GetValue<uint> overflowed for res types >= 0x80000000 (stored as int)
                            uint resType = uint.Parse(subElem.GetAttribute("resType"));
                            resource.AddValue("resType", resType);
                            if (resType == 0x5C4954A6)
                                resource.SetValue("shouldInline", true);
                            resource.AddValue("resRid", (ulong)long.Parse(subElem.GetAttribute("resRid")));

                            byte[] resMeta = DaiHexToBytes(subElem.GetAttribute("meta"));
                            resource.AddValue("resMeta", resMeta ?? new byte[0]);
                        }
                    }
                    else
                    {
                        uint logicalOffset = uint.Parse(subElem.GetAttribute("logicalOffset"));
                        uint logicalSize = uint.Parse(subElem.GetAttribute("logicalSize"));
                        uint rangeStart = uint.Parse(subElem.GetAttribute("rangeStart"));
                        uint rangeEnd = uint.Parse(subElem.GetAttribute("rangeEnd"));

                        // [DAI fix] little-endian int in the meta; was read as big-endian hex (3 became 50331648)
                        int firstMip = DaiParseFirstMip(subElem.GetAttribute("meta"));

                        DaiTextureLayout texLayout;
                        bool hasTexLayout = textureLayouts.TryGetValue(chunkGuid, out texLayout);
                        if (scriptModified)
                        {
                            // [DAI fix] new data from the script: split it by its texture header, else the whole chunk with the range reset, as DAI Mod Manager does
                            if (!hasTexLayout || !DaiCalcTextureRange(texLayout, data, ref firstMip, ref logicalOffset, ref logicalSize, ref rangeStart, ref rangeEnd))
                            {
                                long newSize = DaiDecompressedLength(data);
                                if (newSize >= 0)
                                {
                                    logicalOffset = (uint)(newSize & 0xFF000000);
                                    logicalSize = (uint)(newSize & 0x00FFFFFF);
                                }
                                if (rangeStart != 0 || rangeEnd != 0)
                                {
                                    rangeStart = 0;
                                    rangeEnd = (uint)data.Length;
                                }
                            }
                        }
                        else if (hasTexLayout && texLayout.FirstMip != firstMip)
                        {
                            // [DAI fix] match the texture header
                            if (DaiCalcTextureRange(texLayout, data, ref firstMip, ref logicalOffset, ref logicalSize, ref rangeStart, ref rangeEnd))
                                numTexFixed++;
                        }

                        resource.AddValue("rangeStart", rangeStart);
                        resource.AddValue("rangeEnd", rangeEnd);
                        resource.AddValue("logicalOffset", logicalOffset);
                        resource.AddValue("logicalSize", logicalSize);
                        resource.AddValue("h32", int.Parse(subElem.GetAttribute("chunkH32")));

                        if (firstMip >= 0)
                            resource.SetValue("firstMip", firstMip);

                        // add special chunks bundle
                        // [DAI fix] was resourcesList.Count - 1, the previous resource
                        DbObject chunkAction = new DbObject();
                        chunkAction.AddValue("resourceId", thisResourceId);
                        chunkAction.AddValue("type", "add");
                        chunkAction.AddValue("bundle", "chunks");
                        actionsList.Add(chunkAction);
                    }

                    foreach (string bundleName in targetBundles)
                    {
                        bool usedFallback;
                        string bundleAction = DaiResolveBundleAction(am, bundleIds, type, resName, chunkGuid, bundleName, resAction, out usedFallback);
                        if (usedFallback)
                        {
                            numFallback++;
                            if (firstMissingBundle == null)
                                firstMissingBundle = bundleName;
                        }
                        if (bundleAction == "add")
                            numAdded++;
                        else
                            numModified++;

                        DbObject action = new DbObject();
                        action.AddValue("resourceId", thisResourceId);
                        action.AddValue("type", bundleAction);
                        action.AddValue("bundle", bundleName);
                        actionsList.Add(action);
                    }

                    resourcesList.Add(resource);
                }

                App.Logger.Log(string.Format("[DAI] {0}: {1} bundle modifications, {2} additions, {3} removals{4}{5}{6}",
                    fi.Name, numModified, numAdded, numRemoved,
                    numTexFixed > 0 ? string.Format(", {0} texture streaming ranges corrected", numTexFixed) : "",
                    numFallback > 0 ? string.Format(" ({0} decided from the .daimod's own add/modify flag because the bundle was not found in the game data)", numFallback) : "",
                    changedFiles.Count > 0 ? string.Format(", {0} of {1} modified files updated by a later game patch: {2}", changedFiles.Count, checkedFiles, string.Join(", ", changedFiles)) : ""));

                // [DAI fix] only when every file it changes is provably the game's current copy; otherwise it stays 0 (unknown)
                if (am != null && numFallback == 0 && changedFiles.Count == 0 && checkedFiles > 0 && uncheckedFiles == 0)
                {
                    modObject.SetValue("gameVersion", (int)fs.Head);
                    // the first line stays as is: older Frosty versions find converted mods by it
                    modObject.SetValue("description", newDesc.Insert(DaiConvertedPrefix.Length, "\r\nThe game files it changes match your game, but later patches could still affect it."));
                }
                else if (changedFiles.Count == 0)
                {
                    string reason = am == null ? "the game data wasn't loaded"
                        : numFallback > 0 ? string.Format("{0} of its bundles weren't found in the game data", numFallback)
                        : uncheckedFiles > 0 ? string.Format("{0} of the game files it replaces can't be compared with the game's copy", uncheckedFiles)
                        : "it replaces no game ebx or res that can be compared";
                    App.Logger.Log(string.Format("[DAI] {0}: game version left unknown, {1}", fi.Name, reason));
                }

                if (numDelta > 0)
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = string.Format("{0} of this mod's files were skipped: they are stored as changes to the game's own copy (a patch delta), which Frosty can't install from a .daimod. The rest of the mod is installed.", numDelta), isWarning = true });

                if (changedFiles.Count > 0)
                {
                    string list = string.Join(", ", changedFiles.Take(3)) + (changedFiles.Count > 3 ? string.Format(" and {0} more", changedFiles.Count - 3) : "");
                    string text = changedFiles.Count == 1
                        ? "No action needed: 1 of the {0} game files this mod changes was updated by a game patch after the mod was made ({1}). The mod is installed and works as usual. It uses its own copy of that file, so what the patch changed in it is replaced, which is usually harmless."
                        : "No action needed: {2} of the {0} game files this mod changes were updated by a game patch after the mod was made ({1}). The mod is installed and works as usual. It uses its own copies of those files, so what the patches changed in them is replaced, which is usually harmless.";
                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = string.Format(text, checkedFiles, list, changedFiles.Count), isWarning = true });
                }

                // [DAI fix] log why bundle names didn't match
                if (firstMissingBundle != null)
                {
                    string leaf = firstMissingBundle.Substring(firstMissingBundle.LastIndexOf('/') + 1);
                    string similar = null;
                    if (bundleIds != null)
                    {
                        foreach (string known in bundleIds.Keys)
                        {
                            if (known.EndsWith(leaf, StringComparison.OrdinalIgnoreCase))
                            {
                                similar = known;
                                break;
                            }
                        }
                    }
                    string sample = null;
                    if (bundleIds != null)
                    {
                        foreach (string known in bundleIds.Keys)
                        {
                            sample = known;
                            break;
                        }
                    }
                    App.Logger.Log(string.Format("[DAI] bundle lookup: game data has {0} bundles; '{1}' not found; similar name: '{2}'; example game bundle name: '{3}'",
                        bundleIds == null ? "no asset manager / 0" : bundleIds.Count.ToString(), firstMissingBundle, similar ?? "(none)", sample ?? "(none)"));
                }

                modObject.AddValue("screenshots", screenshotList);
                modObject.AddValue("resources", resourcesList);
                modObject.AddValue("actions", actionsList);

                using (DbWriter writer = new DbWriter(new FileStream(Path.Combine(outputDir, outputBaseName + ".fbmod"), FileMode.Create)))
                {
                    writer.Write(modObject);
                }
                using (NativeWriter writer = new NativeWriter(new FileStream(Path.Combine(outputDir, outputBaseName + "_01.archive"), FileMode.Create)))
                {
                    for (int i = 0; i < resources.Count; i++)
                    {
                        if (shouldWrite[i])
                            writer.Write(resources[i]);
                    }
                }

                chosenValues = chosenSettings;
                return true;
            }
        }

        #endregion

        private void InstallMods(string[] filenames)
        {
            IFrostyMod lastInstalledMod = null;
            List<ImportErrorInfo> errors = new List<ImportErrorInfo>();
            List<string> missingArchive = new List<string>();
            HashSet<IFrostyMod> installedBefore = new HashSet<IFrostyMod>(availableMods);
            HashSet<string> ownMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<PackManifest> packManifests = new List<PackManifest>();

            FrostyTaskWindow.Show("Installing Mods", "", (task) =>
            {
                foreach (string filename in filenames)
                {
                    FileInfo fi = new FileInfo(filename);
                    task.Update(fi.Name);

                    try
                    {
                        if (IsCompressed(fi))
                        {
                            List<string> mods = new List<string>();
                            List<string> collections = new List<string>();
                            List<int> format = new List<int>();
                            List<string> archives = new List<string>();
                            List<CompressedFileInfo> toUnpack = new List<CompressedFileInfo>();
                            List<CompressedFileInfo> daimods = new List<CompressedFileInfo>();
                            int fbpacks = 0;
                            int refused = 0;
                            int noArchive = 0;
                            bool readFailed = false;
                            bool otherFiles = false;
                            HashSet<string> onTheirOwn = new HashSet<string>(availableMods.OfType<FrostyMod>().Select(m => m.Filename), StringComparer.OrdinalIgnoreCase);

                            // create decompressor
                            IDecompressor decompressor = new SharpSevenZipDecompressor();

                            try
                            {
                                // search out fbmods in archive
                                if (!decompressor.OpenArchive(filename))
                                {
                                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Archive is invalid." });
                                    continue;
                                }

                                foreach (CompressedFileInfo compressedFi in decompressor.EnumerateFiles())
                                {
                                    otherFiles |= !OnlyModOrNote(compressedFi.Extension);
                                    if (compressedFi.Extension == ".fbpack")
                                    {
                                        //create temp file
                                        DirectoryInfo tempdir = new DirectoryInfo($"temp/");
                                        FileInfo tempfile = new FileInfo(tempdir + compressedFi.Filename);

                                        tempdir.Create();
                                        decompressor.DecompressToFile(compressedFi, tempfile.FullName);

                                        //install temp file
                                        Dispatcher.Invoke(() => {
                                            InstallMods(new string[] { tempfile.FullName });
                                        });

                                        //delete temp files
                                        if (tempfile.Exists) tempfile.Delete();
                                        if (tempdir.Exists) tempdir.Delete();

                                        fbpacks++;
                                    }
                                    // [Fork] .archive in any letter case
                                    else if (compressedFi.Extension == ".fbcollection" || compressedFi.Extension == ".fbmod" || string.Equals(compressedFi.Extension, ".archive", StringComparison.OrdinalIgnoreCase))
                                    {
                                        if (toUnpack.Exists(f => string.Equals(f.Filename, compressedFi.Filename, StringComparison.OrdinalIgnoreCase)))
                                        {
                                            errors.Add(new ImportErrorInfo() { filename = compressedFi.FullName, error = "Skipped: the archive has another file with the same name, which was used instead. To install this one, extract it and add it by itself.", isWarning = true });
                                            continue;
                                        }
                                        toUnpack.Add(compressedFi);
                                        (compressedFi.Extension == ".fbcollection" ? collections : compressedFi.Extension == ".fbmod" ? mods : archives).Add(compressedFi.Filename);
                                    }
                                    else if (string.Equals(compressedFi.Extension, ".daimod", StringComparison.OrdinalIgnoreCase))
                                    {
                                        // [DAI fix] .daimods in archives used to be ignored
                                        daimods.Add(compressedFi);
                                    }
                                    else if (compressedFi.Filename == "manifest.json")
                                    {
                                        if (ReadPackManifest(decompressor, compressedFi) is PackManifest packManifest)
                                            packManifests.Add(packManifest);
                                    }
                                }
                            }
                            catch
                            {
                                errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Failed to read Archive." });
                                readFailed = true;
                            }

                            if (mods.Count == 0 && fbpacks == 0 && daimods.Count == 0)
                            {
                                // no point continuing with this archive
                                errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Archive contains no installable mods.", isWarning = true });
                                continue;
                            }

                            // [Fork] unpacked once, before an installed version is touched
                            if (mods.Count == 0)
                                toUnpack.RemoveAll(f => !collections.Contains(f.Filename));
                            long modBytes = toUnpack.Sum(f => (long)f.UncompressedSize);
                            if (DiskSpace.Free(modsDir.FullName) is long free && free < modBytes)
                            {
                                errors.Add(new ImportErrorInfo() { filename = fi.Name, error = $"Not installed: it needs {DiskSpace.Text(modBytes)}, and the drive with Frosty's Mods folder has {DiskSpace.Text(free)} free." });
                                continue;
                            }

                            if (toUnpack.Count > 0)
                            {
                                try
                                {
                                    DeleteUnpacked();
                                    Directory.CreateDirectory(UnpackFolder);
                                    decompressor.DecompressFiles(toUnpack, UnpackFolder, percent => task.Update(progress: percent));
                                    task.Update(progress: 0);
                                }
                                // [Fork] a full drive or a damaged archive closed Frosty here
                                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is SharpSevenZip.Exceptions.SharpSevenZipException)
                                {
                                    App.Logger.LogError("Could not install {0}: {1}", fi.Name, e.Message);
                                    errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "Not installed: " + (e.Message.Contains("File is corrupted") ? "the archive is damaged or has a password. Try downloading it again." : e.Message) });
                                    task.Update(progress: 0);
                                    continue;
                                }
                            }

                            foreach (string modFilename in mods.ToList())
                            {
                                int retCode;
                                string modProfile;
                                try
                                {
                                    using (FileStream stream = new FileStream(Path.Combine(UnpackFolder, modFilename), FileMode.Open, FileAccess.Read))
                                        retCode = VerifyMod(stream, out modProfile, true);
                                }
                                // [Fork] an antivirus can lock or remove a file it just saw
                                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                                {
                                    errors.Add(new ImportErrorInfo() { filename = modFilename, error = "Not installed: " + e.Message });
                                    mods.Remove(modFilename);
                                    refused++;
                                    continue;
                                }

                                if (retCode >= 0)
                                {
                                    if ((retCode & 0x4000) != 0)
                                        errors.Add(new ImportErrorInfo() { filename = modFilename, error = FrostyMod.CutOffWarning, isWarning = true });
                                    if ((retCode & 1) != 0 && ReportOtherGameVersions)
                                    {
                                        // continue with import (warning)
                                        errors.Add(new ImportErrorInfo() { filename = modFilename, error = "Mod was designed for a different game version, it may or may not work.", isWarning = true });
                                    }

                                    format.Add((retCode & 0x8000) != 0 ? 1 : 0);
                                }
                                // [Fork] these used to be skipped without a word
                                else
                                {
                                    errors.Add(new ImportErrorInfo() { filename = modFilename, error = retCode == -2 ? WrongGameMods.Error(modProfile) : "File is not a valid Frosty Mod." });
                                    mods.Remove(modFilename);
                                    refused++;
                                }
                            }

                            if (mods.Count == 0 && fbpacks == 0 && daimods.Count == 0)
                                continue;

                            // remove any invalid mods
                            for (int i = 0; i < mods.Count; i++)
                            {
                                string mod = mods[i];
                                // old legacy format requires an archive
                                if (format[i] == 0 && !archives.Contains(Path.GetFileNameWithoutExtension(mod) + "_01.archive", StringComparer.OrdinalIgnoreCase))
                                {
                                    errors.Add(new ImportErrorInfo() { filename = mod, error = "Mod is missing the archive component." });
                                    mods.RemoveAt(i);
                                    // [Fork] format used to stay behind, so later mods were checked with the wrong format
                                    format.RemoveAt(i);
                                    noArchive++;
                                    i--;
                                }
                            }

                            // [Fork] only a file with nothing else in it that could install
                            if (noArchive > 0 && mods.Count == 0 && fbpacks == 0 && daimods.Count == 0 && collections.Count == 0 && refused == 0 && !readFailed && !otherFiles && archives.Count == 0)
                                missingArchive.Add(fi.FullName);

                            for (int i = 0; i < mods.Count; i++)
                            {
                                string target;
                                IFrostyMod existingMod = availableMods.Find(a => a is FrostyMod && string.Equals(a.Filename, mods[i], StringComparison.OrdinalIgnoreCase));
                                try
                                {
                                    target = MoveIntoMods(mods[i]);
                                    availableMods.Remove(existingMod);
                                }
                                // [Fork] a locked file used to close Frosty
                                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                                {
                                    errors.Add(new ImportErrorInfo { filename = mods[i], error = (existingMod != null ? "Not updated, the version you had is still installed. " : "Not installed: ") + e.Message });
                                    mods.RemoveAt(i);
                                    format.RemoveAt(i);
                                    i--;
                                    continue;
                                }

                                // and add it to the mod manager
                                fi = new FileInfo(target);
                                lastInstalledMod = DaiRefuseInstalledPatch(AddMod(fi.FullName, format[i]), errors) ?? lastInstalledMod;
                            }

                            if (daimods.Count > 0)
                                lastInstalledMod = DaiImportFromArchive((SharpSevenZipDecompressor)decompressor, daimods, mods, errors) ?? lastInstalledMod;

                            if (collections.Count > 0)
                            {
                                List<string> movedCollections = new List<string>();
                                foreach (string collection in collections)
                                {
                                    try
                                    {
                                        movedCollections.Add(MoveIntoMods(collection));
                                    }
                                    catch (Exception ex)
                                    {
                                        App.Logger.Log($"Exception while installing collection file '{collection}'. Details: {ex}");
                                        errors.Add(new ImportErrorInfo { error = ex.Message, filename = collection });
                                    }
                                }

                                // and add them to the mod manager
                                foreach (string movedCollection in movedCollections)
                                {
                                    fi = new FileInfo(movedCollection);
                                    FrostyModCollection collection = AddCollection(fi.FullName, 0);
                                    if (collection != null)
                                    {
                                        lastInstalledMod = collection;
                                        // saved right away: from now on they have no row of their own
                                        Dispatcher.Invoke(() => AddOwnMods(collection.Mods.Select(m => m.Filename).Where(onTheirOwn.Contains)));
                                    }
                                    else
                                    {
                                        // [Fork] used to stay in the Mods folder without a word
                                        errors.Add(new ImportErrorInfo { filename = fi.Name, error = "Collection not installed: one or more of its mods are missing or couldn't be installed." });
                                        try
                                        {
                                            File.Delete(fi.FullName);
                                        }
                                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                                        {
                                            App.Logger.LogWarning("Could not delete {0}: {1}", fi.Name, e.Message);
                                        }
                                    }
                                }
                            }
                        }
                        else if (fi.Extension == ".daimod")
                        {
                            // special handling for DAI mod files
                            if (DaiCheckProfile(fi.Name, errors))
                                lastInstalledMod = DaiTryImportMod(fi, fi.Name, errors) ?? lastInstalledMod;
                        }
                        else
                        {
                            // dont allow any files without fbmod extension
                            if (fi.Extension != ".fbmod")
                            {
                                if (fi.Extension == ".archive")
                                    continue;

                                errors.Add(new ImportErrorInfo() { filename = fi.Name, error = "File is not a valid Frosty Mod." });
                                continue;
                            }

                            // make sure mod is designed for current profile
                            bool newFormat = false;
                            using (FileStream stream = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read))
                            {
                                int retCode = VerifyMod(stream, out string modProfile, true);
                                if (retCode >= 0 && (retCode & 0x4000) != 0)
                                    errors.Add(new ImportErrorInfo { filename = fi.Name, error = FrostyMod.CutOffWarning, isWarning = true });
                                // [Fork] -1 and -3 used to pass the version check below
                                if (retCode >= 0 && (retCode & 1) != 0)
                                {
                                    // continue with import (warning)
                                    if (ReportOtherGameVersions)
                                        errors.Add(new ImportErrorInfo { filename = fi.Name, error = "Mod was designed for a different game version, it may or may not work.", isWarning = true });
                                }
                                else if (retCode == -1)
                                {
                                    errors.Add(new ImportErrorInfo { filename = fi.Name, error = "File is not a valid Frosty Mod." });
                                    continue;
                                }
                                else if (retCode == -2)
                                {
                                    errors.Add(new ImportErrorInfo { filename = fi.Name, error = WrongGameMods.Error(modProfile) });
                                    continue;
                                }
                                else if (retCode == -3)
                                {
                                    errors.Add(new ImportErrorInfo { filename = fi.Name, error = "Mod was found to be invalid and cannot be used" });
                                    continue;
                                }

                                if ((retCode & 0x8000) != 0)
                                    newFormat = true;
                            }

                            if (!newFormat)
                            {
                                // make sure mod has archive file
                                // [Fork] built from the file name: Replace also changed ".fbmod" in folder names
                                if (!File.Exists(Path.Combine(fi.DirectoryName, Path.GetFileNameWithoutExtension(fi.Name) + "_01.archive")))
                                {
                                    errors.Add(new ImportErrorInfo { filename = fi.Name, error = "Mod is missing the archive component." });
                                    // [Fork] not offered when the archive may only be misnamed, as with a repeated download like Mod (2).fbmod
                                    string downloadName = Regex.Replace(Path.GetFileNameWithoutExtension(fi.Name), @"\s*\(\d+\)$", "");
                                    if (!File.Exists(Path.Combine(fi.DirectoryName, downloadName + "_01.archive")))
                                        missingArchive.Add(fi.FullName);
                                    continue;
                                }
                            }

                            string destMod = Path.Combine(modsDir.FullName, fi.Name);
                            // [Fork] installing the Mods folder's own copy used to delete it, then crash
                            if (string.Equals(Path.GetFullPath(fi.FullName), Path.GetFullPath(destMod), StringComparison.OrdinalIgnoreCase))
                            {
                                errors.Add(new ImportErrorInfo { filename = fi.Name, error = "Not installed: this is the copy in Frosty's Mods folder. Install it from the original download instead." });
                                continue;
                            }

                            // check for existing mod of same name
                            FrostyMod existingMod = availableMods.Find((IFrostyMod a) => a.Filename.ToLower().CompareTo(fi.Name.ToLower()) == 0) as FrostyMod;
                            if (existingMod != null)
                            {
                                // [Fork] a locked file used to crash Frosty with the mod already gone from the list
                                try
                                {
                                    File.Delete(destMod);
                                }
                                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                                {
                                    errors.Add(new ImportErrorInfo { filename = fi.Name, error = "Not installed: the installed version couldn't be replaced. " + e.Message });
                                    continue;
                                }
                                availableMods.Remove(existingMod);
                            }

                            // [Fork] e.g. a collection's mod, which isn't in the list on its own
                            if (File.Exists(destMod))
                            {
                                ownMods.Add(fi.Name);
                                errors.Add(new ImportErrorInfo { filename = fi.Name, error = "Not installed: Frosty's Mods folder already has a file with this name (for example, a mod inside an installed collection)." });
                                continue;
                            }

                            try
                            {
                                // [Fork] the replaced version's archives, or ones older builds left behind on Remove
                                foreach (string archive in ModArchives(destMod))
                                    File.Delete(archive);

                                // copy mod over
                                File.Copy(fi.FullName, destMod);
                                // [Fork] only this mod's own archives
                                foreach (string archive in ModArchives(fi.FullName))
                                {
                                    File.Copy(archive, Path.Combine(modsDir.FullName, Path.GetFileName(archive)));
                                }
                            }
                            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                            {
                                string removed = existingMod != null ? ", and the previous version was removed" : "";
                                errors.Add(new ImportErrorInfo { filename = fi.Name, error = $"Not installed{removed}: {e.Message}" });
                                // no half-copied mod left behind
                                try
                                {
                                    foreach (string archive in ModArchives(destMod))
                                        File.Delete(archive);
                                    File.Delete(destMod);
                                }
                                catch (Exception) { }
                                continue;
                            }

                            // add mod to manager
                            fi = new FileInfo(Path.Combine(modsDir.FullName, fi.Name));
                            lastInstalledMod = DaiRefuseInstalledPatch(AddMod(fi.FullName, newFormat ? 1 : 0), errors) ?? lastInstalledMod;
                        }
                    }
                    catch (FrostyModLoadException e)
                    {
                        errors.Add(new ImportErrorInfo { error = e.Message, filename = fi.Name });
                        File.Delete(fi.FullName);
                    }
                }

                // [DAI fix] free the game data loaded for .daimod imports
                DaiReleaseAssetManager();
                DeleteUnpacked();
            });

            GroupAvailableMods();
            MarkNewMods(installedBefore);
            // added after the collection that has them
            HashSet<string> inCollections = new HashSet<string>(CollectionMods(availableMods).Select(mod => mod.Filename), StringComparer.OrdinalIgnoreCase);
            AddOwnMods(ownMods.Concat(availableMods.OfType<FrostyMod>().Select(mod => mod.Filename)).Where(inCollections.Contains));

            if (lastInstalledMod != null)
            {
                // set description to last installed mod
                if (HasDetailsPanel)
                    detailsFromOrder = false;
                else
                    tabControl.SelectedIndex = 1;
                SelectForCode(lastInstalledMod);
            }

            if (errors.Count > 0)
            {
                // show error window
                InstallErrorsWindow win = new InstallErrorsWindow(errors);
                win.ShowDialog();
            }

            if (missingArchive.Count > 0)
                OfferDeleteMissingArchive(missingArchive);

            int packsMade = 0, modsLeftOut = 0;
            foreach (PackManifest packManifest in packManifests)
            {
                List<IFrostyMod> packMods = new List<IFrostyMod>();
                foreach (string modName in packManifest.mods)
                {
                    // [Fork] collections too
                    IFrostyMod mod = availableMods.Find((IFrostyMod a) =>
                    {
                        return string.Equals(a.Filename, modName, StringComparison.OrdinalIgnoreCase);
                    });
                    // [Fork] a mod that an installed collection now holds, as when packs load at startup
                    if (mod == null)
                        mod = availableMods.OfType<FrostyModCollection>().SelectMany(c => c.Mods).FirstOrDefault(a => string.Equals(a.Filename, modName, StringComparison.OrdinalIgnoreCase));

                    if (mod != null)
                    {
                        packMods.Add(mod);
                    }
                    else
                    {
                        modsLeftOut++;
                        App.Logger.LogWarning("{0} isn't installed, so it was left out of pack {1}", modName, packManifest.name);
                    }
                }

                // [Fork] no empty pack when none of its mods could be installed
                if (packMods.Count > 0 && AddPack(UniquePackName(packManifest.name)))
                {
                    selectedPack.AddMods(packMods);
                    packsMade++;

                    appliedModsList.Items.Refresh();

                    // focus on tab item
                    ShowLoadOrder();
                }
                else if (packManifest.mods.Count == 0)
                {
                    App.Logger.LogWarning("Pack {0} wasn't made: it has no mods turned on", packManifest.name);
                }
            }

            if (packManifests.Count > 0)
            {
                string message;
                if (packsMade == 0)
                    message = modsLeftOut > 0 ? "No pack was made: none of the mods it lists could be installed" : "No pack was made: the imported pack has no mods turned on";
                else if (packsMade < packManifests.Count)
                    message = $"{packsMade} of {packManifests.Count} packs imported. The log says what was left out";
                else
                {
                    message = packsMade > 1 ? $"{packsMade} packs have been" : "Pack has been";
                    message += modsLeftOut > 0 ? $" imported without {modsLeftOut} of the mods. The log names them" : " successfully imported";
                }
                FrostyMessageBox.Show(message, "Universal Frosty Mod Manager");
            }

            // Re-run filter since we might be filtering on applied mods.
            RefreshFilter();
            UpdateNotInstalled();
        }

        // [Fork] on the drive of the Mods folder, so unpacked mods only have to be moved
        private string UnpackFolder => Path.Combine(modsDir.FullName, "FrostyInstalling");

        private string ReplacedFolder => Path.Combine(UnpackFolder, "Replaced");

        // [Fork] the installed version is only set aside until the new one is in place
        private string MoveIntoMods(string filename)
        {
            string unpacked = Path.Combine(UnpackFolder, filename);
            // packs find a mod by its exact name, so an update keeps the installed one's upper and lower case
            string target = Directory.EnumerateFiles(modsDir.FullName).FirstOrDefault(f => string.Equals(Path.GetFileName(f), filename, StringComparison.OrdinalIgnoreCase)) ?? Path.Combine(modsDir.FullName, filename);
            List<string> added = new List<string>();
            List<string> replaced = new List<string>();
            try
            {
                if (File.Exists(target))
                {
                    List<string> oldArchives = ModArchives(target);
                    Directory.CreateDirectory(ReplacedFolder);
                    // the mod itself first: PutBackReplaced goes by it
                    foreach (string file in new[] { target }.Concat(oldArchives))
                    {
                        string setAside = Path.Combine(ReplacedFolder, Path.GetFileName(file));
                        MoveOver(file, setAside);
                        replaced.Add(setAside);
                    }
                }

                foreach (string archive in ModArchives(unpacked))
                {
                    string archiveTarget = Path.Combine(modsDir.FullName, Path.GetFileName(archive));
                    MoveOver(archive, archiveTarget);
                    added.Add(archiveTarget);
                }
                File.Move(unpacked, target);
            }
            catch
            {
                try
                {
                    added.ForEach(File.Delete);
                    PutBackReplaced();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    App.Logger.LogWarning("Could not put back the installed version of {0}, Frosty tries again on the next start: {1}", filename, e.Message);
                }
                throw;
            }

            try
            {
                // renamed first: one that can't be deleted yet must not be put back later
                foreach (string file in replaced)
                    MoveOver(file, file + DoneExtension);
                foreach (string file in replaced)
                    DeleteFile(file + DoneExtension);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                App.Logger.LogWarning("Could not delete the replaced version of {0} yet: {1}", filename, e.Message);
            }
            return target;
        }

        private const string DoneExtension = ".done";

        private static void MoveOver(string source, string target)
        {
            DeleteFile(target);
            File.Move(source, target);
        }

        // read-only files too
        private static void DeleteFile(string path)
        {
            if (File.Exists(path))
                File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }

        // also after Frosty was closed in the middle of an install
        private void PutBackReplaced()
        {
            if (!Directory.Exists(ReplacedFolder))
                return;

            foreach (string file in Directory.GetFiles(ReplacedFolder).Where(f => !f.EndsWith(".archive", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(DoneExtension)))
            {
                string target = Path.Combine(modsDir.FullName, Path.GetFileName(file));
                if (File.Exists(target))
                    continue;
                foreach (string archive in ModArchives(file))
                    MoveOver(archive, Path.Combine(modsDir.FullName, Path.GetFileName(archive)));
                File.Move(file, target);
            }
        }

        private void DeleteUnpacked()
        {
            try
            {
                PutBackReplaced();
                if (Directory.Exists(UnpackFolder))
                {
                    foreach (string file in Directory.GetFiles(UnpackFolder, "*", SearchOption.AllDirectories))
                        DeleteFile(file);
                    Directory.Delete(UnpackFolder, true);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                App.Logger.LogWarning("Could not delete {0}: {1}", UnpackFolder, e.Message);
            }
        }

        // [Fork] off by default: those mods show their warning on the description page and pane instead
        private static bool ReportOtherGameVersions => Config.Get<bool>("ReportOtherGameVersions", false);

        // [Fork] upper case extensions too
        private bool IsCompressed(FileInfo fi) => new[] { ".rar", ".zip", ".7z", ".fbpack" }.Contains(fi.Extension.ToLowerInvariant());

        private void launchOptionsMenuItem_Click(object sender, RoutedEventArgs e)
        {
            LaunchOptionsWindow win = new LaunchOptionsWindow();
            win.ShowDialog();
        }

        private void aboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            AboutWindow win = new AboutWindow();
            win.ShowDialog();
        }

        private void modDataMenuItem_Click(object sender, RoutedEventArgs e)
        {
            // [DS fix] add-on files in a Dead Space pack are moved to the game folder before it is deleted
            ManageModDataWindow.BeforeDelete = ProfilesLibrary.IsLoaded(ProfileVersion.DeadSpace) ? path => FrostyModExecutor.SaveAddOnFiles(fs.BasePath, path) : (Action<string>)null;
            ManageModDataWindow win = new ManageModDataWindow();
            win.ShowDialog();
        }

        private void dexInstall_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start("https://www.nexusmods.com/dragonagetheveilguard/mods/2315");
            }
            catch
            {
                // ignored
            }
        }

        private void dexMods_Click(object sender, RoutedEventArgs e)
        {
            string selectedPackName = Config.Get<string>("SelectedPack", "", ConfigScope.Game).CleanPackName();
            string modsPath = $"{fs.BasePath}ModData\\{selectedPackName}\\Data\\DAVExtender";

            try
            {
                Process.Start(modsPath);
            }
            catch
            {
                FrostyMessageBox.Show($"{modsPath} could not be found.", "Universal Frosty Mod Manager", MessageBoxButton.OK);
            }
        }

        private void openSettingsModManager_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start($"{Frosty.Core.App.GlobalSettingsPath}/manager_config.json");
            }
            catch (Exception ex)
            {
                FrostyMessageBox.Show($"{Frosty.Core.App.GlobalSettingsPath}/manager_config.json could not be opened.\r\n\r\n{ex.Message}", "Universal Frosty Mod Manager", MessageBoxButton.OK);
            }
        }

        private void createShortcutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (selectedPack != null)
                DesktopShortcut.Create(selectedPack.Name);
        }

        // [Fork] opens Logs with this session's log file selected
        private void openLogFolder_Click(object sender, RoutedEventArgs e)
        {
            string folder = DiagnosticLog.LogsFolder;
            try
            {
                Directory.CreateDirectory(folder);
                DiagnosticLog.Flush();

                string file = DiagnosticLog.LogFilePath;
                Process.Start("explorer.exe", File.Exists(file) ? $"/select,\"{file}\"" : $"\"{folder}\"");
            }
            catch (Exception ex)
            {
                FrostyMessageBox.Show($"The Logs folder could not be opened.\r\n\r\n{folder}\r\n\r\n{ex.Message}", "Universal Frosty Mod Manager");
            }
        }

        private void openSettingsEditor_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start($"{Frosty.Core.App.GlobalSettingsPath}/editor_config.json");
            }
            catch (Exception ex)
            {
                FrostyMessageBox.Show($"{Frosty.Core.App.GlobalSettingsPath}/editor_config.json could not be opened.\r\n\r\n{ex.Message}", "Universal Frosty Mod Manager", MessageBoxButton.OK);
            }
        }

        private void appliedModsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            DeselectHiddenAppliedMods();
            updateAppliedModButtons();
            updateAppliedModDescription();
            if (HasDetailsPanel)
                UpdateDetails();
            FollowAppliedSelection();
        }

        // [Fork] description of the selected applied mod, under the Applied Mods list
        private const double DescDefaultHeight = 150;
        private double appliedModDescHeight = DescDefaultHeight;
        private readonly ModDescriptionConverter appliedModDescConverter = new ModDescriptionConverter();

        private void updateAppliedModDescription()
        {
            // the Unreal and Workbench layouts have their own Details panel
            IFrostyMod mod = HasDetailsPanel ? null : SelectedAppliedMod;
            bool wasShown = appliedModDescPanel.Visibility == Visibility.Visible;

            if (mod == null)
            {
                if (wasShown)
                    appliedModDescHeight = appliedModDescRow.ActualHeight;

                appliedModDescRow.Height = new GridLength(0);
                appliedModDescPanel.Visibility = Visibility.Collapsed;
                appliedModDescSplitter.Visibility = Visibility.Collapsed;
                return;
            }

            if (!wasShown)
            {
                appliedModDescRow.Height = new GridLength(appliedModDescHeight);
                appliedModDescPanel.Visibility = Visibility.Visible;
                appliedModDescSplitter.Visibility = Visibility.Visible;
            }

            appliedModDescTitle.Text = mod.ModDetails.Title;
            appliedModDescAuthor.Text = string.IsNullOrWhiteSpace(mod.ModDetails.Author) ? "" : $"by {mod.ModDetails.Author}";
            appliedModDescVersion.Text = mod.ModDetails.Version;
            appliedModDescFile.Text = mod.Filename ?? "";

            appliedModDescWarningText.Text = mod.HasWarnings ? string.Join("\n", mod.Warnings) : "";
            appliedModDescWarning.Visibility = mod.HasWarnings ? Visibility.Visible : Visibility.Collapsed;

            string desc = appliedModDescConverter.Convert(mod, typeof(string), null, CultureInfo.CurrentCulture) as string;
            appliedModDescText.Text = string.IsNullOrWhiteSpace(desc) ? "This mod has no description." : desc;
            appliedModDescText.ScrollToHome();
        }

        private void appliedModDetailsButton_Click(object sender, RoutedEventArgs e)
        {
            IFrostyMod mod = (appliedModsList.SelectedItem as FrostyAppliedMod)?.Mod;
            if (mod == null)
                return;

            ShowModDescription(mod);
            modDescTabItem.IsSelected = true;
        }

        private void updateAppliedModButtons()
        {
            if (appliedModsList.SelectedItem != null)
            {
                removeButton.IsEnabled = true;

                if (orderComboBox.SelectedIndex == 0)
                {
                    upButton.IsEnabled = appliedModsList.SelectedIndex != 0;
                    downButton.IsEnabled = appliedModsList.SelectedIndex != (appliedModsList.Items.Count - 1);
                }
                else if (orderComboBox.SelectedIndex == 1)
                {
                    upButton.IsEnabled = appliedModsList.SelectedIndex != (appliedModsList.Items.Count - 1);
                    downButton.IsEnabled = appliedModsList.SelectedIndex != 0;
                }
            }
            else
            {
                removeButton.IsEnabled = false;
                upButton.IsEnabled = false;
                downButton.IsEnabled = false;
            }
        }

        private void availableModsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (availableModsList.SelectedIndex == -1)
                return;

            // [Fork] Input Mod Folders: double-click installs
            if (availableModsList.SelectedItem is NotInstalledMod)
            {
                InstallNotInstalled(SelectedNotInstalled());
                return;
            }

            IFrostyMod selectedMod = availableModsList.SelectedItem as IFrostyMod;
            if (DaiRefuseOfficialPatch(new[] { selectedMod }))
                return;
            selectedPack.AddMod(selectedMod);
            ClearNewMods(new[] { selectedMod });
            appliedModsList.Items.Refresh();

            // focus on tab item
            ShowLoadOrder();

            // Re-run filter since we might be filtering on applied mods.
            RefreshFilter();
        }

        private void addModButton_Click(object sender, RoutedEventArgs e)
        {
            ApplyMods(SelectedInstalled());
        }

        // [Fork] an open Resources tab has just been updated and stays open
        private void ShowLoadOrder()
        {
            if (!conflictsTabItem.IsSelected)
                appliedModsTabItem.IsSelected = true;
        }

        private List<IFrostyMod> SelectedInstalled() => availableModsList.SelectedItems.OfType<IFrostyMod>().Distinct().ToList();

        private void ApplyMods(List<IFrostyMod> mods)
        {
            if (DaiRefuseOfficialPatch(mods) && mods.All(DaiOfficialPatch.Is))
                return;

            selectedPack.AddMods(mods);
            ClearNewMods(mods);

            appliedModsList.Items.Refresh();

            // focus on tab item
            ShowLoadOrder();

            // Re-run filter since we might be filtering on applied mods.
            RefreshFilter();

            CheckModConflicts(null, mods);
        }

        private void SelectedProfile_AppliedModsUpdated(object sender, RoutedEventArgs e)
        {
            AppliedModsChangedForFilter();
            UpdateAppliedCategories();
            UpdateV2Counts();
            UpdateEnableAllBar();
            // [Fork] Delete Everywhere changes the pack once per mod, so the Resources tab updates once when it ends
            if (deletingMods)
                conflictsSkipped = true;
            else if (tabControl.SelectedItem.Equals(conflictsTabItem))
                UpdateConflicts();

            conflictsTabItem.Visibility = Visibility.Visible;
        }

        // The hidden Image keeps the old cell size; the masked Rectangle draws the white icon in the theme colour
        private static FrameworkElementFactory CreateTintedActionIcon(Binding sourceBinding, IValueConverter imageConverter, string modFilename, Binding tooltipBinding)
        {
            FrameworkElementFactory icon = new FrameworkElementFactory(typeof(Grid));
            icon.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            icon.SetValue(UIElement.OpacityProperty, 0.75d);
            icon.SetValue(FrameworkElement.ToolTipProperty, tooltipBinding);

            FrameworkElementFactory sizer = new FrameworkElementFactory(typeof(Image));
            sizer.SetBinding(Image.SourceProperty, sourceBinding);
            sizer.SetValue(FrameworkElement.HeightProperty, 18.0d);
            sizer.SetValue(UIElement.OpacityProperty, 0.0d);

            FrameworkElementFactory tint = new FrameworkElementFactory(typeof(System.Windows.Shapes.Rectangle));
            tint.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "IconBrush");
            tint.SetBinding(UIElement.OpacityMaskProperty, new Binding("") { Converter = new ImageSourceMaskConverter(imageConverter), ConverterParameter = modFilename });

            icon.AppendChild(sizer);
            icon.AppendChild(tint);
            return icon;
        }

        private void UpdateConflicts()
        {
            bool onlyShowReplacements = (bool)showOnlyReplacementsCheckBox.IsChecked;

            StringBuilder sb = new StringBuilder();
            List<ModResourceInfo> totalResourceList = new List<ModResourceInfo>();
            Dictionary<int, int> resourceIndex = new Dictionary<int, int>();
            List<string> replacementTitles = new List<string>();
            HashSet<string> fullVersions = new HashSet<string>();

            CancellationTokenSource cancelToken = new CancellationTokenSource();

            bool cancelled = false;
            FrostyTaskWindow.Show("Updating Actions", "", (task) =>
            {
                try
                {
                    // Iterate through mod resources
                    for (int i = 0; i < selectedPack.AppliedMods.Count; i++)
                    {
                        FrostyAppliedMod appliedMod = selectedPack.AppliedMods[i];
                        if (!appliedMod.WillApply)
                            continue;


                        FrostyMod[] mods;
                        if (appliedMod.Mod is FrostyModCollection)
                        {
                            mods = (appliedMod.Mod as FrostyModCollection).Mods.ToArray();
                        }
                        else
                        {
                            mods = new FrostyMod[1];
                            mods[0] = appliedMod.Mod as FrostyMod;
                        }

                        foreach (var mod in mods)
                        {
                            if (mod.NewFormat)
                            {
                                foreach (BaseModResource resource in mod.Resources)
                                {
                                    if (resource.Type == ModResourceType.Embedded)
                                        continue;

                                    string resType = resource.Type.ToString().ToLower();
                                    string resourceName = resource.Name;

                                    if (resource.UserData != "")
                                    {
                                        string[] arr = resource.UserData.Split(';');
                                        resType = arr[0].ToLower();
                                        resourceName = arr[1];
                                    }

                                    int index = ResourceIndex(totalResourceList, resourceIndex, resourceName, resType);

                                    cancelToken.Token.ThrowIfCancellationRequested();

                                    ModPrimaryActionType primaryAction = ModPrimaryActionType.None;
                                    if (resource.HasHandler)
                                    {
                                        if ((uint)resource.Handler == 0xBD9BFB65)
                                            primaryAction = ModPrimaryActionType.Merge;
                                        else
                                        {
                                            ICustomActionHandler handler = null;
                                            if (resource.Type == ModResourceType.Ebx)
                                                handler = App.PluginManager.GetCustomHandler((uint)resource.Handler);
                                            else if (resource.Type == ModResourceType.Res)
                                                handler = App.PluginManager.GetCustomHandler((ResourceType)(resource as ResResource).ResType);
                                            else if (resource.Type == ModResourceType.FsFile)
                                                handler = (ICustomActionHandler)App.PluginManager.GetCustomAssetHandler("fs");

                                            // [Fork] no plugin for it here, so applying skips it
                                            if (handler == null)
                                                primaryAction = ModPrimaryActionType.None;
                                            else if (handler.Usage == HandlerUsage.Merge)
                                            {
                                                foreach (string actionString in handler.GetResourceActions(resource.Name, mod.GetResourceData(resource)))
                                                {
                                                    string[] arr = actionString.Split(';');
                                                    AddResourceAction(totalResourceList, resourceIndex, mod.Filename, mod.ModDetails.Title, arr[0], arr[1], (ModPrimaryActionType)Enum.Parse(typeof(ModPrimaryActionType), arr[2]));
                                                }
                                                primaryAction = ModPrimaryActionType.Merge;
                                            }
                                            else primaryAction = ModPrimaryActionType.Modify;
                                        }
                                    }
                                    else if (resource.IsAdded) primaryAction = ModPrimaryActionType.Add;
                                    // [Fork] single edits go on top of a full version, only a second full version replaces it
                                    else if (resource.IsModified && resource is ResResource full && App.PluginManager.GetCustomHandler((ResourceType)full.ResType) is IFullVersionHandler && fullVersions.Add(resource.Name)) primaryAction = ModPrimaryActionType.Merge;
                                    else if (resource.IsModified) primaryAction = ModPrimaryActionType.Modify;

                                    totalResourceList[index].AddMod(mod.Filename, mod.ModDetails.Title, primaryAction, resource.AddedBundles);
                                }
                            }
                        }
                    }

                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }

                if (onlyShowReplacements)
                {
                    totalResourceList.RemoveAll(item => item.ModCount <= 1);

                    foreach (ModResourceInfo item in totalResourceList)
                    {
                        foreach (ModAction modTitle in item.Mods)
                        {
                            if (!replacementTitles.Contains(modTitle.Title))
                            {
                                replacementTitles.Add(modTitle.Title);
                            }
                        }
                    }
                }
            }, showCancelButton: true, cancelCallback: (task) => cancelToken.Cancel());

            if (cancelled)
            {
                Dispatcher.BeginInvoke((Action)(() => tabControl.SelectedItem = appliedModsTabItem));
                return;
            }

            List<GridViewColumn> columns = new List<GridViewColumn>
            {
                new GridViewColumn
                {
                    Header = "Resource",
                    CellTemplate = conflictsListView.Resources["conflictsNameTemplate"] as DataTemplate
                }
            };

            for (int i = 0; i < selectedPack.AppliedMods.Count; i++)
            {
                FrostyAppliedMod appliedMod = selectedPack.AppliedMods[i];
                if (!appliedMod.WillApply)
                    continue;

                Binding primaryActionBinding = new Binding("") { Converter = new ModPrimaryActionConverter(), ConverterParameter = appliedMod.Mod.Filename };
                Binding primaryTooltipBinding = new Binding("") { Converter = new ModPrimaryActionTooltipConverter(), ConverterParameter = appliedMod.Mod.Filename };
                Binding secondaryActionBinding = new Binding("") { Converter = new ModSecondaryActionConverter(), ConverterParameter = appliedMod.Mod.Filename };
                Binding secondaryTooltipBinding = new Binding("") { Converter = new ModSecondaryActionTooltipConverter(), ConverterParameter = appliedMod.Mod.Filename };

                GridViewColumn gvc = new GridViewColumn() { Header = appliedMod.Mod.ModDetails.Title, HeaderTemplate = conflictsListView.Resources["conflictsModHeaderTemplate"] as DataTemplate };
                DataTemplate dt = new DataTemplate(typeof(Grid));

                FrameworkElementFactory factory = new FrameworkElementFactory(typeof(StackPanel));
                factory.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
                factory.SetValue(StackPanel.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                factory.SetValue(Grid.HeightProperty, 22.0d);

                FrameworkElementFactory img = CreateTintedActionIcon(primaryActionBinding, new ModPrimaryActionConverter(), appliedMod.Mod.Filename, primaryTooltipBinding);
                FrameworkElementFactory simg = CreateTintedActionIcon(secondaryActionBinding, new ModSecondaryActionConverter(), appliedMod.Mod.Filename, secondaryTooltipBinding);

                factory.AppendChild(img);
                factory.AppendChild(simg);

                dt.VisualTree = factory;
                gvc.CellTemplate = dt;
                gvc.Width = 150;

                if (onlyShowReplacements)
                {
                    if (replacementTitles.Any(modTitle => modTitle == gvc.Header.ToString()))
                    {
                        columns.Add(gvc);
                    }
                }
                else
                {
                    columns.Add(gvc);
                }
            }

            GridView gv = conflictsListView.View as GridView;

            gv.Columns.Clear();
            foreach (GridViewColumn gvc in columns)
                gv.Columns.Add(gvc);

            totalResourceList.Sort((ModResourceInfo a, ModResourceInfo b) =>
            {
                int result = a.Type[1].CompareTo(b.Type[1]);
                return result == 0 ? a.Name.CompareTo(b.Name) : result;
            });

            Dispatcher.BeginInvoke((Action)(() => tabControl.SelectedItem = conflictsTabItem));
            conflictsListView.ItemsSource = totalResourceList;
            conflictsListView.SelectedIndex = 0;
            FitResourceColumnLater(columns[0]);
        }

        private GridViewColumn resourceColumnToFit;
        private bool resourceColumnHooked;

        // [Fork] GridView sizes an auto column on its first layout only, and in UIv2 that pass could miss the rows
        private void FitResourceColumnLater(GridViewColumn column)
        {
            resourceColumnToFit = column;
            if (!resourceColumnHooked)
            {
                resourceColumnHooked = true;
                conflictsListView.IsVisibleChanged += (s, e) =>
                {
                    if (conflictsListView.IsVisible)
                        Dispatcher.BeginInvoke((Action)FitResourceColumn, System.Windows.Threading.DispatcherPriority.ContextIdle);
                };
            }
            Dispatcher.BeginInvoke((Action)FitResourceColumn, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        private void FitResourceColumn()
        {
            GridViewColumn column = resourceColumnToFit;
            if (column == null || !conflictsListView.IsVisible)
                return;

            resourceColumnToFit = null;
            if (!(conflictsListView.View is GridView gv) || !gv.Columns.Contains(column) || !double.IsNaN(column.Width))
                return;

            column.Width = column.ActualWidth;
            column.Width = double.NaN;
        }

        private void AddResourceAction(List<ModResourceInfo> totalResourceList, Dictionary<int, int> resourceIndex, string modName, string modTitle, string resourceName, string resourceType, ModPrimaryActionType type)
        {
            int index = ResourceIndex(totalResourceList, resourceIndex, resourceName, resourceType);
            totalResourceList[index].AddMod(modName, modTitle, type, null);
        }

        // [Fork] looked up by name hash, the same match as before without searching the whole list each time
        private static int ResourceIndex(List<ModResourceInfo> totalResourceList, Dictionary<int, int> resourceIndex, string resourceName, string resourceType)
        {
            ModResourceInfo resInfo = new ModResourceInfo(resourceName, resourceType);
            if (resourceIndex.TryGetValue(resInfo.NameHash, out int index))
                return index;

            totalResourceList.Add(resInfo);
            resourceIndex.Add(resInfo.NameHash, totalResourceList.Count - 1);
            return totalResourceList.Count - 1;
        }

        private void tabControlPrimary_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // [Fork] list selections inside the tabs bubble up here too
            if (e.OriginalSource != sender)
                return;

            if (dexTabItem.IsSelected)
            {
                RefreshDexMods();
            }
        }
        
        private void tabControlSecondary_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // [Fork] a click in the Resources list bubbled up here and rebuilt the whole tab, and turned Show conflicts only back on
            if (e.OriginalSource != sender || movingTabs)
                return;

            if (conflictsTabItem.IsSelected && showOnlyReplacementsCheckBox.IsChecked == false)
            {
                // [Fork] once turned off, Show conflicts only stays off until Frosty closes
                if (showAllResources)
                    UpdateConflicts();
                else
                    showOnlyReplacementsCheckBox.IsChecked = true;
            }
            else if (conflictsTabItem.IsSelected && showOnlyReplacementsCheckBox.IsChecked == true)
            {
                UpdateConflicts();
            }
        }

        private void launchConfigurationWindow_Click(object sender, RoutedEventArgs e)
        {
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

        private void RefreshFilter()
        {
            Func<IFrostyMod, bool> nameFilter = a =>
            {
                if (availableModsFilterTextBox.Text != "")
                {
                    return (a).ModDetails.Title.ToLower().Contains(availableModsFilterTextBox.Text.ToLower());
                }

                return true;
            };

            Func<IFrostyMod, bool> appliedOrNotFilter = a =>
            {
                if (appliedModsFilterButton.IsChecked.GetValueOrDefault())
                {
                    return selectedPack.Find(a) != null;
                }
                else if (notAppliedModsFilterButton.IsChecked.GetValueOrDefault())
                {
                    return selectedPack.Find(a) == null;
                }

                return true;
            };

            // [Fork] Not Installed rows have their own filter and aren't counted
            UpdateRootDescriptionButton();
            bool rootOnly = rootDescriptionFilterButton.IsChecked == true;
            listSearched = availableModsFilterTextBox.Text != "";
            availableModsList.Items.Filter = new Predicate<object>((object a) => a is NotInstalledMod notInstalled ? NotInstalledFilter(notInstalled) : appliedOrNotFilter((IFrostyMod)a) && nameFilter((IFrostyMod)a) && V2CategoryMatch((IFrostyMod)a) && (!rootOnly || HasRootDescription((IFrostyMod)a)));
            UpdateV2Counts();
            // a mod in the swap library group is listed twice
            int shownMods = availableModsList.Items.OfType<IFrostyMod>().Distinct().Count();

            // J-Lyt | Changed text based on applied filter.
            if (availableModsFilterTextBox.Text != "")
            {
                availableModsStatusBar.Text = string.Format("{0} Filtered Mod(s)", shownMods);
            }
            else if (rootOnly)
            {
                availableModsStatusBar.Text = string.Format("{0} Mod(s) That Need a Custom Swap Library", shownMods);
            }
            else if (appliedModsFilterButton.IsChecked.GetValueOrDefault())
            {
                availableModsStatusBar.Text = string.Format("{0} Applied Mod(s)", shownMods);
            }
            else if (notAppliedModsFilterButton.IsChecked.GetValueOrDefault())
            {
                availableModsStatusBar.Text = string.Format("{0} Mod(s) Not Applied", shownMods);
            }
            else
            {
                availableModsStatusBar.Text = string.Format("{0} Available Mod(s)", shownMods);
            }
            if (V2FlatList && v2Category == InputMods.Category)
                availableModsStatusBar.Text = string.Format("{0} Not Installed Mod(s)", notInstalledMods.Count(mod => !mod.IsPlaceholder));
        }

        private void appliedModsFilterButton_Click(object sender, RoutedEventArgs e)
        {
            // NotApplied + Applied both checked makes no sense, same as neither checked.
            // J-Lyt | Changed text for tooltips and changed text based on checked.
            if (appliedModsFilterButton.IsChecked.GetValueOrDefault())
            {
                notAppliedModsFilterButton.IsChecked = false;
                appliedModsFilterButton.ToolTip = "Show Available Mod(s)";
                notAppliedModsFilterButton.ToolTip = "Hide Applied Mod(s)";
            }
            else 
            {
                appliedModsFilterButton.ToolTip = "Show Applied Mod(s)";
            }

            RefreshFilter();
        }

        private void notAppliedModsFilterButton_Click(object sender, RoutedEventArgs e)
        {
            // NotApplied + Applied both checked makes no sense, same as neither checked.
            // J-Lyt | Changed text for tooltips and changed text based on checked.
            if (notAppliedModsFilterButton.IsChecked.GetValueOrDefault())
            {
                appliedModsFilterButton.IsChecked = false;
                notAppliedModsFilterButton.ToolTip = "Show Available Mod(s)";
                appliedModsFilterButton.ToolTip = "Show Applied Mod(s)";
            }
            else
            {
                notAppliedModsFilterButton.ToolTip = "Hide Applied Mod(s)";
            }

            RefreshFilter();
        }

        private bool showAllResources;

        private void PART_ShowOnlyReplacementsCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            showAllResources = false;
            UpdateConflicts();

            // Re-run filter since we might be filtering on applied mods.
            RefreshFilter();
        }

        private void PART_ShowOnlyReplacementsCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            MessageBoxResult result = FrostyMessageBox.Show("Are you sure you want to show all resources?\n\nThis may take a while if you have a lot of mods applied.", "Resources", MessageBoxButton.YesNo);

            if (result == MessageBoxResult.Yes)
            {
                showAllResources = true;
                UpdateConflicts();

                // Re-run filter since we might be filtering on applied mods.
                RefreshFilter();
            }
            else
            {
                showOnlyReplacementsCheckBox.IsChecked = true;
            }
        }

        private void optionsMenuItem_Click(object sender, RoutedEventArgs e)
        {
            string inputFolders = Config.Get<string>(InputMods.FoldersKey, "");
            string layout = ModManagerOptionsData.GetLayout();
            string theme = Config.Get<string>("Theme", FrostyThemeManager.DefaultTheme);
            OptionsWindow win = new OptionsWindow();
            win.ShowDialog();
            SwapLayoutTheme(layout, ModManagerOptionsData.GetLayout(), theme);
            ApplyLayoutAndPanes();
            UpdateFilterWatermark();
            GroupAvailableMods();
            InputFoldersChanged(inputFolders);
            ApplyHighlightNewMods();
        }

        // null for another program's manifest.json
        private static PackManifest ReadPackManifest(IDecompressor decompressor, CompressedFileInfo fileInfo)
        {
            try
            {
                using (StreamReader reader = new StreamReader(new MemoryStream(decompressor.DecompressToMemory(fileInfo))))
                {
                    PackManifest manifest = JsonConvert.DeserializeObject<PackManifest>(reader.ReadToEnd());
                    return manifest?.mods != null ? manifest : null;
                }
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private void ZipPack(string filename)
        {
            if (ModsFolderMissing())
                return;

            bool zipped = false;
            int leftOut = 0;
            string file = Path.GetFileName(filename);
            string filepath = Path.GetDirectoryName(filename);
            
            if (File.Exists(filename))
            {
                File.Delete(filename);
            }
            
            FrostyTaskWindow.Show("Exporting Pack", "", (task) =>
            {
#if !FROSTY_DEVELOPER
                try
                {
#endif
                    List<string> mods = new List<string>();
                    foreach (FrostyAppliedMod mod in selectedPack.AppliedMods)
                    {
                        if (mod.WillApply)
                            mods.Add(mod.Mod.Filename);
                        else if (mod.IsEnabled && !mod.IsSeparator)
                        {
                            leftOut++;
                            App.Logger.LogWarning("{0} was left out: its files are no longer in the Mods folder", mod.Mod?.Filename ?? mod.BackupFileName);
                        }
                    }

                    PackManifest manifest = new PackManifest()
                    {
                        managerVersion = Frosty.Core.App.Version,
                        version = manifestVersion,
                        name = selectedPack.Name,
                        mods = mods
                    };

                    using (ZipArchive archive = ZipFile.Open(filename, ZipArchiveMode.Create))
                    {
                        int progress = 0;
                        HashSet<string> written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (FrostyAppliedMod mod in selectedPack.AppliedMods)
                        {
                            if (mod.Mod == null || !File.Exists(mod.Mod.Path))
                                continue;
                            
                            task.Update(mod.Mod.Filename, (progress / (double)selectedPack.AppliedMods.Count) * 100);
                            progress++;
                            
                            // [Fork] .archive files and collections used to be left out, so the pack failed to import
                            foreach (string part in PackFiles(mod.Mod))
                            {
                                // stored, not deflated: mod data is already compressed
                                if (written.Add(Path.GetFileName(part)))
                                    archive.CreateEntryFromFile(part, Path.GetFileName(part), CompressionLevel.NoCompression);
                            }
                        }

                        ZipArchiveEntry manifestEntry = archive.CreateEntry("manifest.json");
                        using (Stream stream = manifestEntry.Open())
                        {
                            byte[] buffer = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(manifest, Formatting.Indented));

                            stream.Write(buffer, 0, buffer.Length);
                        }
                    }

                    zipped = true;
                    App.Logger.Log($"{file} has been exported successfully.");
#if !FROSTY_DEVELOPER
                }
                catch
                {
                    App.Logger.LogError($"{file} has failed to export.");
                    FrostyMessageBox.Show("Failed to Export Pack", "Universal Frosty Mod Manager");
                    File.Delete(filename);
                }
#endif
            });

            string exported = leftOut > 0 ? $"exported without {leftOut} of the mods. The log names them" : "exported successfully";
            if (zipped && FrostyMessageBox.Show($"{file} has been {exported}.\n\nDo you wish to open the export folder?", "Universal Frosty Mod Manager", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                Process.Start(filepath);
            }
        }

        private static List<string> PackFiles(IFrostyMod mod)
        {
            List<string> mods = new List<string> { mod.Path };
            if (mod is FrostyModCollection collection)
                mods.AddRange(collection.ListedModPaths.Where(File.Exists));

            List<string> files = new List<string>();
            foreach (string path in mods)
            {
                files.Add(path);
                files.AddRange(ModArchives(path));
            }
            return files;
        }

        private void packImport_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "*.fbpack;*.zip (Frostbite Pack) | *.fbpack;*.zip",
                Title = "Import Pack",
                Multiselect = false
            };

            if (ofd.ShowDialog() == true)
            {
                InstallMods(ofd.FileNames);
            }
        }

        private void packExport_Click(object sender, RoutedEventArgs e)
        {
            FrostySaveFileDialog sfd = new FrostySaveFileDialog("Export Pack", "*.fbpack (FBPack)|*.fbpack", "FBPack", selectedPack.Name);
            if (sfd.ShowDialog())
            {
                ZipPack(sfd.FileName);
            }
        }

        private void collectionExport_Click(object sender, RoutedEventArgs e)
        {
            var ew = new Windows.CollectionSettingsWindow(selectedPack.AppliedMods);
            ew.ShowDialog();
        }

        private void collectionModsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ListView collectionModsList = (ListView)sender;
            if (collectionModsList.SelectedIndex == -1)
                return;

            availableModsList.SelectedIndex = -1;

            IFrostyMod selectedMod = collectionModsList.SelectedItem as IFrostyMod;
            selectedPack.AddMod(selectedMod);
            ClearNewMods(new[] { selectedMod });
            appliedModsList.Items.Refresh();

            // focus on tab item
            ShowLoadOrder();
        }

        private void ScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is ListBox && !e.Handled)
            {
                e.Handled = true;
                var eventArg = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta);
                eventArg.RoutedEvent = UIElement.MouseWheelEvent;
                eventArg.Source = sender;
                var parent = ((Control)sender).Parent as UIElement;
                parent.RaiseEvent(eventArg);
            }
        }

        private void collectionModsList_LostFocus(object sender, RoutedEventArgs e)
        {
            ((ListView)sender).UnselectAll();
        }

        private void orderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            switch (orderComboBox.SelectedIndex)
            {
                case 0:
                    Config.Add("ApplyModOrder", "List");
                    break;
                case 1:
                    Config.Add("ApplyModOrder", "Priority");
                    break;
            }
            ApplyOrderStyle();

            UpdateAppliedCategories();
            updateAppliedModButtons();
        }

        private void ApplyOrderStyle()
        {
            Style style = new Style(typeof(ListBoxItem), (workbench ? wb.FindResource("OrderItemStyle") : unreal ? ui.FindResource("LoadOrderItemStyle") : FindResource("AppliedModItemStyle")) as Style);
            style.Setters.Add(new Setter(DockPanel.DockProperty, orderComboBox.SelectedIndex == 1 ? Dock.Bottom : Dock.Top));
            appliedModsList.ItemContainerStyle = style;
        }

        private void LoadMenuExtensions()
        {
            // Add menu extensions to Mod Manager
            foreach (MenuExtension menuExtension in App.PluginManager.MenuExtensions)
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

        private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(e.Uri.AbsoluteUri);
            }
            catch
            {
                // ignored
            }
        }

        private void separatorButton_Click(object sender, RoutedEventArgs e)
        {
            string separator;

            var win = new Windows.SeparatorWindow();
            if (win.ShowDialog() == true)
            {
                separator = win.NameSeparator;
            }
            else
            {
                return;
            }

            selectedPack.AddMod(null, false, $"{separator}_Separator");

            appliedModsList.Items.Refresh();

            // focus on tab item
            ShowLoadOrder();
        }
    }
}
