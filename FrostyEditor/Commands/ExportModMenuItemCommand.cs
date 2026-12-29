using Frosty.Controls;
using Frosty.Core.Controls;
using Frosty.Core.Windows;
using FrostyEditor.Scenery;
using FrostyEditor.Windows;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;

namespace FrostyEditor.Commands
{
    class ExportModMenuItemCommand : ICommand
    {
        public event EventHandler CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object parameter)
        {
            //return (App.AssetManager != null && App.AssetManager.GetModifiedCount() != 0);
            return (App.AssetManager != null);
        }

        public void Execute(object parameter)
        {
            FrostyPropertyGrid.CommitPendingEdit((parameter as MainWindow)?.tabContent);
            if (!SceneryEditorWindow.CommitTyped() || !SceneryEditorWindow.MayExport())
                return;

            if (App.AssetManager.GetModifiedCount() == 0)
            {
                MessageBoxResult result = FrostyMessageBox.Show("This project file has no modified assets. Do you wish to export anyway?", "Universal Frosty Editor", MessageBoxButton.YesNo);

                if (result == MessageBoxResult.Yes)
                {
                    ExportMod(parameter);
                }
            }
            else
            {
                ExportMod(parameter);
            }
        }

        private void ExportMod(object parameter)
        {
            MainWindow mainWin = parameter as MainWindow;
            ModSettingsWindow win = new ModSettingsWindow(mainWin.Project);
            win.ShowDialog();

            if (win.DialogResult == true)
            {
                FrostySaveFileDialog sfd = new FrostySaveFileDialog("Save Mod", "*.fbmod (Frosty Mod)|*.fbmod", "Mod");
                if (sfd.ShowDialog())
                {
                    string filename = sfd.FileName;

                    // [Editor fix] Cancel stops the export, as in Frosty 1.0.6.3
                    CancellationTokenSource cancelToken = new CancellationTokenSource();
                    string warning = null;
                    FrostyTaskWindow.Show("Saving Mod", "", (task) =>
                    {
                        try
                        {
                            mainWin.ExportMod(mainWin.Project.GetModSettings(), filename, false, cancelToken.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            App.Logger.Log("Mod export cancelled, nothing was written to {0}", System.IO.Path.GetFileName(filename));
                            return;
                        }
                        warning = SceneryReport.AfterExport(task, filename);
                    }, showCancelButton: true, cancelCallback: (task) => cancelToken.Cancel());
                    if (warning != null)
                        FrostyMessageBox.Show(warning, "Universal Frosty Editor");
                }
            }
        }
    }
}
