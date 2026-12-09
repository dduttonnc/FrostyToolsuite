using FrostySdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FrostyModManager.Windows
{
    // [DAI fix] which games are tested, untested or not supported, from the same lists the Load Profile window uses
    public partial class SupportedGamesWindow
    {
        public SupportedGamesWindow()
        {
            InitializeComponent();

            List<string> known = ProfilesLibrary.ProfileKeys.ToList();
            List<string> tested = known.Where(PrelaunchWindow2.IsTested).ToList();
            List<string> notSupported = known.Where(PrelaunchWindow2.IsNotSupported).ToList();
            List<string> untested = known.Except(tested).Except(notSupported).ToList();

            AddSection("Supported", "SuccessBrush", "Tested with this version of Frosty.", tested, null);
            AddSection("Untested", "WarningBrush", "Frosty can load these, but nobody has tested them with this version yet. Frosty shows a warning before loading one. Games marked anti-cheat also get a warning before mods are applied: Frosty never bypasses anti-cheat.", untested, profile => PrelaunchWindow2.HasAntiCheat(profile) ? "anti-cheat" : null);
            AddSection("Not Supported", "SecondaryFontBrush", "Frosty won't load mods for these.", notSupported, PrelaunchWindow2.NotSupportedShort);
        }

        private void AddSection(string title, string brush, string description, List<string> profiles, Func<string, string> note)
        {
            if (profiles.Count == 0)
                return;

            TextBlock header = new TextBlock { Text = $"{title} ({profiles.Count})", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, sectionsPanel.Children.Count == 0 ? 0 : 16, 0, 2) };
            header.SetResourceReference(TextBlock.ForegroundProperty, brush);
            sectionsPanel.Children.Add(header);

            TextBlock info = new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            info.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
            sectionsPanel.Children.Add(info);

            foreach (var game in profiles.Select(key => new { Name = ProfilesLibrary.FindDisplayName(key), Key = key }).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                string extra = note?.Invoke(game.Key);
                TextBlock line = new TextBlock { Text = "•  " + game.Name + (string.IsNullOrEmpty(extra) ? "" : "  (" + extra + ")"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 1, 0, 1) };
                line.SetResourceReference(TextBlock.ForegroundProperty, "FontColor");
                sectionsPanel.Children.Add(line);
            }
        }

        private void closeButton_Click(object sender, RoutedEventArgs e) => Close();
    }
}
