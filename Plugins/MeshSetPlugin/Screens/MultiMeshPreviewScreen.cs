using Frosty.Core.Screens;
using Frosty.Core.Viewport;
using FrostySdk.Managers;
using MeshSetPlugin.Render;
using MeshSetPlugin.Resources;
using SharpDX;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Frosty.Core;
using FrostySdk.Managers.Entries;
using DXUT = Frosty.Core.Viewport.DXUT;

namespace MeshSetPlugin.Screens
{
    public class MeshAndPreviewContainer
    {
        public MeshSet Mesh;
        public MeshRenderMesh Preview;
        public MeshMaterialCollection Materials;
        public bool bUpdateMaterials;
        public Matrix Transform;
        public int MeshId;

        public MeshAndPreviewContainer(int inMeshId, MeshSet inMesh, MeshRenderMesh inPreview, Matrix inTransform, MeshMaterialCollection inMaterials)
        {
            MeshId = inMeshId;
            Mesh = inMesh;
            Preview = inPreview;
            Materials = inMaterials;
            Transform = inTransform;
        }
    }

    public delegate void RenderAction(RenderCreateState state);

    public class MultiMeshPreviewScreen : DeferredRenderScreen2
    {
        public int CurrentLOD { get; set; }
        public bool IsLoading { get; set; }

        private List<MeshAndPreviewContainer> renderMeshes = new List<MeshAndPreviewContainer>();
        private List<LightRenderInstance> renderLights = new List<LightRenderInstance>();

        private int currentMeshId = 0;
        private int currentLightId = 0;
        private ConcurrentQueue<RenderAction> renderTasks = new ConcurrentQueue<RenderAction>();

        // [Fork] the game's version of the first mesh while they are compared, drawn left of the line
        private MeshAndPreviewContainer gameMesh;

        // @temp
        private MeshRenderAnim anim;

        public MultiMeshPreviewScreen()
        {
        }

        public MeshSet GetMesh(int meshId)
        {
            return renderMeshes.Find((MeshAndPreviewContainer a) => a.MeshId == meshId)?.Mesh;
        }

        public int AddMesh(MeshSet mesh, MeshMaterialCollection materials, Matrix transform, MeshRenderSkeleton skeleton = null)
        {
            int meshId = currentMeshId;
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                // just build a dummy one if one wasnt provided
                if (skeleton == null)
                {
                    skeleton = new MeshRenderSkeleton();
                }

                IsLoading = true;
                MeshRenderMesh renderMesh = new MeshRenderMesh(state, mesh, materials, skeleton);

                // [Editor fix] this task runs again when it was stopped right after the add
                renderMeshes.RemoveAll((MeshAndPreviewContainer a) => a == null || a.MeshId == meshId);
                renderMeshes.Add(new MeshAndPreviewContainer(meshId, mesh, renderMesh, transform, materials));
                CopySectionStates();
                IsLoading = false;
            });

