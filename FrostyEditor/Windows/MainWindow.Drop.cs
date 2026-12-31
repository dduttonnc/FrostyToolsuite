using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrostyEditor.Windows
{
    // [Fork] files dragged in from Windows: onto an asset they are imported into it, a project or mod opens
    public partial class MainWindow
    {
        private class FileLanding
        {
            public FrameworkElement Place;
            public string Text;
            // null when the place doesn't take the file
            public Action Import;
        }

        private DropHint dropHint;
        private object dropOver, dropData;
        private bool isDropAdded, isDropLeaving;
        private FileLanding landing;

        private void TakeFiles(Window window)
        {
            window.AllowDrop = true;
            window.PreviewDragEnter += Files_Over;
            window.PreviewDragOver += Files_Over;
            window.PreviewDragLeave += Files_Leave;
            window.PreviewDrop += Files_Drop;
            window.DragEnter += Other_Over;
            window.DragOver += Other_Over;
        }

        private void LeaveFiles(Window window)
        {
            window.AllowDrop = false;
            window.PreviewDragEnter -= Files_Over;
            window.PreviewDragOver -= Files_Over;
            window.PreviewDragLeave -= Files_Leave;
            window.PreviewDrop -= Files_Drop;
            window.DragEnter -= Other_Over;
            window.DragOver -= Other_Over;
        }

        private void Files_Over(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;
            e.Handled = true;
            isDropLeaving = false;
            FindLanding((Window)sender, e);
            e.Effects = landing?.Import != null ? DragDropEffects.Copy : DragDropEffects.None;
        }

        // the Editor's own tabs can only go to other tabs
        private void Other_Over(object sender, DragEventArgs e)
        {
            if (Above(e.OriginalSource).Any(element => element is FrostyTabItem))
                return;
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        // this also comes at every step from one element to the next
        private void Files_Leave(object sender, DragEventArgs e)
        {
            isDropLeaving = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                if (isDropLeaving)
                    ClearLanding();
            }));
        }

        private void Files_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;
            e.Handled = true;
            Window window = (Window)sender;
            FindLanding(window, e);
            Action import = landing?.Import;
            ClearLanding();
            e.Effects = import != null ? DragDropEffects.Copy : DragDropEffects.None;
            if (import == null)
                return;
            // the program that the file comes from waits until this is over
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                window.Activate();
                import();
            }));
        }

        private void ClearLanding()
        {
            dropHint?.Hide();
            dropHint = null;
            landing = null;
            dropOver = dropData = null;
        }

        private void FindLanding(Window window, DragEventArgs e)
        {
            bool isAdded = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey);
            if (dropData == e.Data && dropOver == e.OriginalSource && isDropAdded == isAdded)
                return;

            FrameworkElement place = landing?.Place;
            string text = landing?.Text;
            dropData = e.Data;
            dropOver = e.OriginalSource;
            isDropAdded = isAdded;
            landing = LandingOf(window, e.Data.GetData(DataFormats.FileDrop) as string[] ?? new string[0], e.OriginalSource, isAdded);
            if (dropHint != null && landing?.Place == place && landing?.Text == text)
                return;
            dropHint?.Hide();
            dropHint = landing == null ? null : DropHint.Show(window.Content as FrameworkElement, landing.Place, landing.Text, landing.Import != null);
        }

        private FileLanding LandingOf(Window window, string[] files, object source, bool isAdded)
        {
            if (files.Length == 0 || files.Any(Directory.Exists))
                return null;

            string name = files.Length == 1 ? Path.GetFileName(files[0]) : files.Length + " files";
            if (files.All(IsImportable))
            {
                FrameworkElement all = window.Content as FrameworkElement;
                if (isAdded || files.Length > 1)
                    return new FileLanding { Place = all, Text = "Import " + name + " into the open project", Import = () => ImportDropped(files) };
                return new FileLanding
                {
                    Place = all, Text = "Open " + name + "\nHold Ctrl to import it into the open project instead",
                    Import = () => FrostyOpenFileDialog.Give(files[0], () => openModMenuItem_Click(this, new RoutedEventArgs()))
                };
            }

            if (!(AssetUnder(source, out FrameworkElement place, out object over) is EbxAssetEntry entry) || entry.Type == "EncryptedAsset")
                return null;
            string[] own = OwnImports(entry), kinds = own.Concat(PlainImports(entry)).ToArray();
            string kind = Path.GetExtension(files[0]).TrimStart('.').ToLowerInvariant();
            if (files.Length > 1)
                return new FileLanding { Place = place, Text = "One file at a time" };
            if (!kinds.Contains(kind))
                return new FileLanding { Place = place, Text = entry.Filename + (kinds.Length == 0 ? " takes no files" : " takes " + string.Join(", ", kinds.Select(each => "." + each)) + " files") };
            return new FileLanding { Place = place, Text = "Import " + name + " into " + entry.Filename, Import = () => ImportDropped(files[0], entry, own.Contains(kind), over) };
        }

        private static IEnumerable<DependencyObject> Above(object source)
        {
            for (DependencyObject at = source as DependencyObject; at != null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
                yield return at;
        }

        // a tile, a row, a tab, or the open asset anywhere in its view
        private AssetEntry AssetUnder(object source, out FrameworkElement place, out object over)
        {
            AssetEntry found = null;
            place = null;
            over = null;
            foreach (FrameworkElement element in Above(source).OfType<FrameworkElement>())
            {
                if (element is FrostyTabItem tab)
                {
                    place = tab;
                    return (tab.Content as FrostyAssetEditor)?.AssetEntry;
                }
                AssetEntry here = element.DataContext as AssetEntry ?? (element.DataContext as ChangeRow)?.Shown;
                if (here != null)
                {
                    found = here;
                    place = element;
                }
                else if (found != null)
                    return found;
                over = over ?? element.DataContext;
                if (element is FrostyAssetEditor editor)
                {
                    place = editor;
                    return editor.AssetEntry;
                }
            }
            return found;
        }

        private static AssetDefinition DefinitionOf(AssetEntry entry) => App.PluginManager.GetAssetDefinition(entry.Type) ?? new AssetDefinition();

        private static string[] OwnImports(AssetEntry entry) => DefinitionOf(entry).EditorImports;

        // of two kinds with the same ending, like .bin, it's the first one, as in the Import window
        private static IEnumerable<string> PlainImports(AssetEntry entry)
        {
            List<AssetImportType> types = new List<AssetImportType>();
            DefinitionOf(entry).GetSupportedImportTypes(types);
            return types.SelectMany(type => type.Extension.Split(';')).Select(ending => ending.TrimStart('*', '.')).Distinct();
        }

        private void ImportDropped(string[] projects)
        {
            Notices.ShowBeforeImport(Frosty.Core.App.WorkWindow);
            ImportProjects(projects.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToList());
        }

        private void ImportDropped(string file, EbxAssetEntry entry, bool isOwn, object over)
        {
            if (!isOwn || entry.IsLocked)
            {
                FrostyOpenFileDialog.Give(file, () => ImportAsset(entry));
                return;
            }

            CommitTyped();
            OpenAsset(entry);
            WhenFree(() =>
            {
                FrostyAssetEditor editor = (TabControl.SelectedItem as FrostyTabItem)?.Content as FrostyAssetEditor;
                if (editor == null || editor.IsReadOnly || editor.AssetEntry?.Name != entry.Name)
                    return;
                FrostyOpenFileDialog.Give(file, () =>
                {
                    if (!editor.ImportDropped(over))
                        FindToolbarItem("Import")?.Command.Execute(null);
                });
            });
        }
    }
}
