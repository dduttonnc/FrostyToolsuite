using Frosty.Hash;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SoundEditorPlugin.Resources
{
    // [Fork] the tables of a NewWaveResource. Set changes one column and leaves every other byte as the game wrote it
    public class SoundBank
    {
        private const uint SetMagic = 0x44534554;
        private const int FirstPointer = 0x18;
        private const int DataPointer = 0x20;
        private const uint EndOfPointers = 0xFFFFFFFF;

        private enum ValueType : byte { Boolean, Int32, UInt32, Int64, UInt64, Float32, Float64, String, Guid }

        private class Column
        {
            public uint Name;
            public int Position;
            public int Rows;
        }

        private byte[] m_data;
        private readonly bool m_bigEndian;
        private readonly Dictionary<uint, List<Column>> m_sets = new Dictionary<uint, List<Column>>();
        private readonly Dictionary<uint, int> m_rows = new Dictionary<uint, int>();

        public SoundBank(byte[] data)
        {
            m_data = (byte[])data.Clone();
            string magic = data.Length < 0x50 ? "" : Encoding.ASCII.GetString(data, 0, 4);
            if (magic != "SBle" && magic != "SBbe")
                throw new InvalidDataException("not a sound bank");

            m_bigEndian = magic == "SBbe";
            int setCount = ReadUShort(0x0A);
            int offsets = (int)ReadUInt(FirstPointer);
            for (int i = 0; i < setCount; i++)
            {
                int start = (int)ReadUInt(offsets + i * 8);
                if (ReadUInt(start) != SetMagic)
                    throw new InvalidDataException("wrong table in a sound bank");

                uint name = ReadUInt(start + 0x08);
                int rows = (int)ReadUInt(start + 0x38);
                int columnCount = ReadUShort(start + 0x3C);
                int columnStart = start + ReadUShort(start + 0x40);
                List<Column> columns = new List<Column>(columnCount);
                for (int j = 0; j < columnCount; j++)
                {
                    int position = columnStart + j * 24;
                    columns.Add(new Column { Name = ReadUInt(position), Position = position, Rows = rows });
                }
                m_sets[name] = columns;
                m_rows[name] = rows;
            }
        }

        public static uint Hash(string name) => (uint)Fnv1.HashString(name);

        public byte[] ToArray() => (byte[])m_data.Clone();

        public int RowCount(string set) => m_rows.TryGetValue(Hash(set), out int rows) ? rows : 0;

        // the raw bits of a column, null when the bank doesn't have it
        public ulong[] Get(string set, string column) => Get(set, Hash(column));

        public ulong[] Get(string set, uint column)
        {
            Column found = Find(set, column);
            if (found == null)
                return null;

            byte storage = m_data[found.Position + 5];
            ushort param = ReadUShort(found.Position + 6);
            long value = ReadLong(found.Position + 8);
            int table = (int)ReadUInt(found.Position + 16);
            byte low = (byte)param;
            byte high = (byte)(param >> 8);

            ulong[] values = new ulong[found.Rows];
            for (int i = 0; i < values.Length; i++)
            {
                switch (storage)
                {
                    case 0: values[i] = (ulong)value; break;
                    case 1: values[i] = (ulong)(value + (long)(short)param * i); break;
                    // low is a shift, high the size of an entry
                    case 2: values[i] = (ulong)((long)(ReadSized(table + high * i, high) << low) + value); break;
                    // low is the bits of an index, high the size of an entry, value the number of entries
                    case 3: values[i] = ReadSized(table + high * ReadIndex(table + (int)value * high, i, low), high); break;
                    default: throw new InvalidDataException("unknown storage " + storage + " in a sound bank");
                }
            }
            return values;
        }

        public Guid[] GetGuids(string set, string column)
        {
            return Get(set, column)?.Select(v =>
            {
                int position = DataPosition(v);
                byte[] bytes = new byte[16];
                Buffer.BlockCopy(m_data, position, bytes, 0, 16);
                if (m_bigEndian)
                {
                    Array.Reverse(bytes, 0, 4);
                    Array.Reverse(bytes, 4, 2);
                    Array.Reverse(bytes, 6, 2);
                }
                return new Guid(bytes);
            }).ToArray();
        }

        public string[] GetStrings(string set, string column)
        {
            return Get(set, column)?.Select(v =>
            {
                int start = DataPosition(v);
                int end = Array.IndexOf(m_data, (byte)0, start);
                return Encoding.UTF8.GetString(m_data, start, end - start);
            }).ToArray();
        }

        public void SetUInts(string set, string column, uint[] values)
        {
            Column found = Find(set, Hash(column));
            if (found == null || found.Rows != values.Length || (ValueType)m_data[found.Position + 4] == ValueType.Guid || (ValueType)m_data[found.Position + 4] == ValueType.String)
                throw new InvalidDataException("can't change " + set + "." + column + " of this sound");
            if (values.Length == 0 || Get(set, column).Select(v => (uint)v).SequenceEqual(values))
                return;

            int pointer = found.Position + 16;
            int oldTable = (int)ReadUInt(pointer);
            int oldSize = TableSize(found);

            // one value for every row needs no table
            if (values.All(v => v == values[0]))
            {
                if (oldTable != 0)
                    RemovePointer(pointer);
                WriteStorage(found, 0, 0, Extend(found, values[0]));
                return;
            }

            uint lowest = values.Min();
            byte[] table = new byte[values.Length * 4];
            for (int i = 0; i < values.Length; i++)
                Put(table, i * 4, values[i] - lowest, 4);

            int start = oldTable;
            if (oldTable == 0 || oldSize < table.Length || SharesTable(found, oldTable, oldSize))
            {
                start = (m_data.Length + 3) & ~3;
                Array.Resize(ref m_data, start + table.Length);
                Put(m_data, 4, (uint)m_data.Length, 4);
                if (oldTable == 0)
                    AddPointer(pointer);
                Put(m_data, pointer, (uint)start, 4);
            }
            Buffer.BlockCopy(table, 0, m_data, start, table.Length);
            WriteStorage(found, 2, 0x0400, lowest);
        }

        // the value of a signed column is stored with its sign
        private long Extend(Column column, uint value) => (ValueType)m_data[column.Position + 4] == ValueType.Int32 ? (int)value : (long)value;

        private void WriteStorage(Column column, byte storage, ushort param, long value)
        {
            m_data[column.Position + 5] = storage;
            Put(m_data, column.Position + 6, param, 2);
            Put(m_data, column.Position + 8, (ulong)value, 8);
        }

        private Column Find(string set, uint column) => m_sets.TryGetValue(Hash(set), out List<Column> columns) ? columns.Find(c => c.Name == column) : null;

        private int TableSize(Column column)
        {
            byte storage = m_data[column.Position + 5];
            byte low = m_data[column.Position + (m_bigEndian ? 7 : 6)];
            byte high = m_data[column.Position + (m_bigEndian ? 6 : 7)];
            if (storage == 2)
                return high * column.Rows;
            return storage == 3 ? (int)ReadLong(column.Position + 8) * high + (column.Rows * low + 7) / 8 : 0;
        }

        private bool SharesTable(Column column, int start, int size)
        {
            foreach (Column other in m_sets.Values.SelectMany(c => c))
            {
                int otherStart = (int)ReadUInt(other.Position + 16);
                if (other != column && otherStart != 0 && otherStart < start + size && start < otherStart + TableSize(other))
                    return true;
            }
            return false;
        }

        // every offset is followed by the position of the next one
        private List<int> Pointers()
        {
            List<int> pointers = new List<int>();
            uint position = FirstPointer;
            while (position != 0 && position != EndOfPointers)
            {
                if (position + 8 > m_data.Length || pointers.Count > 0 && position <= pointers[pointers.Count - 1])
                    throw new InvalidDataException("broken offsets in a sound bank");
                pointers.Add((int)position);
                position = ReadUInt((int)position + 4);
            }
            return pointers;
        }

        private void AddPointer(int position)
        {
            int before = Pointers().Last(p => p < position);
            Put(m_data, position + 4, ReadUInt(before + 4), 4);
            Put(m_data, before + 4, (uint)position, 4);
        }

        private void RemovePointer(int position)
        {
            int before = Pointers().Last(p => p < position);
            Put(m_data, before + 4, ReadUInt(position + 4), 4);
            Put(m_data, position, 0, 8);
        }

        private int DataPosition(ulong value) => (int)ReadUInt(DataPointer) + (int)value - 1;

        private int ReadIndex(int start, int row, int bits)
        {
            if (bits > 8)
                return (int)ReadSized(start + row * bits / 8, bits / 8);
            return m_data[start + row * bits / 8] >> (row * bits % 8) & ((1 << bits) - 1);
        }

        private ulong ReadSized(int position, int size)
        {
            ulong value = 0;
            for (int i = 0; i < size; i++)
                value |= (ulong)m_data[position + (m_bigEndian ? size - 1 - i : i)] << (8 * i);
            return value;
        }

        private ushort ReadUShort(int position) => (ushort)ReadSized(position, 2);
        private uint ReadUInt(int position) => (uint)ReadSized(position, 4);
        private long ReadLong(int position) => (long)ReadSized(position, 8);

        private void Put(byte[] target, int position, ulong value, int size)
        {
            for (int i = 0; i < size; i++)
                target[position + (m_bigEndian ? size - 1 - i : i)] = (byte)(value >> (8 * i));
        }
    }
}
