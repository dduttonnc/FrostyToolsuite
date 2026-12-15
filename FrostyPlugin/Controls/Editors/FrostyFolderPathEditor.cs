using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Ookii.Dialogs.Wpf;

namespace Frosty.Core.Controls.Editors
{
    public class FrostyFolderPathEditor : FrostyTypeEditor<FrostyFolderPathControl>
    {
        public FrostyFolderPathEditor()
        {
            ValueProperty = FrostyFolderPathControl.TextProperty;
        }
    }

    // [DAI fix] several folders separated by "; ": the folder button opens a list to add, change or remove them, Clear removes them all
    public class FrostyFolderListEditor : FrostyFolderPathEditor
    {
        protected override void CustomizeEditor(FrostyFolderPathControl editor, FrostyPropertyGridItemData item)
        {
            base.CustomizeEditor(editor, item);
            editor.MultipleFolders = true;
            editor.ListTitle = item.DisplayName;
            editor.ListHint = "Frosty reads these folders, and the folders in them, for mods you haven't installed yet. Removing a folder here only takes it off the list.\r\n\r\nThe list is in priority order: 1 is the highest. When the same mod is in more than one folder, Not Installed shows the copy from the higher folder. Drag a folder, or use Move Up and Move Down, to change the order.";
        }
    }

    [TemplatePart(Name = PART_BrowseButton, Type = typeof(Button))]
    [TemplatePart(Name = PART_OpenButton, Type = typeof(Button))]
    [TemplatePart(Name = PART_ClearButton, Type = typeof(Button))]
    public class FrostyFolderPathControl : Control
    {
        private const string PART_BrowseButton = "PART_BrowseButton";
        private const string PART_OpenButton = "PART_OpenButton";
        private const string PART_ClearButton = "PART_ClearButton";
        
        private Button browseButton;
        private Button openButton;
        private Button clearButton;

        #region -- Properties --

        #region -- Text --
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(FrostyFolderPathControl), new FrameworkPropertyMetadata(""));
        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }
        #endregion

        #endregion

        private bool multipleFolders;
        public bool MultipleFolders
        {
            get => multipleFolders;
            set
            {
                multipleFolders = value;
                UpdateBrowseToolTip();
            }
        }

        public string ListTitle { get; set; } = "Folders";
        public string ListHint { get; set; } = "";
        public System.Func<string, string> FolderCheck { get; set; }

        private void UpdateBrowseToolTip()
        {
            if (browseButton != null && multipleFolders)
                browseButton.ToolTip = "Edit Folders";
            if (clearButton != null && multipleFolders)
                clearButton.ToolTip = "Clear All Folders";
        }

        private string[] FolderList => (Text ?? "").Split(';').Select(folder => folder.Trim()).Where(folder => folder != "").ToArray();

        static FrostyFolderPathControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyFolderPathControl), new FrameworkPropertyMetadata(typeof(FrostyFolderPathControl)));
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            Focusable = false;

            browseButton = GetTemplateChild(PART_BrowseButton) as Button;
            if (browseButton != null)
            {
                browseButton.Click += BrowseButton_Click;
            }
            
            openButton = GetTemplateChild(PART_OpenButton) as Button;
            if (openButton != null)
            {
                openButton.Click += OpenButton_Click;
            }
            
            clearButton = GetTemplateChild(PART_ClearButton) as Button;
            if (clearButton != null)
            {
                clearButton.Click += ClearButton_Click;
            }
            UpdateBrowseToolTip();
        }

        private void BrowseButton_Click(object sender, RoutedEventArgs e)
        {
            if (MultipleFolders)
            {
                Frosty.Core.Windows.FolderListWindow list = new Frosty.Core.Windows.FolderListWindow(ListTitle, ListHint, FolderList) { Owner = Window.GetWindow(this), FolderCheck = FolderCheck };
                if (list.ShowDialog() == true)
                    Text = string.Join("; ", list.Folders);
                return;
            }

            var fbd = new VistaFolderBrowserDialog();
            
            if (fbd.ShowDialog() == true)
            {
                if (!MultipleFolders)
                    Text = fbd.SelectedPath;
                else if (!FolderList.Contains(fbd.SelectedPath, System.StringComparer.OrdinalIgnoreCase))
                    Text = string.Join("; ", FolderList.Concat(new[] { fbd.SelectedPath }));
            }
        }
        
        private void OpenButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (string folder in MultipleFolders ? FolderList : new[] { Text })
            {
                if (Directory.Exists(folder))
                    Process.Start(folder);
            }
        }
        
        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            Text = "";
        }
    }
}
