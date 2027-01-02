using Frosty.Core;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using MeshSetPlugin.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MeshSetPlugin
{
    // [DAV fix] the Mod Manager hands every modded mesh over here, so mods made before the Editor filled empty parts get it too
    internal static class EmptyPartModFill
    {
        private const string MeshEnd = "_mesh";
        private const string WrappingEnd = "_clothwrappingasset";

        public static MeshRepairService.Result Run(MeshRepairService.Request request)
        {
            EmptyPartFill.Result filled = EmptyPartFill.Run(request.Res, request.Meta, request.Chunk);
            MeshRepairService.Result result = new MeshRepairService.Result
            {
                LodChunks = filled.LodChunks,
                PartsFilled = filled.Filled,
                StartsCorrected = filled.Renumbered,
                LeftAlone = filled.Problem,
                StillEmpty = filled.Problem != null
            };
            if (filled.Res == null)
                return result;

            // cloth has an entry for every vertex, and explodes in game when the numbers differ
            string problem;
            try
            {
                problem = filled.Moved.Count == 0 ? null : FollowWithCloth(request, filled, result.Cloth);
            }
            catch (Exception e)
            {
                problem = $"its cloth can't be read ({e.Message})";
            }
            if (problem != null)
            {
                result.LeftAlone = problem;
                result.StillEmpty |= filled.Filled > 0;
                return result;
            }

            result.Res = filled.Res;
            result.Meta = filled.Meta;
            result.Chunks = filled.Chunks;
            return result;
        }

        private static string FollowWithCloth(MeshRepairService.Request request, EmptyPartFill.Result filled, Dictionary<ulong, byte[]> cloth)
        {
            List<ModFile> files = Files(request);
            string baseName = request.Name.EndsWith(MeshEnd, StringComparison.OrdinalIgnoreCase) ? request.Name.Substring(0, request.Name.Length - MeshEnd.Length) : null;
            Guid mesh = GuidOf(request, files, request.Name);

            // the blueprint's ClothEntityData names the mesh and its wrapping
            List<(Guid Mesh, Guid Wrapping)> users = files.Where(f => f.Links.Contains(mesh)).SelectMany(f => f.Users(request)).ToList();

            // every wrapping in the game is named after its mesh
            Guid namesake = baseName == null ? Guid.Empty : GuidOf(request, files, baseName + WrappingEnd);
            if (baseName != null && !files.Any(f => Same(f.Name, baseName)) && (filled.HasCloth || namesake != Guid.Empty))
                users.AddRange(Users(Read(request, baseName)));
            HashSet<Guid> wrappings = new HashSet<Guid>(users.Where(u => mesh != Guid.Empty && u.Mesh == mesh).Select(u => u.Wrapping));
            if (wrappings.Count == 0 && namesake != Guid.Empty)
                wrappings.Add(namesake);
            if (wrappings.Count == 0)
                return filled.HasCloth ? "its cloth can't be found" : null;

            foreach (Guid wrapping in wrappings)
            {
                string name = files.FirstOrDefault(f => f.Guid == wrapping)?.Name ?? request.Game?.GetEbxEntry(wrapping)?.Name;
                EbxAsset asset = name == null ? null : Read(request, name);
                if (asset == null)
                    return "its cloth can't be read";

                // a copied mesh whose blueprint still names the first mesh's wrapping would break that mesh's cloth
                List<(Guid Mesh, Guid Wrapping)> others = files.Where(f => f.Links.Contains(wrapping)).SelectMany(f => f.Users(request)).ToList();
                string first = name.EndsWith(WrappingEnd, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - WrappingEnd.Length) : null;
                if (first != null && !files.Any(f => Same(f.Name, first)))
                    others.AddRange(Users(Read(request, first)));
                if (others.Any(u => u.Wrapping == wrapping && u.Mesh != mesh))
                    return "its cloth is another mesh's too";

                ulong resRid = ((dynamic)asset.RootObject).ClothWrappingAssetResource;
                // a copied wrapping can still name the first one's res, which then belongs to two meshes
                bool gameCopy = request.Game?.GetEbxEntry(wrapping) == null && request.Game?.GetResEntry(resRid) != null;
                if (gameCopy || files.Any(f => f.Guid != wrapping && f.Res.Contains(resRid)))
                    return "its cloth is another mesh's too";

                byte[] was = request.ResByRid?.Invoke(resRid);
                byte[] now = was == null ? null : EmptyPartFill.FollowMoved(was, filled);
                if (now == null)
                    return was == null ? "no mod has its cloth" : "its cloth doesn't fit its vertices";
                cloth[resRid] = now;
            }
            return null;
        }

        private class ModFile
        {
            public string Name;
            public Guid Guid;
            public HashSet<Guid> Links;
            public HashSet<ulong> Res;
            private List<(Guid Mesh, Guid Wrapping)> m_users;

            public List<(Guid Mesh, Guid Wrapping)> Users(MeshRepairService.Request request) => m_users ?? (m_users = EmptyPartModFill.Users(Read(request, Name)).ToList());
        }

        private static readonly object s_cacheLock = new object();
        private static object s_session;
        private static List<ModFile> s_files;

        // every ebx of the mods with the files it links to, read once for all meshes of a run
        private static List<ModFile> Files(MeshRepairService.Request request)
        {
            lock (s_cacheLock)
            {
                if (request.Session != null && ReferenceEquals(s_session, request.Session))
                    return s_files;

                List<ModFile> files = new List<ModFile>();
                HashSet<ulong> resRids = new HashSet<ulong>(request.ResRids ?? new ulong[0]);
                foreach (string name in request.EbxNames ?? new string[0])
                {
                    try
                    {
                        byte[] data = request.Ebx(name);
                        if (data == null)
                            continue;
                        using (EbxReader reader = EbxReader.CreateReader(new MemoryStream(data), request.FileSystem))
                            files.Add(new ModFile { Name = name, Guid = reader.FileGuid, Links = new HashSet<Guid>(reader.Dependencies), Res = ResIn(data, resRids) });
                    }
                    catch (Exception e)
                    {
                        DiagnosticLog.Log($"Empty mesh parts: {name} could not be read ({e.Message})");
                    }
                }
                s_session = request.Session;
                return s_files = files;
            }
        }

        // an ebx stores a res link as the plain 8-byte id
        private static HashSet<ulong> ResIn(byte[] data, HashSet<ulong> resRids)
        {
            HashSet<ulong> found = new HashSet<ulong>();
            for (int i = 0; i + 8 <= data.Length; i += 4)
            {
                ulong value = BitConverter.ToUInt64(data, i);
                if (value != 0 && resRids.Contains(value))
                    found.Add(value);
            }
            return found;
        }

        private static Guid GuidOf(MeshRepairService.Request request, List<ModFile> files, string name)
        {
            return files.FirstOrDefault(f => Same(f.Name, name))?.Guid ?? request.Game?.GetEbxEntry(name)?.Guid ?? Guid.Empty;
        }

        // the mod's file, or the game's when no mod has it. Null when it can't be read
        private static EbxAsset Read(MeshRepairService.Request request, string name)
        {
            try
            {
                Guid ignored = Guid.Empty;
                EbxAsset asset = DepthCopyModRepair.FromMod(request, name, ref ignored);
                EbxAssetEntry entry = asset != null ? null : request.Game?.GetEbxEntry(name);
                return entry == null ? asset : request.Game.GetEbx(entry);
            }
            catch (Exception e)
            {
                DiagnosticLog.Log($"Empty mesh parts: {name} could not be read ({e.Message})");
                return null;
            }
        }

        private static IEnumerable<(Guid Mesh, Guid Wrapping)> Users(EbxAsset asset)
        {
            return asset == null ? Enumerable.Empty<(Guid, Guid)>() : asset.Objects.Select(o => (Mesh: External(o, "Mesh"), Wrapping: External(o, "ClothWrapping"))).Where(u => u.Wrapping != Guid.Empty);
        }

        private static Guid External(object obj, string property)
        {
            return obj?.GetType().GetProperty(property)?.GetValue(obj) is PointerRef pointer && pointer.Type == PointerRefType.External ? pointer.External.FileGuid : Guid.Empty;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
