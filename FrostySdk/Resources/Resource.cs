using FrostySdk.IO;
using FrostySdk.Managers;
using System;
using System.IO;
using System.Reflection;
using FrostySdk.Managers.Entries;

namespace FrostySdk.Resources
{
    public class Resource
    {
        public ulong ResourceId => resRid;
        public byte[] ResourceMeta => resMeta;

        protected byte[] resMeta;
        protected ulong resRid;

        public Resource()
        {
        }

        public virtual void Read(NativeReader reader, AssetManager am, ResAssetEntry entry, ModifiedResource modifiedData)
        {
            // [Editor fix] saving a resource writes into this, and that changed the game's own copy, which a revert then read
            byte[] edited = entry.ModifiedEntry?.Data != null && (entry.IsAdded || am?.IsReadingOriginals != true) ? entry.ModifiedEntry.ResMeta : null;
            resMeta = (byte[])(edited ?? entry.ResMeta)?.Clone();
            resRid = entry.ResRid;

        }

        /// <summary>
        /// Saves the resource as a specialized ModifiedResource object
        /// </summary>
        public virtual ModifiedResource SaveModifiedResource() => null;

        /// <summary>
        /// Saves the resource as a byte array
        /// </summary>
        public virtual byte[] SaveBytes() => null;
    }

    public class ModifiedResource
    {
        public ModifiedResource()
        {
        }

        public byte[] Save()
        {
            using (NativeWriter writer = new NativeWriter(new MemoryStream()))
            {
                writer.WriteNullTerminatedString(GetType().AssemblyQualifiedName);
                using (NativeWriter subWriter = new NativeWriter(new MemoryStream()))
                {
                    SaveInternal(subWriter);
                    writer.Write(subWriter.ToByteArray());
                }

                return writer.ToByteArray();;
            }
        }

        public virtual void SaveInternal(NativeWriter writer)
        {
        }

        public static ModifiedResource Read(byte[] buffer)
        {
            using (NativeReader reader = new NativeReader(new MemoryStream(buffer)))
            {
                string type = FixupTypes(reader.ReadNullTerminatedString());
                using (NativeReader subReader = new NativeReader(new MemoryStream(reader.ReadToEnd())))
                {
                    ModifiedResource md = (ModifiedResource)Activator.CreateInstance(Type.GetType(type) ?? throw MissingType(type));
                    md.ReadInternal(subReader);

                    return md;
                }
            }
        }

        // [Editor fix] says which plugin is missing instead of "Value cannot be null. Parameter name: type"
        private static Exception MissingType(string type)
        {
            string[] parts = type.Substring(type.LastIndexOf(']') + 1).Split(',');
            string plugin = parts.Length > 1 ? parts[1].Trim() : "";
            if (plugin == "")
                return new InvalidDataException("the name of the plugin is missing");

            try
            {
                Assembly.Load(plugin);
            }
            catch (Exception)
            {
                return new InvalidDataException(string.Format("this needs the plugin {0}, which isn't loaded", plugin));
            }
            return new InvalidDataException(string.Format("this needs a different version of the plugin {0} than the one that is loaded", plugin));
        }

        public virtual void ReadInternal(NativeReader reader)
        {
        }

        private static string FixupTypes(string type)
        {
            return type == "ModifiedShaderBlockDepot" ? "MeshSetPlugin.Resources.ModifiedShaderBlockDepot, MeshSetPlugin" : type;
        }
    }
}
