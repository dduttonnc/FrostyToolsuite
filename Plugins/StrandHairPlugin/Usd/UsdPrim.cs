using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace StrandHairPlugin
{
    // numbers of tuples and arrays come in a row
    public class UsdValue
    {
        public double[] Numbers = new double[0];
        public string[] Texts = new string[0];
    }

    public class UsdPrim
    {
        public string Name = "";
        public string Type = "";
        public bool IsActive = true;
        public UsdPrim Parent;
        public List<UsdPrim> Children { get; } = new List<UsdPrim>();
        public Dictionary<string, UsdValue> Attributes { get; } = new Dictionary<string, UsdValue>();

        public double[] GetNumbers(string name) => Attributes.TryGetValue(name, out UsdValue value) && value.Numbers.Length > 0 ? value.Numbers : null;
        public string GetText(string name) => Attributes.TryGetValue(name, out UsdValue value) ? value.Texts.FirstOrDefault() : null;

        public IEnumerable<UsdPrim> All()
        {
            yield return this;
            foreach (UsdPrim prim in Children.SelectMany(c => c.All()))
                yield return prim;
        }
    }

    public class UsdFile
    {
        public UsdPrim Root { get; } = new UsdPrim();
        public double MetersPerUnit { get; set; } = 0.01;
        public bool IsZUp { get; set; }

        public static UsdFile Read(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length > 4 && data[0] == 'P' && data[1] == 'K')
                throw new InvalidDataException("it's a zipped USD file (.usdz), save it as .usda or .usdc");
            try
            {
                return UsdCrateReader.IsCrate(data) ? new UsdCrateReader(data).Read() : new UsdTextReader(data).Read();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IndexOutOfRangeException || ex is KeyNotFoundException || ex is OverflowException)
            {
                throw new InvalidDataException("the file is damaged, or has something in it that isn't supported");
            }
        }

        // where a prim's points end up in the game: meters, Y up
        public Func<Vec, Vec> GetTransform(UsdPrim prim)
        {
            List<Func<Vec, Vec>> steps = new List<Func<Vec, Vec>>();
            for (UsdPrim current = prim; current != null; current = current.Parent)
            {
                if (!current.Attributes.TryGetValue("xformOpOrder", out UsdValue order))
                    continue;

                bool reset = false;
                foreach (string op in order.Texts.Reverse())
                {
                    if (op == "!resetXformStack!")
                    {
                        reset = true;
                        break;
                    }
                    steps.Add(GetStep(current, op));
                }
                if (reset)
                    break;
            }

            double scale = MetersPerUnit;
            bool zUp = IsZUp;
            return p =>
            {
                foreach (Func<Vec, Vec> step in steps)
                    p = step(p);
                return (zUp ? new Vec(p.X, p.Z, -p.Y) : p) * scale;
            };
        }

        private static Func<Vec, Vec> GetStep(UsdPrim prim, string op)
        {
            const string invert = "!invert!";
            bool isInverted = op.StartsWith(invert);
            string name = isInverted ? op.Substring(invert.Length) : op;
            double[] v = prim.GetNumbers(name) ?? throw new InvalidDataException("a transform of \"" + prim.Name + "\" is missing");
            string kind = name.Split(':').ElementAtOrDefault(1) ?? "";
            int sign = isInverted ? -1 : 1;

            if (kind == "translate" && v.Length >= 3)
                return p => p + new Vec(v[0], v[1], v[2]) * sign;

            if (kind == "scale" && v.Length >= 3)
                return p => isInverted ? new Vec(p.X / v[0], p.Y / v[1], p.Z / v[2]) : new Vec(p.X * v[0], p.Y * v[1], p.Z * v[2]);

            if (kind == "orient" && v.Length >= 4)
            {
                double norm = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2] + v[3] * v[3]);
                Rotation rotation = new Rotation { W = v[0] / norm, X = v[1] / norm, Y = v[2] / norm, Z = v[3] / norm };
                return isInverted ? (Func<Vec, Vec>)rotation.Inverse.Apply : rotation.Apply;
            }

            if (kind.StartsWith("rotate"))
            {
                string axes = kind.Substring("rotate".Length);
                if (axes.Length == 1 && v.Length >= 1)
                    return p => Turn(p, axes[0], v[0] * sign);
                if (axes.Length == 3 && v.Length >= 3)
                {
                    IEnumerable<char> turns = isInverted ? axes.Reverse() : axes;
                    return p => turns.Aggregate(p, (q, axis) => Turn(q, axis, v[axis - 'X'] * sign));
                }
            }

            if (kind == "transform" && v.Length >= 16 && !isInverted)
                return p => new Vec(p.X * v[0] + p.Y * v[4] + p.Z * v[8] + v[12], p.X * v[1] + p.Y * v[5] + p.Z * v[9] + v[13], p.X * v[2] + p.Y * v[6] + p.Z * v[10] + v[14]);

            throw new InvalidDataException("the transform " + op + " of \"" + prim.Name + "\" isn't supported, apply it in your 3D program first");
        }

        private static Vec Turn(Vec p, char axis, double degrees)
        {
            double sin = Math.Sin(degrees * Math.PI / 180);
            double cos = Math.Cos(degrees * Math.PI / 180);
            switch (axis)
            {
                case 'X': return new Vec(p.X, p.Y * cos - p.Z * sin, p.Y * sin + p.Z * cos);
                case 'Y': return new Vec(p.X * cos + p.Z * sin, p.Y, p.Z * cos - p.X * sin);
                case 'Z': return new Vec(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos, p.Z);
                default: throw new InvalidDataException("a rotation around " + axis + " isn't supported");
            }
        }
    }
}
