using FrostySdk;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;

namespace Frosty.Core
{
    // [DAV fix] what the Mod Manager hands the mesh plugin, and what it gets back, when it repairs a mod's mesh.
    // It lives here because FrostyModSupport cannot reference the plugin
    public static class MeshRepairService
    {
        public class Request
        {
            public string Name;
            public byte[] Res;
            public byte[] Meta;

            /// <summary>The mod's whole data for one of the mesh's LOD chunks, or null when the mod does not hold it.</summary>
            public Func<Guid, byte[]> Chunk;

            /// <summary>The mod's own ebx by asset name, or null when the mod does not hold it.</summary>
            public Func<string, byte[]> Ebx;

            /// <summary>The names of all ebx the mods hold.</summary>
            public IEnumerable<string> EbxNames;

            /// <summary>The mods' own res by its resource id, or null when no mod holds it.</summary>
            public Func<ulong, byte[]> ResByRid;

            /// <summary>The resource ids of all res the mods hold.</summary>
            public IEnumerable<ulong> ResRids;

            /// <summary>The names of the mesh variation databases the mod holds.</summary>
            public IEnumerable<string> Databases;

            /// <summary>The game's own data, for the mesh's ebx and anything the mod leaves as it is.</summary>
            public AssetManager Game;

            /// <summary>The game's file system, which an ebx the mod holds is read with.</summary>
            public FileSystemManager FileSystem;

            /// <summary>Also fill depth copies that hold nothing, which a creator may have emptied on purpose.</summary>
            public bool RestoreEmptied;

            /// <summary>One object for every mesh of a run, so the repair reads the mod's databases only once.</summary>
            public object Session;
        }

        public class Result
        {
            public byte[] Res;
            public byte[] Meta;
            public Dictionary<Guid, byte[]> Chunks = new Dictionary<Guid, byte[]>();

            /// <summary>Why the mesh was left as it is, when nothing was repaired.</summary>
            public string LeftAlone;
            public int CopiesPerLod;
            public int SectionsAdded;

            /// <summary>All chunks the mesh uses, also when nothing changed.</summary>
            public List<Guid> LodChunks = new List<Guid>();

            /// <summary>The cloth that has to change along with the mesh, by resource id.</summary>
            public Dictionary<ulong, byte[]> Cloth = new Dictionary<ulong, byte[]>();
            public int PartsFilled;
            public int StartsCorrected;

            /// <summary>A part keeps no triangles, for the reason in LeftAlone.</summary>
            public bool StillEmpty;
        }
    }
}
