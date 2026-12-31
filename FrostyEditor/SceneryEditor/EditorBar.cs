using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using FrostyEditor.Windows;

namespace FrostyEditor.Scenery
{
    // the main window's menu and icon bar once more, every item runs the one in the main window
    public class EditorBar
    {
        private readonly Action<Action> run;

        public Menu Menu { get; } = new Menu { Height = 22, Background = Brushes.Transparent };

        // what has to do with the project, and with the mod and the game
        public UIElement File { get; }
        public UIElement Mod { get; }

        // run gets every click, to do things before and after it
        public EditorBar(MainWindow mainWindow, Action<Action> inRun)
        {
            run = inRun;
            foreach (MenuItem item in mainWindow.menu.Items.OfType<MenuItem>())
                Menu.Items.Add(CopyOf(item));

            StackPanel file = new StackPanel { Orientation = Orientation.Horizontal };
            file.Children.Add(ButtonFor(mainWindow.SaveModMenuItem, "Save", null, "Saves the project (Ctrl+S)"));
            file.Children.Add(ButtonFor(mainWindow.SaveAsModMenuItem, "SaveAs", null, "Saves the project under another name (Ctrl+Shift+S)"));
            file.Children.Add(ButtonFor(mainWindow.OpenModMenuItem, "Open", null, "Opens a project (Ctrl+O)"));
            file.Children.Add(ButtonFor(mainWindow.NewModMenuItem, "New", null, "Starts a new project (Ctrl+N)"));
            Button import = new Button { Tag = "Import", ToolTip = "Brings the edits of another project or mod into this one, or those of a whole folder" };
            StackPanel words = new StackPanel { Orientation = Orientation.Horizontal };
            words.Children.Add(new TextBlock { Text = "Import" });
            words.Children.Add(new SceneIcon { Kind = "Down", Width = 12, Height = 12, Margin = new Thickness(5, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            import.Content = words;
            import.SetResourceReference(FrameworkElement.StyleProperty, "SceneryFlat");
            import.Click += (s, e) =>
            {
                ContextMenu list = new ContextMenu { PlacementTarget = import, Placement = PlacementMode.Bottom };
                list.Resources.MergedDictionaries.Add(SceneryEditor.Look);
                list.Items.Add(CopyOf(mainWindow.ImportProjectMenuItem));
                list.Items.Add(CopyOf(mainWindow.ImportFolderMenuItem));
                list.IsOpen = true;
            };
            file.Children.Add(import);
            File = file;

            StackPanel mod = new StackPanel { Orientation = Orientation.Horizontal };
            Button launch = ButtonFor(mainWindow.LaunchButton, "Play", "Launch", "Starts the game with this project");
            launch.SetResourceReference(Control.ForegroundProperty, "SuccessBrush");
            mod.Children.Add(launch);
            mod.Children.Add(ButtonFor(mainWindow.ExportModMenuItem, "Export", "Export to Mod", "Makes a mod of this project"));
            // what plugins add. The other bar belongs to the open tab
            mod.Children.Add(CopyOf(mainWindow.EditorToolbarItems));
            Mod = mod;
        }

        private Button ButtonFor(Control item, string icon, string text, string tip)
        {
            Button button = new Button { Tag = icon, Content = text, ToolTip = tip };
            button.SetResourceReference(FrameworkElement.StyleProperty, "SceneryFlat");
            button.SetBinding(UIElement.IsEnabledProperty, new Binding("IsEnabled") { Source = item });
            button.Click += (s, e) => run(() =>
            {
                if (item is MenuItem menuItem)
                    Click(menuItem, MenuItem.ClickEvent, menuItem.Command, menuItem.CommandParameter);
                else if (item is Button original)
                    Click(original, ButtonBase.ClickEvent, original.Command, original.CommandParameter);
            });
            return button;
        }

        #region -- Menu --

        private MenuItem CopyOf(MenuItem item)
        {
            MenuItem copy = new MenuItem
            {
                Header = CopyOf(item.Header),
                Icon = CopyOf(item.Icon),
                Height = item.Height,
                InputGestureText = item.InputGestureText,
                ToolTip = CopyOf(item.ToolTip),
                Visibility = item.Visibility,
                IsEnabled = item.IsEnabled,
                IsChecked = item.IsChecked,
                FontWeight = item.FontWeight,
                Focusable = item.Focusable,
                // a title can't be picked. The item's own IsHitTestVisible is false for everything in a closed menu
                IsHitTestVisible = item.Focusable
            };
            if (item.HasItems)
            {
                Fill(copy, item);
                copy.SubmenuOpened += (s, e) =>
                {
                    if (e.Source == copy)
                        Fill(copy, item);
                };
            }
            else
            {
                copy.Click += (s, e) =>
                {
                    e.Handled = true;
                    run(() => Click(item, MenuItem.ClickEvent, item.Command, item.CommandParameter));
                };
            }
            return copy;
        }

        // filled again on every opening, recent projects come and go
        private void Fill(MenuItem copy, MenuItem from)
        {
            copy.Items.Clear();
            foreach (object item in from.Items)
            {
                if (item is MenuItem menuItem)
                    copy.Items.Add(CopyOf(menuItem));
                else if (item is Separator)
                    copy.Items.Add(new Separator());
            }
        }

        #endregion

        #region -- Icons --

        private ItemsControl CopyOf(ItemsControl items)
        {
            ItemsControl copy = new ItemsControl { Margin = items.Margin, ItemsPanel = items.ItemsPanel, ItemTemplate = items.ItemTemplate };
            copy.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("ItemsSource") { Source = items });
            copy.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => run(() => { })));
            return copy;
        }

        #endregion

        private static void Click(UIElement item, RoutedEvent click, System.Windows.Input.ICommand command, object parameter)
        {
            item.RaiseEvent(new RoutedEventArgs(click, item));
            if (command?.CanExecute(parameter) == true)
                command.Execute(parameter);
        }

        // an element can only be in one window
        private static object CopyOf(object content)
        {
            switch (content)
            {
                case Image image:
                    Image picture = new Image { Source = image.Source, Width = image.Width, Height = image.Height };
                    RenderOptions.SetBitmapScalingMode(picture, RenderOptions.GetBitmapScalingMode(image));
                    return picture;
                case Rectangle rectangle:
                    Rectangle shape = new Rectangle { Width = rectangle.Width, Height = rectangle.Height, OpacityMask = rectangle.OpacityMask?.Clone() };
                    shape.SetResourceReference(Shape.FillProperty, "FontColor");
                    return shape;
                case TextBlock text:
                    return new TextBlock { Text = text.Text, Margin = text.Margin, VerticalAlignment = text.VerticalAlignment };
                case ToolTip tip:
                    return CopyOf(tip.Content);
                case Panel panel:
                    StackPanel copy = new StackPanel { Orientation = (panel as StackPanel)?.Orientation ?? Orientation.Horizontal, Margin = panel.Margin };
                    foreach (UIElement child in panel.Children)
                    {
                        if (CopyOf((object)child) is UIElement copied)
                            copy.Children.Add(copied);
                    }
                    return copy;
                case UIElement _:
                    return null;
                default:
                    return content;
            }
        }
    }
}
