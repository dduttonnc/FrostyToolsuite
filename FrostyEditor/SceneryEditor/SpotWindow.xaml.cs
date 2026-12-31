using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Frosty.Controls;

namespace FrostyEditor.Scenery
{
    public partial class SpotWindow : FrostyDockableWindow
    {
        private readonly Func<Point3D, string> findProblem;

        public Point3D Spot { get; private set; }

        public SpotWindow(Func<Point3D, string> inFindProblem)
        {
            findProblem = inFindProblem;
            Resources.MergedDictionaries.Add(SceneryEditor.Look);
            InitializeComponent();
            // most of the time the numbers were copied somewhere
            if (Copied() is string text && text.Length < 200 && CameraSpot.PlaceIn(text) != null)
                numbersBox.Text = text.Trim();
            Loaded += (s, e) =>
            {
                numbersBox.Focus();
                numbersBox.SelectAll();
            };
        }

        private static string Copied()
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText() : null;
            }
            catch (ExternalException)
            {
                // another program has it open
                return null;
            }
        }

        private void NumbersBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            Point3D? spot = CameraSpot.PlaceIn(numbersBox.Text);
            string problem = spot != null ? findProblem(spot.Value) : numbersBox.Text.Trim() == "" ? "" : "It needs three numbers.";
            problemText.Text = problem ?? "";
            goButton.IsEnabled = problem == null;
            Spot = spot ?? new Point3D();
        }

        private void GoButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
