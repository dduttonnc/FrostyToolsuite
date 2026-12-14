using Frosty.Controls;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.ComponentModel;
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
            public FolderNode Node;
            public bool Shown;
        }

        // one game folder in the tick-box tree; Own means the files directly in it are picked
        private class FolderNode : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;

            public FolderNode Parent;
            public string Name;
            public string Path;
            public int OwnCount;
            public int TotalCount;
            public bool Own;
            public List<FolderNode> Children { get; set; } = new List<FolderNode>();

            public string Label => $"{Name} ({TotalCount})";

            private bool? m_checked = false;
            public bool? IsChecked => m_checked;

            private bool m_expanded;
            public bool IsExpanded
            {
                get => m_expanded;
                set { m_expanded = value; Notify(nameof(IsExpanded)); }
            }

            private bool m_selected;
            public bool IsSelected
            {
                get => m_selected;
                set { m_selected = value; Notify(nameof(IsSelected)); }
            }

            public void SetShown(bool? value)
            {
                if (m_checked == value)
                    return;
                m_checked = value;
                Notify(nameof(IsChecked));
            }

            // the box toggles itself on a click, so it's told the real state afterwards
            public void ResetShown() => Notify(nameof(IsChecked));

            private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private static readonly string[] s_meshFormats = { "fbx", "obj" };
        private static readonly string[] s_textureFormats = { "png", "tga", "hdr", "dds" };
        private static readonly string[] s_fbxVersions = { "FBX_2012", "FBX_2013", "FBX_2014", "FBX_2015", "FBX_2016", "FBX_2017" };
        private static readonly string[] s_scales = { "Millimeters", "Centimeters", "Meters", "Kilometers" };

        private const int MeasureCap = 1500;
        private const int BigExport = 5000;
        private const long FileOverhead = 4096;
        private const long MinHeadroom = 2L << 30;

        public BatchExportJob Job { get; private set; }

        private readonly BatchExportMode m_mode;
        private readonly string m_folder;
        private readonly List<Candidate> m_candidates;
        private readonly bool m_searchActive;
        private readonly Dictionary<EbxAssetEntry, List<EbxAssetEntry>> m_usedTextures = new Dictionary<EbxAssetEntry, List<EbxAssetEntry>>();
        private FolderNode m_rootNode;
        private FolderNode m_startNode;
        private bool m_treeTouched;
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

        // folder "" is the root (the whole game), null opens with nothing ticked
        public static void ShowForFolder(string folder, Func<AssetEntry, bool> shownBySearch, bool searchActive)
        {
            List<EbxAssetEntry> assets = App.AssetManager.EnumerateEbx().Where(e => BatchExporter.IsMesh(e) || BatchExporter.IsTexture(e)).ToList();
            if (folder != "" && folder != null)
            {
                string prefix = folder + "/";
                if (!assets.Any(e => e.Path.Equals(folder, StringComparison.OrdinalIgnoreCase) || e.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    FrostyMessageBox.Show("This folder and its subfolders have no meshes or textures to export.", "Export Folder");
                    return;
                }
            }
            if (assets.Count == 0)
            {
                FrostyMessageBox.Show("This game has no meshes or textures to export.", "Export Folder");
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
            InitializeComponent();
            Owner = Application.Current.MainWindow;
            // [DAI fix] the first size from SizeToContent left black bands on the right and bottom until the content changed size
            ContentRendered += (sender, e) =>
            {
                SizeToContent = SizeToContent.Manual;
                SizeToContent = SizeToContent.WidthAndHeight;
            };

            m_mode = mode;
            m_folder = folder;
            m_searchActive = searchActive;
            m_candidates = assets.Select(e => new Candidate
            {
                Entry = e,
                IsMesh = BatchExporter.IsMesh(e),
                Shown = shownBySearch == null || shownBySearch(e)
            }).ToList();

            LoadChoices();
            if (mode == BatchExportMode.Folder)
                BuildTree();
            else
                treePanel.Visibility = Visibility.Collapsed;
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
                    Title = string.IsNullOrEmpty(m_folder) ? "Batch Export" : "Export Folder";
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
            for (int n = 1; n <= 4; n++)
            {
                writersComboBox.Items.Add(n);
                meshThreadsComboBox.Items.Add(n);
            }
            writersComboBox.SelectedItem = Math.Max(1, Math.Min(4, Config.Get("BatchExportWriters", 1, game)));
            meshThreadsComboBox.SelectedItem = Math.Max(1, Math.Min(4, Config.Get("BatchExportMeshThreads", 1, game)));
            foreach (string c in new[] { "default", "0 (off)", "1", "3", "6", "9" })
                fbxCompressComboBox.Items.Add(c);
            bulkArraysCheckBox.IsChecked = Config.Get("BatchExportBulkArrays", false, game);
            decodeFirstCheckBox.IsChecked = Config.Get("BatchExportDecodeFirst", false, game);
            reuseManagerCheckBox.IsChecked = Config.Get("BatchExportReuseManager", false, game);
            keepScenesCheckBox.IsChecked = Config.Get("BatchExportKeepScenes", false, game);
            int compress = Config.Get("BatchExportFbxCompress", -1, game);
            fbxCompressComboBox.SelectedIndex = compress < 0 ? 0 : compress == 0 ? 1 : compress == 1 ? 2 : compress == 3 ? 3 : compress == 6 ? 4 : compress == 9 ? 5 : 0;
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
            bool onlyShown = folderMode && Ticked(searchCheckBox);
            List<Candidate> picked = m_candidates.Where(c => (!folderMode || c.Node.Own) && (!onlyShown || c.Shown)).ToList();
            if (folderMode)
                sourceText.Text = TickedSummary(6);

            bool meshes = Ticked(meshesCheckBox);
            bool meshTextures = meshes && Ticked(meshTexturesCheckBox);
            bool patterns = Ticked(patternsCheckBox);
            m_meshes = meshes ? picked.Where(c => c.IsMesh).Select(c => c.Entry).ToList() : new List<EbxAssetEntry>();
            m_textures = Ticked(texturesCheckBox) ? picked.Where(c => !c.IsMesh).Select(c => c.Entry).ToList() : new List<EbxAssetEntry>();

            int ownTextures = m_textures.Count;
            if (meshTextures)
            {
                // reading the links for thousands of meshes takes a moment the first time
                bool slow = m_meshes.Count(m => !m_usedTextures.ContainsKey(m)) > 200;
                if (slow)
                    System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                try
                {
                    HashSet<EbxAssetEntry> all = new HashSet<EbxAssetEntry>(m_textures);
                    foreach (EbxAssetEntry mesh in m_meshes)
                    {
                        foreach (EbxAssetEntry texture in UsedTextures(mesh))
                        {
                            if (patterns || !IsPatternOnly(mesh, texture))
                                all.Add(texture);
                        }
                    }
                    m_textures = all.ToList();
                }
                finally
                {
                    if (slow)
                        System.Windows.Input.Mouse.OverrideCursor = null;
                }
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

        // the mesh to texture links come from the variation data, read only once they're asked for
        private List<EbxAssetEntry> UsedTextures(EbxAssetEntry mesh)
        {
            if (!m_usedTextures.TryGetValue(mesh, out List<EbxAssetEntry> textures))
            {
                BatchExporter.EnsureVariationsLoaded(this);
                HashSet<EbxAssetEntry> kept = new HashSet<EbxAssetEntry>();
                try
                {
                    textures = BatchExporter.TexturesUsedBy(mesh, true, kept);
                }
                catch (Exception e)
                {
                    App.Logger.LogWarning("Couldn't read the textures {0} uses: {1}", mesh.Name, e.Message);
                    textures = new List<EbxAssetEntry>();
                }
                m_usedTextures[mesh] = textures;
                m_nonPattern[mesh] = kept;
            }
            return textures;
        }

        // pattern textures are left out by slot name, so a texture also used in another slot stays in
        private readonly Dictionary<EbxAssetEntry, HashSet<EbxAssetEntry>> m_nonPattern = new Dictionary<EbxAssetEntry, HashSet<EbxAssetEntry>>();

        private bool IsPatternOnly(EbxAssetEntry mesh, EbxAssetEntry texture)
        {
            UsedTextures(mesh);
            return !m_nonPattern[mesh].Contains(texture);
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
            // what's picked at the start goes first (textures are quick to measure), then a sample of everything else; unmeasured files count at the average
            Random random = new Random(1);
            List<EbxAssetEntry> work = new List<EbxAssetEntry>();
            work.AddRange(m_textures.OrderBy(e => random.Next()).Take(MeasureCap));
            work.AddRange(m_meshes.OrderBy(e => random.Next()).Take(MeasureCap));
            if (m_mode == BatchExportMode.Folder)
            {
                HashSet<EbxAssetEntry> queued = new HashSet<EbxAssetEntry>(work);
                foreach (bool mesh in new[] { false, true })
                    work.AddRange(m_candidates.Where(c => c.IsMesh == mesh && !queued.Contains(c.Entry)).Select(c => c.Entry).OrderBy(e => random.Next()).Take(MeasureCap));
            }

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
                // a whole DAI dump came out near 1x the mesh data as FBX; obj not measured yet
                return settings.MeshFormat == "obj" ? bytes * 5 : bytes * 115 / 100;
            }

            switch (settings.TextureFormat)
            {
                case "dds": return measure.DdsBytes;
                // a whole DAI dump with alpha textures as TGA averaged about 1.8 bytes a pixel
                case "png": return measure.Pixels * 2;
                default: return measure.Pixels * 4;
            }
        }

        // -1 while nothing of this kind has been measured
        private long EstimateAll(List<EbxAssetEntry> entries, bool meshes, BatchExportSettings settings)
        {
            if (entries.Count == 0)
                return 0;

            long known = 0;
            int knownCount = 0;
            long sampled = 0;
            int sampledCount = 0;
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

                // too few measured in what's picked, so the sample of this kind gives the average
                if (knownCount < 30 && knownCount < entries.Count)
                {
                    foreach (KeyValuePair<EbxAssetEntry, BatchExportMeasure> pair in m_measures)
                    {
                        if (pair.Value != null && BatchExporter.IsMesh(pair.Key) == meshes)
                        {
                            sampled += Estimate(pair.Key, pair.Value, settings);
                            sampledCount++;
                        }
                    }
                }
            }

            long average = sampledCount > knownCount ? sampled / sampledCount : knownCount > 0 ? known / knownCount : -1;
            if (average < 0)
                return -1;
            return known + (entries.Count - knownCount) * average + entries.Count * FileOverhead;
        }

        private void UpdateSize()
        {
            if (!m_ready)
                return;

            BatchExportSettings settings = ReadSettings();
            long meshBytes = EstimateAll(m_meshes, true, settings);
            long textureBytes = EstimateAll(m_textures, false, settings);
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
                : $"{Math.Max(1, WorkerPool.MaxThreads)} at a time (CPU Threads in Options).";
            experimentPanel.IsEnabled = !Ticked(slowStorageCheckBox);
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

            bool wholeGame = m_rootNode != null && m_rootNode.IsChecked == true && !Ticked(searchCheckBox) && Ticked(meshesCheckBox) && Ticked(texturesCheckBox);
            if (wholeGame || m_meshes.Count + m_textures.Count > BigExport)
            {
                string question = (wholeGame ? "This exports every mesh and texture in the game: " : "This is a big export: ")
                    + $"{m_meshes.Count} meshes and {m_textures.Count} textures.\r\n\r\n"
                    + sizeText.Text + "\r\n\r\n"
                    + "It can take a long time, likely half an hour or more, and the size is only a rough guess, so keep plenty more space free than that. "
                    + "You can cancel at any time, and with Skip picked a later export carries on where it stopped.\r\n\r\nGo ahead?";
                if (FrostyMessageBox.Show(question, Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    return;
            }

            BatchExportSettings settings = ReadSettings();
            const ConfigScope game = ConfigScope.Game;
            Config.Add("BatchExportMeshFormat", settings.MeshFormat, game);
            Config.Add("BatchExportWriters", (int)writersComboBox.SelectedItem, game);
            Config.Add("BatchExportMeshThreads", (int)meshThreadsComboBox.SelectedItem, game);
            int[] compressLevels = { -1, 0, 1, 3, 6, 9 };
            BatchExportTiming.FbxCompressLevel = compressLevels[Math.Max(0, fbxCompressComboBox.SelectedIndex)];
            Config.Add("BatchExportFbxCompress", BatchExportTiming.FbxCompressLevel, game);
            BatchExportTiming.BulkArrays = Ticked(bulkArraysCheckBox);
            Config.Add("BatchExportBulkArrays", BatchExportTiming.BulkArrays, game);
            BatchExportTiming.DecodeFirst = Ticked(decodeFirstCheckBox);
            Config.Add("BatchExportDecodeFirst", BatchExportTiming.DecodeFirst, game);
            BatchExportTiming.ReuseManager = Ticked(reuseManagerCheckBox);
            Config.Add("BatchExportReuseManager", BatchExportTiming.ReuseManager, game);
            BatchExportTiming.KeepScenes = Ticked(keepScenesCheckBox);
            Config.Add("BatchExportKeepScenes", BatchExportTiming.KeepScenes, game);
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
                Title = m_mode == BatchExportMode.Folder ? TickedSummary(20) : sourceText.Text,
                Meshes = m_meshes,
                Textures = m_textures,
                Root = folder,
                KeepStructure = Ticked(structureCheckBox),
                SkipExisting = Ticked(skipRadioButton),
                SlowStorage = Ticked(slowStorageCheckBox),
                Threads = Math.Max(1, WorkerPool.MaxThreads),
                Writers = (int)writersComboBox.SelectedItem,
                MeshThreads = (int)meshThreadsComboBox.SelectedItem,
                Settings = settings
            };
            DialogResult = true;
        }

        private void BuildTree()
        {
            Dictionary<string, FolderNode> nodes = new Dictionary<string, FolderNode>(StringComparer.OrdinalIgnoreCase);
            m_rootNode = new FolderNode { Name = "All folders (the whole game)", Path = "" };
            nodes[""] = m_rootNode;

            foreach (Candidate c in m_candidates)
            {
                c.Node = GetNode(nodes, c.Entry.Path);
                c.Node.OwnCount++;
                for (FolderNode n = c.Node; n != null; n = n.Parent)
                    n.TotalCount++;
            }
            SortChildren(m_rootNode);
            m_rootNode.IsExpanded = true;
            folderTreeView.ItemsSource = new List<FolderNode> { m_rootNode };

            if (m_folder != null)
                nodes.TryGetValue(m_folder, out m_startNode);
            ApplyStartTicks();

            if (m_startNode != null)
            {
                for (FolderNode n = m_startNode.Parent; n != null; n = n.Parent)
                    n.IsExpanded = true;
                m_startNode.IsSelected = true;
            }
        }

        private FolderNode GetNode(Dictionary<string, FolderNode> nodes, string path)
        {
            path = path.Trim('/');
            if (nodes.TryGetValue(path, out FolderNode node))
                return node;

            int slash = path.LastIndexOf('/');
            FolderNode parent = GetNode(nodes, slash < 0 ? "" : path.Substring(0, slash));
            node = new FolderNode { Parent = parent, Name = slash < 0 ? path : path.Substring(slash + 1), Path = path };
            parent.Children.Add(node);
            nodes[path] = node;
            return node;
        }

        private static void SortChildren(FolderNode node)
        {
            node.Children.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            foreach (FolderNode child in node.Children)
                SortChildren(child);
        }

        private void ApplyStartTicks()
        {
            SetTree(m_rootNode, false);
            if (m_startNode != null)
                Tick(m_startNode, true);
            RefreshTicks(m_rootNode);
        }

        private void SetTree(FolderNode node, bool value)
        {
            node.Own = value;
            foreach (FolderNode child in node.Children)
                SetTree(child, value);
        }

        // with subfolders off a tick takes only the folder's own files, unless it has none
        private void Tick(FolderNode node, bool value)
        {
            if (TakesSubfolders(node))
                SetTree(node, value);
            else
                node.Own = value;
        }

        private bool TakesSubfolders(FolderNode node) => Ticked(subfoldersCheckBox) || node.OwnCount == 0 || node == m_rootNode;

        // ticked when every file under it is picked, a dash when some are
        private bool? RefreshTicks(FolderNode node)
        {
            bool any = node.OwnCount > 0 && node.Own;
            bool all = node.OwnCount == 0 || node.Own;
            foreach (FolderNode child in node.Children)
            {
                bool? state = RefreshTicks(child);
                any |= state != false;
                all &= state == true;
            }

            bool? shown = all ? true : any ? (bool?)null : false;
            node.SetShown(shown);
            return shown;
        }

        private void FolderCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (!(((FrameworkElement)sender).DataContext is FolderNode node))
                return;

            try
            {
                if (m_ready)
                {
                    m_treeTouched = true;
                    Tick(node, TakesSubfolders(node) ? node.IsChecked != true : !node.Own);
                    RefreshTicks(m_rootNode);
                    UpdateCounts();
                }
            }
            finally
            {
                node.ResetShown();
            }
        }

        // folders that are fully picked (their subfolders not listed again), and folders picked without their subfolders
        private string TickedSummary(int max)
        {
            List<string> names = new List<string>();
            CollectTicked(m_rootNode, names);
            if (names.Count == 0)
                return "Tick the folders to export on the right.";
            if (names.Count == 1)
                return "Folder: " + names[0];

            string text = $"{names.Count} folders: " + string.Join(", ", names.Take(max));
            return names.Count > max ? text + $" and {names.Count - max} more" : text;
        }

        private static void CollectTicked(FolderNode node, List<string> names)
        {
            if (node.IsChecked == true)
            {
                names.Add(node.Path == "" ? "the whole game" : node.Path);
                return;
            }
            if (node.IsChecked == false)
                return;

            if (node.Own && node.OwnCount > 0)
                names.Add(node.Path == "" ? "files at the top level" : node.Path + " (its own files only)");
            foreach (FolderNode child in node.Children)
                CollectTicked(child, names);
        }

        private void subfoldersCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (!m_ready)
                return;

            // until the tree is clicked, the box still decides what the right-clicked folder takes
            if (!m_treeTouched)
                ApplyStartTicks();
            UpdateCounts();
        }

        private void tickAllButton_Click(object sender, RoutedEventArgs e)
        {
            m_treeTouched = true;
            SetTree(m_rootNode, true);
            RefreshTicks(m_rootNode);
            UpdateCounts();
        }

        private void untickAllButton_Click(object sender, RoutedEventArgs e)
        {
            m_treeTouched = true;
            SetTree(m_rootNode, false);
            RefreshTicks(m_rootNode);
            UpdateCounts();
        }

        // scrolls to the right-clicked folder once the tree has been laid out
        private void FolderItem_Selected(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is System.Windows.Controls.TreeViewItem item)
                Dispatcher.BeginInvoke(new Action(item.BringIntoView), System.Windows.Threading.DispatcherPriority.Loaded);
            e.Handled = true;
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
