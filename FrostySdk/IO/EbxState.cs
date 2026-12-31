using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace FrostySdk.IO
{
    // [Fork] every value of an open ebx asset at one moment. Putting it back changes the same objects, so a tab that shows them stays right
    public sealed class EbxState
    {
        // an object with its values. Values that are objects themselves, like structs and lists, are parts too
        private sealed class Part
        {
            public object Live;
            public object[] Values;
            // in place of the values, for a list of numbers, texts or links
            public Array Items;
            public int Count;
        }

        // lists of numbers can be very long, so those are kept without a box around each one
        private abstract class PlainList
        {
            public abstract Array Copy(object live);
            public abstract bool IsAsIs(object live, Array items);
            public abstract bool AreSame(Array a, Array b);
            public abstract void Write(object live, Array items);
        }

        private sealed class PlainList<T> : PlainList
        {
            private static readonly EqualityComparer<T> s_comparer = EqualityComparer<T>.Default;

            public override Array Copy(object live) => ((IList<T>)live).ToArray();
            public override bool IsAsIs(object live, Array items) => AreSame((IList<T>)live, (T[])items);
            public override bool AreSame(Array a, Array b) => AreSame((T[])a, (T[])b);

            private static bool AreSame(IList<T> a, T[] b)
            {
                if (a.Count != b.Length)
                    return false;
                for (int i = 0; i < b.Length; i++)
                {
                    if (!s_comparer.Equals(a[i], b[i]))
                        return false;
                }
                return true;
            }

            public override void Write(object live, Array items)
            {
                if (IsAsIs(live, items))
                    return;
                if (live is List<T> list)
                {
                    list.Clear();
                    list.AddRange((T[])items);
                }
                else
                {
                    Array.Copy(items, (Array)live, items.Length);
                }
            }
        }

        private sealed class ByReference : IEqualityComparer<object>
        {
            public static readonly ByReference Comparer = new ByReference();

            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private const int ValueSize = 40;
        private const string IdField = "__id";

        private static readonly ConcurrentDictionary<Type, FieldInfo[]> s_fields = new ConcurrentDictionary<Type, FieldInfo[]>();
        private static readonly ConcurrentDictionary<Type, PlainList> s_lists = new ConcurrentDictionary<Type, PlainList>();

        private Part[] m_objects;
        private int[] m_refCounts;
        private Guid[] m_dependencies;
        private bool m_transientEdit;
        private int m_renames;

        private EbxState()
        {
        }

        // parts that are the same in the older state are shared with it, and so is a state without any change
        public static EbxState Of(EbxAsset asset, EbxState older = null)
        {
            Dictionary<object, Part> known = new Dictionary<object, Part>(ByReference.Comparer);
            if (older != null)
            {
                foreach (Part part in older.m_objects)
                    known[part.Live] = part;
            }

            Part[] parts = new Part[asset.objects.Count];
            for (int i = 0; i < parts.Length; i++)
                parts[i] = known.TryGetValue(asset.objects[i], out Part part) && IsAsIs(part) ? part : Read(asset.objects[i]);

            EbxState state = new EbxState { m_objects = parts, m_refCounts = asset.refCounts.ToArray(), m_dependencies = asset.dependencies.ToArray(), m_transientEdit = asset.TransientEdit, m_renames = asset.Renames };
            return older != null && state.m_transientEdit == older.m_transientEdit && state.m_renames == older.m_renames && state.m_objects.SequenceEqual(older.m_objects)
                && state.m_refCounts.SequenceEqual(older.m_refCounts) && state.m_dependencies.SequenceEqual(older.m_dependencies) ? older : state;
        }

        // the same values, whether or not in the same objects. Ids only count when the user gave one
        public bool HasSameValues(EbxState other)
        {
            if (other == this)
                return true;
            if (other == null || m_renames != other.m_renames || m_objects.Length != other.m_objects.Length || !m_dependencies.SequenceEqual(other.m_dependencies))
                return false;
            for (int i = 0; i < m_objects.Length; i++)
            {
                if (m_objects[i] != other.m_objects[i] && (m_objects[i].Live != other.m_objects[i].Live || !HaveSameValues(m_objects[i], other.m_objects[i])))
                    return false;
            }
            return true;
        }

        // now is how the asset is at the moment, what it shares with this state doesn't have to be written
        public void PutBack(EbxAsset asset, EbxState now)
        {
            HashSet<Part> same = new HashSet<Part>(now.m_objects);
            foreach (Part part in m_objects)
            {
                if (!same.Contains(part))
                    Write(part);
            }

            asset.objects.Clear();
            asset.objects.AddRange(m_objects.Select(part => part.Live));
            asset.refCounts.Clear();
            asset.refCounts.AddRange(m_refCounts);
            asset.dependencies.Clear();
            asset.dependencies.AddRange(m_dependencies);
            asset.TransientEdit = m_transientEdit;
            asset.Renames = m_renames;
        }

        // roughly what it takes in memory beside the other state
        public long SizeBeside(EbxState other)
        {
            if (other == this)
                return 0;
            HashSet<Part> shared = new HashSet<Part>(other?.m_objects ?? new Part[0]);
            return m_objects.Length * 12L + m_objects.Where(part => !shared.Contains(part)).Sum(part => part.Count * (long)ValueSize);
        }

        private static FieldInfo[] FieldsOf(Type type)
        {
            return s_fields.GetOrAdd(type, t =>
            {
                List<FieldInfo> fields = new List<FieldInfo>();
                for (Type at = t; at != null && at != typeof(object); at = at.BaseType)
                    fields.AddRange(at.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
                return fields.OrderBy(field => field.Name == IdField ? 1 : 0).ToArray();
            });
        }

        private static bool IsPart(object value) => !(value == null || value is ValueType || value is string || value is Type || value is Delegate);

        // null for everything but a list of plain values
        private static PlainList PlainListOf(object live)
        {
            return !(live is IList) ? null : s_lists.GetOrAdd(live.GetType(), type =>
            {
                Type item = type.IsArray && type.GetArrayRank() == 1 ? type.GetElementType() : type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ? type.GetGenericArguments()[0] : null;
                return item != null && (item.IsValueType || item == typeof(string)) ? (PlainList)Activator.CreateInstance(typeof(PlainList<>).MakeGenericType(item)) : null;
            });
        }

        private static Part Read(object live)
        {
            Part part = new Part { Live = live };
            if (PlainListOf(live) is PlainList plain)
            {
                part.Items = plain.Copy(live);
                part.Count = part.Items.Length / 2 + 1;
                return part;
            }
            if (live is IList list)
            {
                part.Values = new object[list.Count];
                for (int i = 0; i < part.Values.Length; i++)
                    part.Values[i] = list[i];
            }
            else
            {
                FieldInfo[] fields = FieldsOf(live.GetType());
                part.Values = new object[fields.Length];
                for (int i = 0; i < fields.Length; i++)
                    part.Values[i] = fields[i].GetValue(live);
            }

            part.Count = part.Values.Length + 1;
            for (int i = 0; i < part.Values.Length; i++)
            {
                if (!IsPart(part.Values[i]))
                    continue;
                Part inner = Read(part.Values[i]);
                part.Values[i] = inner;
                part.Count += inner.Count;
            }
            return part;
        }

        private static bool IsAsIs(Part part)
        {
            if (part.Items != null)
                return PlainListOf(part.Live).IsAsIs(part.Live, part.Items);
            IList list = part.Live as IList;
            if (list != null && list.Count != part.Values.Length)
                return false;
            FieldInfo[] fields = list == null ? FieldsOf(part.Live.GetType()) : null;
            for (int i = 0; i < part.Values.Length; i++)
            {
                object now = list != null ? list[i] : fields[i].GetValue(part.Live);
                if (part.Values[i] is Part inner ? !ReferenceEquals(inner.Live, now) || !IsAsIs(inner) : !Equals(part.Values[i], now))
                    return false;
            }
            return true;
        }

        private static bool HaveSameValues(Part a, Part b)
        {
            if (a.Live.GetType() != b.Live.GetType())
                return false;
            if (a.Items != null)
                return PlainListOf(a.Live).AreSame(a.Items, b.Items);
            if (a.Values.Length != b.Values.Length)
                return false;
            int count = a.Values.Length;
            if (count > 0 && !(a.Live is IList) && FieldsOf(a.Live.GetType())[count - 1].Name == IdField)
                count--;
            for (int i = 0; i < count; i++)
            {
                if (a.Values[i] is Part inner ? !(b.Values[i] is Part other) || !HaveSameValues(inner, other) : !Equals(a.Values[i], b.Values[i]))
                    return false;
            }
            return true;
        }

        private static void Write(Part part)
        {
            if (part.Items != null)
            {
                PlainListOf(part.Live).Write(part.Live, part.Items);
                return;
            }
            IList list = part.Live as IList;
            FieldInfo[] fields = list == null ? FieldsOf(part.Live.GetType()) : null;
            bool isResized = list != null && list.Count != part.Values.Length;
            if (isResized)
                list.Clear();

            for (int i = 0; i < part.Values.Length; i++)
            {
                object value = part.Values[i];
                if (value is Part inner)
                {
                    Write(inner);
                    value = inner.Live;
                }

                if (isResized)
                {
                    list.Add(value);
                    continue;
                }
                object now = list != null ? list[i] : fields[i].GetValue(part.Live);
                if (IsPart(value) ? ReferenceEquals(value, now) : Equals(value, now))
                    continue;
                if (list != null)
                    list[i] = value;
                else
                    fields[i].SetValue(part.Live, value);
            }
        }
    }
}
