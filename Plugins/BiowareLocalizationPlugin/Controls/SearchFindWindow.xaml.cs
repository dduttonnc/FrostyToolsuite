using Frosty.Controls;
using System;
using System.Windows;
using System.Windows.Controls;

namespace BiowareLocalizationPlugin.Controls
{
    /// <summary>
    /// This is a non blocking dialog used to search for strings in the currently displayed texts.
    /// </summary>
    public partial class SearchFindWindow : FrostyDockableWindow
    {

        // this is the list box from the main edit window - we search and select directly on there!
        private readonly Func<ListBox> m_getTextList;

        public SearchFindWindow(Func<ListBox> inStringSelectionBox)
        {
            InitializeComponent();
            Owner = Application.Current.MainWindow;
            m_getTextList = inStringSelectionBox;

            searchTextField.Focus();
        }

        private void Close(object sender, RoutedEventArgs e)
        {
            Close();
        }

        /// <summary>
        /// Searches the text, if found the entry is selected and scrolled into view.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Search(object sender, RoutedEventArgs e)
        {

            string searchedFor = searchTextField.Text;
            if(searchedFor == null || searchedFor.Length == 0)
            {
                return;
            }

            bool? nullableSearchBackwards = backSearchCB.IsChecked;
            bool searchBackwards = nullableSearchBackwards.HasValue && nullableSearchBackwards.Value;

            bool? nullableSearchCaseSensitive = caseSensitiveSearchCB.IsChecked;
            bool searchCaseSensitive = nullableSearchCaseSensitive.HasValue && nullableSearchCaseSensitive.Value;

            Func<int, int> updFctn;
            if( searchBackwards)
            {
                updFctn = (int i) => --i;
            }
            else
            {
                updFctn = (int j) => ++j;
            }

            StringComparison comparisonType = searchCaseSensitive ? StringComparison.InvariantCulture : StringComparison.InvariantCultureIgnoreCase;

            ListBox textList = m_getTextList();
            int searchIndex = textList.SelectedIndex;
            searchIndex = updFctn(searchIndex);

            while(searchIndex >=0 && searchIndex < textList.Items.Count)
            {
                string queriedText = ((TextRow)textList.Items[searchIndex]).Text;

                if (queriedText.IndexOf(searchedFor, comparisonType) >= 0)
                {
                    textList.SelectedIndex = searchIndex;
                    textList.ScrollIntoView(textList.SelectedItem);
                    return;
                }

                searchIndex = updFctn(searchIndex);
            }
        }
    }
}
