using Frosty.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    // [Fork] a row of the Content Browser's list, drawn in one go like its tiles
    public class AssetRow : FrameworkElement
    {
        private const double Edge = 6, IconSize = 15, DotSize = 7;

        public static readonly DependencyProperty EntryProperty = DependencyProperty.Register("Entry", typeof(AssetEntry), typeof(AssetRow), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public AssetEntry Entry { get => (AssetEntry)GetValue(EntryProperty); set => SetValue(EntryProperty, value); }

        public static readonly DependencyProperty IsChangedProperty = DependencyProperty.Register("IsChanged", typeof(bool), typeof(AssetRow), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, (o, e) => ((AssetRow)o).ToolTip = (bool)e.NewValue ? "Changed by your project" : null));
        public bool IsChanged { get => (bool)GetValue(IsChangedProperty); set => SetValue(IsChangedProperty, value); }

        // what the columns show and how wide they are, set once on the list
        public static readonly DependencyProperty CellsProperty = DependencyProperty.RegisterAttached("Cells", typeof(IReadOnlyList<KeyValuePair<string, double>>), typeof(AssetRow), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
        public static IReadOnlyList<KeyValuePair<string, double>> GetCells(DependencyObject o) => (IReadOnlyList<KeyValuePair<string, double>>)o.GetValue(CellsProperty);
        public static void SetCells(DependencyObject o, IReadOnlyList<KeyValuePair<string, double>> value) => o.SetValue(CellsProperty, value);

        protected override Size MeasureOverride(Size available) => new Size(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);

        protected override void OnDpiChanged(DpiScale before, DpiScale now)
        {
            base.OnDpiChanged(before, now);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            AssetEntry entry = Entry;
            IReadOnlyList<KeyValuePair<string, double>> cells = GetCells(this);
            if (entry == null || cells == null)
                return;

            Brush color = TextElement.GetForeground(this);
            Typeface face = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            DrawnText text = DrawnText.For(face, TextElement.GetFontSize(this));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip, middle = RenderSize.Height / 2, x = 0;
            double line = text.Middle(RenderSize.Height);
            foreach (KeyValuePair<string, double> cell in cells)
            {
                double left = x + Edge, right = x + cell.Value - Edge;
                x += cell.Value;
                if (cell.Key == "DisplayName")
                {
                    AssetKind.Kind kind = AssetKind.Of(entry.Type);
                    if (right - left > IconSize + 2)
                        AssetTile.DrawIcon(context, kind, IconSize, new Point(left + 2, middle - IconSize / 2));
                    left += IconSize + 10;
                    if (IsChanged && right - left > DotSize)
                    {
                        context.DrawEllipse(AssetTile.GetChangedBrush(this), null, new Point(right - DotSize / 2, middle), DotSize / 2, DotSize / 2);
                        right -= DotSize + Edge;
                    }
                    text.Draw(context, entry.Filename, 0, entry.Filename.Length, true, new Point(left, line), color, right - left, dpi);
                    continue;
                }
                string value = (cell.Key == "Type" ? entry.Type : entry.Path) ?? "";
                context.PushOpacity(0.75);
                text.Draw(context, value, 0, value.Length, true, new Point(left, line), color, right - left, dpi);
                context.Pop();
            }
        }
    }
}
