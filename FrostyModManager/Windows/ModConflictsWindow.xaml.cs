using Frosty.Controls;
using Frosty.Core;
using System;
using System.Collections.Generic;
using System.Windows;

namespace FrostyModManager
{
    public partial class ModConflictsWindow : FrostyDockableWindow
    {
        private readonly Func<List<ModConflictGroup>> find;
        private readonly Action modsChanged;
        private readonly string action;

        public bool Continue { get; private set; }

        // action is what happens on Continue ("Launch", "Build ModData"), or null when there is nothing to go on to
        public ModConflictsWindow(List<ModConflictGroup> groups, Func<List<ModConflictGroup>> inFind, Action inModsChanged, string inAction)
        {
            InitializeComponent();
            find = inFind;
            modsChanged = inModsChanged;
            action = inAction;

            if (action == null)
            {
                cancelButton.Visibility = Visibility.Collapsed;
                continueButton.Content = "OK";
            }
            else
            {
                continueButton.Content = action;
                continueButton.Width = double.NaN;
                continueButton.MinWidth = 90;
                continueButton.Padding = new Thickness(10, 0, 10, 0);
            }
            Show(groups);
        }

        private void Show(List<ModConflictGroup> groups)
        {
            groupsList.ItemsSource = groups;
            introText.Text = (groups.Count == 0)
                ? "No conflicts left."
                : "These applied mods change the same meshes or textures, and the winning mod replaces only part of the other one. In game that can look like a mix of both.\r\n\r\nThe mod higher in the load order wins each file both mods change. Turn off the mods you don't want, or choose Ignore if they are meant to be used together. Frosty doesn't pick for you.";
        }

        private void turnOffButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ModConflictMod mod)
            {
                mod.Applied.IsEnabled = false;
                modsChanged?.Invoke();
                Show(find());
            }
        }

        private void ignoreButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ModConflictGroup group)
            {
                ModConflicts.Ignore(group);
                Show(find());
            }
        }

        private void SaveChoice()
        {
            if (dontShowCheckBox.IsChecked == true)
            {
                Config.Add("WarnModConflicts", false);
                Config.Save();
            }
        }

        private void continueButton_Click(object sender, RoutedEventArgs e)
        {
            SaveChoice();
            Continue = true;
            Close();
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            SaveChoice();
            Close();
        }
    }
}
