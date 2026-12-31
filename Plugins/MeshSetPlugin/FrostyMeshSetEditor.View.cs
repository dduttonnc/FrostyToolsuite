using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Viewport;
using FrostySdk.Ebx;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace MeshSetPlugin
{
    // [Fork] the buttons over the 3D view and the Parts and Variations panels of the Unreal layout. They work on the same data as the toolbar and the grids of the Original layout
    public partial class FrostyMeshSetEditor
    {
        private static DependencyProperty Property<T>(string name, T start, Action<FrostyMeshSetEditor> changed = null)
        {
            return DependencyProperty.Register(name, typeof(T), typeof(FrostyMeshSetEditor), new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (o, e) => changed?.Invoke((FrostyMeshSetEditor)o)));
        }

        public static readonly DependencyProperty LodRowsProperty = Property<IList<MeshLodRow>>("LodRows", null);
        public IList<MeshLodRow> LodRows { get => (IList<MeshLodRow>)GetValue(LodRowsProperty); set => SetValue(LodRowsProperty, value); }

        public static readonly DependencyProperty ShownLodProperty = Property("ShownLod", -1, editor => editor.OnShownLodChanged());
        public int ShownLod { get => (int)GetValue(ShownLodProperty); set => SetValue(ShownLodProperty, value); }

        public static readonly DependencyProperty StatsTextProperty = Property("StatsText", "");
        public string StatsText { get => (string)GetValue(StatsTextProperty); set => SetValue(StatsTextProperty, value); }

        public static readonly DependencyProperty ShowStatsProperty = Property("ShowStats", true, editor => editor.OnShowStatsChanged());
        public bool ShowStats { get => (bool)GetValue(ShowStatsProperty); set => SetValue(ShowStatsProperty, value); }

        public static readonly DependencyProperty ShowControlsProperty = Property("ShowControls", true, editor => editor.OnShowControlsChanged());
        public bool ShowControls { get => (bool)GetValue(ShowControlsProperty); set => SetValue(ShowControlsProperty, value); }

        public static readonly DependencyProperty ShowGroundProperty = Property("ShowGround", true, editor => editor.m_screen.GroundVisible = editor.ShowGround);
        public bool ShowGround { get => (bool)GetValue(ShowGroundProperty); set => SetValue(ShowGroundProperty, value); }

        public static readonly DependencyProperty ShowGridProperty = Property("ShowGrid", true, editor => editor.m_screen.GridVisible = editor.ShowGrid);
        public bool ShowGrid { get => (bool)GetValue(ShowGridProperty); set => SetValue(ShowGridProperty, value); }

        public static readonly DependencyProperty CameraSpeedsProperty = Property<IList<double>>("CameraSpeeds", null);
        public IList<double> CameraSpeeds { get => (IList<double>)GetValue(CameraSpeedsProperty); set => SetValue(CameraSpeedsProperty, value); }

        public static readonly DependencyProperty CameraSpeedProperty = Property("CameraSpeed", 1.0, editor => editor.OnCameraSpeedChanged());
        public double CameraSpeed { get => (double)GetValue(CameraSpeedProperty); set => SetValue(CameraSpeedProperty, value); }

        public static readonly DependencyProperty VariationRowsProperty = Property<IList<MeshVariationRow>>("VariationRows", null);
        public IList<MeshVariationRow> VariationRows { get => (IList<MeshVariationRow>)GetValue(VariationRowsProperty); set => SetValue(VariationRowsProperty, value); }

        public static readonly DependencyProperty PickedVariationProperty = Property<MeshVariationRow>("PickedVariation", null, editor => editor.OnPickedVariationChanged());
        public MeshVariationRow PickedVariation { get => (MeshVariationRow)GetValue(PickedVariationProperty); set => SetValue(PickedVariationProperty, value); }

        public static readonly DependencyProperty VariationFilterProperty = Property("VariationFilter", "", editor => editor.FilterVariations());
        public string VariationFilter { get => (string)GetValue(VariationFilterProperty); set => SetValue(VariationFilterProperty, value); }

        // in the order of DebugRenderMode
        public static string[] ViewModes { get; } = { "Lit", "Wireframe", "Base Color", "Specular Color", "Normals", "Material AO", "Smoothness", "Metallic", "Reflectance" };

        public override IEnumerable<KeyValuePair<string, Action>> GetViewModes()
        {
            return ViewModes.Select((mode, i) => new KeyValuePair<string, Action>(mode, () => m_renderModeComboBox.SelectedIndex = i));
        }

        public ICommand ResetCameraCommand { get; private set; }
        public ICommand ExtractMaterialsCommand { get; private set; }
        public ICommand PickSectionCommand { get; private set; }
        public ICommand ShowOnlySectionCommand { get; private set; }
        public ICommand ShowAllSectionsCommand { get; private set; }
        public ICommand CopySectionNameCommand { get; private set; }
#if FROSTY_DEVELOPER
        public ICommand RenderDocCommand { get; private set; }
#endif

        private readonly double[] normalSpeeds = { 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4 };
        private bool isFillingView;
        private bool isPartsGridOld;

        private void InitView()
        {
            CameraSpeeds = normalSpeeds;
            m_previewSettings.CameraSpeedMultiplier = m_screen.CameraSpeed = Math.Max(0.25f, Math.Min(4, Config.Get("MeshSetViewerCameraSpeed", 1.0f)));
            ShowCameraSpeed();
            m_screen.CameraSpeedAsked = StepCameraSpeed;
            m_screen.GameMeshFailed = e => Dispatcher.BeginInvoke(new Action(() => StopComparing(e)));
            ShowStats = Config.Get("MeshSetViewerShowStats", true);
            ShowControls = Config.Get("MeshSetViewerShowControls", true);
            Loaded += (s, e) => ShowControls = Config.Get("MeshSetViewerShowControls", true);
            ShowGround = m_screen.GroundVisible;
            ShowGrid = m_screen.GridVisible;
            ResetCameraCommand = new RelayCommand(o => m_screen.CenterView());
            ExtractMaterialsCommand = new RelayCommand(o => ExtractButton_Click(this, new RoutedEventArgs()));
            PickSectionCommand = new RelayCommand(o => PickSection(o as MeshSectionRow));
            ShowOnlySectionCommand = new RelayCommand(o => ShowOnly(o as MeshSectionRow));
            ShowAllSectionsCommand = new RelayCommand(o => ShowOnly(null));
            CopySectionNameCommand = new RelayCommand(o => CopyText((o as MeshSectionRow)?.Section.Name));
#if FROSTY_DEVELOPER
            RenderDocCommand = new RelayCommand(o => m_screen.CaptureNextFrame());
#endif
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == EditorLook.IsUnrealProperty && isPartsGridOld && !(bool)e.NewValue)
            {
                isPartsGridOld = false;
                m_pgMeshSettings.SetClass(null);
                m_pgMeshSettings.SetClass(m_meshSettings);
            }
        }

        #region -- LODs and parts --

        private void FillParts(List<List<MeshSetSection>> shownSections)
        {
            MeshMaterialCollection materials = new MeshMaterialCollection(asset, new PointerRef());
            List<MeshLodRow> rows = new List<MeshLodRow>();
            for (int i = 0; i < m_meshSet.Lods.Count; i++)
            {
                MeshSetLod lod = m_meshSet.Lods[i];
                int index = i;
                MeshLodRow row = new MeshLodRow
                {
                    Index = i,
                    FullName = lod.ShortName,
                    Triangles = shownSections[i].Sum(section => (long)section.PrimitiveCount),
                    Vertices = shownSections[i].Sum(section => (long)section.VertexCount),
                    Bones = lod.Type == MeshType.MeshType_Skinned ? Math.Max(lod.BoneCount, shownSections[i].SelectMany(section => section.BoneList).Distinct().Count()) : 0,
                    Parts = lod.Type == MeshType.MeshType_Composite ? lod.PartCount : 0,
                    IsOpen = i == 0,
                    Show = new RelayCommand(o => ShownLod = index)
                };
                for (int j = 0; j < shownSections[i].Count; j++)
                {
                    MeshSetSection section = shownSections[i][j];
                    EbxAssetEntry shader = section.MaterialId < materials.Count ? App.AssetManager.GetEbxEntry(materials[section.MaterialId].Shader.External.FileGuid) : null;
                    row.Sections.Add(new MeshSectionRow
                    {
                        Owner = this,
                        Lod = row,
                        Index = j,
                        Section = section,
                        Data = m_meshSettings.Lods[i].Sections[j],
                        Material = shader?.Filename ?? "no shader",
                        MaterialPath = shader?.Name
                    });
                }
                rows.Add(row);
            }
            isPartsGridOld = false;
            LodRows = rows;
        }

        private MeshSectionRow FindSection(int lod, int section)
        {
            return LodRows != null && lod >= 0 && lod < LodRows.Count && section >= 0 && section < LodRows[lod].Sections.Count ? LodRows[lod].Sections[section] : null;
        }

        internal void ApplySection(MeshSectionRow row)
        {
            m_screen.SetMeshSectionVisible(0, row.Lod.Index, row.Section, row.IsVisible);
            m_screen.SetMeshSectionSelected(0, row.Lod.Index, row.Section, row.IsHighlighted);
            isPartsGridOld = true;
        }

        private void PickSection(MeshSectionRow row)
        {
            if (row == null)
                return;
            bool wasPicked = row.IsPicked;
            foreach (MeshSectionRow other in LodRows.SelectMany(lod => lod.Sections))
                other.IsPicked = false;
            row.IsPicked = !wasPicked;
        }

        private void ShowOnly(MeshSectionRow only)
        {
            foreach (MeshSectionRow row in LodRows.SelectMany(lod => lod.Sections))
                row.IsVisible = only == null || row.Lod != only.Lod || row == only;
            if (only != null)
                ShownLod = only.Lod.Index;
        }

        private static void CopyText(string text)
        {
            try
            {
                Clipboard.SetDataObject(text ?? "");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                App.Logger.LogWarning("Another program is using the clipboard, nothing was copied.");
            }
        }

        private void OnShownLodChanged()
        {
            if (ShownLod < 0 || m_lodComboBox == null)
                return;
            m_lodComboBox.SelectedIndex = ShownLod;
            foreach (MeshLodRow row in LodRows ?? new MeshLodRow[0])
                row.IsShown = row.Index == ShownLod;
            RefreshStats();
            ShowCompareNotes();
        }

        private void RefreshStats()
        {
            if (LodRows == null || ShownLod < 0 || ShownLod >= LodRows.Count)
            {
                StatsText = "";
                return;
            }
            MeshLodRow lod = LodRows[ShownLod];
            string text = lod.Name + " of " + LodRows.Count + "\nTriangles: " + lod.TrianglesText + "\nVertices: " + lod.Vertices.ToString("N0") + "\nSections: " + lod.Sections.Count;
            if (lod.Bones > 0)
                text += "\nBones: " + lod.Bones.ToString("N0");
            if (lod.Parts > 0)
                text += "\nParts: " + lod.Parts.ToString("N0");
            StatsText = text;
        }

        private void OnShowStatsChanged()
        {
            if (Config.Get("MeshSetViewerShowStats", true) != ShowStats)
                Config.Add("MeshSetViewerShowStats", ShowStats);
        }

        #endregion

        #region -- Camera --

        // one switch for every open mesh
        private void OnShowControlsChanged()
        {
            if (Config.Get("MeshSetViewerShowControls", true) != ShowControls)
                Config.Add("MeshSetViewerShowControls", ShowControls);
        }

        // the same number as Speed Multiplier in the scene settings
        private void OnCameraSpeedChanged()
        {
            if (isFillingView)
                return;
            if (m_pgPreviewSettings?.SetItemValue("CameraSpeedMultiplier", (float)CameraSpeed) == true)
                return;
            m_previewSettings.CameraSpeedMultiplier = m_screen.CameraSpeed = (float)CameraSpeed;
            KeepCameraSpeed();
        }

        // the next mesh starts with it
        private void KeepCameraSpeed()
        {
            Config.Add("MeshSetViewerCameraSpeed", m_previewSettings.CameraSpeedMultiplier);
        }

        // the wheel with the right button held
        private void StepCameraSpeed(int steps)
        {
            int next = steps > 0 ? Array.FindIndex(normalSpeeds, speed => speed > CameraSpeed) : Array.FindLastIndex(normalSpeeds, speed => speed < CameraSpeed);
            if (next >= 0)
                CameraSpeed = normalSpeeds[next];
        }

        private void ShowCameraSpeed()
        {
            double speed = Math.Round(m_previewSettings.CameraSpeedMultiplier, 2);
            isFillingView = true;
            if (!CameraSpeeds.Contains(speed))
                CameraSpeeds = normalSpeeds.Concat(new[] { speed }).OrderBy(other => other).ToList();
            CameraSpeed = speed;
            isFillingView = false;
        }

        #endregion

        #region -- Variations --

        private void FillVariations()
        {
            isFillingView = true;
            VariationRows = m_variations.Select(details => new MeshVariationRow { Details = details, MeshName = AssetEntry.Filename, IsPreviewed = details.Preview }).ToList();
            FilterVariations();
            isFillingView = false;
            ShowPickedVariation();
        }

        private void FilterVariations()
        {
            if (VariationRows == null)
                return;
            ICollectionView view = CollectionViewSource.GetDefaultView(VariationRows);
            string text = VariationFilter?.Trim() ?? "";
            view.Filter = text.Length == 0 ? null : (Predicate<object>)(row => ((MeshVariationRow)row).Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void ShowPickedVariation()
        {
            if (VariationRows == null || m_selectedVariationsIndex < 0 || m_selectedVariationsIndex >= VariationRows.Count)
                return;
            isFillingView = true;
            PickedVariation = VariationRows[m_selectedVariationsIndex];
            isFillingView = false;
        }

        // a click on a look shows it on the model as well
        private void OnPickedVariationChanged()
        {
            if (isFillingView || PickedVariation == null)
                return;
            MeshSetVariationDetails details = PickedVariation.Details;
            if (!details.Preview)
            {
                details.Preview = true;
                ShowVariation(details);
            }
            m_variationsComboBox.SelectedIndex = m_variations.IndexOf(details);
        }

        // the picked look can be off again, and a click on it changes no pick
        private void Tiles_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is MeshVariationRow row && row == PickedVariation && !row.Details.Preview)
                OnPickedVariationChanged();
        }

        private void MarkPreviewed()
        {
            foreach (MeshVariationRow row in VariationRows ?? new MeshVariationRow[0])
                row.IsPreviewed = row.Details.Preview;
        }

        #endregion
    }
}
