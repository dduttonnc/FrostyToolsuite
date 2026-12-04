using Frosty.Core;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FrostyModManager
{
    // [DAI fix] Applied Mods: a category (separator) folds the mods shown under it. The load order is never changed by folding
    public partial class MainWindow
    {
        private const string FoldedCategoriesKey = "AppliedModsFoldedCategories";

        private HashSet<string> foldedCategories;
        private HashSet<FrostyAppliedMod> knownAppliedMods;
        private FrostyPack knownAppliedPack;

        private bool TopWins => orderComboBox.SelectedIndex == 1;

        // the rows from top to bottom as the list shows them
        private List<FrostyAppliedMod> AppliedDisplayOrder()
        {
            List<FrostyAppliedMod> rows = new List<FrostyAppliedMod>(selectedPack.AppliedMods);
            if (TopWins)
                rows.Reverse();
            return rows;
        }

        private string FoldKey(FrostyAppliedMod category) => selectedPack.Name + "/" + category.ModName;

        private void UpdateAppliedCategories()
        {
            if (selectedPack == null)
                return;

            if (foldedCategories == null)
                foldedCategories = new HashSet<string>(Config.Get<string>(FoldedCategoriesKey, "", ConfigScope.Game).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

            ApplyCategoryState();

            // a mod that was just applied is never left hidden inside a folded category
            if (knownAppliedPack == selectedPack && UnfoldCategoriesOf(selectedPack.AppliedMods.Where(mod => !knownAppliedMods.Contains(mod))))
                ApplyCategoryState();
            knownAppliedPack = selectedPack;
            knownAppliedMods = new HashSet<FrostyAppliedMod>(selectedPack.AppliedMods);
        }

        // hidden rows are never selected, so Remove and the move buttons only touch what is shown
        private void DeselectHiddenAppliedMods()
        {
            foreach (FrostyAppliedMod mod in appliedModsList.SelectedItems.Cast<FrostyAppliedMod>().Where(mod => mod.IsHiddenInCategory).ToList())
                appliedModsList.SelectedItems.Remove(mod);
        }

        private void ApplyCategoryState()
        {
            FrostyAppliedMod category = null;
            bool folded = false;
            int count = 0;

            foreach (FrostyAppliedMod mod in AppliedDisplayOrder())
            {
                if (mod.IsSeparator)
                {
                    category?.SetCategoryState(folded, false, count);
                    category = mod;
                    folded = foldedCategories.Contains(FoldKey(mod));
                    count = 0;
                }
                else
                {
                    mod.SetCategoryState(false, folded, 0);
                    count++;
                }
            }
            category?.SetCategoryState(folded, false, count);
        }

        private void SetCategoryFolded(FrostyAppliedMod category, bool folded)
        {
            if (folded ? foldedCategories.Add(FoldKey(category)) : foldedCategories.Remove(FoldKey(category)))
                Config.Add(FoldedCategoriesKey, string.Join("|", foldedCategories), ConfigScope.Game);
        }

        private bool UnfoldCategoriesOf(IEnumerable<FrostyAppliedMod> mods)
        {
            HashSet<FrostyAppliedMod> hidden = new HashSet<FrostyAppliedMod>(mods.Where(mod => mod.IsHiddenInCategory));
            if (hidden.Count == 0)
                return false;

            FrostyAppliedMod category = null;
            foreach (FrostyAppliedMod mod in AppliedDisplayOrder())
            {
                if (mod.IsSeparator)
                    category = mod;
                else if (category != null && hidden.Contains(mod))
                    SetCategoryFolded(category, false);
            }
            return true;
        }

        private void categoryFoldButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is FrostyAppliedMod category)
                ToggleCategory(category);
        }

        private void appliedModsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // the fold button has its own click
            if (e.ChangedButton == MouseButton.Left
                && !((e.OriginalSource as FrameworkElement)?.TemplatedParent is Button)
                && ItemsControl.ContainerFromElement(appliedModsList, e.OriginalSource as DependencyObject) is ListBoxItem item
                && item.DataContext is FrostyAppliedMod category)
            {
                ToggleCategory(category);
            }
        }

        private void ToggleCategory(FrostyAppliedMod category)
        {
            if (selectedPack == null || !category.IsSeparator)
                return;

            SetCategoryFolded(category, !category.IsFolded);
            UpdateAppliedCategories();
            DeselectHiddenAppliedMods();
            updateAppliedModButtons();
        }

        // Expand All and Collapse All, for the categories of the pack shown
        private void SetAllAppliedCategoriesFolded(bool folded)
        {
            if (selectedPack == null)
                return;

            if (foldedCategories == null)
                UpdateAppliedCategories();

            foreach (FrostyAppliedMod category in selectedPack.AppliedMods.Where(mod => mod.IsSeparator))
            {
                if (folded)
                    foldedCategories.Add(FoldKey(category));
                else
                    foldedCategories.Remove(FoldKey(category));
            }
            Config.Add(FoldedCategoriesKey, string.Join("|", foldedCategories), ConfigScope.Game);

            UpdateAppliedCategories();
            DeselectHiddenAppliedMods();
            updateAppliedModButtons();
        }

        private void appliedExpandAll_Click(object sender, RoutedEventArgs e) => SetAllAppliedCategoriesFolded(false);

        private void appliedCollapseAll_Click(object sender, RoutedEventArgs e) => SetAllAppliedCategoriesFolded(true);

        // each visible row with the rows folded under it, from top to bottom
        private List<List<FrostyAppliedMod>> AppliedBlocks()
        {
            List<List<FrostyAppliedMod>> blocks = new List<List<FrostyAppliedMod>>();
            foreach (FrostyAppliedMod mod in AppliedDisplayOrder())
            {
                if (mod.IsHiddenInCategory && blocks.Count > 0)
                    blocks[blocks.Count - 1].Add(mod);
                else
                    blocks.Add(new List<FrostyAppliedMod> { mod });
            }
            return blocks;
        }

        private void SetAppliedDisplayOrder(IEnumerable<FrostyAppliedMod> rows)
        {
            List<FrostyAppliedMod> order = rows.ToList();
            if (TopWins)
                order.Reverse();

            selectedPack.AppliedMods.Clear();
            selectedPack.AppliedMods.AddRange(order);
            selectedPack.Refresh();
        }

        // the Up and Down buttons while a category is folded: a folded category moves with its mods and is stepped over as one row
        private bool MoveAppliedRows(bool up)
        {
            List<List<FrostyAppliedMod>> blocks = AppliedBlocks();
            if (blocks.All(block => block.Count == 1))
                return false;

            HashSet<FrostyAppliedMod> selected = new HashSet<FrostyAppliedMod>(appliedModsList.SelectedItems.Cast<FrostyAppliedMod>());
            Func<List<FrostyAppliedMod>, bool> isSelected = block => selected.Contains(block[0]);
            bool shift = Keyboard.IsKeyDown(Key.LeftShift);

            if (shift && Keyboard.IsKeyDown(Key.LeftCtrl))
            {
                blocks = up
                    ? blocks.Where(isSelected).Concat(blocks.Where(block => !isSelected(block))).ToList()
                    : blocks.Where(block => !isSelected(block)).Concat(blocks.Where(isSelected)).ToList();
            }
            else
            {
                for (int step = 0; step < (shift ? 4 : 1); step++)
                {
                    for (int i = 1; i < blocks.Count; i++)
                    {
                        int at = up ? i : blocks.Count - 1 - i;
                        int next = up ? at - 1 : at + 1;
                        if (isSelected(blocks[at]) && !isSelected(blocks[next]))
                        {
                            List<FrostyAppliedMod> block = blocks[at];
                            blocks[at] = blocks[next];
                            blocks[next] = block;
                        }
                    }
                }
            }

            SetAppliedDisplayOrder(blocks.SelectMany(block => block));
            return true;
        }

        // after a drag and drop: folded mods stay under their category, and a mod dropped into a folded category opens it
        internal void AppliedModsDropped(List<List<FrostyAppliedMod>> blocksBefore, object dropped)
        {
            if (selectedPack == null)
                return;

            List<List<FrostyAppliedMod>> folded = blocksBefore.Where(block => block.Count > 1).ToList();
            if (folded.Count > 0)
            {
                HashSet<FrostyAppliedMod> hidden = new HashSet<FrostyAppliedMod>(folded.SelectMany(block => block.Skip(1)));
                List<FrostyAppliedMod> rows = AppliedDisplayOrder().Where(mod => !hidden.Contains(mod)).ToList();
                foreach (List<FrostyAppliedMod> block in folded)
                {
                    int index = rows.IndexOf(block[0]);
                    if (index != -1)
                        rows.InsertRange(index + 1, block.Skip(1));
                    else
                        rows.AddRange(block.Skip(1));
                }
                SetAppliedDisplayOrder(rows);
            }

            IEnumerable<FrostyAppliedMod> mods = dropped is FrostyAppliedMod single ? new[] { single } : (dropped as IEnumerable)?.OfType<FrostyAppliedMod>();
            UpdateAppliedCategories();
            if (mods != null && UnfoldCategoriesOf(mods))
                UpdateAppliedCategories();
            DeselectHiddenAppliedMods();
        }

        internal List<List<FrostyAppliedMod>> AppliedBlocksForDrop()
        {
            return selectedPack != null ? AppliedBlocks() : new List<List<FrostyAppliedMod>>();
        }
    }
}
