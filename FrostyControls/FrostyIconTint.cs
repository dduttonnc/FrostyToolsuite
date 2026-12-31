using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frosty.Controls
{
    // [Fork] the small white icons can't be seen on the light themes, so there they are redrawn in the theme's icon color
    public static class FrostyIconTint
    {
        private const int MaxIconSize = 64;

        private class Tint
        {
            public Color Color;
            public ImageSource Image;
        }

        // set on every Image by a style in Generic.xaml
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(FrostyIconTint), new PropertyMetadata(false, OnEnabledChanged));
        public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);
        public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

        // follows an Image's Source, so a new icon is redrawn too
        private static readonly DependencyProperty WatchedSourceProperty = DependencyProperty.RegisterAttached("WatchedSource", typeof(ImageSource), typeof(FrostyIconTint), new PropertyMetadata(null, OnSourceChanged));

        private static readonly ConditionalWeakTable<ImageSource, Tint> tints = new ConditionalWeakTable<ImageSource, Tint>();
        private static readonly ConditionalWeakTable<ImageSource, ImageSource> originals = new ConditionalWeakTable<ImageSource, ImageSource>();
        private static readonly List<WeakReference<Image>> images = new List<WeakReference<Image>>();
        private static int pruneAt = 256;

        // null on the dark themes, where the icons stay as they are
        private static Color? tintColor;

        // called when a theme is applied
        internal static void Refresh()
        {
            Color? color = null;
            if (Application.Current?.TryFindResource("IconBrush") is SolidColorBrush brush)
            {
                Color c = brush.Color;
                if (0.299 * c.R + 0.587 * c.G + 0.114 * c.B < 128)
                    color = c;
            }
            tintColor = color;

            List<Image> live = new List<Image>();
            lock (images)
            {
                images.RemoveAll(reference => !reference.TryGetTarget(out _));
                foreach (WeakReference<Image> reference in images)
                {
                    if (reference.TryGetTarget(out Image image))
                        live.Add(image);
                }
            }

            foreach (Image image in live)
            {
                if (image.CheckAccess())
                    Update(image);
                else
                    image.Dispatcher.BeginInvoke(new Action(() => Update(image)));
            }
        }

        private static void OnEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            Image image = sender as Image;
            if (image == null || !(bool)e.NewValue || BindingOperations.IsDataBound(image, WatchedSourceProperty))
                return;

            lock (images)
            {
                if (images.Count >= pruneAt)
                {
                    images.RemoveAll(reference => !reference.TryGetTarget(out _));
                    pruneAt = Math.Max(256, images.Count * 2);
                }
                images.Add(new WeakReference<Image>(image));
            }

            // the first value arrives straight away, which draws the icon
            BindingOperations.SetBinding(image, WatchedSourceProperty, new Binding("Source") { RelativeSource = RelativeSource.Self, Mode = BindingMode.OneWay });
        }

        private static void OnSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Image image)
                Update(image);
        }

        private static void Update(Image image)
        {
            try
            {
                ImageSource current = image.Source;
                if (current == null)
                    return;

                ImageSource original = originals.TryGetValue(current, out ImageSource found) ? found : current;
                // [Fork] the Icons option swaps some pictures for line icons
                ImageSource replaced = FrostyIconSet.Replace(original);
                if (replaced != null && !originals.TryGetValue(replaced, out _))
                    originals.Add(replaced, original);
                ImageSource wanted = replaced ?? ((tintColor == null) ? original : (GetTint(original, tintColor.Value) ?? original));
                if (!ReferenceEquals(wanted, current))
                    image.SetCurrentValue(Image.SourceProperty, wanted);
            }
            catch (Exception)
            {
                // the icon stays as it is
            }
        }

        private static ImageSource GetTint(ImageSource original, Color color)
        {
            BitmapSource bitmap = original as BitmapSource;
            // plugin icons are made on another thread, where only frozen ones can be used
            if (bitmap == null || (!bitmap.IsFrozen && bitmap.IsDownloading))
                return null;

            if (tints.TryGetValue(original, out Tint tint) && tint.Color == color)
                return tint.Image;

            ImageSource image = Redraw(bitmap, color);
            tints.Remove(original);
            tints.Add(original, new Tint { Color = color, Image = image });
            if (image != null)
                originals.Add(image, original);
            return image;
        }

        // null when the picture isn't a small white icon on a clear background
        private static ImageSource Redraw(BitmapSource bitmap, Color color)
        {
            int width = bitmap.PixelWidth;
            int height = bitmap.PixelHeight;
            if (width == 0 || height == 0 || width > MaxIconSize || height > MaxIconSize)
                return null;

            // converted even when the format is right, because CopyPixels fails on an icon made on another thread
            BitmapSource source = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            source.CopyPixels(pixels, stride, 0);

            int clear = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] < 24)
                {
                    clear++;
                    continue;
                }

                int max = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                int min = Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
                if (max - min > 24 || max < 150)
                    return null;
            }

            int count = width * height;
            if (clear == count || clear * 10 < count)
                return null;

            for (int i = 0; i < pixels.Length; i += 4)
            {
                int brightness = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                pixels[i + 3] = (byte)(pixels[i + 3] * brightness / 255);
                pixels[i] = color.B;
                pixels[i + 1] = color.G;
                pixels[i + 2] = color.R;
            }

            BitmapSource result = BitmapSource.Create(width, height, bitmap.DpiX, bitmap.DpiY, PixelFormats.Bgra32, null, pixels, stride);
            result.Freeze();
            return result;
        }
    }
}
