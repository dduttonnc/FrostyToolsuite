using AtlasTexturePlugin;
using DuplicationPlugin.Windows;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Managers;
using Frosty.Core.Viewport;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using FrostySdk.Resources;
using MeshSetPlugin.Resources;
//using SoundEditorPlugin.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace DuplicationPlugin
{
    public class TextureBaseExtension : DuplicateAssetExtension
    {
        public override string AssetType => "TextureBaseAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newTextureAsset = newAsset.RootObject;

            // Get the original asset root object data
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            dynamic textureAsset = asset.RootObject;

            // Get the original chunk and res entries
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(textureAsset.Resource);
            Texture texture = App.AssetManager.GetResAs<Texture>(resEntry);
            ChunkAssetEntry chunkEntry = App.AssetManager.GetChunkEntry(texture.ChunkId);

            // Duplicate the res
            ResAssetEntry newResEntry = DuplicateRes(resEntry, newName, ResourceType.Texture);
            Texture newTexture = App.AssetManager.GetResAs<Texture>(newResEntry);
            newTextureAsset.Resource = newResEntry.ResRid;

            // Duplicate the chunk
            ChunkAssetEntry newChunkEntry = DuplicateChunk(chunkEntry, (texture.Flags.HasFlag(TextureFlags.OnDemandLoaded) || texture.Type != TextureType.TT_2d) ? null : texture);
            newTexture.ChunkId = newChunkEntry.Id;

            // Link the newly duplicates ebx, chunk, and res entries together
            newResEntry.LinkAsset(newChunkEntry);
            newEntry.LinkAsset(newResEntry);

            // Modify the newly duplicates ebx, chunk, and res
            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);
            App.AssetManager.ModifyRes(newResEntry.Name, newTexture);

            return newEntry;
        }
    }

    public class AtlasTextureExtension : DuplicateAssetExtension
    {
        public override string AssetType => "AtlasTextureAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // Duplicate the res
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(newRoot.Resource);
            ResAssetEntry newResEntry = DuplicateRes(resEntry, newEntry.Name, ResourceType.AtlasTexture);

            // Update the res
            AtlasTexture atlasTexture = App.AssetManager.GetResAs<AtlasTexture>(newResEntry);
            ChunkAssetEntry newChunkEntry = DuplicateChunk(App.AssetManager.GetChunkEntry(atlasTexture.ChunkId));
            atlasTexture.SetData(atlasTexture.Width, atlasTexture.Height, newChunkEntry.Id, App.AssetManager);
            atlasTexture.SetNameHash((uint)Utils.HashString($"Output/Win32/{newResEntry.Name}.res", true));

            newResEntry.LinkAsset(newChunkEntry);

            // Update the ebx
            newRoot.Resource = newResEntry.ResRid;
            newEntry.LinkAsset(newResEntry);

            App.AssetManager.ModifyRes(newResEntry.Name, atlasTexture);
            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }
    }

    public class MeshExtension : DuplicateAssetExtension
    {
        public override string AssetType => "MeshAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Meshes always have lowercase names
            newName = newName.ToLower();

            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // Duplicate the res
            ResAssetEntry oldResEntry = App.AssetManager.GetResEntry(newRoot.MeshSetResource);
            ResAssetEntry newResEntry = DuplicateRes(oldResEntry, newName, ResourceType.MeshSet);

            // Update new meshset
            MeshSet newMeshSet = App.AssetManager.GetResAs<MeshSet>(newResEntry);
            newMeshSet.FullName = newResEntry.Name;

            // Duplicate the lod chunks
            foreach (var lod in newMeshSet.Lods)
            {
                lod.Name = newResEntry.Name;
                if (lod.ChunkId != Guid.Empty)
                {
                    ChunkAssetEntry lodChunk = App.AssetManager.GetChunkEntry(lod.ChunkId);
                    ChunkAssetEntry newChunkEntry = DuplicateChunk(lodChunk);
                    lod.ChunkId = newChunkEntry.Id;
                    newResEntry.LinkAsset(newChunkEntry);
                }
            }

            // Update the ebx
            newRoot.MeshSetResource = newResEntry.ResRid;
            newRoot.NameHash = (uint)Utils.HashString(newName);
            newEntry.LinkAsset(newResEntry);

            if (ProfilesLibrary.IsLoaded(ProfileVersion.StarWarsBattlefrontII))
            {
                // Load in texture parameters
                if (!entry.IsDirectlyModified)
                {
                    MeshVariationDb.LoadModifiedVariations();
                    MeshVariationDb.KeepOriginal(entry.Guid);
                    MeshVariation mvdbVariation = MeshVariationDb.GetVariations(entry.Guid).Variations[0];
                    for (int i = 0; i < newRoot.Materials.Count; i++)
                    {
                        dynamic material = newRoot.Materials[i].Internal;
                        if (material.Shader.TextureParameters.Count == 0)
                        {
                            dynamic textureParams = mvdbVariation.Materials[i].TextureParameters;
                            foreach (dynamic param in textureParams)
                                material.Shader.TextureParameters.Add(param);
                        }
                    }
                }

                // Duplicate the sbd
                ResAssetEntry oldShaderBlock = App.AssetManager.GetResEntry(entry.Name.ToLower() + "_mesh/blocks");
                ResAssetEntry newShaderBlock = DuplicateRes(oldShaderBlock, newResEntry.Name + "_mesh/blocks", ResourceType.ShaderBlockDepot);
                ShaderBlockDepot newShaderBlockDepot = App.AssetManager.GetResAs<ShaderBlockDepot>(newShaderBlock);

                // TODO: hacky way to generate unique hashes
                for (int i = 0; i < newShaderBlockDepot.ResourceCount; i++)
                {
                    ShaderBlockResource res = newShaderBlockDepot.GetResource(i);
                    res.ChangeHash(newMeshSet.NameHash);
                }

                // Change the references in the sbd
                for (int lod = 0; lod < newMeshSet.Lods.Count; lod++)
                {
                    ShaderBlockEntry sbEntry = newShaderBlockDepot.GetSectionEntry(lod);
                    ShaderBlockMeshVariationEntry sbMvEntry = newShaderBlockDepot.GetResource(sbEntry.Index + 1) as ShaderBlockMeshVariationEntry;

                    // calculate new entry hash
                    sbEntry.SetHash(newMeshSet.NameHash, 0, lod);
                    sbMvEntry.SetHash(newMeshSet.NameHash, 0, lod);

                    // Update the mesh guid
                    for (int section = 0; section < newMeshSet.Lods[lod].Sections.Count; section++)
                    {
                        MeshParamDbBlock mesh = sbEntry.GetMeshParams(section);
                        mesh.MeshAssetGuid = newAsset.RootInstanceGuid;
                    }
                }

                App.AssetManager.ModifyRes(newShaderBlock.Name, newShaderBlockDepot);

                newResEntry.LinkAsset(newShaderBlock);
            }

            App.AssetManager.ModifyRes(newResEntry.Name, newMeshSet);
            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }
    }

    public class ClothWrappingExtension : DuplicateAssetExtension
    {
        public override string AssetType => "ClothWrappingAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // Duplicate the res
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(newRoot.ClothWrappingAssetResource);
            ResAssetEntry newResEntry = DuplicateRes(resEntry, newEntry.Name, ResourceType.EAClothEntityData);

            // Update the ebx
            newRoot.ClothWrappingAssetResource = newResEntry.ResRid;
            newEntry.LinkAsset(newResEntry);

            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }
    }

    public class ClothExtension : DuplicateAssetExtension
    {
        public override string AssetType => "ClothAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            object newRoot = newAsset.RootObject;

            // [Editor fix] DAI and other older games call the res field HavokClothResource
            PropertyInfo resField = newRoot.GetType().GetProperty("ClothAssetResource") ?? newRoot.GetType().GetProperty("HavokClothResource");
            ResAssetEntry resEntry = resField != null ? App.AssetManager.GetResEntry((ResourceRef)resField.GetValue(newRoot)) : null;
            if (resEntry != null)
            {
                // Duplicate the res
                ResourceType resType = resField.Name == "ClothAssetResource" ? ResourceType.EAClothAssetData : (ResourceType)resEntry.ResType;
                ResAssetEntry newResEntry = DuplicateRes(resEntry, newEntry.Name, resType);

                // Update the ebx
                resField.SetValue(newRoot, (ResourceRef)newResEntry.ResRid);
                newEntry.LinkAsset(newResEntry);
            }

            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }
    }

    // J-Lyt | Duplicate ClothColliderSetAsset
    public class ClothColliderSetExtension : DuplicateAssetExtension
    {
        public override string AssetType => "ClothColliderSetAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // Duplicate the res
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(newRoot.ClothColliderSetAssetResource);
            ResAssetEntry newResEntry = DuplicateRes(resEntry, newEntry.Name, ResourceType.ClothColliderSetAssetData);

            // Update the ebx
            newRoot.ClothColliderSetAssetResource = newResEntry.ResRid;
            newEntry.LinkAsset(newResEntry);

            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }
    }

    public class ObjectVariationExtension : DuplicateAssetExtension
    {
        public override string AssetType => "ObjectVariation";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            if (ProfilesLibrary.DataVersion != (int)ProfileVersion.StarWarsBattlefrontII)
            {
                return base.DuplicateAsset(entry, newName, createNew, newType);
            }

            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // Get namehash needed for the sbd
            uint nameHash = newRoot.NameHash;

            foreach (var mv in MeshVariationDb.FindVariations(nameHash))
            {
                // Get meshSet
                EbxAssetEntry meshEntry = App.AssetManager.GetEbxEntry(mv.MeshGuid);
                EbxAsset meshAsset = App.AssetManager.GetEbx(meshEntry);
                dynamic meshRoot = meshAsset.RootObject;
                ResAssetEntry meshRes = App.AssetManager.GetResEntry(meshRoot.MeshSetResource);
                MeshSet meshSet = App.AssetManager.GetResAs<MeshSet>(meshRes);

                // Load in texture parameters
                if (!entry.IsDirectlyModified)
                {
                    foreach (dynamic rootMaterial in newAsset.RootObjects)
                    {
                        Type objType = rootMaterial.GetType();
                        if (TypeLibrary.IsSubClassOf(objType, "MeshMaterialVariation"))
                        {

                            if (rootMaterial.Shader.TextureParameters.Count == 0)
                            {
                                AssetClassGuid guid = rootMaterial.GetInstanceGuid();
                                MeshVariationMaterial mm = null;

                                foreach (MeshVariationMaterial mvm in mv.Materials)
                                {
                                    if (mvm.MaterialVariationClassGuid == guid.ExportedGuid)
                                    {
                                        mm = mvm;
                                        break;
                                    }
                                }

                                if (mm != null)
                                {
                                    dynamic texParams = mm.TextureParameters;
                                    foreach (dynamic param in texParams)
                                        rootMaterial.Shader.TextureParameters.Add(param);
                                }
                            }
                        }
                    }
                }

                // Dupe sbd
                ResAssetEntry resEntry = App.AssetManager.GetResEntry(entry.Name.ToLower() + "/" + meshEntry.Filename + "_" + (uint)Utils.HashString(meshEntry.Name, true) + "/shaderblocks_variation/blocks");
                ResAssetEntry newResEntry = DuplicateRes(resEntry, newName.ToLower() + "/" + meshEntry.Filename + "_" + (uint)Utils.HashString(meshEntry.Name, true) + "/shaderblocks_variation/blocks", ResourceType.ShaderBlockDepot);
                ShaderBlockDepot newShaderBlockDepot = App.AssetManager.GetResAs<ShaderBlockDepot>(newResEntry);

                // change namehash so the sbd hash can be calculated corretcly
                nameHash = (uint)Utils.HashString(newName, true);
                newRoot.NameHash = nameHash;

                for (int i = 0; i < newShaderBlockDepot.ResourceCount; i++)
                {
                    ShaderBlockResource res = newShaderBlockDepot.GetResource(i);
                    if (!(res is MeshParamDbBlock))
                        res.ChangeHash(nameHash);
                }

                // Change the references in the sbd
                for (int lod = 0; lod < meshSet.Lods.Count; lod++)
                {
                    ShaderBlockEntry sbEntry = newShaderBlockDepot.GetSectionEntry(lod);
                    ShaderBlockMeshVariationEntry sbMvEntry = newShaderBlockDepot.GetResource(sbEntry.Index + 1) as ShaderBlockMeshVariationEntry;

                    sbEntry.SetHash(meshSet.NameHash, nameHash, lod);
                    sbMvEntry.SetHash(meshSet.NameHash, nameHash, lod);
                }

                App.AssetManager.ModifyRes(newResEntry.Name, newShaderBlockDepot);
                newEntry.LinkAsset(newResEntry);
                App.AssetManager.ModifyEbx(newName, newAsset);

                break;
            }

            return newEntry;
        }
    }

    public class SvgImageExtension : DuplicateAssetExtension
    {
        public override string AssetType => "SvgImage";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // Duplicate the res
            ResAssetEntry resEntry = App.AssetManager.GetResEntry(newRoot.Resource);
            ResAssetEntry newResEntry = DuplicateRes(resEntry, newEntry.Name, ResourceType.SvgImage);

            // Update the ebx
            newRoot.Resource = newResEntry.ResRid;
            newEntry.LinkAsset(newResEntry);

            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }
    }

    public class SoundDataExtension : DuplicateAssetExtension
    {
        public override string AssetType => "SoundDataAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // Duplicate the chunks
            foreach (dynamic chunk in newRoot.Chunks)
            {
                // [Editor fix] the chunks of a language that isn't installed are missing
                ChunkAssetEntry soundChunk = App.AssetManager.GetChunkEntry(chunk.ChunkId);
                if (soundChunk == null)
                    continue;

                ChunkAssetEntry newChunkEntry = DuplicateChunk(soundChunk);

                chunk.ChunkId = newChunkEntry.Id;
                newEntry.LinkAsset(newChunkEntry);
            }

            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }
    }

    //public class NewWaveExtension : DuplicateAssetExtension
    //{
    //    public override string AssetType => "NewWaveAsset";

    //    public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
    //    {
    //        // Duplicate the ebx
    //        EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);
    //        EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
    //        dynamic newRoot = newAsset.RootObject;

    //        //Duplicate res
    //        ResAssetEntry resEntry = App.AssetManager.GetResEntry(entry.Name.ToLower());
    //        ResAssetEntry newRes = DuplicateRes(resEntry, newName.ToLower(), ResourceType.NewWaveResource);
    //        NewWaveResource newWave = App.AssetManager.GetResAs<NewWaveResource>(newRes);

    //        // Duplicate the chunks
    //        for (int i = 0; i < newRoot.Chunks.Count; i++)
    //        {
    //            ChunkAssetEntry soundChunk = App.AssetManager.GetChunkEntry(newRoot.Chunks[i].ChunkId);
    //            Guid chunkId = DuplicateChunk(soundChunk);

    //            newRoot.Chunks[i].ChunkId = chunkId;
    //            newWave.Chunks[i].ChunkId = chunkId;
    //        }

    //        App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

    //        return newEntry;
    //    }
    //}

    public class BlueprintBundleExtension : DuplicateAssetExtension
    {
        public override string AssetType => "BlueprintBundle";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // BlueprintBundles always have lower case names
            newName = newName.ToLower();

            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);

            // Add new bundle
            BundleEntry newBundle = App.AssetManager.AddBundle("win32/" + newName, BundleType.BlueprintBundle, 0);

            newEntry.AddedBundles.Clear();
            newEntry.AddedBundles.Add(App.AssetManager.GetBundleId(newBundle));

            newBundle.Blueprint = newEntry;

            return newEntry;
        }
    }

    // [Editor fix] the next two are from the Frosty 1.0.6.3 Duplication plugin
    public class SubWorldDataExtension : DuplicateAssetExtension
    {
        public override string AssetType => "SubWorldData";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            // Duplicate the ebx
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);

            // Add new bundle, in the superbundle of the original
            int superBundleId = 0;
            foreach (int bundleId in entry.EnumerateBundles())
            {
                superBundleId = App.AssetManager.GetBundleEntry(bundleId).SuperBundleId;
                break;
            }
            BundleEntry newBundle = App.AssetManager.AddBundle("win32/" + newName.ToLower(), BundleType.SubLevel, superBundleId);

            newEntry.AddedBundles.Clear();
            newEntry.AddedBundles.Add(App.AssetManager.GetBundleId(newBundle));

            newBundle.Blueprint = newEntry;

            return newEntry;
        }
    }

    public class PathfindingExtension : DuplicateAssetExtension
    {
        public override string AssetType => "PathfindingBlobAsset";

        public override EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            EbxAssetEntry newEntry = base.DuplicateAsset(entry, newName, createNew, newType);

            EbxAsset newAsset = App.AssetManager.GetEbx(newEntry);
            dynamic newRoot = newAsset.RootObject;

            // [Editor fix] DAI and other older games keep a list of blobs (Blobs) instead of one
            if (((object)newRoot).GetType().GetProperty("Blob") != null)
            {
                DuplicateBlob(newEntry, (object)newRoot.Blob);
            }
            else if (((object)newRoot).GetType().GetProperty("Blobs") != null)
            {
                foreach (dynamic blob in newRoot.Blobs)
                    DuplicateBlob(newEntry, (object)blob);
            }

            App.AssetManager.ModifyEbx(newEntry.Name, newAsset);

            return newEntry;
        }

        private void DuplicateBlob(EbxAssetEntry newEntry, dynamic blob)
        {
            ChunkAssetEntry pathfindingChunk = App.AssetManager.GetChunkEntry(blob.BlobId);
            if (pathfindingChunk != null)
            {
                ChunkAssetEntry newPathfindingChunk = DuplicateChunk(pathfindingChunk);
                blob.BlobId = newPathfindingChunk.Id;
                newEntry.LinkAsset(newPathfindingChunk);
            }
        }
    }

    public class DuplicateAssetExtension
    {
        public virtual string AssetType => null;
        public static bool dupeResult;

        public virtual EbxAssetEntry DuplicateAsset(EbxAssetEntry entry, string newName, bool createNew, Type newType)
        {
            EbxAsset asset = App.AssetManager.GetEbx(entry);
            EbxAsset newAsset = null;
            dupeResult = false;

            if (createNew)
            {
                newAsset = new EbxAsset(TypeLibrary.CreateObject(newType.Name));
            }
            else
            {
                using (EbxBaseWriter writer = EbxBaseWriter.CreateWriter(new MemoryStream(), EbxWriteFlags.DoNotSort))
                {
                    writer.WriteAsset(asset, App.AssetManager.GetAsset(entry));
                    byte[] buf = writer.ToByteArray();
                    using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(buf), App.FileSystemManager))
                        newAsset = reader.ReadAsset<EbxAsset>();
                }
            }

            byte[] random = new byte[16];
            RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider();
            while (true)
            {
                rng.GetBytes(random);

                if (App.AssetManager.GetEbxEntry(new Guid(random)) == null)
                {
                    break;
                }
                else
                {
                    App.Logger.Log("Randomised onto old guid: " + random.ToString());
                }
            }
            newAsset.SetFileGuid(new Guid(random));

            dynamic obj = newAsset.RootObject;
            obj.Name = newName;

            AssetClassGuid guid = new AssetClassGuid(Utils.GenerateDeterministicGuid(newAsset.Objects, (Type)obj.GetType(), newAsset.FileGuid), -1);
            obj.SetInstanceGuid(guid);

            EbxAssetEntry newEntry = App.AssetManager.AddEbx(newName, newAsset);

            MessageBoxResult result = FrostyMessageBox.Show("Add the duplicated asset to the bundles of the original asset?", "Duplicate", MessageBoxButton.YesNo);
            if (result == MessageBoxResult.Yes)
            {
                newEntry.AddedBundles.AddRange(entry.EnumerateBundles());
                dupeResult = true;
            }
            
            newEntry.ModifiedEntry.DependentAssets.AddRange(newAsset.Dependencies);

            return newEntry;
        }

        public static ChunkAssetEntry DuplicateChunk(ChunkAssetEntry entry, Texture texture = null)
        {
            Stream data = entry != null ? App.AssetManager.GetChunk(entry) : null;
            if (data == null)
                throw new FileNotFoundException("a chunk of the original was not found");

            byte[] random = new byte[16];
            RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider();
            while (true)
            {
                rng.GetBytes(random);

                random[15] |= 1;

                if (App.AssetManager.GetChunkEntry(new Guid(random)) == null)
                {
                    break;
                }
                else
                {
                    App.Logger.Log("Randomised onto old guid: " + random.ToString());
                }
            }
            Guid newGuid;
            using (NativeReader reader = new NativeReader(data))
            {
                if (dupeResult == true)
                {
                    newGuid = App.AssetManager.AddChunk(reader.ReadToEnd(), new Guid(random), texture, entry.EnumerateBundles().ToArray());
                }
                else
                {
                    newGuid = App.AssetManager.AddChunk(reader.ReadToEnd(), new Guid(random), texture);
                }
            }

            ChunkAssetEntry newEntry = App.AssetManager.GetChunkEntry(newGuid);
            foreach (int sbId in entry.SuperBundles)
            {
                newEntry.AddToSuperBundle(sbId);
            }

            App.Logger.Log(string.Format("Duped chunk {0} to {1}", entry.Name, newGuid));
            return newEntry;
        }
        public static ResAssetEntry DuplicateRes(ResAssetEntry entry, string name, ResourceType resType)
        {
            if (App.AssetManager.GetResEntry(name) == null)
            {
                Stream data = entry != null ? App.AssetManager.GetRes(entry) : null;
                if (data == null)
                    throw new FileNotFoundException("no res to copy was found for " + name);

                ResAssetEntry newEntry;
                using (NativeReader reader = new NativeReader(data))
                {
                    if (dupeResult == true)
                    {
                        newEntry = App.AssetManager.AddRes(name, resType, entry.CurrentMeta, reader.ReadToEnd(), entry.EnumerateBundles().ToArray());
                    }
                    else
                    {
                        newEntry = App.AssetManager.AddRes(name, resType, entry.CurrentMeta, reader.ReadToEnd());
                    }  
                }

                App.Logger.Log(string.Format("Duped res {0} to {1}", entry.Name, newEntry.Name));
                return newEntry;
            }
            else
            {
                throw new InvalidOperationException("there is already a res named " + name);
            }
        }
    }

    public class DuplicateContextMenuItem : DataExplorerContextMenuExtension
    {
        private Dictionary<string, DuplicateAssetExtension> extensions = new Dictionary<string, DuplicateAssetExtension>();

        public DuplicateContextMenuItem()
        {
            foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
            {
                if (type.IsSubclassOf(typeof(DuplicateAssetExtension)))
                {
                    var extension = (DuplicateAssetExtension)Activator.CreateInstance(type);
                    extensions.Add(extension.AssetType, extension);
                }
            }
            extensions.Add("null", new DuplicateAssetExtension());
        }

        public override string ContextItemName => "Duplicate";

        public override ImageSource Icon => new ImageSourceConverter().ConvertFromString("pack://application:,,,/FrostyEditor;component/Images/Add.png") as ImageSource;

        public override RelayCommand ContextItemClicked => new RelayCommand((o) =>
        {
            EbxAssetEntry entry = App.SelectedAsset as EbxAssetEntry;
            if (entry != null && entry.IsLocked)
            {
                FrostyMessageBox.Show(entry.Filename + " can't be duplicated: it is locked, as it holds a mod's edit this Editor can't read." + (entry.IsAdded ? "" : "\n\nRevert it to duplicate the game's version."), "Universal Frosty Editor");
                return;
            }

            EbxAsset asset = App.AssetManager.GetEbx(entry);
            EbxAsset newAsset = null;

            DuplicateAssetWindow win = new DuplicateAssetWindow(entry);
            if (win.ShowDialog() == false)
                return;

            string newName = win.SelectedPath + "/" + win.SelectedName;
            newName = newName.Trim('/');

            Type newType = win.SelectedType;
            FrostyTaskWindow.Show("Duplicating asset", "", (task) =>
            {
                if (!MeshVariationDb.IsLoaded)
                    MeshVariationDb.LoadVariations(task);

                HashSet<AssetEntry> oldEntries = new HashSet<AssetEntry>(EnumerateAdded());
                HashSet<BundleEntry> oldBundles = new HashSet<BundleEntry>(App.AssetManager.EnumerateBundles(modifiedOnly: true));

                try
                {
                    string key = "null";
                    foreach (string typekey in extensions.Keys)
                    {
                        // [Editor fix] a type picked with Change Type can lack the resource or chunks of the original's type
                        if (TypeLibrary.IsSubClassOf(entry.Type, typekey) && (newType == null || TypeLibrary.IsSubClassOf(newType, typekey)))
                        {
                            key = typekey;
                            break;
                        }
                    }

                    ProjectHistory.Name("Duplicate " + entry.Filename);
                    EbxAssetEntry newEntry = extensions[key].DuplicateAsset(entry, newName, newType != null, newType);
                    newAsset = App.AssetManager.GetEbx(newEntry);
                }
                catch (Exception e)
                {
                    RemoveNew(oldEntries, oldBundles);
                    DiagnosticLog.Detail("Duplicate error: " + e);
                    string reason = e.GetBaseException() is NullReferenceException ? "a part of the original could not be found" : e.GetBaseException().Message;
                    App.Logger.LogError("Could not duplicate {0} to {1}, nothing was added: {2}", entry.Name, newName, reason);
                }
            });

            if (newAsset != null)
            {
                App.EditorWindow.DataExplorer.ItemsSource = App.AssetManager.EnumerateEbx();
                App.EditorWindow.DataExplorer.SelectAsset(App.AssetManager.GetEbxEntry(newAsset.FileGuid));
            }
        });

        private static IEnumerable<AssetEntry> EnumerateAdded()
        {
            return App.AssetManager.EnumerateEbx().Cast<AssetEntry>()
                .Concat(App.AssetManager.EnumerateRes())
                .Concat(App.AssetManager.EnumerateChunks())
                .Where(e => e.IsAdded);
        }

        private static void RemoveNew(HashSet<AssetEntry> oldEntries, HashSet<BundleEntry> oldBundles)
        {
            foreach (AssetEntry entry in EnumerateAdded().Where(e => !oldEntries.Contains(e)).ToList())
            {
                // [Editor fix] a revert follows the links, and they can lead to assets that were there before
                entry.LinkedAssets.Clear();
                App.AssetManager.RevertAsset(entry);
            }

            foreach (BundleEntry bundle in App.AssetManager.EnumerateBundles(modifiedOnly: true).Where(b => !oldBundles.Contains(b)).ToList())
                App.AssetManager.RevertBundle(bundle);
        }
    }
}
