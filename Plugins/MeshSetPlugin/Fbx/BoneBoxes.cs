using System.Collections.Generic;
using System.Linq;

namespace MeshSetPlugin
{
    // [DAV fix] rebuilds the per-bone boxes of a skinned mesh the way the game's own meshes have them
    internal static class BoneBoxes
    {
        // a weight above a third counts for its bone, and so does a vertex's highest weight
        public static bool Counts(byte weight, bool highest)
        {
            return weight > 0 && (highest || weight * 3 > 255);
        }

        // perBone holds min xyz then max xyz per bone, the result is the bones that get a box in ascending order
        public static List<KeyValuePair<ushort, float[]>> Build(IEnumerable<ushort> listed, IList<int> parents, IDictionary<ushort, float[]> perBone)
        {
            HashSet<int> boxed = new HashSet<int>(listed.Select(b => (int)b));
            List<KeyValuePair<ushort, float[]>> used = perBone.Where(p => p.Key < parents.Count).ToList();

            // a bone with no listed bone above it gets a box of its own
            foreach (int orphan in used.Select(p => (int)p.Key).Where(b => Above(b, boxed, parents) < 0).ToList())
            {
                boxed.Add(orphan);
            }

            // every other bone goes into the nearest listed bone above it, as the game does for the outer finger bones
            Dictionary<int, float[]> direct = new Dictionary<int, float[]>();
            foreach (KeyValuePair<ushort, float[]> pair in used)
            {
                Grow(direct, Above(pair.Key, boxed, parents), pair.Value);
            }

            List<int>[] children = new List<int>[parents.Count];
            for (int bone = 0; bone < parents.Count; bone++)
            {
                int parent = parents[bone];
                if (parent >= 0 && parent < parents.Count && parent != bone)
                {
                    (children[parent] ?? (children[parent] = new List<int>())).Add(bone);
                }
            }

            // a listed bone with listed bones below it also holds theirs, down to the next such bone
            HashSet<int> holders = new HashSet<int>(boxed.Where(b => b < parents.Count && HasBoxedBelow(b, boxed, children, 0)));
            Dictionary<int, float[]> boxes = direct.ToDictionary(p => p.Key, p => (float[])p.Value.Clone());
            foreach (int holder in holders)
            {
                Collect(holder, holder, holders, children, direct, boxes, 0);
            }

            return boxes.OrderBy(p => p.Key).Select(p => new KeyValuePair<ushort, float[]>((ushort)p.Key, p.Value)).ToList();
        }

        public static void Grow(float[] box, float x, float y, float z)
        {
            if (x < box[0]) box[0] = x;
            if (y < box[1]) box[1] = y;
            if (z < box[2]) box[2] = z;
            if (x > box[3]) box[3] = x;
            if (y > box[4]) box[4] = y;
            if (z > box[5]) box[5] = z;
        }

        private static void Grow(Dictionary<int, float[]> boxes, int bone, float[] box)
        {
            if (!boxes.TryGetValue(bone, out float[] current))
            {
                boxes[bone] = (float[])box.Clone();
                return;
            }

            Grow(current, box[0], box[1], box[2]);
            Grow(current, box[3], box[4], box[5]);
        }

        private static int Above(int bone, HashSet<int> boxed, IList<int> parents)
        {
            for (int steps = 0; bone >= 0 && bone < parents.Count && steps <= parents.Count; steps++)
            {
                if (boxed.Contains(bone))
                {
                    return bone;
                }
                bone = parents[bone];
            }
            return -1;
        }

        private static bool HasBoxedBelow(int bone, HashSet<int> boxed, List<int>[] children, int depth)
        {
            if (children[bone] == null || depth > children.Length)
            {
                return false;
            }
            return children[bone].Any(c => boxed.Contains(c) || HasBoxedBelow(c, boxed, children, depth + 1));
        }

        private static void Collect(int holder, int bone, HashSet<int> holders, List<int>[] children, Dictionary<int, float[]> direct, Dictionary<int, float[]> boxes, int depth)
        {
            if (children[bone] == null || depth > children.Length)
            {
                return;
            }

            foreach (int child in children[bone].Where(c => !holders.Contains(c)))
            {
                if (direct.TryGetValue(child, out float[] box))
                {
                    Grow(boxes, holder, box);
                }
                Collect(holder, child, holders, children, direct, boxes, depth + 1);
            }
        }
    }
}
