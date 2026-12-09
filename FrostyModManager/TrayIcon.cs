using System;
using System.IO;
using System.Reflection;
using System.Windows;
using Forms = System.Windows.Forms;

namespace FrostyModManager
{
    // [DAI fix] Post Launch Behavior > Minimize to System Tray: the window hides and an icon by the clock brings it back
    public static class TrayIcon
    {
        private static Forms.NotifyIcon icon;
        private static Window window;
        private static bool removedOnExit;

        public static void Show(Window hidden, string game, Action launchAgain)
        {
            Remove();
            window = hidden;

            try
            {
                Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
                Forms.ToolStripItem restore = menu.Items.Add("Restore Universal Frosty Mod Manager", null, (s, e) => Later(Restore));
                restore.Font = new System.Drawing.Font(restore.Font, System.Drawing.FontStyle.Bold);
                menu.Items.Add("Launch " + game.Replace("&", "&&"), null, (s, e) => Later(() =>
                {
                    Restore();
                    launchAgain();
                }));
                menu.Items.Add(new Forms.ToolStripSeparator());
                menu.Items.Add("Exit", null, (s, e) => Later(Exit));

                // Windows allows 63 characters here
                string text = "Universal Frosty Mod Manager - " + game;
                icon = new Forms.NotifyIcon
                {
                    Icon = LoadIcon(),
                    Text = (text.Length > 63) ? text.Substring(0, 63) : text,
                    ContextMenuStrip = menu,
                    Visible = true
                };
                icon.MouseDoubleClick += (s, e) =>
                {
                    if (e.Button == Forms.MouseButtons.Left)
                        Later(Restore);
                };

                if (!removedOnExit)
                {
                    removedOnExit = true;
                    Application.Current.Exit += (s, e) => Remove();
                }

                window.Hide();
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("The system tray icon couldn't be shown, so Frosty was minimized instead: {0}", e.Message);
                Remove();
                window.WindowState = WindowState.Minimized;
            }
        }

        public static void Restore()
        {
            Remove();
            if (window == null)
                return;

            window.Show();
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
            window.Activate();
        }

        public static void Remove()
        {
            if (icon == null)
                return;

            System.Drawing.Icon image = icon.Icon;
            icon.Visible = false;
            icon.ContextMenuStrip?.Dispose();
            icon.Dispose();
            image?.Dispose();
            icon = null;
        }

        private static void Exit()
        {
            Remove();
            window?.Close();
        }

        // the icon is removed inside these, so they run after its own click has finished
        private static void Later(Action action)
        {
            Application.Current.Dispatcher.BeginInvoke(action);
        }

        private static System.Drawing.Icon LoadIcon()
        {
            try
            {
                using (Stream stream = Application.GetResourceStream(new Uri("pack://application:,,,/FrostyModManager;component/AppIcon.ico")).Stream)
                    return new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
            }
            catch (Exception)
            {
                return System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetEntryAssembly().Location);
            }
        }
    }
}
