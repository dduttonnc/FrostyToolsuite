using Frosty.Controls;
using Frosty.Core.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace FrostyEditor.Windows
{
    // [Fork] gives the small windows (Options, Import, questions) the look of the Unreal layout as they open. The windows themselves stay as they are
    public static class WindowLook
    {
        private const double TitleHeight = 31;
        private const double UsualTitleHeight = 23;
        private const double FooterHeight = 44;

        private static ResourceDictionary looks;

        private static readonly Dictionary<string, string> icons = new Dictionary<string, string>
        {
            { "OptionsWindow", "settings" }, { "DuplicateAssetWindow", "copy-plus" }, { "BatchExportWindow", "folder-output" }, { "ModSettingsWindow", "package" }, { "ImportProjectWindow", "import" },
            { "ImportNoticeWindow", "import" }, { "NameWindow", "pencil" }, { "AboutWindow", "info" }, { "GuideWindow", "book-open" }, { "ManageModDataWindow", "database" }, { "AssetInstancesWindow", "list-tree" },
            { "FrostyExceptionBox", "triangle-alert" }, { "SearchFindWindow", "search" }, { "EbxToXmlWindow", "upload" },
        };

        public static void Dress(FrostyDockableWindow window)
        {
            if (window.GetType().Namespace == "FrostyEditor.SceneryEditor")
                return;

            looks = looks ?? new ResourceDictionary { Source = new Uri("/FrostyEditor;component/Themes/UnrealWindowStyle.xaml", UriKind.Relative) };
            EditorLook.SetIsUnreal(window, true);
            window.Resources.MergedDictionaries.Add(looks);
            window.Template = (ControlTemplate)looks["UnrealWindowTemplate"];
            WindowChrome chrome = WindowChrome.GetWindowChrome(window);
            if (chrome != null)
                chrome.CaptionHeight = TitleHeight;

            window.SourceInitialized += (s, e) =>
            {
                EditorLook.SetIcon(window, window is FrostyImportExportBox box ? (box.IsImport ? "download" : "upload") : icons.TryGetValue(window.GetType().Name, out string icon) ? icon : null);
                Grow(window, TitleHeight - UsualTitleHeight);
                window.UpdateLayout();
                // a handful of settings needs no filter
                if (window is FrostyImportExportBox && FindIn<FrostyPropertyGrid>(window) is FrostyPropertyGrid grid)
                    grid.FilterBarVisible = false;
                ArrangeFooter(window);
                AlignCheckBoxes(window);
                ShowEveryRow(window);
                Center(window);
            };
        }

        // some check boxes have a label that is moved up by hand to fit the usual look
        private static void AlignCheckBoxes(DependencyObject at)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(at, i);
                if (child is CheckBox box && box.Content is Label label && label.Margin.Top < 0)
                {
                    label.Margin = new Thickness();
                    label.Padding = new Thickness(5, 0, 0, 0);
                    box.VerticalContentAlignment = VerticalAlignment.Center;
                }
                AlignCheckBoxes(child);
            }
        }

        // import and export settings show without scrolling
        private static void ShowEveryRow(Window window)
        {
            if (!(window is FrostyImportExportBox) || FindIn<FrostyPropertyGrid>(window) is null)
                return;
            window.UpdateLayout();
            ScrollViewer scroller = FindIn<ScrollViewer>(FindIn<FrostyPropertyGrid>(window), viewer => viewer.Name != "PART_ContentHost");
            if (scroller != null && scroller.ScrollableHeight > 0)
                window.Height += Math.Min(scroller.ScrollableHeight + 6, 300);
        }

        // some windows name no place, or the middle of an owner they don't have
        private static void Center(Window window)
        {
            Window over = Frosty.Core.App.WorkWindow;
            bool hasPlace = window.WindowStartupLocation == WindowStartupLocation.CenterScreen || window.Owner != null && window.WindowStartupLocation == WindowStartupLocation.CenterOwner;
            CompositionTarget target = over == null || over == window ? null : PresentationSource.FromVisual(over)?.CompositionTarget;
            if (hasPlace || target == null || over.WindowState == WindowState.Minimized)
                return;
            window.UpdateLayout();
            Point corner = target.TransformFromDevice.Transform(over.PointToScreen(new Point()));
            window.Left = Math.Max(SystemParameters.VirtualScreenLeft, corner.X + (over.ActualWidth - window.ActualWidth) / 2);
            window.Top = Math.Max(SystemParameters.VirtualScreenTop, corner.Y + (over.ActualHeight - window.ActualHeight) / 2);
        }

        // a window that keeps its size between starts would get bigger every time
        private static void Grow(Window window, double height)
        {
            if (window.ResizeMode == ResizeMode.NoResize && window.SizeToContent == SizeToContent.Manual && !double.IsNaN(window.Height))
                window.Height += height;
        }

        // the main button comes first, on the left, then the others
        private static void ArrangeFooter(Window window)
        {
            if (VisualTreeHelper.GetChildrenCount(window) == 0)
                return;

            FrameworkElement root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            double Left(FrameworkElement element) => element.TransformToAncestor(root).Transform(new Point()).X;
            double Bottom(FrameworkElement element) => element.TransformToAncestor(root).Transform(new Point(0, element.ActualHeight)).Y;

            Button main = ButtonsIn(root).Where(button => button.IsVisible && root.ActualHeight - Bottom(button) < 22 && (button.Content as string == "OK" || Left(button) + button.ActualWidth > root.ActualWidth - 40)).OrderByDescending(Left).FirstOrDefault();
            if (main == null)
                window.KeyDown += CloseOnEscape;
            else if (window is FrostyMessageBox && main.Content as string == "OK")
                main.IsDefault = true;
            if (main == null || Left(main) < 60 || main.Content as string == "Cancel")
                return;

            if (main.Parent is Border || main.Parent is Grid alone && alone.Children.Count == 1)
            {
                StyleButton(main, true);
                main.HorizontalAlignment = HorizontalAlignment.Left;
                main.Margin = new Thickness(12, 0, 0, 0);
                main.IsCancel = true;
                if (GridWithRow(main, root, out RowDefinition own) != null)
                    MakeRoom(window, own);
                return;
            }

            // everything in the same low row belongs to it
            Panel footer = null;
            for (DependencyObject at = VisualTreeHelper.GetParent(main); at != null && at != root; at = VisualTreeHelper.GetParent(at))
            {
                if (at is Panel panel && (footer == null || panel.ActualHeight <= 50))
                    footer = panel;
                else if (at is Panel || at is ItemsPresenter)
                    break;
            }
            if (footer == null)
                return;
            bool isWholeWindow = footer.ActualHeight > 50;
            int row = Grid.GetRow(main);

            List<Button> buttons = ButtonsIn(footer).Where(button => !isWholeWindow || (button.Parent == footer && Grid.GetRow(button) == row)).ToList();
            List<TextBlock> texts = isWholeWindow ? new List<TextBlock>() : footer.Children.OfType<TextBlock>().ToList();
            buttons = buttons.Where(button => button.IsVisible).OrderByDescending(Left).Concat(buttons.Where(button => !button.IsVisible).Reverse()).ToList();
            if (buttons.Any(button => !(button.Parent is Panel)))
                return;

            bool isAlone = buttons.Count(button => button.IsVisible) == 1;
            StackPanel line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            foreach (Button button in buttons)
            {
                ((Panel)button.Parent).Children.Remove(button);
                StyleButton(button, button == main);
                button.Margin = new Thickness(0, 0, 6, 0);
                if (isAlone && button == main || button.Content as string == "Cancel")
                    button.IsCancel = true;
                line.Children.Add(button);
            }
            foreach (TextBlock text in texts)
            {
                footer.Children.Remove(text);
                text.Margin = new Thickness(8, 0, 0, 0);
                text.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(text);
            }

            if (footer is Grid)
            {
                Grid.SetColumnSpan(line, 100);
                Grid.SetRow(line, isWholeWindow ? row : 0);
            }
            footer.Children.Add(line);
            if (!isWholeWindow)
                ClearSpaceAround(footer, root);
            GridWithRow(isWholeWindow ? line : (FrameworkElement)footer, root, out RowDefinition definition);
            MakeRoom(window, definition);
            line.UpdateLayout();
            double space = definition != null && definition.Height.IsAbsolute ? 0 : 8;
            line.Margin = new Thickness(Math.Max(0, 12 - Left(line)), space, 0, space);
        }

        private static void CloseOnEscape(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                ((Window)sender).Close();
        }

        private static void StyleButton(Button button, bool isMain)
        {
            button.Style = (Style)looks[isMain ? "UnrealMainButtonStyle" : "UnrealFilledButtonStyle"];
            button.ClearValue(FrameworkElement.WidthProperty);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.MinWidth = 84;
            button.Height = 28;
        }

        private static void MakeRoom(Window window, RowDefinition row)
        {
            if (row == null || !row.Height.IsAbsolute || row.Height.Value >= FooterHeight)
                return;
            double more = FooterHeight - row.Height.Value;
            row.Height = new GridLength(FooterHeight);
            Grow(window, more);
        }

        private static T FindIn<T>(DependencyObject parent, Func<T, bool> isRight = null) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                T found = child is T one && (isRight == null || isRight(one)) ? one : FindIn(child, isRight);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static IEnumerable<Button> ButtonsIn(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is Button button)
                    yield return button;
                else if (!(child is ItemsControl || child is FrostyPropertyGrid))
                {
                    foreach (Button inner in ButtonsIn(child))
                        yield return inner;
                }
            }
        }

        private static void ClearSpaceAround(FrameworkElement footer, FrameworkElement root)
        {
            for (FrameworkElement at = footer; at != null && at != root && at.ActualHeight <= 50; at = VisualTreeHelper.GetParent(at) as FrameworkElement)
                at.Margin = new Thickness(at.Margin.Left, 0, at.Margin.Right, 0);
        }

        // the row of the window's own grid that the footer sits in
        private static Grid GridWithRow(FrameworkElement element, FrameworkElement root, out RowDefinition definition)
        {
            definition = null;
            for (FrameworkElement at = element; at != null && at != root; at = VisualTreeHelper.GetParent(at) as FrameworkElement)
            {
                if (VisualTreeHelper.GetParent(at) is Grid grid && grid.RowDefinitions.Count > 1)
                {
                    definition = grid.RowDefinitions[Math.Min(Grid.GetRow(at), grid.RowDefinitions.Count - 1)];
                    return grid;
                }
            }
            return null;
        }
    }
}
