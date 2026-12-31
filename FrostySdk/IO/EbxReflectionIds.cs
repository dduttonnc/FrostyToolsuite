using System;
using System.Collections.Generic;
using System.IO;

namespace FrostySdk.IO
{
    // [DAV fix] mods exported before Frosty wrote reflection ids have 0 on every list, which can crash the game
    public static class EbxReflectionIds
    {
        private const int EntrySize = 16;

        // looks at the entries only, so it doesn't need the game's type list
        public static int CountMissing(byte[] ebx) => CountMissing(ebx, out _);

        public static int CountMissing(byte[] ebx, out int count)
        {
            int missing = 0;
            if (TryFindEntries(ebx, out int offset, out count))
            {
                for (int i = 0; i < count; i++)
                {
                    if (BitConverter.ToUInt32(ebx, offset + (i * EntrySize) + 8) == 0)
                        missing++;
                }
            }
            return missing;
        }

        // returns null when there was nothing to fill in, only the ids differ from the input otherwise
        public static byte[] Fill(byte[] ebx, FileSystemManager fs, out int filled)
        {
            filled = 0;
            using (Walker walker = new Walker(ebx, fs))
            {
                uint[] ids = walker.FindIds();
                byte[] result = (byte[])ebx.Clone();
                for (int i = 0; i < ids.Length; i++)
                {
                    int hashOffset = (int)walker.ebxxEntriesOffset + (i * EntrySize) + 8;
                    if (ids[i] == 0 || BitConverter.ToUInt32(ebx, hashOffset) != 0)
                        continue;

                    BitConverter.GetBytes(ids[i]).CopyTo(result, hashOffset);
                    filled++;
                }
                return filled != 0 ? result : null;
            }
        }

        private static bool TryFindEntries(byte[] ebx, out int offset, out int count)
        {
            offset = 0;
            count = 0;
            if (ebx.Length < 12 || BitConverter.ToUInt32(ebx, 0) != (uint)EbxVersion.Version6)
                return false;

            long pos = 12;
            while (pos + 8 <= ebx.Length)
            {
                uint section = ((uint)ebx[pos] << 24) | ((uint)ebx[pos + 1] << 16) | ((uint)ebx[pos + 2] << 8) | ebx[pos + 3];
                uint size = BitConverter.ToUInt32(ebx, (int)pos + 4);
                pos += 8;
                if (section == (uint)RiffEbxSection.EBXX)
                {
                    if (pos + 8 > ebx.Length)
                        return false;
                    long entries = (long)BitConverter.ToUInt32(ebx, (int)pos) + BitConverter.ToUInt32(ebx, (int)pos + 4);
                    if (pos + 8 + (entries * EntrySize) > ebx.Length)
                        return false;
                    offset = (int)pos + 8;
                    count = (int)entries;
                    return true;
                }
                pos += (long)size + (size & 1);
            }
            return false;
        }

        // NativeReader doesn't notice the end of a file, so a damaged count would read on until the memory is full
        private sealed class StrictStream : MemoryStream
        {
            public StrictStream(byte[] data)
                : base(data)
            {
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (count > Length - Position)
                    throw new EndOfStreamException("the file ends too early");
                return base.Read(buffer, offset, count);
            }
        }

        // follows the fields the way EbxWriterRiff does, because an id belongs to the path of fields that leads to a list
        private sealed class Walker : EbxReaderRiff
        {
            private readonly Dictionary<uint, int> listIndices = new Dictionary<uint, int>();
            private readonly Dictionary<uint, int> boxedIndices = new Dictionary<uint, int>();
            private readonly HashSet<int> visited = new HashSet<int>();
            private uint[] ids;

            public Walker(byte[] ebx, FileSystemManager fs)
                : base(new StrictStream(ebx), fs, false)
            {
            }

            public uint[] FindIds()
            {
                ids = new uint[arrays.Count + boxedValues.Count];
                for (int i = 0; i < arrays.Count; i++)
                    listIndices[arrays[i].Offset] = i;
                for (int i = 0; i < boxedValues.Count; i++)
                    boxedIndices[boxedValues[i].Offset] = i;

                for (int i = 0; i < instances.Count; i++)
                {
                    EbxClass classType = FindClass(null, instances[i].ClassRef);
                    WalkClass(classType, classType, dataStartOffset + dataOffsets[i], new EbxWriterRiff.ReflectionContext(EbxWriterRiff.GetSharedTypeDescriptors(classType)));
                }
                return ids;
            }

