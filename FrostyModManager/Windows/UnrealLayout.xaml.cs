using Frosty.Core.Mod;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;

namespace FrostyModManager
{
    // [Fork] the Unreal layout (Options > Theme > Layout): an empty frame that MainWindow.Unreal.cs fills with the usual controls
    public partial class UnrealLayout : UserControl
    {
        internal event RoutedEventHandler EnabledClicked;
        internal event RoutedEventHandler FoldClicked;
        internal event MouseButtonEventHandler ChevronClicked;
        internal event RequestNavigateEventHandler LinkClicked;

        private readonly object descriptionHeight;
        private readonly object filesHeight;

        public UnrealLayout()
        {
            InitializeComponent();
            descriptionHeight = Resources["DescriptionHeight"];
            filesHeight = Resources["FilesHeight"];
            Toolbar.SizeChanged += (s, e) => FitToolbars();
            CollectionBar.SizeChanged += (s, e) => FitToolbars();
            OrderBar.SizeChanged += (s, e) => FitToolbars();
            FilterBar.SizeChanged += (s, e) => FitFilterBar();
            CollectionHeader.SizeChanged += (s, e) => FitTabs();
            foreach (RadioButton tab in PageTabs.Children.OfType<RadioButton>().Concat(CollectionTabs.Children.OfType<RadioButton>()))
                tab.Checked += (s, e) => FitTabs();
            LoadOrderPage.SizeChanged += (s, e) => ((UnrealColumns)Resources["Columns"]).Fit(LoadOrderPage.ActualWidth);
            LoadOrderKeeper.Child = null;
        }

        private void EnabledCheckBox_Click(object sender, RoutedEventArgs e) => EnabledClicked?.Invoke(sender, e);

        private void FoldButton_Click(object sender, RoutedEventArgs e) => FoldClicked?.Invoke(sender, e);

        private void FolderChevron_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => ChevronClicked?.Invoke(sender, e);

        private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e) => LinkClicked?.Invoke(sender, e);

