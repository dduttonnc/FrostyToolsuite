using Frosty.Controls;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Frosty.Core.Windows
{
    public enum BatchExportMode
    {
        Folder,
        Selected,
        WithTextures
    }

    // [DAI fix] the choices for a batch export of meshes and textures
    public partial class BatchExportWindow : FrostyDockableWindow
    {
        private class Candidate
        {
            public EbxAssetEntry Entry;
            public bool IsMesh;
            public bool Direct;
            public bool Shown;
        }

        private static readonly string[] s_meshFormats = { "fbx", "obj" };
        private static readonly string[] s_textureFormats = { "png", "tga", "hdr", "dds" };
        private static readonly string[] s_fbxVersions = { "FBX_2012", "FBX_2013", "FBX_2014", "FBX_2015", "FBX_2016", "FBX_2017" };
        private static readonly string[] s_scales = { "Millimeters", "Centimeters", "Meters", "Kilometers" };

        private const int MeasureCap = 1500;
        private const long FileOverhead = 4096;
        private const long MinHeadroom = 2L << 30;

        public BatchExportJob Job { get; private set; }

        private readonly BatchExportMode m_mode;
        private readonly string m_folder;
        private readonly List<Candidate> m_candidates;
        private readonly bool m_searchActive;
        private readonly Dictionary<EbxAssetEntry, List<EbxAssetEntry>> m_usedTextures = new Dictionary<EbxAssetEntry, List<EbxAssetEntry>>();
        private readonly Dictionary<EbxAssetEntry, BatchExportMeasure> m_measures = new Dictionary<EbxAssetEntry, BatchExportMeasure>();
        private readonly CancellationTokenSource m_measureCancel = new CancellationTokenSource();
        private Task m_measureTask;
        private bool m_measuring = true;
        private bool m_ready;
        private bool m_slowStorageSetByHand;
        private readonly bool? m_gameDriveFast = DriveSpeed.IsFast(App.FileSystemManager?.BasePath);
        private string m_exportDrive;
        private bool? m_exportDriveFast;

        private List<EbxAssetEntry> m_meshes = new List<EbxAssetEntry>();
        private List<EbxAssetEntry> m_textures = new List<EbxAssetEntry>();

        public static void ShowForFolder(string folder, Func<AssetEntry, bool> shownBySearch, bool searchActive)
        {
            string prefix = folder + "/";
            List<EbxAssetEntry> assets = App.AssetManager.EnumerateEbx()
                .Where(e => (BatchExporter.IsMesh(e) || BatchExporter.IsTexture(e)) && (e.Path.Equals(folder, StringComparison.OrdinalIgnoreCase) || e.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (assets.Count == 0)
            {
                FrostyMessageBox.Show("This folder and its subfolders have no meshes or textures to export.", "Export Folder");
                return;
            }

            Open(() => new BatchExportWindow(BatchExportMode.Folder, folder, assets, shownBySearch, searchActive));
        }

        public static void ShowForSelection(IEnumerable<AssetEntry> selection, bool withTextures)
        {
            List<EbxAssetEntry> assets = selection.OfType<EbxAssetEntry>().Where(e => BatchExporter.IsMesh(e) || BatchExporter.IsTexture(e)).Distinct().ToList();
            if (withTextures)
                assets = assets.Where(BatchExporter.IsMesh).ToList();

            if (assets.Count == 0)
            {
                FrostyMessageBox.Show(withTextures ? "Select one or more meshes first." : "Select one or more meshes or textures first.", withTextures ? "Export With Textures" : "Export Selected");
                return;
            }

            Open(() => new BatchExportWindow(withTextures ? BatchExportMode.WithTextures : BatchExportMode.Selected, "", assets, null, false));
        }

        private static void Open(Func<BatchExportWindow> create)
        {
            try
            {
                BatchExportWindow win = create();
                bool go = win.ShowDialog() == true;
                win.StopMeasuring();
                if (go)
                    BatchExporter.Run(win.Job);
            }
            catch (Exception e)
            {
                App.Logger.LogError("Batch export: {0}", e.Message);
                FrostyMessageBox.Show("The batch export couldn't go on: " + e.Message, "Batch Export");
            }
        }

        private BatchExportWindow(BatchExportMode mode, string folder, List<EbxAssetEntry> assets, Func<AssetEntry, bool> shownBySearch, bool searchActive)
        {
            // the mesh to texture links come from the variation data
            if (assets.Any(BatchExporter.IsMesh))
                BatchExporter.EnsureVariationsLoaded();

            InitializeComponent();
            Owner = Application.Current.MainWindow;

            m_mode = mode;
            m_folder = folder;
            m_searchActive = searchActive;
            m_candidates = assets.Select(e => new Candidate
            {
                Entry = e,
                IsMesh = BatchExporter.IsMesh(e),
                Direct = e.Path.Equals(folder, StringComparison.OrdinalIgnoreCase),
                Shown = shownBySearch == null || shownBySearch(e)
            }).ToList();

            foreach (Candidate c in m_candidates.Where(c => c.IsMesh))
                m_usedTextures[c.Entry] = SafeTexturesUsedBy(c.Entry, true);

            LoadChoices();
            m_ready = true;
            UpdateSlowStorage();
            UpdateCounts();
            StartMeasuring();
        }

        private void LoadChoices()
        {
            switch (m_mode)
            {
                case BatchExportMode.Folder:
                    Title = "Export Folder";
                    sourceText.Text = "Folder: " + m_folder;
                    break;
                case BatchExportMode.Selected:
                    Title = "Export Selected";
                    sourceText.Text = m_candidates.Count == 1 ? "1 selected asset" : m_candidates.Count + " selected assets";
                    whichPanel.Visibility = Visibility.Collapsed;
                    break;
                case BatchExportMode.WithTextures:
                    Title = "Export With Textures";
                    sourceText.Text = m_candidates.Count == 1 ? "1 selected mesh and the textures it uses" : m_candidates.Count + " selected meshes and the textures they use";
                    whichPanel.Visibility = Visibility.Collapsed;
                    texturesCheckBox.Visibility = Visibility.Collapsed;
                    meshesCheckBox.IsEnabled = false;
                    break;
            }

            const ConfigScope game = ConfigScope.Game;
            meshFormatComboBox.ItemsSource = s_meshFormats.Select(f => f.ToUpper()).ToList();
            textureFormatComboBox.ItemsSource = s_textureFormats.Select(f => f.ToUpper()).ToList();
            fbxVersionComboBox.ItemsSource = s_fbxVersions;
            scaleComboBox.ItemsSource = s_scales;

            meshFormatComboBox.SelectedIndex = IndexOr(s_meshFormats, Config.Get("BatchExportMeshFormat", "fbx", game));
            textureFormatComboBox.SelectedIndex = IndexOr(s_textureFormats, Config.Get("BatchExportTextureFormat", "png", game));
            meshesCheckBox.IsChecked = m_mode == BatchExportMode.WithTextures || Config.Get("BatchExportMeshes", true, game);
            texturesCheckBox.IsChecked = m_mode == BatchExportMode.WithTextures || Config.Get("BatchExportTextures", true, game);
            meshTexturesCheckBox.IsChecked = m_mode == BatchExportMode.WithTextures || Config.Get("BatchExportMeshTextures", false, game);
            patternsCheckBox.IsChecked = Config.Get("BatchExportPatternTextures", false, game);
            alphaCheckBox.IsChecked = Config.Get("BatchExportAlphaAsTga", true, game);
            subfoldersCheckBox.IsChecked = Config.Get("BatchExportSubfolders", true, game);
            searchCheckBox.IsChecked = m_searchActive;
            searchCheckBox.IsEnabled = m_searchActive;
            searchCheckBox.ToolTip = m_searchActive ? "Only the assets that the Data Explorer's search and type filter show" : "No search is active in the Data Explorer";
            structureCheckBox.IsChecked = Config.Get("BatchExportKeepStructure", true, game);
            bool skip = Config.Get("BatchExportSkipExisting", true, game);
            skipRadioButton.IsChecked = skip;
            overwriteRadioButton.IsChecked = !skip;
            folderTextBox.Text = Config.Get("BatchExportFolder", "", game);

            // first batch starts from the last single mesh export, else the settings modders use most
            bool usedSingle = Config.EnumerateKeys(game).Contains("MeshSetExportVersion");
            string version = Config.Get("BatchExportFbxVersion", usedSingle ? Config.Get("MeshSetExportVersion", "FBX_2012", game) : "FBX_2012", game);
            string scale = Config.Get("BatchExportScale", usedSingle ? Config.Get("MeshSetExportScale", "Meters", game) : "Meters", game);
            bool flatten = Config.Get("BatchExportFlattenHierarchy", usedSingle ? Config.Get("MeshSetExportFlattenHierarchy", true, game) : true, game);
            bool singleLod = Config.Get("BatchExportSingleLod", usedSingle ? Config.Get("MeshSetExportExportSingleLod", true, game) : true, game);
            fbxVersionComboBox.SelectedIndex = IndexOr(s_fbxVersions, version);
            scaleComboBox.SelectedIndex = IndexOr(s_scales, scale, 2);
            flattenCheckBox.IsChecked = flatten;
            singleLodCheckBox.IsChecked = singleLod;
        }

        private static int IndexOr(string[] values, string value, int fallback = 0)
        {
            int index = Array.FindIndex(values, v => v.Equals(value, StringComparison.OrdinalIgnoreCase));
            return index >= 0 ? index : fallback;
        }

        private bool Ticked(System.Windows.Controls.Primitives.ToggleButton box) => box.IsChecked == true;

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (m_ready)
                UpdateCounts();
        }

        private void UpdateCounts()
        {
            bool folderMode = m_mode == BatchExportMode.Folder;
            bool subfolders = !folderMode || Ticked(subfoldersCheckBox);
            bool onlyShown = folderMode && Ticked(searchCheckBox);
            List<Candidate> picked = m_candidates.Where(c => (subfolders || c.Direct) && (!onlyShown || c.Shown)).ToList();

            bool meshes = Ticked(meshesCheckBox);
            bool meshTextures = meshes && Ticked(meshTexturesCheckBox);
            bool patterns = Ticked(patternsCheckBox);
            m_meshes = meshes ? picked.Where(c => c.IsMesh).Select(c => c.Entry).ToList() : new List<EbxAssetEntry>();
            m_textures = Ticked(texturesCheckBox) ? picked.Where(c => !c.IsMesh).Select(c => c.Entry).ToList() : new List<EbxAssetEntry>();

            int ownTextures = m_textures.Count;
            if (meshTextures)
            {
                HashSet<EbxAssetEntry> all = new HashSet<EbxAssetEntry>(m_textures);
                foreach (EbxAssetEntry mesh in m_meshes)
                {
                    foreach (EbxAssetEntry texture in m_usedTextures[mesh])
                    {
                        if (patterns || !IsPatternOnly(mesh, texture))
                            all.Add(texture);
                    }
                }
                m_textures = all.ToList();
            }

            int meshTotal = picked.Count(c => c.IsMesh);
            int textureTotal = picked.Count(c => !c.IsMesh);
            meshesCheckBox.Content = $"Meshes ({meshTotal})";
            texturesCheckBox.Content = $"Textures ({textureTotal})";
            meshTexturesCheckBox.Content = meshTextures
                ? $"Also export the textures these meshes use ({m_textures.Count - ownTextures} more)"
                : "Also export the textures these meshes use";

            meshTexturesCheckBox.IsEnabled = meshes && m_mode != BatchExportMode.WithTextures;
            patternsCheckBox.IsEnabled = meshTextures;
            meshFormatComboBox.IsEnabled = meshes;
            textureFormatComboBox.IsEnabled = Ticked(texturesCheckBox) || meshTextures;
            alphaCheckBox.IsEnabled = textureFormatComboBox.IsEnabled;
            exportButton.IsEnabled = m_meshes.Count + m_textures.Count > 0;

            UpdateSize();
        }

        // pattern textures are left out by slot name, so a texture also used in another slot stays in
        private readonly Dictionary<EbxAssetEntry, HashSet<EbxAssetEntry>> m_nonPattern = new Dictionary<EbxAssetEntry, HashSet<EbxAssetEntry>>();

        private bool IsPatternOnly(EbxAssetEntry mesh, EbxAssetEntry texture)
        {
            if (!m_nonPattern.TryGetValue(mesh, out HashSet<EbxAssetEntry> kept))
            {
                kept = new HashSet<EbxAssetEntry>(SafeTexturesUsedBy(mesh, false));
                m_nonPattern[mesh] = kept;
            }
            return !kept.Contains(texture);
        }

        private static List<EbxAssetEntry> SafeTexturesUsedBy(EbxAssetEntry mesh, bool includePatterns)
        {
            try
            {
                return BatchExporter.TexturesUsedBy(mesh, includePatterns);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Couldn't read the textures {0} uses: {1}", mesh.Name, e.Message);
                return new List<EbxAssetEntry>();
            }
        }

        private BatchExportSettings ReadSettings()
        {
            return new BatchExportSettings
            {
                MeshFormat = s_meshFormats[Math.Max(0, meshFormatComboBox.SelectedIndex)],
                TextureFormat = s_textureFormats[Math.Max(0, textureFormatComboBox.SelectedIndex)],
                AlphaTexturesAsTga = Ticked(alphaCheckBox),
                FbxVersion = s_fbxVersions[Math.Max(0, fbxVersionComboBox.SelectedIndex)],
                Scale = s_scales[Math.Max(0, scaleComboBox.SelectedIndex)],
                FlattenHierarchy = Ticked(flattenCheckBox),
                ExportSingleLod = Ticked(singleLodCheckBox)
            };
        }

        private void StartMeasuring()
        {
            List<EbxAssetEntry> meshes = m_candidates.Where(c => c.IsMesh).Select(c => c.Entry).ToList();
            List<EbxAssetEntry> textures = m_candidates.Where(c => !c.IsMesh).Select(c => c.Entry)
                .Concat(m_usedTextures.Values.SelectMany(t => t)).Distinct().ToList();

            // a random sample when there are many, the rest are counted at the sample's average
            Random random = new Random(1);
            List<EbxAssetEntry> work = meshes.OrderBy(e => random.Next()).Take(MeasureCap)
                .Concat(textures.OrderBy(e => random.Next()).Take(MeasureCap)).ToList();

            CancellationToken token = m_measureCancel.Token;
            m_measureTask = Task.Run(() =>
            {
                for (int i = 0; i < work.Count && !token.IsCancellationRequested; i++)
                {
                    BatchExportMeasure measure = null;
                    try
                    {
                        measure = App.PluginManager.GetAssetDefinition(work[i].Type)?.MeasureForBatchExport(work[i]);
                    }
                    catch (Exception)
                    {
                    }

                    lock (m_measures)
                        m_measures[work[i]] = measure;

                    if (i % 100 == 99)
                        Dispatcher.BeginInvoke(new Action(UpdateSize));
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    m_measuring = false;
                    UpdateSize();
                }));
            }, token);
        }

        private long Estimate(EbxAssetEntry entry, BatchExportMeasure measure, BatchExportSettings settings)
        {
            if (BatchExporter.IsMesh(entry))
            {
                long bytes = settings.ExportSingleLod ? measure.FirstLodBytes : measure.AllLodBytes;
                return bytes * (settings.MeshFormat == "obj" ? 5 : 3);
            }

            switch (settings.TextureFormat)
            {
                case "dds": return measure.DdsBytes;
                case "png": return measure.Pixels * 2;
                default: return measure.Pixels * 4;
            }
        }

        // -1 while nothing of this kind has been measured
        private long EstimateAll(List<EbxAssetEntry> entries, BatchExportSettings settings)
        {
            if (entries.Count == 0)
                return 0;

            long known = 0;
            int knownCount = 0;
            lock (m_measures)
            {
                foreach (EbxAssetEntry entry in entries)
                {
                    if (m_measures.TryGetValue(entry, out BatchExportMeasure measure) && measure != null)
                    {
                        known += Estimate(entry, measure, settings);
                        knownCount++;
                    }
                }
            }

            if (knownCount == 0)
                return -1;
            return known + (entries.Count - knownCount) * (known / knownCount) + entries.Count * FileOverhead;
        }

        private void UpdateSize()
        {
            if (!m_ready)
                return;

            BatchExportSettings settings = ReadSettings();
            long meshBytes = EstimateAll(m_meshes, settings);
            long textureBytes = EstimateAll(m_textures, settings);
            string what = $"{m_meshes.Count} meshes and {m_textures.Count} textures";
            warningText.Visibility = Visibility.Collapsed;

            if (meshBytes < 0 || textureBytes < 0)
            {
                sizeText.Text = what + (m_measuring ? ". Working out the size..." : ". The size couldn't be worked out.");
                return;
            }

            long estimate = meshBytes + textureBytes;
            string text = $"{what}, roughly {BatchExporter.FormatSize(estimate)}" + (m_measuring ? " so far (still counting)." : ".");

            long free = FreeSpace(folderTextBox.Text, out string driveName);
            if (free >= 0)
            {
                text += $" Drive {driveName} has {BatchExporter.FormatSize(free)} free.";
                long needed = estimate + Math.Max(estimate / 2, MinHeadroom);
                if (free < needed)
                {
                    warningText.Text = $"That may not be enough. The size is only a rough estimate, so keep well more than that free: at least {BatchExporter.FormatSize(needed)}. You can still export, and it pauses if the drive runs low.";
                    warningText.Visibility = Visibility.Visible;
                }
            }
            sizeText.Text = text;
        }

        private static long FreeSpace(string folder, out string driveName)
        {
            driveName = "";
            try
            {
                if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder))
                    return -1;

                string root = Path.GetPathRoot(Path.GetFullPath(folder));
                if (root.StartsWith("\\\\"))
                    return -1;

                DriveInfo drive = new DriveInfo(root);
                driveName = drive.Name.TrimEnd('\\');
                return drive.IsReady ? drive.AvailableFreeSpace : -1;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        private void folderTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            UpdateSlowStorage();
            UpdateSize();
        }

        // ticked when either drive spins or can't be identified, unless the user set it
        private void UpdateSlowStorage()
        {
            if (!m_ready)
                return;

            if (!m_slowStorageSetByHand)
            {
                // asked once per drive letter, not on every key press
                string drive = DriveSpeed.DriveOf(folderTextBox.Text.Trim());
                if (drive != m_exportDrive)
                {
                    m_exportDrive = drive;
                    m_exportDriveFast = drive != null ? DriveSpeed.IsFast(drive + "\\") : null;
                }
                slowStorageCheckBox.IsChecked = m_gameDriveFast != true || m_exportDriveFast != true;
            }
            UpdateThreadsText();
        }

        private void slowStorageCheckBox_Click(object sender, RoutedEventArgs e)
        {
            m_slowStorageSetByHand = true;
            UpdateThreadsText();
        }

        private void UpdateThreadsText()
        {
            threadsText.Text = Ticked(slowStorageCheckBox)
                ? "One asset at a time."
                : $"{Math.Max(1, WorkerPool.MaxThreads)} at a time (CPU Threads in Options), meshes one at a time.";
        }

        private void browseButton_Click(object sender, RoutedEventArgs e)
        {
            FrostyOpenFolderDialog dialog = new FrostyOpenFolderDialog("Pick the folder to export to", "BatchExport");
            if (dialog.ShowDialog())
                folderTextBox.Text = dialog.SelectedPath;
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void exportButton_Click(object sender, RoutedEventArgs e)
        {
            string folder = folderTextBox.Text.Trim();
            if (folder == "" || !Path.IsPathRooted(folder))
            {
                FrostyMessageBox.Show("Pick the folder to export to first (Browse...).", Title);
                return;
            }

            try
            {
                folder = Path.GetFullPath(folder);
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex)
            {
                FrostyMessageBox.Show("That folder can't be used: " + ex.Message, Title);
                return;
            }

            BatchExportSettings settings = ReadSettings();
            const ConfigScope game = ConfigScope.Game;
            Config.Add("BatchExportMeshFormat", settings.MeshFormat, game);
            Config.Add("BatchExportTextureFormat", settings.TextureFormat, game);
            Config.Add("BatchExportAlphaAsTga", settings.AlphaTexturesAsTga, game);
            Config.Add("BatchExportFbxVersion", settings.FbxVersion, game);
            Config.Add("BatchExportScale", settings.Scale, game);
            Config.Add("BatchExportFlattenHierarchy", settings.FlattenHierarchy, game);
            Config.Add("BatchExportSingleLod", settings.ExportSingleLod, game);
            if (m_mode != BatchExportMode.WithTextures)
            {
                Config.Add("BatchExportMeshes", Ticked(meshesCheckBox), game);
                Config.Add("BatchExportTextures", Ticked(texturesCheckBox), game);
                Config.Add("BatchExportMeshTextures", Ticked(meshTexturesCheckBox), game);
            }
            Config.Add("BatchExportPatternTextures", Ticked(patternsCheckBox), game);
            if (m_mode == BatchExportMode.Folder)
                Config.Add("BatchExportSubfolders", Ticked(subfoldersCheckBox), game);
            Config.Add("BatchExportKeepStructure", Ticked(structureCheckBox), game);
            Config.Add("BatchExportSkipExisting", Ticked(skipRadioButton), game);
            Config.Add("BatchExportFolder", folder, game);
            Config.Save();

            Job = new BatchExportJob
            {
                Title = sourceText.Text,
                Meshes = m_meshes,
                Textures = m_textures,
                Root = folder,
                KeepStructure = Ticked(structureCheckBox),
                SkipExisting = Ticked(skipRadioButton),
                SlowStorage = Ticked(slowStorageCheckBox),
                Threads = Math.Max(1, WorkerPool.MaxThreads),
                Settings = settings
            };
            DialogResult = true;
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            m_measureCancel.Cancel();
        }

        // lets the read in progress finish before the export starts reading
        private void StopMeasuring()
        {
            m_measureCancel.Cancel();
            try
            {
                m_measureTask?.Wait(10000);
            }
            catch (AggregateException)
            {
            }
        }
    }
}
