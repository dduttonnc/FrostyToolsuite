using FrostySdk;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Navigation;

namespace Frosty.Core.Windows
{
    /// <summary>
    /// Interaction logic for AboutWindow.xaml
    /// </summary>
    public partial class AboutWindow
    {
        public AboutWindow()
        {
            InitializeComponent();

            Window mainWin = Application.Current.MainWindow;
            if (mainWin != null)
            {
                Icon = mainWin.Icon;
            }
            
            if (!App.IsEditor)
            {
                Title = "About Universal Frosty Mod Manager";
                
                using (StreamReader reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Frosty.Core.CreditsFMM.txt")))
                {
                    creditsTextBox.Text = reader.ReadToEnd();
                }

                managerLogoPanel.Visibility = Visibility.Visible;
                editorLogoPanel.Visibility = Visibility.Collapsed;
            }

            if (App.ShowDiscordLinks)
            {
                generalSupportPanel.Visibility = Visibility.Visible;
                originalFrostyPanel.Visibility = Visibility.Visible;
            }

            versionTextBox.Text = "Version " + App.FullVersion;
        }

        private void hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            System.Diagnostics.Process.Start(e.Uri.ToString());
        }
    }
}
