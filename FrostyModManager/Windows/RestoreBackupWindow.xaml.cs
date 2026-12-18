using Frosty.Controls;
using System;
using System.Linq;
using System.Windows;

namespace FrostyModManager
{
    public partial class RestoreBackupWindow : FrostyDockableWindow
    {
        private BackupTools.RestoreChoice answer = BackupTools.RestoreChoice.Cancel;

        private RestoreBackupWindow(BackupTools.RestoreInfo info)
        {
            InitializeComponent();
            // Font Size scales MaxHeight as the window loads
            MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height / FrostyFontScale.Scale);

            Window owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? Application.Current.MainWindow;
            if (owner != null && owner != this && owner.IsLoaded)
                Owner = owner;
            else
                WindowStartupLocation = WindowStartupLocation.CenterScreen;

            backupText.Text = info.Backup;
            everythingText.Text = info.Everything;
            notesText.Text = info.Notes;

            bool hasMods = info.ModsOnly != null;
            modsOnlyText.Text = info.ModsOnly;
            modsOnlyText.Visibility = hasMods ? Visibility.Visible : Visibility.Collapsed;
            modsOnlyButton.Visibility = hasMods ? Visibility.Visible : Visibility.Collapsed;
            if (!hasMods)
                everythingButton.Content = "Restore";

            if (info.NotInBackup.Count > 0)
            {
                headerGlyph.Visibility = Visibility.Visible;
                headerText.SetResourceReference(ForegroundProperty, "WarningBrush");
                missingTitle.Text = $"This backup doesn't have everything you have now. {(hasMods ? "Restore Everything" : "Restoring it")} takes these away:";
                missingList.ItemsSource = info.NotInBackup.Select(line => "• " + line).ToList();
                missingBox.Visibility = Visibility.Visible;
            }

            otherText.Text = info.OtherSettings;
            otherText.Visibility = (info.OtherSettings != null) ? Visibility.Visible : Visibility.Collapsed;
        }

        public static BackupTools.RestoreChoice Ask(BackupTools.RestoreInfo info)
        {
            RestoreBackupWindow win = new RestoreBackupWindow(info);
            win.ShowDialog();
            return win.answer;
        }

        private void everythingButton_Click(object sender, RoutedEventArgs e) => Close(BackupTools.RestoreChoice.Everything);

        private void modsOnlyButton_Click(object sender, RoutedEventArgs e) => Close(BackupTools.RestoreChoice.ModsOnly);

        private void cancelButton_Click(object sender, RoutedEventArgs e) => Close(BackupTools.RestoreChoice.Cancel);

        private void Close(BackupTools.RestoreChoice choice)
        {
            answer = choice;
            Close();
        }
    }
}
