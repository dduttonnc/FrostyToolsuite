using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace FrostyEditor.Windows
{
    public class NotConverter : IValueConverter
    {
        public static readonly NotConverter Instance = new NotConverter();
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => !(value is true);
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => !(value is true);
    }

    // how far a row of a tree is moved in
    public class TreeIndentConverter : IValueConverter
    {
        public static readonly TreeIndentConverter Instance = new TreeIndentConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            int level = 0;
            for (ItemsControl parent = ItemsControl.ItemsControlFromItemContainer(value as DependencyObject); parent is TreeViewItem; parent = ItemsControl.ItemsControlFromItemContainer(parent))
                level++;
            return new Thickness(2 + level * 14, 0, 0, 0);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    // the star after a changed asset's name is a dot in the Unreal layout
    public class AssetTabNameConverter : IValueConverter
    {
        public static readonly AssetTabNameConverter Name = new AssetTabNameConverter(false);
        public static readonly AssetTabNameConverter Changed = new AssetTabNameConverter(true);
        private readonly bool isChanged;

        private AssetTabNameConverter(bool isChanged)
        {
            this.isChanged = isChanged;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string name = value as string ?? value?.ToString() ?? "";
            if (isChanged)
                return name.Contains("*");
            return name.Replace("*", "");
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
