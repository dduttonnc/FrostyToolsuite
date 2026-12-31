using System;
using System.IO;

namespace StrandHairPlugin
{
    // one place on the head that hair starts from: a fixed strand's, or a guide's
    public struct StrandRoot
    {
        public bool IsFixed;
        public int Index;

        public static readonly StrandRoot None = new StrandRoot { Index = -1 };
    }

    // The third resource of a hair, which belongs to a head: the triangle that each fixed strand and guide starts on.
    // The game draws hair from there, wherever its first point is.
    public static class StrandHairBind
    {
        private const int Tables = 25;

        // six detail levels of the head, each a triangle and a place in it
        private const int RootTables = 12;
        private const int ShadeTable = 24;

        // the same data with the removed strands on the roots of the ones they lie on
        public static byte[] Change(byte[] bind, StrandHair hair, StrandHairChange change)
        {
            StrandHair.Table[] tables = StrandHair.ReadTables(bind, Tables);
            for (int i = 0; i < Tables; i++)
            {
                int count = i == ShadeTable ? hair.PointCount : i < RootTables ? tables[0].Count : hair.FixedCount;
                if (tables[i].Count != count || tables[i].Offset + count * 4L > bind.Length || tables[0].Count < hair.GuideCount)
                    throw new InvalidDataException("the data that holds it to the head has a layout that isn't known");
            }

            byte[] result = (byte[])bind.Clone();
            foreach ((StrandRoot to, StrandRoot from) in change.Roots)
            {
                if (to.Index >= tables[to.IsFixed ? RootTables : 0].Count)
                    throw new InvalidDataException("the data that holds it to the head has a layout that isn't known");
                for (int i = 0; i < RootTables; i++)
                    Copy(from.IsFixed ? RootTables + i : i, from.Index, to.IsFixed ? RootTables + i : i, to.Index);
            }

            for (int i = 0; i < hair.StrandCount; i++)
            {
                int from = change.ShadeFrom[i];
                for (int k = 0; k < hair.Counts[i] && from >= 0; k++)
                    Copy(ShadeTable, hair.Starts[from] + k * (hair.Counts[from] - 1) / Math.Max(1, hair.Counts[i] - 1), ShadeTable, hair.Starts[i] + k);
            }
            return result;

            void Copy(int fromTable, int from, int toTable, int to) => Buffer.BlockCopy(bind, tables[fromTable].Offset + from * 4, result, tables[toTable].Offset + to * 4, 4);
        }
    }
}
