using System;
using System.Linq;
using System.Windows.Data;
using System.Windows.Media.Media3D;
using Frosty.Core.Controls.Editors;
using FrostySdk;

namespace FrostyEditor.Scenery
{
    public struct Triple
    {
        public float X;
        public float Y;
        public float Z;

        public Triple(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public string ToText(string format) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:" + format + "}  {1:" + format + "}  {2:" + format + "}", X, Y, Z);
    }

    // position, rotation and size the way the property grid shows them
    public class PieceTransform
    {
        private static readonly IValueConverter Converter = new LinearTransformConverter();

        public Triple Position;
        public Triple Rotation;
        public Triple Size = new Triple(1, 1, 1);

        public float[] Values => new[] { Position.X, Position.Y, Position.Z, Rotation.X, Rotation.Y, Rotation.Z, Size.X, Size.Y, Size.Z };

        public static PieceTransform Of(float[] values)
        {
            return new PieceTransform
            {
                Position = new Triple(values[0], values[1], values[2]),
                Rotation = new Triple(values[3], values[4], values[5]),
                Size = new Triple(values[6], values[7], values[8])
            };
        }

        // the way back through a file rounds a little
        public bool IsSame(PieceTransform other) => Values.Zip(other.Values, (a, b) => Math.Abs(a - b)).All(d => d < 0.00005f);

        public static PieceTransform Read(object linearTransform)
        {
            bool mirrored = IsMirrored(linearTransform);
            EditorLinearTransform values = (EditorLinearTransform)Converter.Convert(mirrored ? Unmirror(linearTransform) : linearTransform, null, null, null);
            PieceTransform transform = new PieceTransform { Position = From(values.Translation), Rotation = From(values.Rotation), Size = From(values.Scale) };
            if (mirrored)
                transform.Size.X = -transform.Size.X;
            return transform;
        }

        public static PieceTransform Read(Matrix3D place)
        {
            dynamic t = TypeLibrary.CreateObject("LinearTransform");
            To(new Triple((float)place.M11, (float)place.M12, (float)place.M13), t.right);
            To(new Triple((float)place.M21, (float)place.M22, (float)place.M23), t.up);
            To(new Triple((float)place.M31, (float)place.M32, (float)place.M33), t.forward);
            To(new Triple((float)place.OffsetX, (float)place.OffsetY, (float)place.OffsetZ), t.trans);
            return Read((object)t);
        }

        public PieceTransform At(Triple position) => new PieceTransform { Position = position, Rotation = Rotation, Size = Size };

        // clockwise from above, by degrees
        public PieceTransform SpunBy(double degrees) => TurnedBy(new Vector3D(0, 1, 0), -degrees);

        // around any axis through its own place
        public PieceTransform TurnedBy(Vector3D axis, double degrees)
        {
            Matrix3D wanted = ToMatrix();
            wanted.RotateAt(new Quaternion(axis, degrees), new Point3D(wanted.OffsetX, wanted.OffsetY, wanted.OffsetZ));
            // one angle alone when that is enough
            for (int i = 0; i < 6; i++)
            {
                PieceTransform simple = At(Position);
                float by = (float)(i % 2 == 0 ? degrees : -degrees);
                if (i < 2)
                    simple.Rotation.Y = Within(Rotation.Y + by);
                else if (i < 4)
                    simple.Rotation.X = Within(Rotation.X + by);
                else
                    simple.Rotation.Z = Within(Rotation.Z + by);
                if (IsNear(simple.ToMatrix(), wanted))
                    return simple;
            }
            PieceTransform turned = Read(wanted).At(Position);
            // turning never changes the size, reading it back rounds a little
            if (new PieceTransform { Size = turned.Size }.IsNearSize(Size))
                turned.Size = Size;
            return turned;
        }

        private static float Within(double degrees) => (float)Math.IEEERemainder(degrees, 360);

        private bool IsNearSize(Triple other) => Math.Max(Math.Abs(Size.X - other.X), Math.Max(Math.Abs(Size.Y - other.Y), Math.Abs(Size.Z - other.Z))) < 0.001;

        public Matrix3D ToMatrix()
        {
            object transform = TypeLibrary.CreateObject("LinearTransform");
            Write(transform);
            return Surroundings.ToMatrix(transform);
        }

        private static bool IsNear(Matrix3D a, Matrix3D b)
        {
            double size = new[] { 1, b.M11, b.M12, b.M13, b.M21, b.M22, b.M23, b.M31, b.M32, b.M33 }.Max(d => Math.Abs(d));
            return new[] { a.M11 - b.M11, a.M12 - b.M12, a.M13 - b.M13, a.M21 - b.M21, a.M22 - b.M22, a.M23 - b.M23, a.M31 - b.M31, a.M32 - b.M32, a.M33 - b.M33 }.All(d => Math.Abs(d) < 0.00002 * size);
        }

        // the converter only finds sizes above 0 in a transform of the game's own form
        private static bool IsMirrored(dynamic t)
        {
            return t.Rotation.x >= float.MaxValue
                && t.right.x * (t.up.y * t.forward.z - t.up.z * t.forward.y)
                 + t.right.y * (t.up.z * t.forward.x - t.up.x * t.forward.z)
                 + t.right.z * (t.up.x * t.forward.y - t.up.y * t.forward.x) < 0;
        }

        private static object Unmirror(dynamic t)
        {
            dynamic copy = TypeLibrary.CreateObject("LinearTransform");
            copy.Rotation.x = t.Rotation.x;
            To(new Triple(-t.right.x, -t.right.y, -t.right.z), copy.right);
            To(From(t.up), copy.up);
            To(From(t.forward), copy.forward);
            To(From(t.trans), copy.trans);
            return copy;
        }

        public void Write(object linearTransform)
        {
            PieceTransform old = Read(linearTransform);
            if (old.Rotation.Equals(Rotation) && old.Size.Equals(Size))
            {
                // only moved: the game's own numbers for the rotation stay as they are
                dynamic target = linearTransform;
                target.trans.x = Position.X;
                target.trans.y = Position.Y;
                target.trans.z = Position.Z;
                target.Translate.x = Position.X;
                target.Translate.y = Position.Y;
                target.Translate.z = Position.Z;
                return;
            }

            EditorLinearTransform values = new EditorLinearTransform();
            To(Position, values.Translation);
            To(Rotation, values.Rotation);
            To(Size, values.Scale);
            Converter.ConvertBack(values, null, linearTransform, null);
        }

        // with everything the game has in it, so the file ends up the same again
        public static void Copy(dynamic from, dynamic to)
        {
            To(From(from.right), to.right);
            To(From(from.up), to.up);
            To(From(from.forward), to.forward);
            To(From(from.trans), to.trans);
            To(From(from.Translate), to.Translate);
            To(From(from.Rotation), to.Rotation);
            To(From(from.Scale), to.Scale);
        }

        private static Triple From(dynamic vector) => new Triple(vector.x, vector.y, vector.z);

        private static void To(Triple values, dynamic vector)
        {
            vector.x = values.X;
            vector.y = values.Y;
            vector.z = values.Z;
        }
    }
}
