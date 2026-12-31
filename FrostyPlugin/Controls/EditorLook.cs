using System.Windows;

namespace Frosty.Core.Controls
{
    // [Fork] set on the root of the Unreal layout and on its windows, so the template of a viewer knows where it is shown
    public static class EditorLook
    {
        public static readonly DependencyProperty IsUnrealProperty = DependencyProperty.RegisterAttached("IsUnreal", typeof(bool), typeof(EditorLook), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

        public static bool GetIsUnreal(DependencyObject element) => (bool)element.GetValue(IsUnrealProperty);
        public static void SetIsUnreal(DependencyObject element, bool value) => element.SetValue(IsUnrealProperty, value);

        // line icon in the title bar of a small window
        public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached("Icon", typeof(string), typeof(EditorLook), new FrameworkPropertyMetadata(null));

        public static string GetIcon(DependencyObject element) => (string)element.GetValue(IconProperty);
        public static void SetIcon(DependencyObject element, string value) => element.SetValue(IconProperty, value);

        // a property grid with only its rows, for a panel that has a list or a search box of its own
        public static readonly DependencyProperty IsShortProperty = DependencyProperty.RegisterAttached("IsShort", typeof(bool), typeof(EditorLook), new FrameworkPropertyMetadata(false));

        public static bool GetIsShort(DependencyObject element) => (bool)element.GetValue(IsShortProperty);
        public static void SetIsShort(DependencyObject element, bool value) => element.SetValue(IsShortProperty, value);
    }
}