            private EbxClass FindClass(EbxClass? owner, int index)
            {
                EbxClass? found;
                if (owner.HasValue)
                {
                    EbxSharedTypeDescriptors types = EbxWriterRiff.GetSharedTypeDescriptors(owner.Value);
                    Guid? guid = types.GetGuid(index);
                    found = types.GetClass(index) ?? (guid.HasValue ? std.GetClass(guid.Value) : null);
                }
                else
                {
                    if (index >= classGuids.Count)
                        throw new InvalidDataException($"type {index} is not in the file");
                    found = patchStd?.GetClass(classGuids[index]) ?? std.GetClass(classGuids[index]);
                }

                if (!found.HasValue)
                    throw new InvalidDataException("it uses a type this version of the game doesn't have");
                return found.Value;
            }

            private void WalkClass(EbxClass classType, EbxClass outerClass, long start, EbxWriterRiff.ReflectionContext context)
            {
                for (int i = 0; i < classType.FieldCount; i++)
                {
                    EbxField field = GetField(classType, classType.FieldIndex + i);
                    if (field.DebugType == EbxFieldType.Inherited)
                    {
                        WalkClass(FindClass(classType, field.ClassRef), outerClass, start, context);
                        continue;
                    }

                    bool isList = field.DebugCategory == EbxFieldCategory.ArrayType;
                    if (!isList && field.DebugType != EbxFieldType.Struct && field.DebugType != EbxFieldType.BoxedValueRef)
                        continue;

                    long pos = start + field.DataOffset;
                    EbxWriterRiff.ReflectionContext fieldContext = context.Append(outerClass, field.NameHash);
                    if (isList)
                        WalkList(classType, field.DebugType, field.ClassRef, pos, fieldContext);
                    else
                        WalkValue(classType, field.DebugType, field.ClassRef, pos, fieldContext);
                }
            }

            private void WalkValue(EbxClass? owner, EbxFieldType type, int classRef, long pos, EbxWriterRiff.ReflectionContext context, bool inList = false)
            {
                if (type == EbxFieldType.Struct)
                {
                    EbxClass structType = FindClass(owner, classRef);
                    WalkClass(structType, structType, pos, context);
                }
                else if (type == EbxFieldType.BoxedValueRef)
                {
                    WalkBoxedValue(pos, context, !inList);
                }
            }

            private void WalkList(EbxClass? owner, EbxFieldType itemType, int classRef, long pos, EbxWriterRiff.ReflectionContext context, bool hasId = true)
            {
                Position = pos;
                int relative = ReadInt();
                if (relative == 0)
                    return;

                // empty lists have no entry
                long target = pos + relative;
                if (!listIndices.TryGetValue((uint)(target - dataStartOffset), out int index) || !visited.Add(index))
                    return;

                ids[index] = hasId ? context.GetReflectionId() : 0;

                int itemSize;
                if (itemType == EbxFieldType.Struct)
                {
                    EbxClass structType = FindClass(owner, classRef);
                    int alignment = Math.Max((int)structType.Alignment, 1);
                    itemSize = Math.Max((structType.Size + alignment - 1) / alignment * alignment, 1);
                }
                else if (itemType == EbxFieldType.BoxedValueRef)
                {
                    itemSize = 16;
                }
                else
                {
                    return;
                }

                uint count = arrays[index].Count;
                if (target < dataStartOffset || target + ((long)count * itemSize) > Length)
                    throw new InvalidDataException("a list runs past the end of the file");
                for (uint i = 0; i < count; i++)
                    WalkValue(owner, itemType, classRef, target + ((long)i * itemSize), context, true);
            }

            // the writer gives boxed values that are items of a list no id
            private void WalkBoxedValue(long pos, EbxWriterRiff.ReflectionContext context, bool hasId)
            {
                Position = pos + 8;
                long relative = ReadLong();
                if (relative == 0)
                    return;

                long target = pos + 8 + relative;
                if (!boxedIndices.TryGetValue((uint)(target - dataStartOffset), out int index) || !visited.Add(arrays.Count + index))
                    return;

                ids[arrays.Count + index] = hasId ? context.GetReflectionId() : 0;

                EbxBoxedValue boxed = boxedValues[index];
                EbxFieldType type = (EbxFieldType)((boxed.Type >> 5) & 0x1F);
                if ((EbxFieldCategory)((boxed.Type >> 1) & 0xF) == EbxFieldCategory.ArrayType)
                    WalkList(null, type, boxed.ClassRef, target, context, hasId);
                else
                    WalkValue(null, type, boxed.ClassRef, target, context);
            }
        }
    }
}
