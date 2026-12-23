using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Frosty.Controls;

namespace FrostyModManager.Windows
{
    /// <summary>
    /// Interaction logic for AddProfileWindow.xaml
    /// </summary>
    public partial class AddProfileWindow
    {
        public string ProfileName { get; set; }
        private List<FrostyPack> packs;
        private string currentName;

        public AddProfileWindow(string title, string button, List<FrostyPack> frostyPacks, string renaming = null)
        {
            InitializeComponent();

            Title = title;
            addButton.Content = button;
            packs = frostyPacks;
            currentName = renaming;
            Loaded += (s, e) => profileNameTextBox.Focus();

            Window mainWin = Application.Current.MainWindow;
            if (mainWin != null)
            {
                double x = mainWin.Left + (mainWin.Width / 2.0);
                double y = mainWin.Top + (mainWin.Height / 2.0);

                Left = x - (Width / 2.0);
                Top = y - (Height / 2.0);
            }
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void addButton_Click(object sender, RoutedEventArgs e)
        {
            string profileName = profileNameTextBox.Text.Trim();
            
            if (string.IsNullOrWhiteSpace(profileName))
            {
                FrostyMessageBox.Show("Pack name cannot be empty", "Universal Frosty Mod Manager");
                return;
            }

            // [Fork] checked after trimming, so "Default " can't make a second Default pack; a rename only clashes with the other packs
            if (packs.Any(s => s.Name != currentName && string.Equals(s.Name, profileName, StringComparison.OrdinalIgnoreCase)))
            {
                FrostyMessageBox.Show("A pack with this name already exists", "Universal Frosty Mod Manager");
                return;
            }

            ProfileName = profileName;
            DialogResult = true;
            Close();
        }
    }
}
