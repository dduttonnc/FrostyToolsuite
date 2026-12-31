using Frosty.Core;
using Frosty.Core.Mod;
using FrostySdk;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace FrostyModManager
{
    public class FrostyAppliedMod : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        // [Fork] a separator is a category: it folds the rows shown under it, up to the next separator
        public bool IsSeparator => Mod == null && BackupFileName != null && BackupFileName.EndsWith("_Separator");
        public bool IsFolded { get; private set; }
        public bool IsHiddenInCategory { get; private set; }
        public int CategoryCount { get; private set; }

        public Visibility RowVisibility => IsHiddenInCategory ? Visibility.Collapsed : Visibility.Visible;
        public Visibility FoldVisibility => IsSeparator ? Visibility.Visible : Visibility.Collapsed;
        public string FoldGlyph => IsFolded ? "\uE76C" : "\uE70D";
        public string ModDisplayName => IsFolded ? $"{ModName}  ({CategoryCount})" : ModName;

        public void SetCategoryState(bool folded, bool hidden, int count)
        {
            if (folded == IsFolded && hidden == IsHiddenInCategory && count == CategoryCount)
                return;

            IsFolded = folded;
            IsHiddenInCategory = hidden;
            CategoryCount = count;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }

        public string ModName
        {
            get {
                if (Mod != null)
                {
                    return Mod.ModDetails.Title;
                }

                if (BackupFileName.EndsWith("_Separator"))
                {
                    return BackupFileName.Replace("_Separator", "");
                }

                return BackupFileName;
            }
        }
        public ImageSource ModIcon
        {
            get {
                if (Mod != null)
                {
                    if (Mod.ModDetails.Icon != null)
                    {
                        return Mod.ModDetails.Icon;
                    }

                    return new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyModManager;component/Images/DefaultModIcon.png") as ImageSource;
                }

                if (BackupFileName.EndsWith("_Separator"))
                {
                    return null;
                }

                return new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyModManager;component/Images/ModImportWarningApplied.png") as ImageSource;
            }
        }

        public string ModTooltip
        {
            get {
                if (Mod == null)
                {
                    DirectoryInfo modsDir = new DirectoryInfo(Path.Combine("Mods", ProfilesLibrary.ProfileName));

                    if (Config.Get<bool>("UseCustomModsDirectory", false) && Directory.Exists(Config.Get<string>("CustomModsDirectory", "")))
                    {
                        modsDir = new DirectoryInfo(Path.Combine(Config.Get<string>("CustomModsDirectory", ""), ProfilesLibrary.ProfileName));
                    }
                        
                    return $"Missing from: {modsDir}";
                }

                return null;
            }
        }

        private List<string> packList;

        public int ModIndex
        {
            get 
            {
                string modFilename = BackupFileName;

                if (Mod != null)
                {
                    modFilename = Mod.Filename;
                }

                string selectedPack = Config.Get<string>("SelectedPack", "", ConfigScope.Game);
                string pack = Config.Get(selectedPack, "", ConfigScope.Pack);

                packList = pack.Split('|').ToList();

                string entry = $"{modFilename}:{IsEnabled}";
                int index = packList.IndexOf(entry);
                return index;
            }
        }

        public string ModPriority
        {
            get {
                if (ModIndex == 0)
                {
                    return "Low Priority";
                }

                if (ModIndex == packList.Count - 1)
                {
                    return "High Priority";
                }

                return null;
            }
        }

        public string ModVisibility
        {
            get {
                if (Mod == null && BackupFileName.EndsWith("_Separator"))
                {
                    return "Collapsed";
                }

                return "Visible";
            }
        }

        public string ModHorizontalAlignment
        {
            get {
                if (Mod == null && BackupFileName.EndsWith("_Separator"))
                {
                    return "Center";
                }

                return "Stretch";
            }
        }

        public string ModFontWeight {
            get {
                if (Mod == null && BackupFileName.EndsWith("_Separator"))
                {
                    return "Bold";
                }

                return "Normal";
            }
        }

        private bool isEnabled;
        public bool IsEnabled
        {
            get => isEnabled;
            set
            {
                if (isEnabled == value)
                    return;
                isEnabled = value;
                // the row turns grey right away
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
            }
        }
        public bool IsFound { get; set; }
        public IFrostyMod Mod { get; }

        // [Fork] false for an uninstalled mod too: other packs still list it
        public bool WillApply => IsFound && IsEnabled && File.Exists(Mod.Path) && (!(Mod is FrostyModCollection collection) || collection.ListedModPaths.All(File.Exists));

        public string BackupFileName { get; }

        public FrostyAppliedMod(IFrostyMod inMod, bool inIsEnabled = true)
        {
            Mod = inMod;
            IsEnabled = inIsEnabled;
            IsFound = true;
        }

        public FrostyAppliedMod(string inBackupFileName, bool inIsEnabled = true)
        {
            BackupFileName = inBackupFileName;
            IsEnabled = inIsEnabled;
            IsFound = false;
        }
    }
}
