using Frosty.Controls;
using Frosty.Core.Windows;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    // [Fork] a tile of the Content Browser, drawn in one go. Made of the usual controls it took ten times as long, and a big window shows 150 of them
    public class AssetTile : FrameworkElement
    {
        private const double TextHeight = 54, LineHeight = 15, NameSize = 11.5, TypeSize = 10.5, Side = 7;
        private static readonly Dictionary<Type, bool> drawing = new Dictionary<Type, bool>();
        private static readonly Dictionary<string, Pen> pens = new Dictionary<string, Pen>();
        private static readonly Brush back = MakeBack();
        private static readonly Dictionary<Type, bool> picturing = new Dictionary<Type, bool>();
        private ImageSource picture;

        // Entry, for the thread that makes the pictures
        internal volatile AssetEntry Shown;

        public static readonly DependencyProperty EntryProperty = DependencyProperty.Register("Entry", typeof(AssetEntry), typeof(AssetTile), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (o, e) => ((AssetTile)o).Entry_Changed()));
        public AssetEntry Entry
        {
            get => (AssetEntry)GetValue(EntryProperty);
            set => SetValue(EntryProperty, value);
        }

        public static readonly DependencyProperty IsChangedProperty = Register("IsChanged", typeof(bool), false);
        public bool IsChanged { get => (bool)GetValue(IsChangedProperty); set => SetValue(IsChangedProperty, value); }

        public static readonly DependencyProperty IsPickedProperty = Register("IsPicked", typeof(bool), false);
        public bool IsPicked { get => (bool)GetValue(IsPickedProperty); set => SetValue(IsPickedProperty, value); }

        public static readonly DependencyProperty IsHotProperty = Register("IsHot", typeof(bool), false);
        public bool IsHot { get => (bool)GetValue(IsHotProperty); set => SetValue(IsHotProperty, value); }

        // only the picture, for a row
        public static readonly DependencyProperty IsSmallProperty = Register("IsSmall", typeof(bool), false);
        public bool IsSmall { get => (bool)GetValue(IsSmallProperty); set => SetValue(IsSmallProperty, value); }

        // another number after each edit, so that the picture is looked up again
        public static readonly DependencyProperty EditProperty = Register("Edit", typeof(int), 0);
        public int Edit { get => (int)GetValue(EditProperty); set => SetValue(EditProperty, value); }

        // the colors are set once on the list. Looked up by every tile, a theme's color took longer than drawing the tile
        public static readonly DependencyProperty BackgroundProperty = RegisterColor("Background");
        public static Brush GetBackground(DependencyObject o) => (Brush)o.GetValue(BackgroundProperty);
        public static void SetBackground(DependencyObject o, Brush value) => o.SetValue(BackgroundProperty, value);

        public static readonly DependencyProperty HotBrushProperty = RegisterColor("HotBrush");
        public static Brush GetHotBrush(DependencyObject o) => (Brush)o.GetValue(HotBrushProperty);
        public static void SetHotBrush(DependencyObject o, Brush value) => o.SetValue(HotBrushProperty, value);

        public static readonly DependencyProperty PickedBrushProperty = RegisterColor("PickedBrush");
        public static Brush GetPickedBrush(DependencyObject o) => (Brush)o.GetValue(PickedBrushProperty);
        public static void SetPickedBrush(DependencyObject o, Brush value) => o.SetValue(PickedBrushProperty, value);

        public static readonly DependencyProperty TypeBrushProperty = RegisterColor("TypeBrush");
        public static Brush GetTypeBrush(DependencyObject o) => (Brush)o.GetValue(TypeBrushProperty);
        public static void SetTypeBrush(DependencyObject o, Brush value) => o.SetValue(TypeBrushProperty, value);

        public static readonly DependencyProperty PickedTypeBrushProperty = RegisterColor("PickedTypeBrush");
        public static Brush GetPickedTypeBrush(DependencyObject o) => (Brush)o.GetValue(PickedTypeBrushProperty);
        public static void SetPickedTypeBrush(DependencyObject o, Brush value) => o.SetValue(PickedTypeBrushProperty, value);

        public static readonly DependencyProperty ChangedBrushProperty = RegisterColor("ChangedBrush");
        public static Brush GetChangedBrush(DependencyObject o) => (Brush)o.GetValue(ChangedBrushProperty);
        public static void SetChangedBrush(DependencyObject o, Brush value) => o.SetValue(ChangedBrushProperty, value);

        public AssetTile()
        {
            // the list was left, so its pictures aren't needed any more
            Unloaded += (s, e) =>
            {
                if (!IsLoaded)
                    Shown = null;
            };
            Loaded += (s, e) =>
            {
                if (Shown != null || Entry == null)
                    return;
                Shown = Entry;
                InvalidateVisual();
            };
        }

        private static DependencyProperty RegisterColor(string name)
        {
            return DependencyProperty.RegisterAttached(name, typeof(Brush), typeof(AssetTile), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
        }

        private static DependencyProperty Register(string name, Type type, object usual)
        {
            return DependencyProperty.Register(name, type, typeof(AssetTile), new FrameworkPropertyMetadata(usual, FrameworkPropertyMetadataOptions.AffectsRender));
        }

        private static Brush MakeBack()
        {
            Brush brush = new RadialGradientBrush(Color.FromRgb(0x4A, 0x4D, 0x52), Color.FromRgb(0x20, 0x21, 0x24)) { Center = new Point(0.5, 0.35), GradientOrigin = new Point(0.5, 0.35), RadiusX = 0.9, RadiusY = 0.9 };
            brush.Freeze();
            return brush;
        }

        private void Entry_Changed()
        {
            picture = null;
            Shown = Entry;
            ToolTip = Entry?.Name;
        }

        protected override Size MeasureOverride(Size available) => new Size(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);

        protected override void OnDpiChanged(DpiScale before, DpiScale now)
        {
            base.OnDpiChanged(before, now);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            Rect all = new Rect(RenderSize);
            if (IsSmall)
            {
                if (Entry != null)
                    DrawPicture(context, all, AssetKind.Of(Entry.Type));
                return;
            }
            context.DrawRoundedRectangle(IsPicked ? GetPickedBrush(this) : IsHot ? GetHotBrush(this) : GetBackground(this), null, all, 4, 4);
            if (Entry == null || all.Width < 24 || all.Height < TextHeight + 16)
                return;

            AssetKind.Kind kind = AssetKind.Of(Entry.Type);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip, top = Math.Round((all.Height - 1 - TextHeight) * dpi) / dpi;
            DrawPicture(context, new Rect(1, 1, all.Width - 2, top - 4), kind);
            context.DrawRectangle(kind.Color, null, new Rect(1, top - 3, all.Width - 2, 3));
            if (IsChanged)
                context.DrawEllipse(GetChangedBrush(this), null, new Point(12, 12), 4, 4);

            Brush color = TextElement.GetForeground(this), typeColor = IsPicked ? GetPickedTypeBrush(this) : GetTypeBrush(this);
            Typeface face = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double width = all.Width - 2 * Side;
            DrawnText name = DrawnText.For(face, NameSize), type = DrawnText.For(face, TypeSize);
            string file = Entry.Filename;
            int first = name.Fit(file, 0, width);
            name.Draw(context, file, 0, first, false, new Point(Side, top + 4 + name.Baseline(LineHeight)), color, width, dpi);
            if (first < file.Length)
                name.Draw(context, file, first, file.Length - first, true, new Point(Side, top + 4 + LineHeight + name.Baseline(LineHeight)), color, width, dpi);
            type.Draw(context, kind.Name, 0, kind.Name.Length, true, new Point(Side, top + TextHeight - 4 - type.Below), typeColor, width, dpi);
        }

        // the picture of the type's plugin where it draws the asset itself, else the big icon
        private void DrawPicture(DrawingContext context, Rect area, AssetKind.Kind kind)
        {
            context.DrawRoundedRectangle(back, null, area, 3, 3);
            if (area.Width < 8 || area.Height < 8)
                return;

            AssetDefinition definition = App.PluginManager.GetAssetDefinition(Entry.Type);
            if (picture == null && Draws(definition))
                picture = definition.GetIcon(Entry, area.Width, area.Height);
            ImageSource drawn = picture;
            if (drawn == null && Pictures(definition) && EditorOptionsData.GetTilePictures())
                drawn = AssetPictures.Find(this, definition, Math.Max(area.Width, area.Height) * VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (drawn != null && drawn.Width > 0 && drawn.Height > 0)
            {
                double edge = IsSmall ? 2 : 6, fit = Math.Min((area.Width - edge) / drawn.Width, (area.Height - edge) / drawn.Height);
                Size shown = new Size(drawn.Width * fit, drawn.Height * fit);
                context.DrawImage(drawn, new Rect(new Point(area.X + (area.Width - shown.Width) / 2, area.Y + (area.Height - shown.Height) / 2), shown));
                return;
            }

            double size = Math.Round(Math.Min(area.Width, area.Height) * 0.42);
            DrawIcon(context, kind, size, new Point(area.X + (area.Width - size) / 2, area.Y + (area.Height - size) / 2));
        }

        internal static void DrawIcon(DrawingContext context, AssetKind.Kind kind, double size, Point corner)
        {
            double scale = size / 24;
            string key = kind.Icon + kind.Color + scale;
            if (!pens.TryGetValue(key, out Pen pen))
            {
                pens[key] = pen = new Pen(kind.Color, 1.5 / scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                pen.Freeze();
            }
            MatrixTransform place = new MatrixTransform(scale, 0, 0, scale, corner.X, corner.Y);
            place.Freeze();
            context.PushTransform(place);
            context.DrawGeometry(null, pen, FrostyLineIcon.GetShape(kind.Icon));
            context.Pop();
        }

        private static bool Draws(AssetDefinition definition) => Has(drawing, definition, "GetIcon", typeof(AssetEntry), typeof(double), typeof(double));

        private static bool Pictures(AssetDefinition definition) => Has(picturing, definition, "GetPicture", typeof(AssetEntry), typeof(PictureOrder));

        // true when the plugin has its own version of the method
        private static bool Has(Dictionary<Type, bool> known, AssetDefinition definition, string method, params Type[] values)
        {
            if (definition == null)
                return false;
            Type type = definition.GetType();
            if (!known.TryGetValue(type, out bool has))
                known[type] = has = type.GetMethod(method, values)?.DeclaringType != typeof(AssetDefinition);
            return has;
        }
    }
}
