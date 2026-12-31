using System;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace FrostyEditor.Windows
{
    // [Fork] says what a dragged file would do, over the place where it would land
    internal class DropHint : Adorner
    {
        private readonly string text;
        private readonly Rect area;
        private readonly bool isGood;
        private AdornerLayer layer;

        private DropHint(FrameworkElement content, Rect area, string text, bool isGood) : base(content)
        {
            this.area = area;
            this.text = text;
            this.isGood = isGood;
            IsHitTestVisible = false;
        }

        public static DropHint Show(FrameworkElement content, FrameworkElement place, string text, bool isGood)
        {
            AdornerLayer layer = content == null ? null : AdornerLayer.GetAdornerLayer(content);
            if (layer == null || !(place == content || content.IsAncestorOf(place)))
                return null;
            Rect area = place.TransformToAncestor(content).TransformBounds(new Rect(place.RenderSize));
            area.Intersect(new Rect(content.RenderSize));
            if (area.IsEmpty)
                return null;
            DropHint hint = new DropHint(content, area, text, isGood) { layer = layer };
            layer.Add(hint);
            return hint;
        }

        public void Hide() => layer.Remove(this);

        protected override void OnRender(DrawingContext drawing)
        {
            FrameworkElement content = (FrameworkElement)AdornedElement;
            Brush Find(string name, Brush usual) => content.TryFindResource(name) as Brush ?? usual;

            Brush accent = isGood ? Find("AccentBrush", Brushes.DodgerBlue) : Find("SecondaryFontBrush", Brushes.Gray);
            Brush tint = accent.CloneCurrentValue();
            tint.Opacity = 0.16;
            Rect frame = Rect.Inflate(area, -Math.Min(1, area.Width / 2), -Math.Min(1, area.Height / 2));
            drawing.DrawRoundedRectangle(tint, new Pen(accent, 2), frame, 3, 3);

            Typeface face = new Typeface(System.Windows.Controls.TextBlock.GetFontFamily(content), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            FormattedText words = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 13, Find("HeaderFontBrush", Brushes.White), VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                MaxTextWidth = Math.Max(120, Math.Min(560, content.ActualWidth - 48)),
                MaxLineCount = 3,
                Trimming = TextTrimming.CharacterEllipsis
            };

            // in the middle of a big place, above a tile or a row
            Size box = new Size(words.Width + 24, words.Height + 14);
            double y = area.Width > box.Width && area.Height > 4 * box.Height ? area.Y + (area.Height - box.Height) / 2 : area.Y - box.Height - 6;
            if (y < 2)
                y = area.Bottom + 6;
            double x = area.X + (area.Width - box.Width) / 2;
            x = Math.Max(2, Math.Min(x, content.ActualWidth - box.Width - 2));
            drawing.DrawRoundedRectangle(Find("PopupBackgroundBrush", Brushes.Black), new Pen(accent, 1), new Rect(Math.Round(x) + 0.5, Math.Round(y) + 0.5, Math.Round(box.Width), Math.Round(box.Height)), 4, 4);
            drawing.DrawText(words, new Point(Math.Round(x) + 12, Math.Round(y) + 7));
        }
    }
}
