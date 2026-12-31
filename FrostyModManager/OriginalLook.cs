using Frosty.Controls;
using Frosty.Core.Windows;
using System;
using System.Windows;

namespace FrostyModManager
{
    // [Fork] Options > Theme > Layout > Original: the controls as they looked before the themes, always in the Original theme's colors
    internal static class OriginalLook
    {
        public static bool IsWanted => ModManagerOptionsData.GetLayout() == ModManagerOptionsData.OriginalLayout;
        public static bool IsOn => FrostyThemeManager.HasLook;

        // true when the look changed
        public static bool Apply()
        {
            if (IsWanted == IsOn)
                return false;

            if (IsWanted)
            {
                ResourceDictionary controls = new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/FrostyModManager;component/Themes/OriginalControls.xaml", UriKind.Absolute)
                };
                FrostyThemeManager.SetLook("Original", controls);
            }
            else
            {
                FrostyThemeManager.ChangeTogether(() =>
                {
                    FrostyThemeManager.SetLook(null, null);
                    BaseOptionsData.ApplyTheme();
                });
            }
            return true;
        }
    }
}
