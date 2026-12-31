using System;
using System.Windows;
using System.Windows.Controls;
using Frosty.Controls;

namespace FrostyEditor.Scenery
{
    // the check's list before an export. It stays open, a list under a button closes with the next click
    public partial class CheckWindow : FrostyDockableWindow
    {
        private readonly Action checkAgain;

        public Panel Rows => rows;
        public ScrollViewer Scroller => scroller;

        public CheckWindow(Action inCheckAgain)
        {
            checkAgain = inCheckAgain;
            Resources.MergedDictionaries.Add(SceneryEditor.Look);
            InitializeComponent();
        }

        private void AgainButton_Click(object sender, RoutedEventArgs e) => checkAgain();

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    }
}
