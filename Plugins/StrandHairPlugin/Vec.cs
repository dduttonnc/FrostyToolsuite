using System;

namespace StrandHairPlugin
{
    // doubles, since a float loses the last digits of the stored offsets
    public struct Vec
    {
        public double X, Y, Z;

        public Vec(double x, double y, double z) { X = x; Y = y; Z = z; }

        public static Vec operator +(Vec a, Vec b) => new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec operator -(Vec a, Vec b) => new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec operator *(Vec a, double s) => new Vec(a.X * s, a.Y * s, a.Z * s);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public bool IsFinite => !double.IsNaN(X + Y + Z) && !double.IsInfinity(X + Y + Z);

        public static double Dot(Vec a, Vec b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static Vec Cross(Vec a, Vec b) => new Vec(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public static Vec Min(Vec a, Vec b) => new Vec(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
        public static Vec Max(Vec a, Vec b) => new Vec(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
    }

    public struct Rotation
    {
        public double X, Y, Z, W;

        // the shortest turn from +Z to a direction
        public static Rotation FromZ(Vec direction)
        {
            double length = direction.Length;
            if (length < 1e-12)
                return new Rotation { W = 1 };

            double w = 1 + direction.Z / length;
            if (w < 1e-9)
                return new Rotation { X = 1 };

            double x = -direction.Y / length;
            double y = direction.X / length;
            double norm = Math.Sqrt(x * x + y * y + w * w);
            return new Rotation { X = x / norm, Y = y / norm, W = w / norm };
        }

        public bool IsNear(Rotation other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y) + Math.Abs(Z - other.Z) + Math.Abs(W - other.W) < 1e-5;

        public Rotation Inverse => new Rotation { X = -X, Y = -Y, Z = -Z, W = W };

        public Vec Apply(Vec v)
        {
            Vec axis = new Vec(X, Y, Z);
            Vec t = Vec.Cross(axis, v) * 2;
            return v + t * W + Vec.Cross(axis, t);
        }

        public static Rotation operator *(Rotation a, Rotation b) => new Rotation
        {
            X = a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            Y = a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            Z = a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            W = a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z
        };
    }
}
