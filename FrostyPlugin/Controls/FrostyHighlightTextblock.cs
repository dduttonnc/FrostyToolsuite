using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Frosty.Core.Controls
{
    public class FrostyHightlightTextBlock : TextBlock
    {
        public FrostyHightlightTextBlock()
        {
        }

        // [Editor fix] marking the found letters cut the text off from its value, so the rows of a list kept their old numbers after Insert or Remove
        public static new readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(FrostyHightlightTextBlock), new FrameworkPropertyMetadata("", OnDataChanged));
        public new string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        public string HighlightText
        {
            get => (string)GetValue(HighlightTextProperty);
            set => SetValue(HighlightTextProperty, value);
        }

        private static void OnDataChanged(DependencyObject source, DependencyPropertyChangedEventArgs e)
        {
            FrostyHightlightTextBlock block = (FrostyHightlightTextBlock)source;
            string text = block.Text ?? "";
            string toFind = block.HighlightText ?? "";
            int start = toFind == "" ? -1 : text.ToUpper().IndexOf(toFind.ToUpper());

            block.Inlines.Clear();
            if (start == -1)
            {
                block.Inlines.Add(new Run(text));
                return;
            }

            Run found = new Run(text.Substring(start, toFind.Length));
            found.SetResourceReference(TextElement.BackgroundProperty, "SelectionBrush");
            found.SetResourceReference(TextElement.ForegroundProperty, "HeaderFontBrush");
            block.Inlines.Add(new Run(text.Substring(0, start)));
            block.Inlines.Add(found);
            block.Inlines.Add(new Run(text.Substring(start + toFind.Length)));
        }

        public static readonly DependencyProperty HighlightTextProperty =
            DependencyProperty.Register("HighlightText",
                                        typeof(string),
                                        typeof(FrostyHightlightTextBlock),
                                        new FrameworkPropertyMetadata(null, OnDataChanged));
    }
}
