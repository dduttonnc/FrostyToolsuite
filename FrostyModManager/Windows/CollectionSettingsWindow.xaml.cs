using Frosty.Controls;
using System.Windows.Media.Imaging;
using System.IO;
using Frosty.Core.Mod;
using System.Collections.Generic;
using Frosty.Core.Controls;
using System.IO.Compression;
using Frosty.Core.Windows;
using System;

namespace FrostyModManager.Windows
{
    /// <summary>
    /// Interaction logic for ModSettingsWindow.xaml
    /// </summary>
    public partial class CollectionSettingsWindow : FrostyDockableWindow
    {
        private List<FrostyAppliedMod> availableMods;

        private List<FrostyMod> appliedMods = new List<FrostyMod>();

        private List<string> categories = new List<string>()
        {
            "Custom",
            "Audio",
            "Cosmetic",
            "Gameplay",
            "Graphic",
            "Map",
            "User Interface"
        };

        public CollectionSettingsWindow(List<FrostyAppliedMod> mods)
        {
            InitializeComponent();

            availableMods = mods;

            Loaded += ModSettingsWindow_Loaded;
        }

        private void ModSettingsWindow_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            modCategoryComboBox.ItemsSource = categories;

            if (modCategoryComboBox.SelectedIndex == 0)
            {
                modCategoryTextBox.IsEnabled = true;
            }
            else if (modCategoryComboBox.SelectedIndex < 0)
                modCategoryComboBox.SelectedIndex = 0;
            else
            {
                modCategoryTextBox.Text = categories[0];
                modCategoryTextBox.IsEnabled = false;
            }
        }

        private void cancelButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void saveButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (modTitleTextBox.Text == "" || modAuthorTextBox.Text == "" || modCategoryTextBox.Text == "" || modVersionTextBox.Text == "")
            {
                FrostyMessageBox.Show("Title, Author, Category and Version are mandatory fields", "Universal Frosty Mod Manager");
                return;
            }
            if (modLinkTextBox.Text != "" && (!Uri.IsWellFormedUriString(modLinkTextBox.Text, UriKind.RelativeOrAbsolute) || (!modLinkTextBox.Text.Contains("nexusmods.com") && !modLinkTextBox.Text.Contains("moddb.com"))))
            {
                FrostyMessageBox.Show("Link needs to be valid", "Universal Frosty Mod Manager");
                return;
            }

            // [Fork] Save can be pressed again after Cancel in the file dialog
            appliedMods.Clear();
            for (int i = 0; i < availableMods.Count; i++)
            {
                if (availableMods[i].WillApply && availableMods[i].Mod is FrostyMod fmod)
                    appliedMods.Add(fmod);
                else if (!availableMods[i].WillApply && availableMods[i].IsEnabled && !availableMods[i].IsSeparator)
                    App.Logger.LogWarning("{0} was left out: its files are no longer in the Mods folder", availableMods[i].Mod?.Filename ?? availableMods[i].BackupFileName);
                else if (availableMods[i].WillApply)
                    App.Logger.LogWarning("{0} was left out: a collection can't be put inside another collection", availableMods[i].Mod.Filename);
            }

            if (appliedMods.Count == 0)
            {
                FrostyMessageBox.Show("None of this pack's mods can go into a collection. Turn one on first, or check that Frosty's Mods folder is there.", "Universal Frosty Mod Manager");
                return;
            }

            CollectionManifest details = new CollectionManifest()
            {
                title = modTitleTextBox.Text,
                author = modAuthorTextBox.Text,
                category = modCategoryTextBox.Text,
                version = modVersionTextBox.Text,
                description = modDescriptionTextBox.Text,
                link = modLinkTextBox.Text,
            };

            FrostySaveFileDialog sfd = new FrostySaveFileDialog("Export Collection", "*.zip (Zip File) |*.zip", "");
            if (sfd.ShowDialog())
            {
                string error = null;
                string temp = sfd.FileName + ".tmp";
                bool written = false;
                FrostyTaskWindow.Show("Exporting Collection", "", (task) =>
                {
                    try
                    {
                        File.Delete(temp);
                        using (ZipArchive archive = ZipFile.Open(temp, ZipArchiveMode.Create))
                        {
                            FrostyModCollection collection = new FrostyModCollection(details, appliedMods);
                            collection.ModDetails.SetIcon(iconImageButton.GetImage());

                            if (ssImageButton1.GetImage() != null)
                                collection.ModDetails.AddScreenshot(ssImageButton1.GetImage());
                            if (ssImageButton2.GetImage() != null)
                                collection.ModDetails.AddScreenshot(ssImageButton2.GetImage());
                            if (ssImageButton3.GetImage() != null)
                                collection.ModDetails.AddScreenshot(ssImageButton3.GetImage());
                            if (ssImageButton4.GetImage() != null)
                                collection.ModDetails.AddScreenshot(ssImageButton4.GetImage());

                            ZipArchiveEntry manifestEntry = archive.CreateEntry(collection.Filename);
                            using (Stream stream = manifestEntry.Open())
                            {
                                byte[] buffer = collection.WriteCollection();

                                stream.Write(buffer, 0, buffer.Length);
                            }

                            foreach (FrostyMod mod in appliedMods)
                            {
                                archive.CreateEntryFromFile(mod.Path, mod.Filename);
                                if (!mod.NewFormat)
                                {
                                    List<string> parts = MainWindow.ModArchives(mod.Path);
                                    if (parts.Count == 0)
                                        throw new FileNotFoundException(mod.Filename + " has no .archive file in the Mods folder.");
                                    foreach (string part in parts)
                                        archive.CreateEntryFromFile(part, Path.GetFileName(part));
                                }
                            }

                            archive.Dispose();
                        }

                        // [Fork] an older zip of that name goes only once the new one is complete
                        written = true;
                        File.Delete(sfd.FileName);
                        File.Move(temp, sfd.FileName);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        error = ex.Message;
                        try
                        {
                            if (!written || File.Exists(sfd.FileName))
                                File.Delete(temp);
                        }
                        catch (Exception) { }
                    }
                });

                if (error != null)
                {
                    FrostyMessageBox.Show("The collection could not be exported.\r\n\r\n" + error, "Universal Frosty Mod Manager");
                    return;
                }

                DialogResult = true;
                Close();
            }
        }

        private bool FrostyImageButton_OnValidate(object sender, FileInfo fi, BitmapImage bimage)
        {
            FrostyImageButton btn = sender as FrostyImageButton;
            if (btn == iconImageButton)
            {
                if (bimage.PixelWidth > 128 || bimage.PixelHeight > 128)
                {
                    FrostyMessageBox.Show("Icon cannot be larger than 128x128");
                    return false;
                }
            }
            else
            {
                if (fi.Length > (5 * 1024 * 1024))
                {
                    FrostyMessageBox.Show("Screenshots cannot be larger than 5mb each");
                    return false;
                }
            }

            return true;
        }

        private void modCategoryComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (modCategoryComboBox.SelectedItem.ToString() == "Custom")
            {
                modCategoryTextBox.Text = "";
                modCategoryTextBox.IsEnabled = true;
            }
            else
            {
                modCategoryTextBox.Text = modCategoryComboBox.SelectedItem.ToString();
                modCategoryTextBox.IsEnabled = false;
            }
        }
    }
}
