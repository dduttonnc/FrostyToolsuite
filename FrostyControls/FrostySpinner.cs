using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Frosty.Controls
{
    public class FrostySpinner : Control
    {
        private RotateTransform outer;
        private RotateTransform inner;

        static FrostySpinner()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostySpinner), new FrameworkPropertyMetadata(typeof(FrostySpinner)));
        }

        public FrostySpinner()
        {
            IsVisibleChanged += (s, e) => Spin();
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            outer = Rotation("path1");
            inner = Rotation("path2");
            Spin();
        }

        private RotateTransform Rotation(string name)
        {
            if (!(GetTemplateChild(name) is UIElement part))
                return null;

            RotateTransform rotation = new RotateTransform();
            part.RenderTransform = rotation;
            return rotation;
        }

        // [DAI fix] spins only while on screen; started from the template it kept running after its window had closed
        private void Spin()
        {
            Spin(outer, 360, 0.8);
            Spin(inner, -360, 0.6);
        }

        private void Spin(RotateTransform rotation, double to, double seconds)
        {
            rotation?.BeginAnimation(RotateTransform.AngleProperty, IsVisible
                ? new DoubleAnimation(0, to, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever }
                : null);
        }
    }
}