        // kept as resources, so the next mod's details have them too and folding a section still works
        private void DetailsSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            Grid grid = (Grid)((FrameworkElement)sender).Parent;
            RowDefinition description = grid.RowDefinitions[5], files = grid.RowDefinitions[7];
            Resources["DescriptionHeight"] = new GridLength(Math.Max(1, description.ActualHeight), GridUnitType.Star);
            Resources["FilesHeight"] = new GridLength(Math.Max(1, files.ActualHeight), GridUnitType.Star);
            description.ClearValue(RowDefinition.HeightProperty);
            files.ClearValue(RowDefinition.HeightProperty);
        }

        internal void ResetDetails()
        {
            Resources["DescriptionHeight"] = descriptionHeight;
            Resources["FilesHeight"] = filesHeight;
        }

        // buttons drop their text, last one first, when the bar is too narrow for all of them
        internal void FitToolbars()
        {
            FitToolbar(Toolbar.ActualWidth - 16, ToolbarLeft, ToolbarRight);
            FitToolbar(CollectionBar.ActualWidth, CollectionLeft, CollectionRight);
            FitToolbar(OrderBar.ActualWidth, OrderLeft, OrderRight);
            FitTabs();
        }

        // tabs lose their name the same way, the open one last
        private void FitTabs()
        {
            Fit(TopBar.ActualWidth - PageTabs.Margin.Left - PageTabs.Margin.Right, TabNames(PageTabs), PageTabs);
            double button = CollectionMaximize.Visibility == Visibility.Visible ? CollectionMaximize.Width + 4 : 0;
            Fit(CollectionHeader.ActualWidth - CollectionTabs.Margin.Left - button, TabNames(CollectionTabs), CollectionTabs);
        }

        private static IEnumerable<UIElement> TabNames(Panel tabs)
        {
            return tabs.Children.OfType<RadioButton>().OrderBy(tab => tab.IsChecked == true ? 0 : 1).Select(tab => tab.Template?.FindName("name", tab)).OfType<UIElement>();
        }

        // the search box gets a row of its own when the panel is narrow
        private void FitFilterBar()
        {
            bool narrow = FilterBar.ActualWidth < 430;
            Grid.SetColumnSpan(SearchFrame, narrow ? 4 : 1);
            Grid.SetRow(FilterHost, narrow ? 1 : 0);
            Grid.SetRow(ViewHost, narrow ? 1 : 0);
            Grid.SetColumn(FilterHost, narrow ? 0 : 1);
        }

        private static void FitToolbar(double width, params Panel[] sides) => Fit(width, sides.SelectMany(Labels), sides);

        private static void Fit(double width, IEnumerable<UIElement> texts, params Panel[] sides)
        {
            if (width <= 0)
                return;

            List<UIElement> labels = texts.ToList();
            foreach (UIElement label in labels)
            {
                label.ClearValue(VisibilityProperty);
                InvalidateUp(label);
            }
            for (int i = labels.Count - 1; i >= 0 && TotalWidth(sides) > width; i--)
            {
                labels[i].Visibility = Visibility.Collapsed;
                InvalidateUp(labels[i]);
            }
        }

        private static double TotalWidth(Panel[] sides)
        {
            foreach (Panel side in sides)
                side.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return sides.Sum(side => side.DesiredSize.Width);
        }

        // measured right away, so everything around the text has to be measured again too
        private static void InvalidateUp(DependencyObject element)
        {
            for (; element is UIElement parent && !(element is DockPanel); element = VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element))
                parent.InvalidateMeasure();
        }

        // the texts next to an icon, in every button of the bar that has a tooltip to explain it
        private static IEnumerable<TextBlock> Labels(DependencyObject parent)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is ButtonBase button)
                {
                    if (button.ToolTip != null && button.Name != "launchButton" && button.Content is Panel content && content.Children.Count > 1)
                    {
                        foreach (TextBlock text in content.Children.OfType<TextBlock>().Where(text => text.Text.Length > 1))
                            yield return text;
                    }
                }
                else if (child is DependencyObject element && !(child is Selector))
                {
                    foreach (TextBlock text in Labels(element))
                        yield return text;
                }
            }
        }

        internal void ShowAllLabels()
        {
            foreach (TextBlock label in new Panel[] { ToolbarLeft, ToolbarRight, CollectionLeft, CollectionRight, OrderLeft, OrderRight }.SelectMany(Labels).ToList())
                label.ClearValue(VisibilityProperty);
        }
    }

    // the last columns of the load order, left out one by one when the panel is narrow
    public class UnrealColumns : INotifyPropertyChanged
    {
        public GridLength Category { get; private set; } = new GridLength(0);
        public GridLength Author { get; private set; } = new GridLength(0);
        public GridLength Version { get; private set; } = new GridLength(0);

        public event PropertyChangedEventHandler PropertyChanged;

        internal void Fit(double width)
        {
            Set(width < 520 ? 0 : width < 800 ? 130 : 170, width < 700 ? 0 : width < 900 ? 130 : 170, width < 600 ? 0 : 84);
        }

        internal void Set(double category, double author, double version)
        {
            if (Category.Value == category && Author.Value == author && Version.Value == version)
                return;
            Category = new GridLength(category);
            Author = new GridLength(author);
            Version = new GridLength(version);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        }
    }

    public class ModCategoryConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is IFrostyMod mod))
                return "";
            string category = ModCategoryGrouping.Current?.CategoryOf(mod) ?? mod.ModDetails?.Category ?? "";
            return ModCategoryGrouping.Nested ? category.Replace("/", " / ") : category;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    // each category keeps one color while Frosty is open; a subcategory has its parent's
    public class CategoryColorConverter : IValueConverter
    {
        private static readonly Brush None = Frozen(0x8C, 0x8C, 0x8C);
        private static readonly Brush[] Palette =
        {
            Frozen(0x4F, 0x9B, 0xE0), Frozen(0xD9, 0x8A, 0x3D), Frozen(0x67, 0xB3, 0x5B), Frozen(0xC4, 0x5F, 0x8E),
            Frozen(0xC9, 0xB0, 0x4A), Frozen(0x8F, 0x79, 0xD1), Frozen(0x45, 0xB0, 0xA6), Frozen(0xD0, 0x64, 0x57),
            Frozen(0x93, 0xAC, 0x4C), Frozen(0x6C, 0x86, 0xC9), Frozen(0xB2, 0x82, 0x62), Frozen(0xB0, 0x6A, 0xC2)
        };
        private static readonly Dictionary<string, Brush> used = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);

        private static Brush Frozen(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string path = value is IFrostyMod mod ? ModCategoryGrouping.Current?.CategoryOf(mod) ?? mod.ModDetails?.Category : value as string;
            if (string.IsNullOrEmpty(path) || path == InputMods.Category)
                return None;

            if (used.Count == 0 && ModCategoryGrouping.Current != null)
            {
                foreach (string name in ModCategoryGrouping.Current.AllNames())
                    ColorOf(name);
            }
            return ColorOf(path);
        }

        private static Brush ColorOf(string path)
        {
            string name = ModCategoryGrouping.Nested ? path.Split('/')[0] : path;
            if (!used.TryGetValue(name, out Brush brush))
                used[name] = brush = Palette[used.Count % Palette.Length];
            return brush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    public class IsCollectionConverter : IValueConverter
    {
        public static readonly IsCollectionConverter Instance = new IsCollectionConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is FrostyModCollection;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
