using System;
using System.Windows;
using Frosty.Controls;
using Frosty.Core;
using FrostyEditor.Windows;

namespace FrostyEditor
{
    // [Fork] messages everyone gets, until they turn them off or have seen them once
    internal static class Notices
    {
        private const string Title = "Universal Frosty Editor";

        // stays until the Editor is called stable
        private const string TestingText = "This editor is currently only for testing purposes.\r\n\r\nNEVER work with an original project - only a copy.";

        // a plugin that wasn't loaded shares the box, so a new user gets one instead of two
        public static void ShowAtStart()
        {
            string plugins = ReplacedPlugins.GetMessage();
            if (Config.Get("TestingNoticeOff", false))
            {
                if (plugins != null)
                    FrostyMessageBox.Show(plugins, Title);
                return;
            }

            bool dontShow = false;
            FrostyMessageBox.Show(plugins == null ? TestingText : TestingText + "\r\n\r\n" + plugins, Title, MessageBoxButton.OK, ref dontShow);
            if (dontShow)
                Remember("TestingNoticeOff", true);
        }

        // once per person, not per game
        public static void ShowBeforeImport(Window owner)
        {
            if (Config.Get("ImportPermissionNoticeShown", false))
                return;

            new ImportNoticeWindow { Owner = owner }.ShowDialog();
            Remember("ImportPermissionNoticeShown", true);
        }

        public static void Remember(string option, object value)
        {
            Config.Add(option, value);
            try
            {
                Config.Save();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Could not save the settings: {0}", e.Message);
            }
        }
    }
}
