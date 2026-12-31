using Frosty.Controls;
using System;
using System.Windows;
using System.Windows.Controls;

namespace FrostyEditor.Windows
{
    // [Fork] asks for a name, of a saved panel layout or of a bookmark
    public partial class NameWindow : FrostyDockableWindow
    {
        private readonly Func<string, string> problem;

        public string PickedName => NameBox.Text.Trim();

        public NameWindow(string title, string question, string name, Func<string, string> problem = null)
        {
            this.problem = problem;
            InitializeComponent();
            Title = title;
            Question.Text = question;
            NameBox.Text = name;
            Check();
            Loaded += (s, e) =>
            {
                NameBox.Focus();
                NameBox.SelectAll();
            };
        }

        private void NameBox_TextChanged(object sender, TextChangedEventArgs e) => Check();

        private void Check()
        {
            Hint.Text = problem?.Invoke(PickedName) ?? "";
            SaveButton.IsEnabled = PickedName.Length > 0 && Hint.Text.Length == 0;
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
