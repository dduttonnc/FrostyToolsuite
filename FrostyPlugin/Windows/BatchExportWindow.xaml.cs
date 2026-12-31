using Frosty.Controls;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.IO;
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

    // [Fork] the choices for a batch export
    public partial class BatchExportWindow : FrostyDockableWindow
    {
        private class Candidate
        {
            public EbxAssetEntry Entry;
            public BatchExportKind Kind;
            public string Language;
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
            public Visibility Visibility => TotalCount > 0 || Parent == null ? Visibility.Visible : Visibility.Collapsed;

            public void CountsChanged()
            {
                Notify(nameof(Label));
                Notify(nameof(Visibility));
            }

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
        private static readonly string[] s_ebxFormats = { "bin", "xml", "yaml" };
        private static readonly string[] s_fbxVersions = { "FBX_2012", "FBX_2013", "FBX_2014", "FBX_2015", "FBX_2016", "FBX_2017" };
        private static readonly string[] s_scales = { "Millimeters", "Centimeters", "Meters", "Kilometers" };

        private const int MeasureCap = 1500;
        private const int TextSampleCap = 200;
        private const long TextSampleMaxBytes = 1L << 20;
        private const int BigExport = 5000;
        private const long FileOverhead = 4096;
        private const long MinHeadroom = 2L << 30;

        public BatchExportJob Job { get; private set; }

        private readonly BatchExportMode m_mode;
        private readonly string m_folder;
        private readonly List<Candidate> m_candidates;
        private readonly bool m_searchActive;
        private readonly Dictionary<EbxAssetEntry, List<EbxAssetEntry>> m_usedTextures = new Dictionary<EbxAssetEntry, List<EbxAssetEntry>>();
        private bool m_variationsLoaded;
        private FolderNode m_rootNode;
        private FolderNode m_startNode;
        private bool m_treeTouched;
        private readonly Dictionary<EbxAssetEntry, BatchExportMeasure> m_measures = new Dictionary<EbxAssetEntry, BatchExportMeasure>();
        private readonly CancellationTokenSource m_measureCancel = new CancellationTokenSource();
        private Task m_measureTask;
        private bool m_measuring = true;
        private bool m_ready;
        private bool m_lookupStopped;
        private bool m_slowStorageSetByHand;
        // a kind ticked for this once because nothing else was there to export; not remembered
        private System.Windows.Controls.CheckBox m_tickedForNow;
        private readonly string m_voiceLanguage;
        private double m_xmlRatio = -1;
        private double m_yamlRatio = -1;
        private readonly bool? m_gameDriveFast = DriveSpeed.IsFast(App.FileSystemManager?.BasePath);
        private string m_exportDrive;
        private bool? m_exportDriveFast;

        private List<EbxAssetEntry> m_meshes = new List<EbxAssetEntry>();
        private List<EbxAssetEntry> m_textures = new List<EbxAssetEntry>();
        private List<EbxAssetEntry> m_sounds = new List<EbxAssetEntry>();
        private List<EbxAssetEntry> m_ebx = new List<EbxAssetEntry>();

        // folder "" is the root (the whole game), null opens with nothing ticked
        public static void ShowForFolder(string folder, Func<AssetEntry, bool> shownBySearch, bool searchActive)
        {
            List<EbxAssetEntry> assets = App.AssetManager.EnumerateEbx().Where(BatchExporter.CanExport).ToList();
            if (folder != "" && folder != null)
            {
                string prefix = folder + "/";
                if (!assets.Any(e => e.Path.Equals(folder, StringComparison.OrdinalIgnoreCase) || e.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    FrostyMessageBox.Show(BatchExporter.HasEbx ? "This folder and its subfolders have nothing to export." : "This folder and its subfolders have no meshes, textures or sounds.", "Export Folder");
                    return;
                }
            }
            if (assets.Count == 0)
            {
                FrostyMessageBox.Show("This game has nothing to export.", "Export Folder");
                return;
            }

            Open(() => new BatchExportWindow(BatchExportMode.Folder, folder, assets, shownBySearch, searchActive));
        }

        public static void ShowForSelection(IEnumerable<AssetEntry> selection, bool withTextures)
        {
            List<EbxAssetEntry> assets = selection.OfType<EbxAssetEntry>().Where(BatchExporter.CanExport).Distinct().ToList();
            if (withTextures)
                assets = assets.Where(BatchExporter.IsMesh).ToList();

            if (assets.Count == 0)
            {
                FrostyMessageBox.Show(withTextures ? "Select one or more meshes first." : BatchExporter.HasEbx ? "Select one or more assets first." : "Select one or more meshes, textures or sounds first.", withTextures ? "Export With Textures" : "Export Selected");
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
            Owner = App.WorkWindow;
            // [Fork] the first size from SizeToContent left black bands on the right and bottom until the content changed size
            ContentRendered += (sender, e) =>
            {
                SizeToContent = SizeToContent.Manual;
                SizeToContent = SizeToContent.WidthAndHeight;
            };

            m_mode = mode;
            m_folder = folder;
            m_searchActive = searchActive;
            m_voiceLanguage = BatchExporter.CurrentVoiceLanguage();
            m_candidates = assets.Select(e => new Candidate
            {
                Entry = e,
                Kind = BatchExporter.KindOf(e),
                Language = BatchExporter.IsSound(e) ? BatchExporter.LanguageOf(e) : null,
                Shown = !searchActive || shownBySearch == null || shownBySearch(e)
            }).ToList();

            LoadChoices();
            if (mode == BatchExportMode.Folder)
                BuildTree();
            else
                treePanel.Visibility = Visibility.Collapsed;
            if (TickWhatIsThere())
                RecountTree();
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
                    soundsPanel.Visibility = Visibility.Collapsed;
                    ebxPanel.Visibility = Visibility.Collapsed;
                    meshesCheckBox.IsEnabled = false;
                    break;
            }

            if (!BatchExporter.HasEbx)
                ebxPanel.Visibility = Visibility.Collapsed;
            if (!BatchExporter.TexturesFromVariations)
            {
                patternsCheckBox.Visibility = Visibility.Collapsed;
                meshTexturesCheckBox.ToolTip = "Adds the textures of these meshes' own materials, also when they live in other folders. Textures that only another color or look of a mesh uses aren't added";
                skeletonText.Text = "Each skinned mesh gets the skeleton the game has it on. The few where that isn't certain export as shape only, with no skeleton or weights. The low-detail crowd copies (swarm) can't be read yet and are skipped. The log lists both.";
            }

            const ConfigScope game = ConfigScope.Game;
            meshFormatComboBox.ItemsSource = s_meshFormats.Select(f => f.ToUpper()).ToList();
            textureFormatComboBox.ItemsSource = s_textureFormats.Select(f => f.ToUpper()).ToList();
            ebxFormatComboBox.ItemsSource = s_ebxFormats.Select(f => f.ToUpper()).ToList();
            fbxVersionComboBox.ItemsSource = s_fbxVersions;
            scaleComboBox.ItemsSource = s_scales;

            meshFormatComboBox.SelectedIndex = IndexOr(s_meshFormats, Config.Get("BatchExportMeshFormat", "fbx", game));
            textureFormatComboBox.SelectedIndex = IndexOr(s_textureFormats, Config.Get("BatchExportTextureFormat", "png", game));
            ebxFormatComboBox.SelectedIndex = IndexOr(s_ebxFormats, Config.Get("BatchExportEbxFormat", "bin", game));
            bool sounds = m_mode != BatchExportMode.WithTextures;
            soundsCheckBox.IsChecked = sounds && Config.Get("BatchExportSounds", false, game);
            ebxCheckBox.IsChecked = sounds && BatchExporter.HasEbx && Config.Get("BatchExportEbx", false, game);
            allVoicesCheckBox.Content = $"Voice lines in every language, not only {m_voiceLanguage}";
            allVoicesCheckBox.IsChecked = Config.Get("BatchExportAllVoices", false, game);
            // hand-picked sounds go out whatever their language
            allVoicesCheckBox.Visibility = m_mode == BatchExportMode.Folder ? Visibility.Visible : Visibility.Collapsed;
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
            fasterMeshesCheckBox.IsChecked = Config.Get("BatchExportFasterMeshes", false, game);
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

        private void Kind_Changed(object sender, RoutedEventArgs e)
        {
            if (!m_ready)
                return;
            if (ReferenceEquals(sender, m_tickedForNow))
                m_tickedForNow = null;
            RecountTree();
            UpdateCounts();
        }

        private bool IsRightLanguage(Candidate c)
        {
            return m_mode != BatchExportMode.Folder || Ticked(allVoicesCheckBox) || c.Language == null || c.Language.Equals(m_voiceLanguage, StringComparison.OrdinalIgnoreCase);
        }

        // exported as its own kind, not as EBX
        private bool IsKindTicked(Candidate c)
        {
            switch (c.Kind)
            {
                case BatchExportKind.Mesh: return Ticked(meshesCheckBox);
                case BatchExportKind.Texture: return Ticked(texturesCheckBox);
                case BatchExportKind.Sound: return Ticked(soundsCheckBox) && IsRightLanguage(c);
                default: return false;
            }
        }

        // when none of the ticked kinds is in what was picked, the kind that is there gets ticked
        private bool TickWhatIsThere()
        {
            if (m_mode == BatchExportMode.WithTextures || m_mode == BatchExportMode.Folder && m_startNode == null || Ticked(ebxCheckBox))
                return false;

            List<Candidate> picked = m_candidates.Where(c => (m_mode != BatchExportMode.Folder || c.Node.Own) && (!Ticked(searchCheckBox) || c.Shown)).ToList();
            if (picked.Count == 0 || picked.Any(IsKindTicked))
                return false;

            m_tickedForNow = picked.Any(c => c.Kind == BatchExportKind.Mesh) ? meshesCheckBox
                : picked.Any(c => c.Kind == BatchExportKind.Texture) ? texturesCheckBox
                : picked.Any(c => c.Kind == BatchExportKind.Sound && IsRightLanguage(c)) || !BatchExporter.HasEbx ? soundsCheckBox
                : ebxCheckBox;
            m_tickedForNow.IsChecked = true;
            return true;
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
            List<EbxAssetEntry> meshesThere = picked.Where(c => c.Kind == BatchExportKind.Mesh).Select(c => c.Entry).ToList();
            List<EbxAssetEntry> texturesThere = picked.Where(c => c.Kind == BatchExportKind.Texture).Select(c => c.Entry).ToList();
            List<EbxAssetEntry> soundsThere = picked.Where(c => c.Kind == BatchExportKind.Sound && IsRightLanguage(c)).Select(c => c.Entry).ToList();
            m_meshes = meshes ? meshesThere : new List<EbxAssetEntry>();
            m_textures = Ticked(texturesCheckBox) ? texturesThere : new List<EbxAssetEntry>();
            m_sounds = Ticked(soundsCheckBox) ? soundsThere : new List<EbxAssetEntry>();
            m_ebx = Ticked(ebxCheckBox) ? picked.Select(c => c.Entry).ToList() : new List<EbxAssetEntry>();

            int ownTextures = m_textures.Count;
            if (meshTextures && !ReadMaterials())
            {
                m_lookupStopped = true;
                meshTextures = false;
                meshTexturesCheckBox.IsChecked = false;
            }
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

            meshesCheckBox.Content = $"Meshes ({meshesThere.Count})";
            texturesCheckBox.Content = $"Textures ({texturesThere.Count})";
            soundsCheckBox.Content = $"Sounds ({soundsThere.Count})";
            ebxCheckBox.Content = $"EBX, the data of every asset ({picked.Count})";
            meshTexturesCheckBox.Content = meshTextures
                ? $"Also export the textures these meshes use ({m_textures.Count - ownTextures} more)"
                : "Also export the textures these meshes use";

            meshTexturesCheckBox.IsEnabled = meshes && (m_mode != BatchExportMode.WithTextures || m_lookupStopped);
            patternsCheckBox.IsEnabled = meshTextures;
            meshFormatComboBox.IsEnabled = meshes;
            textureFormatComboBox.IsEnabled = Ticked(texturesCheckBox) || meshTextures;
            alphaCheckBox.IsEnabled = textureFormatComboBox.IsEnabled;
            ebxFormatComboBox.IsEnabled = Ticked(ebxCheckBox);
            allVoicesCheckBox.IsEnabled = Ticked(soundsCheckBox);
            exportButton.IsEnabled = FileCount > 0;

            UpdateSize();
        }

        // without variation data every mesh has to be opened, which takes a while for a whole game. False when it was stopped
        private bool ReadMaterials()
        {
            List<EbxAssetEntry> meshes = m_meshes.Where(m => !m_usedTextures.ContainsKey(m)).ToList();
            if (BatchExporter.TexturesFromVariations || meshes.Count <= 200)
                return true;

            using (CancellationTokenSource cancel = new CancellationTokenSource())
            {
                CancellationToken token = cancel.Token;
                bool done = false;
                FrostyTaskCallback read = task =>
                {
                    for (int i = 0; i < meshes.Count && !token.IsCancellationRequested; i++)
                    {
                        if (i % 50 == 0)
                            task.Update($"{i} of {meshes.Count} meshes", i / (double)meshes.Count * 100.0);
                        try
                        {
                            BatchExporter.TexturesUsedBy(meshes[i], true);
                        }
                        catch (Exception)
                        {
                            // read again and logged by UsedTextures
                        }
                    }
                    done = !token.IsCancellationRequested;
                };
                FrostyTaskWindow.Show(IsLoaded ? this : App.WorkWindow, "Looking Up Textures", "", read, true, task => cancel.Cancel());
                // closed with Alt+F4 it would go on in the background
                if (!done)
                    cancel.Cancel();
                return done;
            }
        }

        private int FileCount => m_meshes.Count + m_textures.Count + m_sounds.Count + m_ebx.Count;

        // the mesh to texture links come from the variation data, read only once they're asked for
        private List<EbxAssetEntry> UsedTextures(EbxAssetEntry mesh)
        {
            if (!m_usedTextures.TryGetValue(mesh, out List<EbxAssetEntry> textures))
            {
                HashSet<EbxAssetEntry> kept = new HashSet<EbxAssetEntry>();
                try
                {
                    // nothing in the project changes while this window is open
                    if (!m_variationsLoaded)
                    {
                        m_variationsLoaded = true;
                        BatchExporter.EnsureVariationsLoaded(this);
                    }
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
                ExportSingleLod = Ticked(singleLodCheckBox),
                FasterMeshes = Ticked(fasterMeshesCheckBox),
                EbxFormat = s_ebxFormats[Math.Max(0, ebxFormatComboBox.SelectedIndex)],
                VoiceLanguage = m_mode == BatchExportMode.Folder && !Ticked(allVoicesCheckBox) ? m_voiceLanguage : null
            };
        }

        private void StartMeasuring()
        {
            // what's picked at the start goes first (textures are quick to measure), then a sample of everything else; unmeasured files count at the average
            Random random = new Random(1);
            List<EbxAssetEntry> work = new List<EbxAssetEntry>();
            work.AddRange(m_textures.OrderBy(e => random.Next()).Take(MeasureCap));
            work.AddRange(m_sounds.OrderBy(e => random.Next()).Take(MeasureCap));
            work.AddRange(m_meshes.OrderBy(e => random.Next()).Take(MeasureCap));
            if (m_mode == BatchExportMode.Folder)
            {
                HashSet<EbxAssetEntry> queued = new HashSet<EbxAssetEntry>(work);
                foreach (BatchExportKind kind in new[] { BatchExportKind.Texture, BatchExportKind.Sound, BatchExportKind.Mesh })
                    work.AddRange(m_candidates.Where(c => c.Kind == kind && !queued.Contains(c.Entry)).Select(c => c.Entry).OrderBy(e => random.Next()).Take(MeasureCap));
            }

            // EBX sizes are known, only the text formats need a sample
            List<EbxAssetEntry> textSample = m_mode == BatchExportMode.WithTextures || !BatchExporter.HasEbx ? new List<EbxAssetEntry>()
                : App.AssetManager.EnumerateEbx().Where(e => e.OriginalSize > 0 && e.OriginalSize <= TextSampleMaxBytes && !e.HasModifiedData).OrderBy(e => random.Next()).Take(TextSampleCap).ToList();

            CancellationToken token = m_measureCancel.Token;
            m_measureTask = Task.Run(() =>
            {
                MeasureText(textSample, token);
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

        // how much bigger the sample gets as XML and YAML
        private void MeasureText(List<EbxAssetEntry> sample, CancellationToken token)
        {
            long bin = 0;
            long xml = 0;
            long yaml = 0;
            foreach (EbxAssetEntry entry in sample)
            {
                if (token.IsCancellationRequested)
                    return;
                try
                {
                    EbxAsset asset = App.AssetManager.GetEbx(entry);
                    long xmlBytes = AssetDefinition.EbxToText(asset, "xml").Length;
                    long yamlBytes = AssetDefinition.EbxToText(asset, "yaml").Length;
                    bin += entry.OriginalSize;
                    xml += xmlBytes;
                    yaml += yamlBytes;
                }
                catch (Exception)
                {
                }
            }
            if (bin == 0)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                m_xmlRatio = xml / (double)bin;
                m_yamlRatio = yaml / (double)bin;
                UpdateSize();
            }));
        }

        private long EstimateEbx(BatchExportSettings settings)
        {
            double ratio = settings.EbxFormat == "xml" ? m_xmlRatio : settings.EbxFormat == "yaml" ? m_yamlRatio : 1.0;
            if (m_ebx.Count == 0)
                return 0;
            return ratio < 0 ? -1 : (long)(m_ebx.Sum(e => Math.Max(e.OriginalSize, e.Size)) * ratio) + m_ebx.Count * FileOverhead;
        }

        private long Estimate(EbxAssetEntry entry, BatchExportMeasure measure, BatchExportSettings settings)
        {
            if (BatchExporter.IsMesh(entry))
            {
                long bytes = settings.ExportSingleLod ? measure.FirstLodBytes : measure.AllLodBytes;
                // a whole DAI dump came out near 1x the mesh data as FBX, and 2.9 times that without FBX's compression; obj not measured yet
                return settings.MeshFormat == "obj" ? bytes * 5 : settings.FasterMeshes ? bytes * 337 / 100 : bytes * 115 / 100;
            }

            if (BatchExporter.IsSound(entry))
                return measure.WavBytes;

            switch (settings.TextureFormat)
            {
                case "dds": return measure.DdsBytes;
                // a whole DAI dump with alpha textures as TGA averaged about 1.8 bytes a pixel
                case "png": return measure.Pixels * 2;
                default: return measure.Pixels * 4;
            }
        }

        // -1 while nothing of this kind has been measured
        private long EstimateAll(List<EbxAssetEntry> entries, BatchExportKind kind, BatchExportSettings settings)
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
                        if (pair.Value != null && BatchExporter.KindOf(pair.Key) == kind)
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
            long meshBytes = EstimateAll(m_meshes, BatchExportKind.Mesh, settings);
            long textureBytes = EstimateAll(m_textures, BatchExportKind.Texture, settings);
            long soundBytes = EstimateAll(m_sounds, BatchExportKind.Sound, settings);
            long ebxBytes = EstimateEbx(settings);
            string what = CountsText();
            warningText.Visibility = Visibility.Collapsed;

            if (FileCount == 0)
            {
                sizeText.Text = "Nothing to export yet.";
                return;
            }
            if (meshBytes < 0 || textureBytes < 0 || soundBytes < 0 || ebxBytes < 0)
            {
                sizeText.Text = what + (m_measuring ? ". Working out the size..." : ". The size couldn't be worked out.");
                return;
            }

            long estimate = meshBytes + textureBytes + soundBytes + ebxBytes;
            string text = $"{what}, roughly {BatchExporter.FormatSize(estimate)}" + (m_measuring ? " so far (still counting)." : ".");

            long free = FreeSpace(folderTextBox.Text, out string driveName);
            if (free >= 0)
            {
                text += $" Drive {driveName} has {BatchExporter.FormatSize(free)} free.";
                // the size of a WAV is known from its length, only the picked sample can be off
                long needed = estimate + Math.Max((estimate - soundBytes) / 2 + soundBytes / 5, MinHeadroom);
                if (free < needed)
                {
                    warningText.Text = $"That may not be enough. The size is only a rough estimate, so keep well more than that free: at least {BatchExporter.FormatSize(needed)}. You can still export, and it pauses if the drive runs low.";
                    warningText.Visibility = Visibility.Visible;
                }
            }
            sizeText.Text = text;
        }

        private string CountsText() => BatchExporter.CountsText(m_meshes.Count, m_textures.Count, m_sounds.Count, m_ebx.Count);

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
                : $"{Math.Max(1, WorkerPool.MaxThreads)} at a time (CPU Threads in Options), up to {Math.Min(4, Math.Max(1, WorkerPool.MaxThreads))} of them meshes.";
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

            bool wholeGame = m_rootNode != null && m_rootNode.IsChecked == true && !Ticked(searchCheckBox);
            if (wholeGame || FileCount > BigExport)
            {
                string question = (wholeGame ? "This exports from the whole game: " : "This is a big export: ")
                    + CountsText() + ".\r\n\r\n"
                    + sizeText.Text + "\r\n\r\n"
                    + "It can take a long time, and the size is only a rough guess, so keep plenty more space free than that. "
                    + "You can cancel at any time, and with Skip picked a later export carries on where it stopped.\r\n\r\nGo ahead?";
                if (FrostyMessageBox.Show(question, Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    return;
            }

            BatchExportSettings settings = ReadSettings();
            const ConfigScope game = ConfigScope.Game;
            Config.Add("BatchExportMeshFormat", settings.MeshFormat, game);
            Config.Add("BatchExportFasterMeshes", settings.FasterMeshes, game);
            Config.Add("BatchExportTextureFormat", settings.TextureFormat, game);
            Config.Add("BatchExportAlphaAsTga", settings.AlphaTexturesAsTga, game);
            Config.Add("BatchExportFbxVersion", settings.FbxVersion, game);
            Config.Add("BatchExportScale", settings.Scale, game);
            Config.Add("BatchExportFlattenHierarchy", settings.FlattenHierarchy, game);
            Config.Add("BatchExportSingleLod", settings.ExportSingleLod, game);
            if (m_mode != BatchExportMode.WithTextures)
            {
                if (Remembered(meshesCheckBox) || Remembered(texturesCheckBox) || Remembered(soundsCheckBox) || Remembered(ebxCheckBox))
                {
                    Config.Add("BatchExportMeshes", Remembered(meshesCheckBox), game);
                    Config.Add("BatchExportTextures", Remembered(texturesCheckBox), game);
                    Config.Add("BatchExportSounds", Remembered(soundsCheckBox), game);
                    Config.Add("BatchExportEbx", Remembered(ebxCheckBox), game);
                }
                Config.Add("BatchExportEbxFormat", settings.EbxFormat, game);
                Config.Add("BatchExportMeshTextures", Ticked(meshTexturesCheckBox), game);
            }
            Config.Add("BatchExportPatternTextures", Ticked(patternsCheckBox), game);
            if (m_mode == BatchExportMode.Folder)
            {
                Config.Add("BatchExportSubfolders", Ticked(subfoldersCheckBox), game);
                Config.Add("BatchExportAllVoices", Ticked(allVoicesCheckBox), game);
            }
            Config.Add("BatchExportKeepStructure", Ticked(structureCheckBox), game);
            Config.Add("BatchExportSkipExisting", Ticked(skipRadioButton), game);
            Config.Add("BatchExportFolder", folder, game);
            Config.Save();

            Job = new BatchExportJob
            {
                Title = m_mode == BatchExportMode.Folder ? TickedSummary(20) : sourceText.Text,
                Meshes = m_meshes,
                Textures = m_textures,
                Sounds = m_sounds,
                Ebx = m_ebx,
                Root = folder,
                KeepStructure = Ticked(structureCheckBox),
                SkipExisting = Ticked(skipRadioButton),
                SlowStorage = Ticked(slowStorageCheckBox),
                Threads = Math.Max(1, WorkerPool.MaxThreads),
                Settings = settings
            };
            DialogResult = true;
        }

        private bool Remembered(System.Windows.Controls.CheckBox box) => Ticked(box) && !ReferenceEquals(box, m_tickedForNow);

        private void BuildTree()
        {
            Dictionary<string, FolderNode> nodes = new Dictionary<string, FolderNode>(StringComparer.OrdinalIgnoreCase);
            m_rootNode = new FolderNode { Name = "All folders (the whole game)", Path = "" };
            nodes[""] = m_rootNode;

            foreach (Candidate c in m_candidates)
            {
                c.Node = GetNode(nodes, c.Entry.Path);
            }
            SortChildren(m_rootNode);
            m_rootNode.IsExpanded = true;
            folderTreeView.ItemsSource = new List<FolderNode> { m_rootNode };

            if (m_folder != null)
                nodes.TryGetValue(m_folder, out m_startNode);
            RecountTree();

            if (m_startNode != null)
            {
                for (FolderNode n = m_startNode.Parent; n != null; n = n.Parent)
                    n.IsExpanded = true;
                m_startNode.IsSelected = true;
            }
        }

        // the tree shows and counts the folders that have something of the ticked kinds
        private void RecountTree()
        {
            if (m_rootNode == null)
                return;

            // with no kind ticked the tree stays as it was, or starts with every folder
            bool none = !Ticked(ebxCheckBox) && !Ticked(meshesCheckBox) && !Ticked(texturesCheckBox) && !Ticked(soundsCheckBox);
            if (none && m_rootNode.TotalCount > 0)
                return;

            bool ebx = Ticked(ebxCheckBox) || none;
            ClearCounts(m_rootNode);
            foreach (Candidate c in m_candidates)
            {
                if (!ebx && !IsKindTicked(c))
                    continue;
                c.Node.OwnCount++;
                for (FolderNode n = c.Node; n != null; n = n.Parent)
                    n.TotalCount++;
            }
            AnnounceCounts(m_rootNode);
            if (m_treeTouched)
                RefreshTicks(m_rootNode);
            else
                ApplyStartTicks();
        }

        private static void ClearCounts(FolderNode node)
        {
            node.OwnCount = 0;
            node.TotalCount = 0;
            foreach (FolderNode child in node.Children)
                ClearCounts(child);
        }

        private static void AnnounceCounts(FolderNode node)
        {
            node.CountsChanged();
            foreach (FolderNode child in node.Children)
                AnnounceCounts(child);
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
            if (node.TotalCount == 0)
            {
                node.SetShown(false);
                return false;
            }

            bool any = node.OwnCount > 0 && node.Own;
            bool all = node.OwnCount == 0 || node.Own;
            foreach (FolderNode child in node.Children)
            {
                bool? state = RefreshTicks(child);
                if (child.TotalCount == 0)
                    continue;
                any |= state != false;
                all &= state == true;
            }

            bool? shown = all ? true : any ? (bool?)null : false;
            node.SetShown(shown);
            return shown;
        }

        // hidden folders under an unticked one would come back ticked when another kind shows them
        private void DropHiddenTicks(FolderNode node)
        {
            if (node.IsChecked == false && node.TotalCount > 0)
            {
                SetTree(node, false);
                return;
            }
            foreach (FolderNode child in node.Children)
                DropHiddenTicks(child);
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
                    DropHiddenTicks(m_rootNode);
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
