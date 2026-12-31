using Frosty.Core.Controls;
using FrostySdk.Attributes;
using FrostySdk.Ebx;
using FrostySdk.Managers.Entries;
using System;
using System.Globalization;
using System.Windows.Data;

namespace FrostyEditor.Windows
{
    // [Fork] the type of the picked property, shown behind its name in the Unreal layout
    public class RowTypeConverter : IValueConverter
    {
        public static readonly RowTypeConverter Instance = new RowTypeConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is FrostyPropertyGridItemData item) || item.IsCategory || item.Value == null)
                return "";

            Type type = item.Value.GetType();
            if (item.Value is PointerRef)
            {
                string linked = item.GetCustomAttribute<EbxFieldMetaAttribute>()?.BaseType?.Name;
                return linked == null ? "Link" : "Link to " + linked;
            }
            if (type.IsGenericType)
            {
                Type[] inner = type.GetGenericArguments();
                if (inner.Length != 1)
                    return "";
                string held = inner[0] == typeof(PointerRef) ? item.GetCustomAttribute<EbxFieldMetaAttribute>()?.BaseType?.Name ?? "links" : inner[0].Name;
                return "List of " + held;
            }
            return type.Name;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    // the type of what a link points to
    public class LinkTypeConverter : IValueConverter
    {
        public static readonly LinkTypeConverter Instance = new LinkTypeConverter();
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is AssetEntry entry ? entry.Type : value as string;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    public class IsNullConverter : IValueConverter
    {
        public static readonly IsNullConverter Instance = new IsNullConverter();
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value == null;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
