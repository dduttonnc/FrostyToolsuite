using System.Windows;

namespace Frosty.Controls
{
    // [Fork] a list with columns builds all its rows at once, because its template turns content scrolling off. True builds only the rows on screen
    public static class FrostyListRows
    {
        public static readonly DependencyProperty OnlyVisibleProperty = DependencyProperty.RegisterAttached("OnlyVisible", typeof(bool), typeof(FrostyListRows), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
        public static bool GetOnlyVisible(DependencyObject element) => (bool)element.GetValue(OnlyVisibleProperty);
        public static void SetOnlyVisible(DependencyObject element, bool value) => element.SetValue(OnlyVisibleProperty, value);
    }
}
