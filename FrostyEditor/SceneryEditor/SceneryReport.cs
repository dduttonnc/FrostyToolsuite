using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Frosty.Controls;
using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.IO;
using Frosty.Core.Mod;
using Frosty.Core.Windows;
using FrostyEditor.Windows;
using FrostySdk;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    // a text file in Logs with everything the project changes in the level, to find out why something doesn't show in the game.
    // After an export it also says whether all of it can be read back from the mod
    public class SceneryReport
    {
        private const string MessageTitle = "Scenery Editor";

        private readonly Level level = Level.Skyhold;
        private readonly StringBuilder lines = new StringBuilder();
        private readonly string modPath;
        private readonly HashSet<string> modNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> modLight = new List<string>();
        private readonly Dictionary<string, EbxAsset> modFiles = new Dictionary<string, EbxAsset>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> unreadable = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string modProblem;
        private int count, compared, missing, unread, lost;

        private class RoomPieces
        {
            public EbxAssetEntry Entry;
            public List<Piece> InProject, InMod;
            public string Problem;
        }

        public string FileName { get; private set; }

        private bool HasMod => modPath != null && modProblem == null;

        private SceneryReport(string inModPath)
        {
            modPath = inModPath;
        }

        private static FrostyProject OpenProject => ((MainWindow)Application.Current.MainWindow).Project;

        private static List<EbxAssetEntry> ChangedFiles() => App.AssetManager.EnumerateEbx(modifiedOnly: true).Where(e => Level.Skyhold.IsInside(e.Name)).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();

        // from the menu, about the project as it is now
        public static void Save()
        {
            if (!SceneryEditorWindow.CommitTyped())
                return;
            if (ChangedFiles().Count == 0)
            {
                FrostyMessageBox.Show("Your project changes nothing in Skyhold yet, so there is nothing to report.", MessageTitle);
                return;
            }
            SceneryReport report = new SceneryReport(null);
            FrostyTaskWindow.Show("Writing Report", "", task => report.Write(task));
            if (report.FileName != null)
                Process.Start("explorer.exe", "/select,\"" + Path.Combine(DiagnosticLog.LogsFolder, report.FileName) + "\"");
        }

        // gives back what to tell the user when something is missing in the mod. The mod is fine without the report, so nothing here may stop the export
        public static string AfterExport(FrostyTaskWindow task, string modPath)
        {
            try
            {
                if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition) || ChangedFiles().Count == 0)
                    return null;
                SceneryReport report = new SceneryReport(modPath);
                report.Write(task);
                App.Logger.Log("Scenery Editor: {0} The report is {1} in the Logs folder", report.Result, report.FileName);
                return report.missing == 0 && report.lost == 0 ? null : report.Result + (report.missing == 0 ? "" : " They won't show in the game.") + "\n\nThe report in the Logs folder says which ones:\n" + report.FileName;
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: no report could be written: {0}", e.GetBaseException().Message);
                return null;
            }
        }

        private string Result
        {
            get
            {
                string changes = count == 1 ? "1 change in Skyhold" : count + " changes in Skyhold";
                string rooms = (lost == 0 ? "" : lost == 1 ? " 1 hidden thing lost its switch, so it shows again." : " " + lost + " hidden things lost their switches, so they show again.") + (unread == 0 ? "" : unread == 1 ? " One room couldn't be read." : " " + unread + " rooms couldn't be read.");
                if (modPath == null)
                    return changes + ". No mod was checked." + rooms;
                if (modProblem != null)
                    return changes + ". The mod couldn't be checked: " + modProblem;
                if (missing != 0)
                    return missing + " of " + changes + (missing == 1 ? " is" : " are") + " MISSING in the mod." + rooms;
                return changes + (compared == count ? ", all of them are in the mod." : ", " + compared + " found in the mod.") + rooms;
            }
        }

        private void Write(FrostyTaskWindow task)
        {
            task.Update("Writing the scenery report");
            if (modPath != null)
                ReadMod();
            // the lists the rooms come from belong to the window's thread
            List<EbxAssetEntry> changed = null;
            OnWindowThread(() => changed = Room.Changed(level.Rooms()));
            List<RoomPieces> rooms = new List<RoomPieces>();
            foreach (EbxAssetEntry entry in changed)
            {
                task.Update(progress: rooms.Count * 100.0 / changed.Count);
                OnWindowThread(() => rooms.Add(ReadRoom(entry)));
            }
            AddRooms(rooms);
            OnWindowThread(AddFindings);
            AddFiles();
            string heading = null;
            OnWindowThread(() => heading = Heading());

            Directory.CreateDirectory(DiagnosticLog.LogsFolder);
            string name = "SceneryReport_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".txt";
            File.WriteAllText(Path.Combine(DiagnosticLog.LogsFolder, name), heading + lines);
            FileName = name;
        }

        private static void OnWindowThread(Action action) => Application.Current.Dispatcher.Invoke(action);

        // only names of files, a folder can have somebody's name in it
        private string Heading()
        {
            FrostyProject project = OpenProject;
            StringBuilder text = new StringBuilder();
            text.AppendLine("Scenery Editor report");
            text.AppendLine("If something doesn't look right in the game, send this file together with the newest log from the Mod Manager's Logs folder.");
            text.AppendLine();
            text.AppendLine("Date:            " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            text.AppendLine("Scenery Editor:  " + SceneryEditorWindow.BuildName);
            text.AppendLine("Editor:          " + Frosty.Core.App.Version);
            text.AppendLine("Game:            " + ProfilesLibrary.ProfileName + ", version " + Frosty.Core.App.FileSystemManager.Head);
            text.AppendLine("Project:         " + project.DisplayName + (App.AssetManager.GetDirtyCount() != 0 ? ", with changes that aren't saved" : ""));
            if (modPath != null)
                text.AppendLine("Mod:             " + Path.GetFileName(modPath) + ", \"" + project.ModSettings.Title + "\" " + project.ModSettings.Version);
            text.AppendLine("Plugins:         " + string.Join(", ", App.PluginManager.LoadedPlugins.Select(p => p.Name + " " + p.Version).OrderBy(p => p, StringComparer.OrdinalIgnoreCase)));
            if (DiagnosticLog.LogFilePath != null)
                text.AppendLine("Editor log:      " + Path.GetFileName(DiagnosticLog.LogFilePath));
            text.AppendLine();
            text.AppendLine(Result);
            return text.ToString();
        }

        private RoomPieces ReadRoom(EbxAssetEntry entry)
        {
            RoomPieces room = new RoomPieces { Entry = entry };
            try
            {
                room.InProject = new Room(level, entry).Pieces().OrderBy(p => p.Model, StringComparer.OrdinalIgnoreCase).ToList();
                if (HasMod)
                    room.InMod = new Room(level, entry, FromMod).Pieces();
            }
            catch (Exception e)
            {
                room.Problem = Reason(e);
            }
            return room;
        }

        private void AddRooms(List<RoomPieces> rooms)
        {
            // one that went into another room is there twice, only the new place counts
            foreach (Piece piece in rooms.Where(r => r.InProject != null).SelectMany(r => r.InProject).Where(p => p.From != null && p.From.Room != p.Room))
            {
                Piece old = rooms.FirstOrDefault(r => r.Entry == piece.From.Room)?.InProject?.FirstOrDefault(p => p.Id == piece.From.Id);
                if (old != null)
                    old.Copy = piece;
            }

            foreach (RoomPieces room in rooms.Where(r => r.Problem != null || r.InProject.Count != 0))
            {
                string friendly = Level.FriendlyName(room.Entry.Filename);
                lines.AppendLine();
                lines.AppendLine(room.Entry.Filename + (friendly != "" ? ", " + friendly : ""));
                if (room.Problem != null)
                {
                    unread++;
                    lines.AppendLine("  Couldn't be read" + (room.InProject != null ? " from the mod" : "") + ": " + room.Problem);
                }
                foreach (Piece piece in room.InProject ?? new List<Piece>())
                {
                    if (piece.IsBroken)
                    {
                        lost++;
                        lines.AppendLine("  LOST        " + piece.Model.PadRight(48) + "  The switch that hides it is missing in the project, so it isn't hidden. At " + piece.PositionText);
                        continue;
                    }
                    Piece found = room.InMod?.FirstOrDefault(p => IsSame(p, piece));
                    room.InMod?.Remove(found);
                    bool isMissing = room.InMod != null && found == null;
                    if (piece.Copy == null)
                    {
                        count++;
                        compared += room.InMod != null ? 1 : 0;
                        missing += isMissing ? 1 : 0;
                    }
                    lines.AppendLine("  " + (room.InMod == null ? "" : isMissing ? "MISSING     " : "in the mod  ") + Describe(piece));
                }
            }
        }

        // a moved one also needs its old place to be empty
        private static bool IsSame(Piece inMod, Piece piece)
        {
            if (inMod.Id != piece.Id)
                return false;
            // a mod has no angles, and what comes out of its numbers can be -180 for 180
            if (inMod.Matrix != null && inMod.Matrix == piece.Matrix)
                inMod.Transform = piece.Transform;
            return inMod.IsSame(piece) && inMod.IsMoved == piece.IsMoved && inMod.Switch == piece.Switch && inMod.HasMoreChecks == piece.HasMoreChecks && inMod.StaysSolid == piece.StaysSolid && inMod.From?.Id == piece.From?.Id && (piece.From == null || inMod.From.IsSame(piece.From));
        }

        private static string Describe(Piece piece)
        {
            string what = piece.From != null || piece.IsMoved || piece.Copy != null ? "Moved" : piece.IsGames ? "Hidden" : "Added";
            string from = piece.From != null && !piece.IsInPlace ? ", was at " + piece.From.PositionText + (piece.From.Room != piece.Room ? " in " + piece.From.Room.Filename : "") : "";
            return what.PadRight(8) + piece.Model.PadRight(40) + "  " + piece.ShownText + (piece.Finish != null && !piece.IsGames ? ", clean look" : "") + ", at " + piece.PositionText + from + ", in " + piece.File.Filename;
        }

        private void AddFindings()
        {
            List<SceneryCheck.Finding> findings;
            try
            {
                findings = SceneryCheck.Run(level, r => new Piece[0]);
            }
            catch (Exception e)
            {
                App.Logger.LogWarning("Scenery Editor: the changes couldn't be checked: {0}", e.GetBaseException().Message);
                return;
            }
            if (findings.Count == 0)
                return;
            lines.AppendLine();
            lines.AppendLine("What the check found");
            foreach (SceneryCheck.Finding finding in findings)
                lines.AppendLine("  " + finding.Kind.Name + ": " + finding.Name + (finding.Piece != Guid.Empty ? " in " + finding.Room.Filename : ""));
        }

        private void AddFiles()
        {
            lines.AppendLine();
            lines.AppendLine("Files of Skyhold in the project. When two mods have the same file, the game only gets the one of the mod that wins.");
            foreach (EbxAssetEntry entry in ChangedFiles())
                lines.AppendLine("  " + (!HasMod ? "" : modNames.Contains(entry.Name) ? "in the mod  " : "MISSING     ") + entry.Name);
            if (!HasMod || modLight.Count == 0)
                return;
            lines.AppendLine();
            lines.AppendLine("Files in the mod with the soft light of all of Skyhold. When two mods have them, the game only gets those of the mod that wins, and what the other one adds gets the light of the room around it.");
            modLight.ForEach(n => lines.AppendLine("  " + n));
        }

        // what the game gets with only this mod
        private EbxAsset FromMod(EbxAssetEntry entry)
        {
            if (unreadable.TryGetValue(entry.Name, out string problem))
                throw new InvalidDataException(entry.Filename + ", " + problem);
            return modFiles.TryGetValue(entry.Name, out EbxAsset asset) ? asset : entry.HasModifiedData ? App.AssetManager.GetEbx(entry, true) : null;
        }

        private void ReadMod()
        {
            try
            {
                using (FrostyModReader reader = new FrostyModReader(new FileStream(modPath, FileMode.Open, FileAccess.Read, FileShare.Read)))
                {
                    if (!reader.IsValid)
                        throw new InvalidDataException("it isn't a mod for this game");
                    reader.ReadModDetails();
                    foreach (BaseModResource resource in reader.ReadResources().Where(r => level.IsInside(r.Name)))
                    {
                        if (level.Light?.All.Contains(resource.Name.Substring(level.Path.Length), StringComparer.OrdinalIgnoreCase) == true)
                            modLight.Add(resource.Name);
                        if (resource.Type != ModResourceType.Ebx)
                            continue;
                        modNames.Add(resource.Name);
                        if (resource.HasHandler)
                            unreadable[resource.Name] = "a plugin saved it";
                        else if (resource.IsModified)
                            ReadFile(reader, resource);
                    }
                }
            }
            catch (Exception e)
            {
                modProblem = Reason(e);
            }
        }

        private void ReadFile(FrostyModReader reader, BaseModResource resource)
        {
            try
            {
                using (CasReader data = new CasReader(new MemoryStream(reader.GetResourceData(resource))))
                using (EbxReader ebx = EbxReader.CreateReader(new MemoryStream(data.Read()), Frosty.Core.App.FileSystemManager))
                    modFiles[resource.Name] = ebx.ReadAsset<EbxAsset>();
            }
            catch (Exception e)
            {
                unreadable[resource.Name] = Reason(e);
            }
        }

        // Windows puts whole paths into its messages
        private static string Reason(Exception e) => Regex.Replace(e.GetBaseException().Message, @"(?:[A-Za-z]:|\\)\\(?:[^\\:""\r\n]+\\)*", "");
    }
}
