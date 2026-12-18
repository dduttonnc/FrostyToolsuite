using Frosty.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace FrostyModManager
{
    public partial class GameWarningWindow : FrostyDockableWindow
    {
        private readonly Action openLink;

        public bool Continue { get; private set; }
        public bool DontWarnAgain => dontWarnCheckBox.IsChecked == true;

        public GameWarningWindow(string title, string text, IEnumerable<string> items, string continueText, string cancelText, string linkText, Action inOpenLink)
        {
            InitializeComponent();
            Title = title;
            messageText.Text = text;
            continueButton.Content = continueText;
            cancelButton.Content = cancelText;
            openLink = inOpenLink;

            List<string> list = items?.ToList();
            if (list != null && list.Count > 0)
            {
                itemsList.ItemsSource = list;
                itemsList.Visibility = Visibility.Visible;
            }
            if (linkText != null && openLink != null)
            {
                link.Inlines.Add(linkText);
                linkBlock.Visibility = Visibility.Visible;
            }
        }

        // [Fork] for a warning that should never be turned off: no tick box, Cancel is blue and picked by Enter
        public void CancelByDefault()
        {
            dontWarnCheckBox.Visibility = Visibility.Collapsed;
            cancelButton.IsDefault = true;
            cancelButton.Style = (Style)FindResource("AccentButtonStyle");
            continueButton.ClearValue(StyleProperty);
            Loaded += (s, e) => cancelButton.Focus();
        }

        private void link_Click(object sender, RoutedEventArgs e) => openLink?.Invoke();

        private void continueButton_Click(object sender, RoutedEventArgs e)
        {
            Continue = true;
            Close();
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e) => Close();
    }
}
