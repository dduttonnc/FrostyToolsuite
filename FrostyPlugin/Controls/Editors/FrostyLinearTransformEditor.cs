using FrostySdk;
using System;
using System.Windows;
using System.Windows.Data;
using System.Globalization;
using FrostySdk.Attributes;
using Frosty.Core.Viewport;
using SharpDX;

namespace Frosty.Core.Controls.Editors
{
    [ClassConverter(typeof(LinearTransformConverter))]
    public class LinearTransformOverride : BaseTypeOverride
    {
    }

    public class FrostyRotationEditor : FrostyTypeEditor<FrostyRotationControl>
    {
        public FrostyRotationEditor()
        {
            ValueProperty = FrostyVectorControl.ResultProperty;
        }
    }

    // [Editor fix] rotations are X, Y, Z as in Frosty 1.0.6.3. The option brings back yaw, pitch, roll
    public static class RotationStyle
    {
        public const string YawPitchRollKey = "RotationsAsYawPitchRoll";

        public static bool YawPitchRoll => Config.Get<bool>(YawPitchRollKey, false);

        public static Vector3 ToAngles(Matrix m)
        {
            if (!YawPitchRoll)
                return SharpDXUtils.ExtractEulerAngles(m);

            float toDegrees = (float)(180.0 / Math.PI);
            float yaw = (float)Math.Atan2(m.M31, m.M33);
            float pitch = (float)Math.Atan2(-m.M32, Math.Sqrt((double)m.M12 * m.M12 + (double)m.M22 * m.M22));
            float roll = (float)Math.Atan2(m.M12, m.M22);
            return new Vector3(-yaw * toDegrees, pitch * toDegrees, roll * toDegrees);
        }

        public static Quaternion ToQuaternion(float x, float y, float z)
        {
            float val = (float)(Math.PI / 180.0);
            if (YawPitchRoll)
                return Quaternion.RotationYawPitchRoll(-x * val, y * val, z * val);
            return Quaternion.RotationMatrix(Matrix.RotationX(x * val) * Matrix.RotationY(y * val) * Matrix.RotationZ(z * val));
        }
    }

