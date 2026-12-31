using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using TestPlugin.Managers;

namespace TestPlugin.Controls
{
    // Classes that derive from FrostyBaseEditor are used for generic editors, they contain no boiler plate code for loading of any kind of
    // data, it is left up to the developer to decide on what the editor will do and how it will function.

    [TemplatePart(Name = PART_ListBox, Type = typeof(ListBox))]
    [TemplatePart(Name = PART_Contents, Type = typeof(TextBox))]
    [TemplatePart(Name = PART_DataExplorer, Type = typeof(FrostyDataExplorer))]
    [TemplatePart(Name = PART_RevertMenuItem, Type = typeof(MenuItem))]
    public class InitFSViewer : FrostyBaseEditor
    {
        private const string PART_ListBox = "PART_ListBox";
        private const string PART_Contents = "PART_Contents";
        private const string PART_DataExplorer = "PART_DataExplorer";
        private const string PART_RevertMenuItem = "PART_RevertMenuItem";

        private ListBox listBox;
        private TextBox contentsBox;
        private FrostyDataExplorer dataExplorer;
        private MenuItem revertMenuItem;

        private bool firstLoad = true;

        // [Fork] the Unreal layout has a template with none of the parts above
        private FsView view;
        public FsView View => view ?? (view = new FsView());
        private bool isHooked;

        static InitFSViewer()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(InitFSViewer), new FrameworkPropertyMetadata(typeof(InitFSViewer)));
        }

        public InitFSViewer()
        {
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            FsFileEntry picked = dataExplorer != null ? dataExplorer.SelectedAsset as FsFileEntry : view?.Picked?.Entry;
            if (!isHooked)
            {
                Loaded += InitFSViewer_Loaded;
                isHooked = true;
            }

            if (contentsBox != null)
                contentsBox.TextChanged -= ContentsBox_TextChanged;
            listBox = GetTemplateChild(PART_ListBox) as ListBox;
            contentsBox = GetTemplateChild(PART_Contents) as TextBox;
            dataExplorer = GetTemplateChild(PART_DataExplorer) as FrostyDataExplorer;
            revertMenuItem = GetTemplateChild(PART_RevertMenuItem) as MenuItem;

            if (dataExplorer == null)
            {
                if (picked != null)
                    View.Show(row => row.Entry == picked);
                return;
            }

            contentsBox.TextChanged += ContentsBox_TextChanged;
            dataExplorer.SelectionChanged += DataExplorer_SelectionChanged;
            listBox.SelectionChanged += ListBox_SelectionChanged;
            revertMenuItem.Click += RevertMenuItem_Click;

            firstLoad = true;
            if (IsLoaded)
                InitFSViewer_Loaded(this, null);
            // its folders are there once it has been drawn
            if (picked != null)
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => dataExplorer?.SelectAsset(picked)));
        }

        public override void Reload()
        {
            if (dataExplorer == null)
            {
                View.Refresh();
                return;
            }
            if (dataExplorer.SelectedAsset is FsFileEntry entry && ReadText(entry) is string text && text != contentsBox.Text)
                ShowText(text);
            dataExplorer.RefreshItems();
        }

        public override void ShowFile(AssetEntry entry)
        {
            if (dataExplorer == null)
                View.Show(row => row.Entry == entry);
        }

        internal static string ReadText(FsFileEntry entry)
        {
            Stream stream = App.AssetManager.GetCustomAsset("fs", entry);
            if (stream == null)
                return "";
            using (TextReader reader = new StreamReader(stream))
                return reader.ReadToEnd();
        }

        // false if that is what the file has already
        internal static bool SaveText(FsFileEntry entry, string text)
        {
            if (entry == null || text.Equals(ReadText(entry)))
                return false;

            // [Editor fix] letters such as an e with an accent were cut to one byte and came back as something else
            DbObject file = new DbObject();
            file.AddValue("name", entry.Name);
            file.AddValue("payload", new UTF8Encoding(false).GetBytes(text));
            DbObject fileStub = new DbObject();
            fileStub.AddValue("$file", file);

            using (DbWriter writer = new DbWriter(new MemoryStream()))
            {
                writer.Write(fileStub);
                App.AssetManager.ModifyCustomAsset("fs", entry.Name, writer.ToByteArray());
            }
            return true;
        }

        private void RevertMenuItem_Click(object sender, RoutedEventArgs e)
        {
            FsFileEntry entry = dataExplorer.SelectedAsset as FsFileEntry;
            if (entry == null)
                return;

            // [Editor fix] the text on the right goes back too, and closing the project asks to save
            App.AssetManager.RevertAsset(entry, suppressOnModify: false);
            ShowText(ReadText(entry));
            dataExplorer.RefreshItems();
        }

        private void ContentsBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SaveText(dataExplorer.SelectedAsset as FsFileEntry, contentsBox.Text);
            dataExplorer.RefreshItems();
        }

        private void DataExplorer_SelectionChanged(object sender, RoutedEventArgs e)
        {
            ShowText(ReadText(dataExplorer.SelectedAsset as FsFileEntry));
        }

        // [Editor fix] Ctrl+Z put the text of the file picked before into this one
        private void ShowText(string text)
        {
            contentsBox.IsUndoEnabled = false;
            contentsBox.Text = text;
            contentsBox.IsUndoEnabled = true;
        }

        private void ListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string filename = listBox.SelectedItem as string;
            byte[] buf = App.FileSystemManager.GetFileFromMemoryFs(filename);

            using (TextReader reader = new StreamReader(new MemoryStream(buf)))
                contentsBox.Text = reader.ReadToEnd();
        }

        private void InitFSViewer_Loaded(object sender, RoutedEventArgs e)
        {
            if (dataExplorer == null)
            {
                View.Refresh();
                return;
            }

            if (firstLoad)
            {
                //listBox.ItemsSource = App.FileSystem.EnumerateFilesInMemoryFs();

                dataExplorer.ItemsSource = App.AssetManager.EnumerateCustomAssets("fs");

                firstLoad = false;
            }
        }
    }
}
