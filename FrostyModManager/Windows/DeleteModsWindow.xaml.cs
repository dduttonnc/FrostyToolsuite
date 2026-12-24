using Frosty.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace FrostyModManager
{
    public partial class DeleteModsWindow : FrostyDockableWindow
    {
        public sealed class FileRow
        {
            public string Path { get; set; }
            public string Note { get; set; }
            public string Label { get; set; }
        }

        public sealed class ModRow
        {
            public string Title { get; set; }
            public string Status { get; set; }
            public string State { get; set; }
            public string Packs { get; set; }
            public List<FileRow> Files { get; set; }
            public List<FileRow> Kept { get; set; }
        }

        public enum Choice { No, Yes, BackUpFirst }

        public Choice Answer { get; private set; }
        public bool DontShowAgain => dontShowCheckBox.IsChecked == true;

        private DeleteModsWindow(Window owner)
        {
            InitializeComponent();
            // Font Size scales MaxHeight as the window loads
            MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height / FrostyFontScale.Scale);
            if (owner != null && owner.IsLoaded)
                Owner = owner;
            else
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        // packs: the packs each mod is applied in
        internal static DeleteModsWindow Warning(Window owner, List<ModDelete.Target> targets, Func<ModDelete.Target, List<string>> packs, List<string> missingFolders)
        {
            DeleteModsWindow win = new DeleteModsWindow(owner);
            bool one = targets.Count == 1;
            bool installed = targets.Any(target => target.Mod != null);
            win.headerText.Text = one ? $"Delete \"{targets[0].Title}\" everywhere?" : $"Delete these {targets.Count} mods everywhere?";
            win.messageText.Text = $"This deletes {(one ? "the mod" : "the mods")} from the Mod Manager AND from your input folders. To use {(one ? "it" : "them")} again, you'll have to download {(one ? "it" : "them")} again.\r\n\r\n"
                + $"The files go to the {RecycleBin.Name}. Other versions of a mod are left alone.\r\n\r\n{RecycleBin.Warning}";
            win.modsList.ItemsSource = targets.Select(target =>
            {
                List<string> applied = packs(target);
                ModRow row = Row(target, target.Files, "Stays:");
                row.Packs = applied.Count == 0 ? null : $"Taken out of {(applied.Count == 1 ? "pack" : "packs")}: {string.Join(", ", applied)}";
                return row;
            }).ToList();

            List<string> footer = new List<string>();
            if (installed)
                footer.Add("Only want it out of Frosty? Pick No and use Uninstall instead. That keeps your downloads.");
            AddMissing(footer, missingFolders);
            win.SetFooter(footer);
            win.dontShowText.Text = "Don't show this warning again";
            win.noButton.IsDefault = true;
            return win;
        }

        internal static DeleteModsWindow Report(Window owner, List<ModDelete.Target> targets, List<string> missingFolders, bool canTurnOff)
        {
            DeleteModsWindow win = new DeleteModsWindow(owner);
            win.Title = "Delete Everywhere Report";
            int whole = targets.Count(target => StateOf(target) == "All");
            int none = targets.Count(target => StateOf(target) == "None");
            win.headerText.Text = whole == targets.Count ? (whole == 1 ? "The mod was deleted" : $"All {whole} mods were deleted")
                : none == targets.Count ? (none == 1 ? "The mod was not deleted" : "None of the mods were deleted")
                : "Some files were not deleted";
            string brush = whole == targets.Count ? "SuccessBrush" : none == targets.Count ? "ErrorBrush" : "WarningBrush";
            win.headerText.SetResourceReference(ForegroundProperty, brush);
            win.headerGlyph.SetResourceReference(ForegroundProperty, brush);
            win.headerGlyph.Text = whole == targets.Count ? "" : "";

            List<string> text = new List<string>();
            if (targets.Any(target => target.Deleted.Any(file => !file.NotInBin)))
                text.Add($"Deleted files are in the {RecycleBin.Name}, where you can still get them back.");
            if (targets.Any(target => target.Kept.Count > 0))
                text.Add("Files marked Not deleted are where they were, with the reason under each. Downloads you don't want any more can be deleted by hand.");
            win.messageText.Text = string.Join("\r\n", text);
            win.messageText.Visibility = text.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            win.modsList.ItemsSource = targets.Select(target =>
            {
                ModRow row = Row(target, target.Deleted, "Not deleted:");
                row.State = StateOf(target);
                row.Status = row.State == "All" ? "Deleted" : row.State == "None" ? "Not deleted" : "Deleted, some files left";
                return row;
            }).ToList();

            List<string> footer = new List<string>();
            AddMissing(footer, missingFolders);
            win.SetFooter(footer);
            win.dontShowText.Text = "Don't show this report again";
            win.dontShowCheckBox.Visibility = canTurnOff ? Visibility.Visible : Visibility.Collapsed;
            win.yesButton.Visibility = Visibility.Collapsed;
            win.backUpButton.Visibility = Visibility.Collapsed;
            win.noButton.Content = "OK";
            win.noButton.IsDefault = true;
            return win;
        }

        internal static string StateOf(ModDelete.Target target)
        {
            if (!target.Removed && target.Deleted.Count == 0)
                return "None";
            return target.Kept.Count == 0 ? "All" : "Partly";
        }

        private static ModRow Row(ModDelete.Target target, List<ModDelete.PlannedFile> files, string keptLabel)
        {
            return new ModRow
            {
                Title = target.Title,
                Files = files.Select(file => new FileRow { Path = file.Path, Note = file.Note == null ? "" : $"  ({file.Note})" }).ToList(),
                Kept = target.Kept.Select(file => new FileRow { Path = file.Path, Note = Sentence(file.Reason), Label = keptLabel }).ToList()
            };
        }

        private static string Sentence(string reason) => char.ToUpper(reason[0]) + reason.Substring(1).TrimEnd('.') + ".";

        private static void AddMissing(List<string> lines, List<string> missingFolders)
        {
            if (missingFolders.Count > 0)
                lines.Add($"{(missingFolders.Count == 1 ? "This input folder" : "These input folders")} couldn't be opened, so copies in {(missingFolders.Count == 1 ? "it" : "them")} stay: {string.Join(", ", missingFolders)}");
        }

        private void SetFooter(List<string> lines)
        {
            footerText.Text = string.Join("\r\n\r\n", lines);
            footerText.Visibility = lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void showInFolder_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkContentElement)?.DataContext is FileRow file)
                MainWindow.ShowFileInFolder(file.Path, Path.GetFileName(file.Path));
        }

        private void yesButton_Click(object sender, RoutedEventArgs e) => Close(Choice.Yes);

        private void backUpButton_Click(object sender, RoutedEventArgs e) => Close(Choice.BackUpFirst);

        private void noButton_Click(object sender, RoutedEventArgs e) => Close(Choice.No);

        private void Close(Choice answer)
        {
            Answer = answer;
            Close();
        }
    }
}
