using Microsoft.Win32;
using Ookii.Dialogs.Wpf;
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Frosty.Core.Controls
{
    public class FrostyOpenFileDialog
    {
        public string FileName => ofd.FileName;
        public string[] FileNames => ofd.FileNames;
        public int FilterIndex => ofd.FilterIndex;

        public bool Multiselect { get => ofd.Multiselect; set => ofd.Multiselect = value; }
        public string Title { get => ofd.Title; set => ofd.Title = value; }

        // [Fork] a file dropped on an asset, taken by the dialog of its import instead of asking
        private static string given;

        private string key;
        private OpenFileDialog ofd;

        public FrostyOpenFileDialog(string title, string filter, string inKey)
        {
            key = inKey + "ImportPath";
            DirectoryInfo di = new DirectoryInfo(Config.Get(key, new FileInfo(Assembly.GetExecutingAssembly().FullName).DirectoryName));

            ofd = new OpenFileDialog
            {
                Title = title,
                Filter = filter,
                Multiselect = false,
                InitialDirectory = di.Exists ? di.FullName : ""
            };
        }

        public bool ShowDialog()
        {
            if (TakeGiven() || ofd.ShowDialog() == true)
            {
                Config.Add(key, Path.GetDirectoryName(ofd.FileName));
                Config.Save();
                return true;
            }

            return false;
        }

        public static void Give(string file, Action import)
        {
            given = file;
            try
            {
                import();
            }
            finally
            {
                given = null;
            }
        }

        private bool TakeGiven()
        {
            string file = given;
            given = null;
            if (file == null)
                return false;
            string[] filter = ofd.Filter.Split('|');
            for (int i = 1; i < filter.Length; i += 2)
            {
                if (!filter[i].Split(';').Any(kind => file.EndsWith(kind.Trim().TrimStart('*'), StringComparison.OrdinalIgnoreCase)))
                    continue;
                ofd.FilterIndex = (i + 1) / 2;
                ofd.FileName = file;
                return true;
            }
            return false;
        }
    }

    public class FrostySaveFileDialog
    {
        public string FileName => sfd.FileName;
        public string InitialDirectory { get => sfd.InitialDirectory; set => sfd.InitialDirectory = value; }
        public int FilterIndex => sfd.FilterIndex;

        private string key;
        private SaveFileDialog sfd;

        public FrostySaveFileDialog(string title, string filter, string inKey, string filename = "", bool overwritePrompt = true)
        {
            key = inKey + "ExportPath";
            DirectoryInfo di = new DirectoryInfo(Config.Get(key, new FileInfo(Assembly.GetExecutingAssembly().FullName).DirectoryName));

            sfd = new SaveFileDialog
            {
                Title = title,
                Filter = filter,
                FileName = filename,
                OverwritePrompt = overwritePrompt,
                InitialDirectory = di.Exists ? di.FullName : ""
            };
        }

        public bool ShowDialog()
        {
            if (sfd.ShowDialog() == true)
            {
                Config.Add(key, Path.GetDirectoryName(sfd.FileName));
                Config.Save();
                return true;
            }

            return false;
        }
    }

    // [Editor fix] folder picker that starts where the last one was left
    public class FrostyOpenFolderDialog
    {
        public string SelectedPath => dialog.SelectedPath;

        private string key;
        private VistaFolderBrowserDialog dialog;

        public FrostyOpenFolderDialog(string title, string inKey)
        {
            key = inKey + "ImportFolder";
            string start = Config.Get(key, Config.Get(inKey + "ImportPath", ""));

            dialog = new VistaFolderBrowserDialog { Description = title, UseDescriptionForTitle = true };
            if (!string.IsNullOrEmpty(start) && Directory.Exists(start))
                dialog.SelectedPath = start.TrimEnd('\\') + "\\";
        }

        public bool ShowDialog()
        {
            if (dialog.ShowDialog() == true)
            {
                Config.Add(key, dialog.SelectedPath);
                Config.Save();
                return true;
            }

            return false;
        }
    }
}
