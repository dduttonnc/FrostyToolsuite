using Frosty.Core.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Frosty.Core.Managers
{
    public class NotificationManager
    {
        private readonly List<FrostyNotification> notifications = new List<FrostyNotification>();

        private void AddNotification(FrostyNotification notification)
        {
            if (App.EditorWindow is Window)
            {
                Window window = App.WorkWindow;
                notification.Owner = window;
                // [Fork] Left and Top of a maximized window are the ones from before
                Point corner = new Point(window.Left + window.ActualWidth, window.Top + window.ActualHeight);
                if (window.WindowState == WindowState.Maximized && PresentationSource.FromVisual(window) is PresentationSource source)
                    corner = source.CompositionTarget.TransformFromDevice.Transform(window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight)));
                notification.Top = corner.Y - notification.Height - 10;
                notification.Left = corner.X - notification.Width - 10;

                foreach (FrostyNotification existingNotification in notifications)
                {
                    existingNotification.Top -= 51;
                }

                notifications.Add(notification);
                notification.Show();
            }
            else
            {
                notification.Close();
            }
        }

        public void RemoveNotification(FrostyNotification notification)
        {
            notifications.Remove(notification);
            notification.Close();
        }

        public void RemoveAllNotifications()
        {
            notifications.ForEach(notification => notification.Close());
            notifications.Clear();
        }

        public async void Show(string text, int duration = 3)
        {
            if (Thread.CurrentThread == Application.Current.Dispatcher.Thread)
            {
                FrostyNotification notification = new FrostyNotification(text, duration);
                AddNotification(notification);
            }
            else
            {
                await Application.Current.Dispatcher.BeginInvoke((Action)(() =>
                {
                    FrostyNotification notification = new FrostyNotification(text, duration);
                    AddNotification(notification);
                }));
            }
        }
    }
}