    public class FrostyRotationControl : FrostyVectorControl
    {
        static FrostyRotationControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyRotationControl), new FrameworkPropertyMetadata(typeof(FrostyRotationControl)));
            ControlTypeProperty.OverrideMetadata(typeof(FrostyRotationControl), new FrameworkPropertyMetadata(FrostyVectorControlType.Vec3));
        }

        public FrostyRotationControl()
        {
            if (RotationStyle.YawPitchRoll)
            {
                XLabel = "Y";
                YLabel = "P";
                ZLabel = "R";
            }
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
        }

        protected override void UpdateValues()
        {
            dynamic vector = Result;
            if (X != vector.x || Y != vector.y || Z != vector.z)
            {
                dynamic newVector = TypeLibrary.CreateObject("Vec3");

                if (RotationStyle.YawPitchRoll)
                {
                    if (X < -180.0f) X = -180.0f;
                    else if (X > 180.0f) X = 180.0f;
                    if (Y < -180.0f) Y = -180.0f;
                    else if (Y > 180.0f) Y = 180.0f;
                    if (Z < -180.0f) Z = -180.0f;
                    else if (Z > 180.0f) Z = 180.0f;
                }

                newVector.x = X;
                newVector.y = Y;
                newVector.z = Z;

                Result = newVector;

                textBoxX.Text = X.ToString();
                textBoxY.Text = Y.ToString();
                textBoxZ.Text = Z.ToString();
            }
        }
    }

    [DisplayName("EditorLinearTransform")]
    public class LinearTransformConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            dynamic obj = value;
            EditorLinearTransform trns = new EditorLinearTransform();

            if (obj.Rotation.x >= float.MaxValue)
            {
                // first time convert from raw matrix values

                Matrix matrix = new Matrix(
                        obj.right.x, obj.right.y, obj.right.z, 0.0f,
                        obj.up.x, obj.up.y, obj.up.z, 0.0f,
                        obj.forward.x, obj.forward.y, obj.forward.z, 0.0f,
                        obj.trans.x, obj.trans.y, obj.trans.z, 1.0f
                        );


                matrix.Decompose(out Vector3 scale, out Quaternion rotation, out Vector3 translation);

                // the angles are read without the scale, or a stretched object reads wrong
                if (scale.X != 0.0f && scale.Y != 0.0f && scale.Z != 0.0f)
                {
                    matrix.Row1 /= scale.X;
                    matrix.Row2 /= scale.Y;
                    matrix.Row3 /= scale.Z;
                }
                Vector3 euler = RotationStyle.ToAngles(matrix);

                trns.Translation.x = translation.X;
                trns.Translation.y = translation.Y;
                trns.Translation.z = translation.Z;

                trns.Scale.x = scale.X;
                trns.Scale.y = scale.Y;
                trns.Scale.z = scale.Z;

                trns.Rotation.x = euler.X;
                trns.Rotation.y = euler.Y;
                trns.Rotation.z = euler.Z;
            }
            else
            {
                // grab values directly

                trns.Translation.x = obj.Translate.x;
                trns.Translation.y = obj.Translate.y;
                trns.Translation.z = obj.Translate.z;

                trns.Rotation.x = obj.Rotation.x;
                trns.Rotation.y = obj.Rotation.y;
                trns.Rotation.z = obj.Rotation.z;

                trns.Scale.x = obj.Scale.x;
                trns.Scale.y = obj.Scale.y;
                trns.Scale.z = obj.Scale.z;
            }

            return trns;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            dynamic trns = parameter;
            EditorLinearTransform obj = (EditorLinearTransform)value;

            // store directly...

            trns.Translate.x = obj.Translation.x;
            trns.Translate.y = obj.Translation.y;
            trns.Translate.z = obj.Translation.z;

            trns.Rotation.x = obj.Rotation.x;
            trns.Rotation.y = obj.Rotation.y;
            trns.Rotation.z = obj.Rotation.z;

            trns.Scale.x = obj.Scale.x;
            trns.Scale.y = obj.Scale.y;
            trns.Scale.z = obj.Scale.z;

            // then convert...

            Vector3 scaleVec = new Vector3(obj.Scale.x, obj.Scale.y, obj.Scale.z);
            Vector3 center = default(Vector3);
            Quaternion rotScale = new Quaternion(0f, 0f, 0f, 1f);
            Quaternion rot = RotationStyle.ToQuaternion(obj.Rotation.x, obj.Rotation.y, obj.Rotation.z);
            Matrix m = Matrix.Transformation(center, rotScale, scaleVec, center, rot, center);

            //float val = (float)(Math.PI / 180.0);
            //Matrix m = Matrix.RotationYawPitchRoll(-obj.Rotation.x * val, obj.Rotation.y * val, obj.Rotation.z * val);
            //m = m * Matrix.Scaling(obj.Scale.x, obj.Scale.y, obj.Scale.z);

            trns.trans.x = obj.Translation.x;
            trns.trans.y = obj.Translation.y;
            trns.trans.z = obj.Translation.z;

            trns.right.x = m.M11;
            trns.right.y = m.M12;
            trns.right.z = m.M13;

            trns.up.x = m.M21;
            trns.up.y = m.M22;
            trns.up.z = m.M23;

            trns.forward.x = m.M31;
            trns.forward.y = m.M32;
            trns.forward.z = m.M33;

            return trns;
        }
    }
    public class EditorLinearTransform
    {
        // vec3 translation
        public dynamic Translation { get; set; }

        // vec3 (roll/pitch/yaw) rotation
        [Editor(typeof(FrostyRotationEditor))]
        public dynamic Rotation { get; set; }

        // vec3 scale
        public dynamic Scale { get; set; }

        public EditorLinearTransform()
        {
            Translation = TypeLibrary.CreateObject("Vec3");
            Rotation = TypeLibrary.CreateObject("Vec3");
            Scale = TypeLibrary.CreateObject("Vec3");

            Scale.x = 1.0f;
            Scale.y = 1.0f;
            Scale.z = 1.0f;
        }

        public override string ToString()
        {
            return "LinearTransform";
        }
    }
}
