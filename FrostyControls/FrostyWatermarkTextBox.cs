using System;
using System.Windows;
using System.Windows.Controls;

namespace Frosty.Controls
{
    [TemplatePart(Name = PART_Watermark, Type = typeof(TextBlock))]
    [TemplatePart(Name = PART_ClearButton, Type = typeof(Button))]
    public class FrostyWatermarkTextBox : TextBox
    {
        private const string PART_Watermark = "PART_Watermark";
        private const string PART_ClearButton = "PART_ClearButton";

        #region -- Properties --

        #region -- WatermarkText --

        public static readonly DependencyProperty WatermarkTextProperty = DependencyProperty.Register("WatermarkText", typeof(string), typeof(FrostyWatermarkTextBox), new FrameworkPropertyMetadata(""));
        public string WatermarkText
        {
            get => (string)GetValue(WatermarkTextProperty);
            set => SetValue(WatermarkTextProperty, value);
        }

        #endregion

        #region -- KeepWatermarkOnFocus --

        public static readonly DependencyProperty KeepWatermarkOnFocusProperty = DependencyProperty.Register("KeepWatermarkOnFocus", typeof(bool), typeof(FrostyWatermarkTextBox), new FrameworkPropertyMetadata(false));
        public bool KeepWatermarkOnFocus
        {
            get => (bool)GetValue(KeepWatermarkOnFocusProperty);
            set => SetValue(KeepWatermarkOnFocusProperty, value);
        }

        #endregion

        #region -- ShowClearButton --

        // [Fork] a small X at the right edge while the box has text
        public static readonly DependencyProperty ShowClearButtonProperty = DependencyProperty.Register("ShowClearButton", typeof(bool), typeof(FrostyWatermarkTextBox), new FrameworkPropertyMetadata(false));
        public bool ShowClearButton
        {
            get => (bool)GetValue(ShowClearButtonProperty);
            set => SetValue(ShowClearButtonProperty, value);
        }

        #endregion

        #endregion

        public event EventHandler Cleared;

        private TextBlock watermarkTextBlock;
        private Button clearButton;

        static FrostyWatermarkTextBox()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyWatermarkTextBox), new FrameworkPropertyMetadata(typeof(FrostyWatermarkTextBox)));
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            watermarkTextBlock = GetTemplateChild(PART_Watermark) as TextBlock;
            GotFocus += FrostyWatermarkTextBox_GotFocus;
            LostFocus += FrostyWatermarkTextBox_LostFocus;
            UpdateWatermark();

            clearButton = GetTemplateChild(PART_ClearButton) as Button;
            if (clearButton != null)
                clearButton.Click += ClearButton_Click;
            UpdateClearButton();
        }

        // [Fork] text set from code (not typed) also hides the watermark
        protected override void OnTextChanged(TextChangedEventArgs e)
        {
            base.OnTextChanged(e);
            UpdateWatermark();
            UpdateClearButton();
        }

        private void UpdateClearButton()
        {
            if (clearButton != null)
                clearButton.Visibility = ShowClearButton && Text != "" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            // not Clear(), so Ctrl+Z brings the text back
            SelectAll();
            SelectedText = "";
            Focus();
            Cleared?.Invoke(this, EventArgs.Empty);
        }

        private void UpdateWatermark()
        {
            if (watermarkTextBlock != null)
                watermarkTextBlock.Visibility = (Text == "" && (!IsFocused || KeepWatermarkOnFocus)) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void FrostyWatermarkTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            UpdateWatermark();
        }

        private void FrostyWatermarkTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            UpdateWatermark();
        }
    }
}