            return currentMeshId++;
        }

        // [Fork] it comes from the render thread
        public Action<Exception> GameMeshFailed { get; set; }

        // [Fork] null takes it away again
        public void SetGameMesh(MeshSet mesh, MeshMaterialCollection materials = null, MeshRenderSkeleton skeleton = null)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                MeshAndPreviewContainer newMesh = null;
                if (mesh != null)
                {
                    try
                    {
                        using (App.AssetManager.ReadOriginals())
                        {
                            newMesh = new MeshAndPreviewContainer(-1, mesh, new MeshRenderMesh(state, mesh, materials, skeleton), Matrix.Identity, materials);
                        }
                    }
                    catch (Exception e) when (!(e.GetBaseException() is ThreadAbortException))
                    {
                        // the own mesh stays
                        GameMeshFailed?.Invoke(e);
                    }
                }

                MeshAndPreviewContainer oldMesh = gameMesh;
                gameMesh = newMesh;
                oldMesh?.Preview.UnloadTextures(state);
                oldMesh?.Preview.Dispose();
                CopySectionStates();
            });
        }

        public void LoadGameMaterials(MeshMaterialCollection materials)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                using (App.AssetManager.ReadOriginals())
                {
                    gameMesh?.Preview.SetMaterials(state, materials);
                }
            });
        }

        private void CopySectionStates()
        {
            MeshAndPreviewContainer first = renderMeshes.FirstOrDefault();
            if (gameMesh == null || first == null)
            {
                return;
            }

            int lodId = 0;
            foreach (MeshRenderLod lod in first.Preview.LODs)
            {
                foreach (MeshRenderSection section in lod.Sections)
                {
                    MeshRenderSection gameSection = GetGameSection(lodId, section.MeshSection);
                    if (gameSection != null)
                    {
                        gameSection.IsVisible = section.IsVisible;
                        gameSection.IsSelected = section.IsSelected;
                    }
                }
                lodId++;
            }
        }

        // an import can change the order of the sections and leave some out
        private MeshRenderSection GetGameSection(int lodId, MeshSetSection meshSection)
        {
            MeshAndPreviewContainer game = gameMesh;
            if (game == null || lodId >= game.Mesh.Lods.Count)
            {
                return null;
            }

            // several sections can have the same name and material, then it goes by their order
            bool IsAlike(MeshRenderSection a) => a.MeshSection.Name == meshSection.Name && a.MeshSection.MaterialId == meshSection.MaterialId;
            List<MeshRenderSection> alike = game.Preview.GetLod(lodId).Sections.Where(IsAlike).ToList();
            if (alike.Count == 0)
            {
                return game.Preview.GetLod(lodId).Sections.FirstOrDefault((MeshRenderSection a) => a.MeshSection.Name == meshSection.Name);
            }

            int index = renderMeshes[0].Preview.GetLod(lodId).Sections.Where(IsAlike).ToList().FindIndex((MeshRenderSection a) => a.MeshSection == meshSection);
            return index < 0 ? alike[0] : index < alike.Count ? alike[index] : null;
        }

        public int AddLight(LightRenderType type, Matrix transform, Vector3 color, float intensity, float attenuationRadius, float sphereRadius)
        {
            renderLights.Add(new LightRenderInstance()
            {
                Type = type,
                Transform = transform,
                Color = color,
                Intensity = intensity,
                AttenuationRadius = attenuationRadius,
                SphereRadius = sphereRadius,
                LightId = currentLightId
            });
            return currentLightId++;
        }

        public void ModifyLight(int lightId, Matrix transform, Vector3 color, float intensity, float attenuationRadius, float sphereRadius)
        {
            int idx = renderLights.FindIndex((LightRenderInstance inst) => inst.LightId == lightId);
            if (idx != -1)
            {
                renderLights[idx] = new LightRenderInstance()
                {
                    Type = renderLights[lightId].Type,
                    Transform = transform,
                    Color = color,
                    Intensity = intensity,
                    AttenuationRadius = attenuationRadius,
                    SphereRadius = sphereRadius,
                    LightId = renderLights[idx].LightId
                };
            }
        }

        public void RemoveMesh(int meshId)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                MeshAndPreviewContainer meshContainer = renderMeshes.Find((MeshAndPreviewContainer a) => a.MeshId == meshId);
                if (meshContainer != null)
                {
                    meshContainer.Preview.Dispose();
                    renderMeshes.Remove(meshContainer);
                }
            });
        }

        public void RemoveLight(int lightId)
        {
            int idx = renderLights.FindIndex((LightRenderInstance inst) => inst.LightId == lightId);
            if (idx != -1)
            {
                renderLights.RemoveAt(idx);
            }
        }

        public void ClearMeshes(bool clearAll = false)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                // [Editor fix] empty when the first mesh could not be shown
                if (renderMeshes.Count == 0)
                {
                    return;
                }

                // [Editor fix] a new list, because this can be stopped halfway and run again
                List<MeshAndPreviewContainer> oldMeshes = renderMeshes;
                renderMeshes = oldMeshes.GetRange(0, clearAll ? 0 : 1);
                foreach (MeshAndPreviewContainer mesh in oldMeshes.GetRange(renderMeshes.Count, oldMeshes.Count - renderMeshes.Count))
                {
                    mesh.Preview.Dispose();
                }
            });

            if (clearAll)
            {
                currentMeshId = 0;
            }
        }

        public void ClearLights()
        {
            renderLights.Clear();
        }

        public void LoadMaterials(int meshId, MeshMaterialCollection inMaterials)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                MeshAndPreviewContainer meshContainer = renderMeshes.Find((MeshAndPreviewContainer a) => a.MeshId == meshId);
                meshContainer?.Preview.SetMaterials(RenderCreateState, inMaterials);
            });
        }

        public void SetTransform(int meshId, Matrix transform)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                MeshAndPreviewContainer meshContainer = renderMeshes.Find((MeshAndPreviewContainer a) => a.MeshId == meshId);
                if (meshContainer != null)
                {
                    meshContainer.Transform = transform;
                }
            });
        }

        public void SetMeshSectionSelected(int meshId, int lodId, MeshSetSection meshSection, bool newSelected)
        {
            MeshRenderSection section = GetSection(meshId, lodId, meshSection);
            if (section != null)
            {
                section.IsSelected = newSelected;
            }
            if (meshId == 0 && GetGameSection(lodId, meshSection) is MeshRenderSection gameSection)
            {
                gameSection.IsSelected = newSelected;
            }
        }

        public void SetMeshSectionVisible(int meshId, int lodId, MeshSetSection meshSection, bool newVisible)
        {
            MeshRenderSection section = GetSection(meshId, lodId, meshSection);
            if (section != null)
            {
                section.IsVisible = newVisible;
            }
            if (meshId == 0 && GetGameSection(lodId, meshSection) is MeshRenderSection gameSection)
            {
                gameSection.IsVisible = newVisible;
            }
        }

        // [Editor fix] null when the preview has no such mesh, or left that section out
        private MeshRenderSection GetSection(int meshId, int lodId, MeshSetSection meshSection)
        {
            return renderMeshes.Find((MeshAndPreviewContainer a) => a.MeshId == meshId)?.Preview.GetLod(lodId).Sections.FirstOrDefault((MeshRenderSection a) => a.MeshSection == meshSection);
        }

        public void SetDistantLightProbeTexture(EbxAssetEntry entry)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                DistantLightProbe = (entry != null)
                    ? state.TextureLibrary.LoadTextureAsset(entry.Guid, true)
                    : null;
            });
        }

        public void SetLookupTableTexture(EbxAssetEntry entry)
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                LookupTable = (entry != null)
                    ? state.TextureLibrary.LoadTextureAsset(entry.Guid)
                    : null;
            });
        }

        public void SetAnimation(MeshRenderAnim inAnim)
        {
            anim = inAnim;
        }

        public void SetTexture(string name, string paramName, EbxAssetEntry texture)
        {
            //if (!meshes.ContainsKey(name))
            //    return;

            //MeshSet mesh = meshes[name].Mesh;
            //for (int i = 0; i < mesh.Lods[0].Sections.Count; i++)
            //    SetTexture(name, i, paramName, texture);
        }

        public void SetTexture(string name, int sectionId, string paramName, EbxAssetEntry texture, int uvChannel = 0)
        {
            //if (!meshes.ContainsKey(name))
            //    return;

            //MeshRenderMesh preview = meshes[name].Preview;
            //if (preview == null)
            //{
            //    MeshAndPreviewContainer mesh = meshes[name];
            //    mesh.PreviewLoaded += (o, e) => { SetTexture(name, sectionId, paramName, texture, uvChannel); };
            //    return;
            //}

            //MeshRenderLod lod = preview.GetLod(0);
            //if (lod.GetFallbackSection(sectionId) == null)
            //    return;

            //MeshSetPreviewSection section = lod.GetFallbackSection(sectionId);
            //ShaderResourceView srv = null;

            //if (paramName == "base")
            //{
            //    srv = section.DiffuseTexture;
            //    section.DiffuseTexture = LoadTextureAsset(texture.Guid);
            //}
            //else if (paramName == "normal")
            //{
            //    srv = section.NormTexture;
            //    section.NormTexture = LoadTextureAsset(texture.Guid);
            //}
            //else if (paramName == "coeff")
            //{
            //    srv = section.MaskTexture;
            //    section.MaskTexture = LoadTextureAsset(texture.Guid);
            //}

            //if (uvChannel != 0)
            //    section.CustomParam3 = 1;

            //if (srv != null)
            //    UnloadTexture(srv);
        }

        // [Fork] 1 is the speed that fits the size of the model
        private float cameraSpeed = 1;
        public float CameraSpeed
        {
            get => cameraSpeed;
            set
            {
                cameraSpeed = value;
                camera?.SetMoveScaler(value);
            }
        }
        public Action<int> CameraSpeedAsked { get; set; }

        public override void CreateBuffers()
        {
            if (camera == null)
            {
                camera = new DXUT.FirstPersonCamera { ModelBounds = CalcWorldBoundingBox, SpeedAsked = steps => CameraSpeedAsked?.Invoke(steps) };
                camera.SetMoveScaler(cameraSpeed);
                camera.SetViewParams(new Vector3(0, 1.5f, 4.0f), new Vector3(0, 0, 0));
            }

            base.CreateBuffers();
        }

        public override void DisposeBuffers()
        {
            foreach (MeshAndPreviewContainer mesh in renderMeshes)
            {
                mesh.Preview?.Dispose();
            }
            renderMeshes.Clear();
            gameMesh?.Preview.Dispose();
            gameMesh = null;

            base.DisposeBuffers();
        }

        public override void Closed()
        {
            base.Closed();
        }

        public override void Update(double timestep)
        {
            base.Update(timestep);

            if (anim != null)
            {
                anim.Update(timestep);
                foreach (MeshAndPreviewContainer mesh in AllMeshes())
                {
                    foreach (MeshRenderSection section in mesh.Preview.GetLod(CurrentLOD).Sections)
                    {
                        anim.UpdateSkeleton(section.Skeleton);
                    }
                }
            }
        }

        bool oneTimeAction = true;
        public override void Render()
        {
            while (renderTasks.TryPeek(out RenderAction renderTask))
            {
                try
                {
                    renderTask.Invoke(RenderCreateState);
                }
                // [Editor fix] a task stopped by leaving the tab stays in the queue, so the mesh still loads on return
                catch (Exception e) when (!(e.GetBaseException() is ThreadAbortException))
                {
                    renderTasks.TryDequeue(out _);
                    throw;
                }
                renderTasks.TryDequeue(out _);
            }

            // @hack
            if (renderMeshes.Count > 0 && oneTimeAction)
            {
                CenterView();
                oneTimeAction = false;
            }

            base.Render();
        }

        public override List<MeshRenderInstance> CollectMeshInstances()
        {
            List<MeshRenderInstance> instances = new List<MeshRenderInstance>();
            foreach (MeshAndPreviewContainer mesh in AllMeshes())
            {
                MeshRenderLod lod = mesh.Preview.GetLod(CurrentLOD);
                MeshRenderInstance inst = new MeshRenderInstance()
                {
                    RenderMesh = lod,
                    Transform = mesh.Transform,
                    Side = mesh == gameMesh ? SplitSide.Left : mesh.MeshId == 0 && gameMesh != null ? SplitSide.Right : SplitSide.Both
                };
                instances.Add(inst);
            }
            return instances;
        }

        private IEnumerable<MeshAndPreviewContainer> AllMeshes()
        {
            MeshAndPreviewContainer game = gameMesh;
            return game == null ? renderMeshes : renderMeshes.Concat(new[] { game });
        }

        public override List<LightRenderInstance> CollectLightInstances()
        {
            return renderLights;
        }

        public override void CharTyped(char ch)
        {
            base.CharTyped(ch);
            if (ch == 'f' || ch == 'F')
            {
                FitView();
            }
        }

        // [Fork] F as in the Unreal Editor: the whole model, from the side you look at. Home goes back to the first view
        public void FitView()
        {
            renderTasks.Enqueue((RenderCreateState state) =>
            {
                if (renderMeshes.Count > 0 && camera is DXUT.FirstPersonCamera fpCamera)
                {
                    fpCamera.Fit(CalcWorldBoundingBox());
                }
                else if (renderMeshes.Count > 0)
                {
                    CenterView();
                }
            });
        }

        public void CenterView()
        {
            BoundingBox aabb = CalcWorldBoundingBox();
            if (camera is DXUT.ModelViewerCamera mvCamera)
            {
                mvCamera.Reset();
                mvCamera.SetLookAtPt(aabb.Minimum + (aabb.Maximum - aabb.Minimum) * 0.5f);
                mvCamera.SetEyePt(aabb.Minimum + (aabb.Maximum - aabb.Minimum) * 0.5f + Vector3.UnitY);
                mvCamera.SetRadius((aabb.Maximum - aabb.Minimum).Length() * 1.0f);
            }
            else if (camera is DXUT.FirstPersonCamera fpCamera)
            {
                Vector3 center = aabb.Minimum + (aabb.Maximum - aabb.Minimum) * 0.5f;
                Vector3 offset = center + new Vector3(0, Math.Abs(aabb.Maximum.Y - aabb.Minimum.Y) / 1.25f, (aabb.Maximum - aabb.Minimum).Length() * 0.9f);
                if (offset.Y < 0.5f)
                {
                    offset.Y = 0.5f;
                }

                fpCamera.SetViewParams(offset, center);
            }
        }

        protected override BoundingBox CalcWorldBoundingBox()
        {
            BoundingBox aabb = new BoundingBox();
            int i = 0;

            foreach (MeshAndPreviewContainer mesh in AllMeshes())
            {
                BoundingBox bb = mesh.Preview.Bounds;
                bb.Minimum = (bb.Minimum + mesh.Transform.TranslationVector) * new Vector3(-1, 1, 1);
                bb.Maximum = (bb.Maximum + mesh.Transform.TranslationVector) * new Vector3(-1, 1, 1);

                float tmp = bb.Minimum.X;
                bb.Minimum.X = bb.Maximum.X;
                bb.Maximum.X = tmp;

                if (i++ == 0)
                {
                    aabb = bb;
                }
                else
                {
                    aabb = BoundingBox.Merge(aabb, bb);
                }
            }

            return aabb;
        }
    }
}
