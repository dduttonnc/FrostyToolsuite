using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FrostySdk;

namespace StrandHairPlugin
{
    public static class StrandHairFile
    {
        public const string FixedName = "static";
        public const string MovingName = "simulated";

        // 0 is what a strand drawn in a 3D program gets, so the numbers start at 1
        public const string NumberAttribute = "primvars:strand";
        private const string GroupAttribute = "primvars:group";

        // the same for every strand of a hair, to tell two hairs in one scene apart
        public const string HairAttribute = "primvars:hair";

        public static int GetHairNumber(string name) => Utils.HashString(name.ToLowerInvariant());

        public static void WriteUsd(StrandHair hair, string name, bool straight, Stream stream)
        {
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false), 1 << 16, true) { NewLine = "\n" })
            {
                string root = GetPrimName(name);
                writer.WriteLine("#usda 1.0");
                writer.WriteLine("(");
                writer.WriteLine("    defaultPrim = \"" + root + "\"");
                writer.WriteLine("    metersPerUnit = 1");
                writer.WriteLine("    upAxis = \"Y\"");
                writer.WriteLine(")");
                writer.WriteLine();
                writer.WriteLine("def Xform \"" + root + "\"");
                writer.WriteLine("{");
                WriteCurves(writer, hair, GetStrands(hair, false), FixedName, GetHairNumber(name), straight);
                WriteCurves(writer, hair, GetStrands(hair, true), MovingName, GetHairNumber(name), straight);
                writer.WriteLine("}");
            }
        }

        // many hairs have only one kind, and the missing one looks like an error in Blender
        public static string Describe(StrandHair hair)
        {
            int moving = GetStrands(hair, true).Length;
            int still = GetStrands(hair, false).Length;
            if (moving > 0 && still > 0)
                return moving + " " + MovingName + " and " + still + " " + FixedName + " strands exported";
            return moving + still + " " + (moving > 0 ? MovingName : FixedName) + " strands exported, there are no " + (moving > 0 ? FixedName : MovingName) + " ones in it";
        }

        private static int[] GetStrands(StrandHair hair, bool moving)
        {
            return Enumerable.Range(0, hair.StrandCount).Where(i => hair.IsMoving[i] == moving && !hair.IsRemoved[i] && hair.Counts[i] > 1).ToArray();
        }

        private static void WriteCurves(TextWriter writer, StrandHair hair, int[] strands, string name, int hairNumber, bool straight)
        {
            if (strands.Length == 0)
                return;

            Vec min = new Vec(double.MaxValue, double.MaxValue, double.MaxValue);
            Vec max = min * -1;
            foreach (int strand in strands)
            {
                for (int i = hair.Starts[strand]; i < hair.Starts[strand] + hair.Counts[strand]; i++)
                {
                    min = Vec.Min(min, hair.Points[i]);
                    max = Vec.Max(max, hair.Points[i]);
                }
            }

            writer.WriteLine("    def BasisCurves \"" + name + "\"");
            writer.WriteLine("    {");
            writer.WriteLine("        uniform token type = \"" + (straight ? "linear" : "cubic") + "\"");
            if (!straight)
            {
                writer.WriteLine("        uniform token basis = \"catmullRom\"");
                writer.WriteLine("        uniform token wrap = \"pinned\"");
            }
            writer.WriteLine("        float3[] extent = [" + GetText(min) + ", " + GetText(max) + "]");
            WriteList(writer, "int[] curveVertexCounts", strands.Select(i => hair.Counts[i].ToString()), "");
            WriteList(writer, "point3f[] points", strands.SelectMany(s => Enumerable.Range(hair.Starts[s], hair.Counts[s])).Select(i => GetText(hair.Points[i])), "");
            writer.WriteLine("        float[] widths = [0.0001] (interpolation = \"constant\")");
            WriteList(writer, "int[] " + NumberAttribute, strands.Select(i => (i + 1).ToString()), " (interpolation = \"uniform\")");
            WriteList(writer, "int[] " + GroupAttribute, strands.Select(i => hair.Groups[i].ToString()), " (interpolation = \"uniform\")");
            WriteList(writer, "int[] " + HairAttribute, strands.Select(i => hairNumber.ToString()), " (interpolation = \"uniform\")");
            writer.WriteLine("    }");
        }

        private static void WriteList(TextWriter writer, string name, IEnumerable<string> values, string end)
        {
            writer.Write("        " + name + " = [");
            string separator = "";
            foreach (string value in values)
            {
                writer.Write(separator);
                writer.Write(value);
                separator = ", ";
            }
            writer.WriteLine("]" + end);
        }

        private static string GetText(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
        private static string GetText(Vec point) => "(" + GetText(point.X) + ", " + GetText(point.Y) + ", " + GetText(point.Z) + ")";

        private static string GetPrimName(string name)
        {
            string safe = new string(name.Select(c => c < 128 && char.IsLetterOrDigit(c) ? c : '_').ToArray());
            return safe.Length == 0 || char.IsDigit(safe[0]) ? "_" + safe : safe;
        }

        public static void WriteObj(StrandHair hair, Stream stream)
        {
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false), 1 << 16, true) { NewLine = "\n" })
            {
                int next = 1;
                foreach (bool moving in new[] { false, true })
                {
                    int[] strands = GetStrands(hair, moving);
                    if (strands.Length == 0)
                        continue;

                    writer.WriteLine("o " + (moving ? MovingName : FixedName));
                    foreach (int i in strands.SelectMany(s => Enumerable.Range(hair.Starts[s], hair.Counts[s])))
                        writer.WriteLine("v " + GetText(hair.Points[i].X) + " " + GetText(hair.Points[i].Y) + " " + GetText(hair.Points[i].Z));
                    foreach (int strand in strands)
                    {
                        writer.WriteLine("l " + string.Join(" ", Enumerable.Range(next, hair.Counts[strand])));
                        next += hair.Counts[strand];
                    }
                }
            }
        }
    }
}
