using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FrostyEditor.Scenery
{
    // a number in a bar that fills up. Dragging anywhere in it changes the number, a double click brings back the standard
    public class ValueSlider : Slider
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(ValueSlider), new FrameworkPropertyMetadata(""));
        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        // NaN for a slider without one
        public static readonly DependencyProperty StandardProperty = DependencyProperty.Register("Standard", typeof(double), typeof(ValueSlider), new FrameworkPropertyMetadata(double.NaN));
        public double Standard
        {
            get => (double)GetValue(StandardProperty);
            set => SetValue(StandardProperty, value);
        }

        // how wide the full part is
        private static readonly DependencyPropertyKey FillPropertyKey = DependencyProperty.RegisterReadOnly("Fill", typeof(double), typeof(ValueSlider), new FrameworkPropertyMetadata(0.0));
        public static readonly DependencyProperty FillProperty = FillPropertyKey.DependencyProperty;
        public double Fill => (double)GetValue(FillProperty);

        static ValueSlider()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(ValueSlider), new FrameworkPropertyMetadata(typeof(ValueSlider)));
        }

        protected override void OnValueChanged(double oldValue, double newValue)
        {
            base.OnValueChanged(oldValue, newValue);
            ShowFill();
        }

        protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
        {
            base.OnMinimumChanged(oldMinimum, newMinimum);
            ShowFill();
        }

        protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
        {
            base.OnMaximumChanged(oldMaximum, newMaximum);
            ShowFill();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            ShowFill();
        }

        private void ShowFill() => SetValue(FillPropertyKey, Maximum > Minimum ? Math.Max(0, ActualWidth * (Value - Minimum) / (Maximum - Minimum)) : 0);

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            Focus();
            if (e.ClickCount == 2 && !double.IsNaN(Standard))
            {
                ReleaseMouseCapture();
                Value = Standard;
                return;
            }
            CaptureMouse();
            GoTo(e.GetPosition(this).X);
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (IsMouseCaptured)
                GoTo(e.GetPosition(this).X);
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            ReleaseMouseCapture();
        }

        private void GoTo(double x)
        {
            double value = Minimum + Math.Max(0, Math.Min(1, x / Math.Max(1, ActualWidth))) * (Maximum - Minimum);
            if (IsSnapToTickEnabled && TickFrequency > 0)
                value = Minimum + Math.Round((value - Minimum) / TickFrequency) * TickFrequency;
            Value = value;
        }
    }
}
