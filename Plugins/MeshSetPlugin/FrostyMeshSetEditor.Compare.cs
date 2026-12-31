using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Viewport;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace MeshSetPlugin
{
    // [Fork] Compare, the game's version of an edited mesh next to yours. Both are in one view, so they have the same camera and light
    public partial class FrostyMeshSetEditor
    {
        public static readonly DependencyProperty IsComparingProperty = Property("IsComparing", false, editor => editor.OnIsComparingChanged());
        public bool IsComparing { get => (bool)GetValue(IsComparingProperty); set => SetValue(IsComparingProperty, value); }

        public static readonly DependencyProperty CanCompareProperty = Property("CanCompare", false);
        public bool CanCompare { get => (bool)GetValue(CanCompareProperty); set => SetValue(CanCompareProperty, value); }

        public static readonly DependencyProperty CompareTipProperty = Property("CompareTip", "");
        public string CompareTip { get => (string)GetValue(CompareTipProperty); set => SetValue(CompareTipProperty, value); }

        // where the line is, as a part of the view's width
        public static readonly DependencyProperty CompareAtProperty = Property("CompareAt", 0.5, editor => editor.m_screen.SplitAt = (float)editor.CompareAt);
        public double CompareAt { get => (double)GetValue(CompareAtProperty); set => SetValue(CompareAtProperty, value); }

        public static readonly DependencyProperty GameNoteProperty = Property("GameNote", "");
        public string GameNote { get => (string)GetValue(GameNoteProperty); set => SetValue(GameNoteProperty, value); }

        public static readonly DependencyProperty OwnNoteProperty = Property("OwnNote", "");
        public string OwnNote { get => (string)GetValue(OwnNoteProperty); set => SetValue(OwnNoteProperty, value); }

        private EbxAsset gameAsset;
        private MeshSet gameMeshSet;

        private bool startsComparing;

        public override void StartCompare()
        {
            startsComparing = true;
            UpdateCompare();
        }

        // the look on the model
        private MeshSetVariationDetails shownDetails;
        private MeshMaterialCollection shownMaterials;
        private MeshSetVariationDetails gameDetails;
        private int shownState;

        private void ShowVariation(MeshSetVariationDetails details)
        {
            m_screen.LoadMaterials(0, GetVariation(details));
            if (gameMeshSet != null && gameDetails != shownDetails)
            {
                using (App.AssetManager.ReadOriginals())
                    m_screen.LoadGameMaterials(new MeshMaterialCollection(gameAsset, shownDetails.Variation));
                gameDetails = shownDetails;
            }
            UpdateCompare();
        }

        // a texture or a variation can have changed in its own tab
        private void RefreshLook()
        {
            try
            {
                MeshVariationDb.FollowProject(now: true);
                if (m_selectedPreviewIndex != -1 && shownDetails != null && shownState != GetLookState())
                    ShowVariation(shownDetails);
                else
                    UpdateCompare();
            }
            catch (Exception e)
            {
                FrostySdk.DiagnosticLog.Detail("Look of a mesh: " + e);
                logger.LogWarning("The changed look of {0} can't be shown: {1}", AssetEntry.Name, e.Message);
            }
        }

        private void StopComparing(Exception e)
        {
            FrostySdk.DiagnosticLog.Detail("Compare: " + e);
            logger.LogWarning("The game's version of {0} can't be shown: {1}", AssetEntry.Name, e.Message);
            SetCurrentValue(IsComparingProperty, false);
        }

        private void UpdateCompare()
        {
            if (m_meshSet == null || shownMaterials == null)
                return;

            shownState = GetLookState();
            CanCompare = !AssetEntry.IsAdded && (shownState != 0 || AssetEntry.IsDataChanged || GetMeshData().Any(entry => entry?.HasModifiedData == true));
            CompareTip = CanCompare ? "The game's version next to yours, with a line to drag between them"
                : AssetEntry.IsAdded ? "This mesh is new, so the game has no version of it" : "Nothing is changed on this mesh or its textures yet";
            if (!CanCompare)
                IsComparing = false;
            ShowCompareNotes();

            if (!startsComparing || m_firstTimeLoad)
                return;
            startsComparing = false;
            if (CanCompare)
                SetCurrentValue(IsComparingProperty, true);
        }

        private IEnumerable<AssetEntry> GetMeshData()
        {
            yield return App.AssetManager.GetResEntry((ulong)((dynamic)RootObject).MeshSetResource);
            foreach (MeshSetLod lod in m_meshSet.Lods)
                yield return App.AssetManager.GetChunkEntry(lod.ChunkId);
        }

        // 0 while the look is the game's, else a number that changes with every edit of it
        private int GetLookState()
        {
            HashSet<Guid> guids = new HashSet<Guid>();
            if (shownDetails.Variation.Type == PointerRefType.External)
                guids.Add(shownDetails.Variation.External.FileGuid);
            foreach (MeshMaterial material in shownMaterials)
            {
                foreach (dynamic parameter in material.TextureParameters)
                {
                    if (((PointerRef)parameter.Value).Type == PointerRefType.External)
                        guids.Add(((PointerRef)parameter.Value).External.FileGuid);
                }
            }

            List<AssetEntry> entries = guids.Select(guid => (AssetEntry)App.AssetManager.GetEbxEntry(guid)).Where(entry => entry != null && (entry.IsAdded || IsLookEdited(entry))).ToList();
            int state = PictureOrder.StateOf(entries), change = MeshVariationDb.ChangeOf(m_meshGuid);
            return state == 0 && change == 0 ? 0 : state * 31 + change | 1;
        }

        // a change of only the bundles can't be seen
        private static bool IsLookEdited(AssetEntry entry) => entry.IsDataChanged || App.AssetManager.GetResEntry(entry.Name)?.IsDataChanged == true;

        private void OnIsComparingChanged()
        {
            gameAsset = null;
            gameMeshSet = null;
            gameDetails = null;
            if (!IsComparing)
            {
                m_screen.SetGameMesh(null);
                return;
            }

            try
            {
                using (App.AssetManager.ReadOriginals())
                {
                    EbxAsset game = App.AssetManager.GetEbx((EbxAssetEntry)AssetEntry);
                    MeshSet mesh = LoadMeshSet(game.RootObject);
                    m_screen.SetGameMesh(mesh, new MeshMaterialCollection(game, shownDetails.Variation), LoadPose(AssetEntry.Filename, game));
                    gameAsset = game;
                    gameMeshSet = mesh;
                    gameDetails = shownDetails;
                }
                ShowCompareNotes();
            }
            catch (Exception e)
            {
                StopComparing(e);
            }
        }

        private void ShowCompareNotes()
        {
            if (gameMeshSet == null || ShownLod < 0)
                return;
            GameNote = Describe(gameMeshSet, ShownLod);
            OwnNote = Describe(m_meshSet, ShownLod);
        }

        // a version with fewer LODs shows its last one
        private static string Describe(MeshSet mesh, int index)
        {
            index = Math.Min(index, mesh.Lods.Count - 1);
            MeshSetLod lod = mesh.Lods[index];
            List<MeshSetSection> sections = lod.Sections.Where(section => lod.IsSectionRenderable(section) && section.PrimitiveCount > 0).ToList();
            long triangles = sections.Sum(section => (long)section.PrimitiveCount), vertices = sections.Sum(section => (long)section.VertexCount);
            return $"LOD {index}, {triangles:N0} {(triangles == 1 ? "triangle" : "triangles")}, {vertices:N0} vertices";
        }
    }
}
