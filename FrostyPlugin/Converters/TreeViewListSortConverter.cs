using Frosty.Core.Controls;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;

namespace Frosty.Core.Converters
{
    public class TreeViewListSortConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            IList collection = (IList)value;
            ListCollectionView view = new ListCollectionView(collection);
            // [Editor fix] sorting by the name of a property is slow for folders with thousands of others in them
            if (collection is List<AssetPath> && (string)parameter == nameof(AssetPath.PathName))
                view.CustomSort = new PathOrder();
            else
                view.SortDescriptions.Add(new SortDescription(parameter.ToString(), ListSortDirection.Ascending));

            return view;
        }

        private class PathOrder : IComparer
        {
            public int Compare(object a, object b) => Comparer.DefaultInvariant.Compare(((AssetPath)a).PathName, ((AssetPath)b).PathName);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw null;
    }
}
