using Frosty.Controls;
using FrostySdk.Managers;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Frosty.Core.Controls
{
    // [Fork] line icon, color and readable name of each asset type in the Unreal layout
    public static class AssetKind
    {
        public struct Kind
        {
            public string Icon;
            public Brush Color;
            public string Name;
        }

        private static readonly ConcurrentDictionary<string, Kind> kinds = new ConcurrentDictionary<string, Kind>();
        private static readonly string[] known =
        {
            "SkinnedMeshAsset", "person-standing", "#2EC4B6", "Skinned Mesh",
            "RigidMeshAsset", "box", "#2EC4B6", "Rigid Mesh",
            "CompositeMeshAsset", "boxes", "#2EC4B6", "Composite Mesh",
            "TextureAsset", "image", "#D1495B", "Texture",
            "AtlasTextureAsset", "grid-2x2", "#D1495B", "Atlas Texture",
            "SvgImage", "image", "#D1495B", "SVG Image",
            "ObjectVariation", "palette", "#5FAE57", "Object Variation",
            "MeshVariationDatabase", "database", "#B58A3C", "Mesh Variation Database",
            "ItemBlueprint", "shirt", "#3B82F6", "Item Blueprint",
            "ObjectBlueprint", "component", "#3B82F6", "Object Blueprint",
            "BlueprintBundle", "package", "#8D8D8D", "Blueprint Bundle",
            "AppearanceMeshSet", "layers", "#8F6BD6", "Appearance Mesh Set",
            "SoundWaveAsset", "audio-lines", "#5B7FFF", "Sound Wave",
            "NewWaveAsset", "audio-lines", "#5B7FFF", "New Wave",
            "HarmonySampleBankAsset", "audio-lines", "#5B7FFF", "Harmony Sample Bank",
            "OctaneAsset", "audio-lines", "#5B7FFF", "Octane Sound",
            "ImpulseResponseAsset", "audio-lines", "#5B7FFF", "Impulse Response",
            "Conversation", "messages-square", "#D08A2E", "Conversation",
            "LocalizedStringResource", "languages", "#66B7D6", "Texts",
            "ShaderGraph", "workflow", "#5FAE57", "Shader Graph",
            "SurfaceShaderInstanceDataStruct", "workflow", "#5FAE57", "Shader",
            "SkeletonAsset", "bone", "#66B7D6", "Skeleton",
            "EffectBlueprint", "sparkles", "#C9B037", "Effect Blueprint",
            "EncryptedAsset", "file-lock-2", "#7A7A7A", "Encrypted Asset",
            "Chunk", "binary", "#7A7A7A", "Chunk",
        };

        public static readonly Kind Folder = Make("folder", "#B9905A", "Folder");
        public static Brush FolderColor => Folder.Color;
        public static readonly Kind Home = Make("home", null, "Home");

        static AssetKind()
        {
            for (int i = 0; i < known.Length; i += 4)
                kinds[known[i]] = Make(known[i + 1], known[i + 2], known[i + 3]);
        }

        private static Kind Make(string icon, string color, string name)
        {
            Brush brush = color == null ? null : new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush?.Freeze();
            return new Kind { Icon = icon, Color = brush, Name = name };
        }

        public static Kind Of(string type)
        {
            if (string.IsNullOrEmpty(type))
                return Make("file-box", "#7A7A7A", "");
            if (kinds.TryGetValue(type, out Kind kind))
                return kind;

            // games without a fixed color: the ending of the type's name tells what it is
            string icon = "file-box", color = "#7A7A7A";
            if (type.EndsWith("MeshAsset"))
                (icon, color) = ("box", "#2EC4B6");
            else if (type.EndsWith("TextureAsset"))
                (icon, color) = ("image", "#D1495B");
            else if (type.EndsWith("Blueprint") || type.EndsWith("Prefab"))
                (icon, color) = ("component", "#3B82F6");
            else if (type.EndsWith("Bundle"))
                (icon, color) = ("package", "#8D8D8D");
            else if (type.Contains("Sound") || type.EndsWith("WaveAsset"))
                (icon, color) = ("audio-lines", "#5B7FFF");
            else if (type.Contains("Anim"))
                (icon, color) = ("person-standing", "#66B7D6");
            else if (type.Contains("Shader"))
                (icon, color) = ("workflow", "#5FAE57");
            return kinds[type] = Make(icon, color, Spaced(type));
        }

        // the ones that get a button of their own in the Content Browser
        private static readonly string[] common = { "SkinnedMeshAsset", "RigidMeshAsset", "TextureAsset", "ObjectVariation", "ItemBlueprint", "ObjectBlueprint", "SoundWaveAsset", "NewWaveAsset", "Conversation" };
        public static IEnumerable<string> CommonTypes => common.Concat(known.Where((text, i) => i % 4 == 0 && !common.Contains(text)));

        // the tools of the View menu, by the name on their tab
        private static readonly Dictionary<string, string> tools = new Dictionary<string, string>
        {
            { "Animation Editor", "person-standing" }, { "Bioware Localized String Editor", "languages" }, { "Localized String Editor", "languages" }, { "Bundle Editor", "package" },
            { "Chunk/Res Editor", "binary" }, { "InitFS Explorer", "folder-cog" }, { "InitFS Viewer", "folder-cog" }, { "Type Explorer", "braces" }, { "DelayLoadBundle Preview", "timer" }, { "Scenery Editor", "castle" },
        };
        public static string IconOfTool(string name) => name != null && tools.TryGetValue(name, out string icon) ? icon : null;

        // SkinnedMeshAsset is shown as Skinned Mesh Asset
        private static string Spaced(string name)
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]) && char.IsLetter(name[i - 1]))))
                    text.Append(' ');
                text.Append(name[i]);
            }
            return text.ToString();
        }
    }

    // the icon of an asset, or the picture of a tab that isn't an asset
    public class AssetTypeIcon : Decorator
    {
        public static readonly DependencyProperty EntryProperty = DependencyProperty.Register("Entry", typeof(AssetEntry), typeof(AssetTypeIcon), new FrameworkPropertyMetadata(null, Changed));
        public AssetEntry Entry
        {
            get => (AssetEntry)GetValue(EntryProperty);
            set => SetValue(EntryProperty, value);
        }

        public static readonly DependencyProperty TypeNameProperty = DependencyProperty.Register("TypeName", typeof(string), typeof(AssetTypeIcon), new FrameworkPropertyMetadata(null, Changed));
        public string TypeName
        {
            get => (string)GetValue(TypeNameProperty);
            set => SetValue(TypeNameProperty, value);
        }

        public static readonly DependencyProperty PictureProperty = DependencyProperty.Register("Picture", typeof(ImageSource), typeof(AssetTypeIcon), new FrameworkPropertyMetadata(null, Changed));
        public ImageSource Picture
        {
            get => (ImageSource)GetValue(PictureProperty);
            set => SetValue(PictureProperty, value);
        }

        public static readonly DependencyProperty ToolProperty = DependencyProperty.Register("Tool", typeof(string), typeof(AssetTypeIcon), new FrameworkPropertyMetadata(null, Changed));
        public string Tool
        {
            get => (string)GetValue(ToolProperty);
            set => SetValue(ToolProperty, value);
        }

        public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register("IconSize", typeof(double), typeof(AssetTypeIcon), new FrameworkPropertyMetadata(15.0, Changed));
        public double IconSize
        {
            get => (double)GetValue(IconSizeProperty);
            set => SetValue(IconSizeProperty, value);
        }

        public AssetTypeIcon()
        {
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
        }

        private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs e) => ((AssetTypeIcon)target).Refresh();

        private void Refresh()
        {
            string type = Entry != null ? Entry.Type : TypeName, tool = AssetKind.IconOfTool(Tool);
            if (type == null && tool != null)
            {
                Child = new FrostyLineIcon { Kind = tool, Width = IconSize, Height = IconSize };
                return;
            }
            if (type == null)
            {
                Child = Picture == null ? null : new Image { Source = Picture, Width = IconSize, Height = IconSize };
                if (Child != null)
                    RenderOptions.SetBitmapScalingMode(Child, BitmapScalingMode.Fant);
                return;
            }

            AssetKind.Kind kind = AssetKind.Of(type);
            FrostyLineIcon icon = Child as FrostyLineIcon ?? new FrostyLineIcon();
            icon.Kind = kind.Icon;
            icon.Foreground = kind.Color;
            icon.Width = icon.Height = IconSize;
            Child = icon;
        }
    }

    // the readable name or the color of a type
    public class AssetKindConverter : IValueConverter
    {
        public static readonly AssetKindConverter Name = new AssetKindConverter(false);
        public static readonly AssetKindConverter Color = new AssetKindConverter(true);
        private readonly bool isColor;

        private AssetKindConverter(bool isColor)
        {
            this.isColor = isColor;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            AssetKind.Kind kind = AssetKind.Of(value as string);
            return isColor ? kind.Color : (object)kind.Name;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    // icon, name and kind of the asset a panel is about
    public class AssetHeader : Border
    {
        public static readonly DependencyProperty EntryProperty = DependencyProperty.Register("Entry", typeof(AssetEntry), typeof(AssetHeader), new FrameworkPropertyMetadata(null, (o, e) => ((AssetHeader)o).Refresh()));
        public AssetEntry Entry
        {
            get => (AssetEntry)GetValue(EntryProperty);
            set => SetValue(EntryProperty, value);
        }

        public static readonly DependencyProperty ShowsTypeProperty = DependencyProperty.Register("ShowsType", typeof(bool), typeof(AssetHeader), new FrameworkPropertyMetadata(true, (o, e) => ((AssetHeader)o).Refresh()));
        public bool ShowsType
        {
            get => (bool)GetValue(ShowsTypeProperty);
            set => SetValue(ShowsTypeProperty, value);
        }

        private readonly AssetTypeIcon icon = new AssetTypeIcon { IconSize = 16, Margin = new Thickness(0, 0, 8, 0) };
        private readonly TextBlock name = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock type = new TextBlock { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        private readonly Ellipse changed = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(9, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Changed by your project" };

        public AssetHeader()
        {
            Grid row = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            foreach (UIElement part in new UIElement[] { icon, name, type, changed })
            {
                Grid.SetColumn(part, row.ColumnDefinitions.Count);
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = part == name ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                row.Children.Add(part);
            }
            Child = row;
            name.SetResourceReference(TextBlock.ForegroundProperty, "HeaderFontBrush");
            type.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
            changed.SetResourceReference(Shape.FillProperty, "WarningBrush");
            Refresh();
        }

        public void Refresh()
        {
            icon.Entry = Entry;
            name.Text = Entry?.Filename ?? "No asset picked";
            name.ToolTip = Entry?.Name;
            type.Text = Entry == null ? "" : AssetKind.Of(Entry.Type).Name;
            type.Visibility = ShowsType ? Visibility.Visible : Visibility.Collapsed;
            changed.Visibility = Entry != null && Entry.IsModified ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
