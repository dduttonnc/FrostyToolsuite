using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Frosty.Core.Controls.Editors
{
    // [Fork] the slider of the Gamma option, with its value and a button back to 1
    public class FrostyGammaControl : Control
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(FrostyGammaControl), new FrameworkPropertyMetadata(1.0, (o, e) => ((FrostyGammaControl)o).ShowValue()));
        public double Value
        {
            get => (double)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        private Slider slider;

        static FrostyGammaControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyGammaControl), new FrameworkPropertyMetadata(typeof(FrostyGammaControl)));
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            slider = GetTemplateChild("PART_Slider") as Slider;
            ShowValue();
            if (slider != null)
                slider.ValueChanged += (s, e) => SetCurrentValue(ValueProperty, Math.Round(slider.Value, 2));
            if (GetTemplateChild("PART_Reset") is ButtonBase reset)
                reset.Click += (s, e) => SetCurrentValue(ValueProperty, 1.0);
        }

        private void ShowValue()
        {
            if (slider != null && Math.Round(slider.Value, 2) != Value)
                slider.Value = Value;
        }
    }

    public class FrostyGammaEditor : FrostyTypeEditor<FrostyGammaControl>
    {
        public FrostyGammaEditor()
        {
            ValueProperty = FrostyGammaControl.ValueProperty;
        }
    }
}
