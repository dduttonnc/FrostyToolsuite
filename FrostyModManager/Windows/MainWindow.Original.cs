using Frosty.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FrostyModManager
{
    // [Fork] the Original layout (Options > Theme > Layout): the usual window with the sizes, pictures and grey groups it had before the themes
    public partial class MainWindow
    {
        private readonly List<SavedValue> originalSaved = new List<SavedValue>();
        private bool original;

        private void ApplyLook()
        {
            if (!OriginalLook.Apply())
                return;

            // these styles are built on the plain control styles, which have just changed
            Resources.BeginInit();
            try
            {
                RebaseStyle("ModTooltipListViewItemStyle", typeof(ListViewItem));
                RebaseStyle("DrawerItemStyle", typeof(ListBoxItem));
                RebaseStyle("AppliedModItemStyle", typeof(ListBoxItem));
                RebaseStyle("CollectionHeaderStyle", typeof(GridViewColumnHeader));
            }
            finally
            {
                Resources.EndInit();
            }
            ApplyOrderStyle();
        }

        private void RebaseStyle(string key, Type type)
        {
            Style old = (Style)Resources[key];
            Style style = new Style(type, (Style)Application.Current.FindResource(type));
            foreach (SetterBase setter in old.Setters)
                style.Setters.Add(setter);
            foreach (TriggerBase trigger in old.Triggers)
                style.Triggers.Add(trigger);
            Resources[key] = style;
        }

        private void EnterOriginal()
        {
            original = true;

            SetOldBrush(rootGrid, Panel.BackgroundProperty, "ListBackground");
            SetOldRows(v1Root, 22, 26);
            SetOldBrush(menu, Control.BackgroundProperty, "ControlBackground");
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
                SetOld(item, HeightProperty, 22.0);
            SetOld(launchConfigurationWindow, MenuItem.IconProperty, OldImage("Change"));
            SetOld(exitMenuItem, MenuItem.IconProperty, OldImage("Exit"));

            // top toolbar
            SetOldBrush(toolbarGrid, Panel.BackgroundProperty, "ListBackground");
            SetOldBrush(toolbarBorder, Border.BorderBrushProperty, "ControlBackground");
            SetOld(toolbarBorder, Border.BorderThicknessProperty, new Thickness(2, 0, 2, 0));
            SetOld(toolbarDock, MarginProperty, new Thickness(1));
            SetOldGroup(packGroup, new Thickness(0));
            SetOld(packGroup, Border.BorderThicknessProperty, new Thickness(0));
            SetOld(packGroup, Border.CornerRadiusProperty, new CornerRadius(0));
            SetOld(packGroup, HeightProperty, double.NaN);
            SetOld(packStack, MarginProperty, new Thickness(6, 0, 6, 0));
            SetOldBrush(packLabel, TextBlock.ForegroundProperty, "FontColor");
            SetOld(packsComboBox, HeightProperty, 22.0);
            SetOld(packsComboBox, MarginProperty, new Thickness(4, 0, 0, 0));
            SetOldIconButton(addProfileButton, "Plus");
            SetOldIconButton(removeProfileButton, "Minus");
            SetOldIconButton(importPackButton, "Import");
            SetOldIconButton(exportPackButton, "Export");
            SetOldGroup(launchGroup, new Thickness(1, 0, 0, 0));
            SetOldTextButton(launchButton, "Play", "Launch", new Thickness(0));
            SetOld((FrameworkElement)launchButton.Parent, MarginProperty, new Thickness(6, 0, 6, 0));
            SetOldBrush(toolbarToolsPanel, Panel.BackgroundProperty, "ControlBackground");
            SetOld(toolbarToolsPanel, MarginProperty, new Thickness(1, 0, 0, 0));
            SetOld(toolbarToolsPanel, VerticalAlignmentProperty, VerticalAlignment.Stretch);
            SetOldButton(buildModDataButton, new Thickness(6, 0, 0, 0));
            SetOldButton(advancedButton, new Thickness(4, 0, 6, 0));
            SetOldGroup(shortcutGroup, new Thickness(1, 0, 0, 0));
            SetOldButton(createShortcutButton, new Thickness(6, 0, 6, 0));
            SetOldBrush(paneButtonsBorder, Border.BorderBrushProperty, "ControlBackground");
            SetOld(paneButtonsBorder, Border.BorderThicknessProperty, new Thickness(0, 0, 2, 0));
            SetOldButton(showAvailableButton, new Thickness(0, 0, 4, 0));
            SetOldButton(showAppliedButton, new Thickness(0, 0, 4, 0));

            // the two panels
            SetOld(contentGrid, MarginProperty, new Thickness(0));
            SetOld(availablePanel, MarginProperty, new Thickness(0));
            SetOld(appliedPanel, MarginProperty, new Thickness(0));
            SetOldPanel(availablePanelGrid, availableDivider, availableModsTabControl);
            SetOldPanel(appliedPanelGrid, appliedDivider, tabControl);

            // Available Mods
            SetOldRows(availableTabGrid, 26, 26);
            SetOldToolbar(availableToolbar, availableToolbarDock, installGroup, applyGroup);
            SetOldTextButton(installModButton, "AddMod", "Add Mod(s)", new Thickness(0));
            SetOldTextButton(uninstallModButton, "RemoveMod", "Uninstall Mod(s)", new Thickness(4, 0, 0, 0));
            SetOldTextButton(addModButton, "Up", "Apply Mod(s)", new Thickness(0));
            ((Panel)addModButton.Content).Children[0].RenderTransform = new RotateTransform(90, 10, 10);
            SetOld(availableFilterDock, MarginProperty, new Thickness(0));
            SetOldFilterButton(appliedModsFilterButton, OldImage("CircleCheck"));
            SetOldFilterButton(notAppliedModsFilterButton, OldImage("CircleX"));
            SetOldFilterButton(rootDescriptionFilterButton, null);
            SetOldFilterButton(availableCollapseAllButton, null);
            SetOldFilterButton(availableExpandAllButton, null);
            SetOld(clearNewButton, HeightProperty, 22.0);
            SetOld(clearNewButton, Control.PaddingProperty, new Thickness(4, 0, 4, 0));
            SetOld(clearNewButton, MarginProperty, new Thickness(2, 0, 0, 0));
            SetOld(availableModsFilterTextBox, HeightProperty, 25.0);
            SetOld(availableModsFilterTextBox, MarginProperty, new Thickness(1, 1, 1, 0));
            SetOldBrush(availableModsStatusBar, Control.BackgroundProperty, "ControlBackground");
            SetOldBrush(availableModsStatusBar, Control.ForegroundProperty, "FontColor");
            SetOld(availableModsStatusBar, Control.BorderThicknessProperty, new Thickness(1));
            SetOld(availableModsStatusBar, Control.PaddingProperty, new Thickness(0));
            SetOldBrush(logBorder, Border.BorderBrushProperty, "ControlBackground");
            SetOld(logBorder, Border.BorderThicknessProperty, new Thickness(0, 2, 0, 0));

            // Applied Mods
            SetOldRows(appliedTabGrid, 26);
            SetOldToolbar(appliedToolbar, appliedToolbarDock, appliedButtonsGroup, orderGroup);
            SetOldListButton(downButton, "Down");
            SetOldListButton(upButton, "Up");
            SetOldListButton(removeButton, "Remove");
            SetOldListButton(separatorButton, "ModifyAction");
            SetOldFilterButton(appliedExpandAllButton, null);
            SetOldFilterButton(appliedCollapseAllButton, null);
            SetOldBrush(orderLabel, TextBlock.ForegroundProperty, "FontColor");
            SetOld(orderComboBox, HeightProperty, 22.0);
            SetOld(orderComboBox, MarginProperty, new Thickness(4, 0, 0, 0));

            // Resources
            SetOldRows(conflictsTabGrid, 26);
            SetOldToolbar(conflictsToolbar, conflictsToolbarDock, conflictsGroup);
            SetOld(conflictsListBorder, MarginProperty, new Thickness(2));
        }

        private void LeaveOriginal()
        {
            original = false;
            RestoreValues(originalSaved);
        }

        private void SetOld(DependencyObject target, DependencyProperty property, object value)
        {
            SaveValue(originalSaved, target, property);
            target.SetValue(property, value);
        }

        private void SetOldBrush(FrameworkElement target, DependencyProperty property, string key)
        {
            SaveValue(originalSaved, target, property);
            target.SetResourceReference(property, key);
        }

        private void SetOldRows(Grid grid, params double[] heights)
        {
            for (int i = 0; i < heights.Length; i++)
                SetOld(grid.RowDefinitions[i], RowDefinition.HeightProperty, new GridLength(heights[i]));
        }

        private void SetOldPanel(Grid panel, Grid divider, FrostyTabControl tabs)
        {
            SetOldRows(panel, 33, 2);
            SetOld(divider, HeightProperty, 2.0);
            SetOldBrush(divider, Panel.BackgroundProperty, "ControlBackground");
            SetOldBrush(tabs, StyleProperty, "OriginalPanelTabStyle");
        }

        // a grey block behind the buttons that belong together
        private void SetOldGroup(Border group, Thickness margin)
        {
            SetOldBrush(group, Border.BackgroundProperty, "ControlBackground");
            SetOld(group, MarginProperty, margin);
            SetOld(group, VerticalAlignmentProperty, VerticalAlignment.Stretch);
        }

        private void SetOldToolbar(Border toolbar, DockPanel dock, params Border[] groups)
        {
            SetOldBrush(toolbar, Border.BorderBrushProperty, "ControlBackground");
            SetOld(toolbar, Border.BorderThicknessProperty, new Thickness(0, 0, 0, 2));
            SetOld(dock, MarginProperty, new Thickness(1));
            foreach (Border group in groups)
            {
                SetOldGroup(group, new Thickness(0));
                if (group != orderGroup)
                    SetOld((FrameworkElement)group.Child, MarginProperty, group == appliedButtonsGroup ? new Thickness(4, 0, 4, 0) : new Thickness(6, 0, 6, 0));
            }
        }

        private void SetOldButton(ButtonBase button, Thickness margin)
        {
            SetOld(button, HeightProperty, 20.0);
            SetOld(button, Control.PaddingProperty, new Thickness(2));
            SetOld(button, MarginProperty, margin);
        }

        private void SetOldTextButton(Button button, string image, string text, Thickness margin)
        {
            Image picture = OldImage(image);
            picture.Margin = new Thickness(0, 0, image == "Play" ? 0 : image == "Up" ? 4 : 2, 0);
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(picture);
            content.Children.Add(new TextBlock { Text = text, Margin = new Thickness(2, 0, 3, 2), VerticalAlignment = VerticalAlignment.Center });
            SetOldButton(button, margin);
            SetOld(button, ContentProperty, content);
        }

        private void SetOldIconButton(Button button, string image)
        {
            SetOldButton(button, new Thickness(4, 0, 0, 0));
            SetOld(button, WidthProperty, 20.0);
            SetOld(button, ContentProperty, OldImage(image));
        }

        // a null picture keeps the button's own icon, for buttons the old window didn't have
        private void SetOldFilterButton(ButtonBase button, Image image)
        {
            SetOldButton(button, new Thickness(0));
            SetOld(button, WidthProperty, 22.0);
            if (image == null)
                return;
            image.Width = image.Height = 16;
            image.Margin = new Thickness(0, 0, 2, 0);
            SetOld(button, ContentProperty, image);
        }

        private void SetOldListButton(Button button, string image)
        {
            Image picture = OldImage(image);
            picture.Margin = new Thickness(0, 0, 2, 0);
            SetOldButton(button, new Thickness(0));
            SetOld(button, HeightProperty, double.NaN);
            SetOld(button, WidthProperty, double.NaN);
            SetOld(button, ContentProperty, picture);
        }

        private static Image OldImage(string name)
        {
            Image image = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/FrostyModManager;component/Images/" + name + ".png")) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Fant);
            return image;
        }
    }
}
