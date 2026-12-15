using Frosty.Core.Sdk;
using Frosty.Core.IO;
using FrostySdk;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Frosty.Core.Windows
{
    public enum SdkUpdateTaskState
    {
        Inactive,
        Active,
        CompletedSuccessful,
        CompletedFail
    }

    public class SdkUpdateTask : INotifyPropertyChanged
    {
        public delegate bool TaskDelegate(SdkUpdateTask task, object state);

        public string DisplayName { get => displayName; set { displayName = value; NotifyPropertyChanged(); } }
        public SdkUpdateTaskState State { get => state; set { state = value; NotifyPropertyChanged(); } }
        public string StatusMessage { get => statusMessage; set { statusMessage = value; NotifyPropertyChanged(); } }
        public string FailMessage { get => failMessage; set { failMessage = value; NotifyPropertyChanged(); } }
        public TaskDelegate Task { get; set; }
        public CancellationToken CancelToken { get; set; }

        private string displayName;
        private SdkUpdateTaskState state;
        private string statusMessage;
        private string failMessage;

        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged([CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class SdkUpdateState
    {
        public Process Process;
        public long TypeInfoOffset;
        public ClassesSdkCreator Creator;
    }

    /// <summary>
    /// Interaction logic for SdkUpdateWindow.xaml
    /// </summary>
    public partial class SdkUpdateWindow
    {
        public string ProfileName => ProfilesLibrary.DisplayName;
        private SdkUpdateTask failedTask = null;
        private readonly CancellationTokenSource cancelSource = new CancellationTokenSource();
        private bool running;
        private bool writingSdk;

        public SdkUpdateWindow(Window owner)
        {
            InitializeComponent();
            Owner = owner;

            // [SDK fix] Skip keeps the current SDK, so it's only offered when there is one
            if (TypeLibrary.GetSdkVersion() == 0)
                skipButton.Visibility = Visibility.Collapsed;

            Closing += SdkUpdateWindow_Closing;
        }

        private void SkipButton_Click(object sender, RoutedEventArgs e)
        {
            App.Logger.LogWarning("SDK update skipped, the old SDK may not match the game");
            DialogResult = false;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            RequestCancel();
        }

        // [SDK fix] the window waits for the running step to stop, so nothing reads the game data while loading carries on
        private void SdkUpdateWindow_Closing(object sender, CancelEventArgs e)
        {
            if (!running)
                return;

            e.Cancel = true;
            RequestCancel();
        }

        private void RequestCancel()
        {
            if (writingSdk || cancelSource.IsCancellationRequested)
                return;

            cancelSource.Cancel();
            cancelButton.IsEnabled = false;
            cancelButton.Content = "Cancelling...";
        }

        private async void NextButton_Click(object sender, RoutedEventArgs e)
        {
            pageOne.Visibility = Visibility.Collapsed;
            pageTwo.Visibility = Visibility.Visible;

            // tasks to execute async
            List<SdkUpdateTask> tasks = new List<SdkUpdateTask>()
            {
                new SdkUpdateTask() { DisplayName = "Waiting for process to become active", Task = OnDetectRunningProcess },
                new SdkUpdateTask() { DisplayName = "Scanning for type info offset", Task = OnFindTypeInfoOffset },
                new SdkUpdateTask() { DisplayName = "Dumping types from memory", Task = OnGatherTypesFromMemory },
                new SdkUpdateTask() { DisplayName = "Cross referencing assets", Task = OnCrossReferenceAssets },
                new SdkUpdateTask() { DisplayName = "Creating SDK", Task = OnCreateSdk }
            };
            foreach (var task in tasks)
                task.CancelToken = cancelSource.Token;
            SdkUpdateTask createSdkTask = tasks[tasks.Count - 1];
            tasksListBox.ItemsSource = tasks;

            SdkUpdateState state = new SdkUpdateState();
            running = true;

            foreach (var task in tasks)
            {
                if (cancelSource.IsCancellationRequested)
                    break;

                // writing the SDK files can't be stopped halfway
                if (task == createSdkTask)
                {
                    writingSdk = true;
                    cancelButton.IsEnabled = false;
                }

                // set current task to active and execute
                task.State = SdkUpdateTaskState.Active;
                Stopwatch timer = Stopwatch.StartNew();
                await Task.Run(() => { task.Task(task, state); });
                task.StatusMessage = string.IsNullOrEmpty(task.StatusMessage)
                    ? $"{timer.Elapsed.TotalSeconds:0} s"
                    : $"{task.StatusMessage}, {timer.Elapsed.TotalSeconds:0} s";

                if (cancelSource.IsCancellationRequested && !writingSdk)
                    break;

                if (task.State == SdkUpdateTaskState.CompletedFail)
                {
                    failedTask = task;
                    break;
                }
            }

            running = false;
            if (cancelSource.IsCancellationRequested && !writingSdk)
            {
                App.Logger.LogWarning("SDK update cancelled, the old SDK may not match the game");
                DialogResult = false;
                return;
            }

            cancelButton.Visibility = Visibility.Collapsed;
            quitButton.Visibility = Visibility.Visible;
            successMessage.Visibility = (failedTask == null) ? Visibility.Visible : Visibility.Collapsed;
            failMessage.Text = (failedTask != null) ? failedTask.FailMessage : "";
            quitButton.IsEnabled = true;
            finishButton.IsEnabled = true;
        }

        private void QuitButton_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
            DialogResult = true;
            Close();
        }
        
        private void FinishButton_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(Assembly.GetEntryAssembly().Location);
            Application.Current.Shutdown();
            DialogResult = true;
            Close();
        }

        /// <summary>
        /// Waits for the game process to become active before completing
        /// </summary>
        private bool OnDetectRunningProcess(SdkUpdateTask task, object state)
        {
            Process foundProcess = null;
            SdkUpdateState updateState = state as SdkUpdateState;

            while (true)
            {
                if (task.CancelToken.IsCancellationRequested)
                    return false;

                foreach (var process in Process.GetProcesses())
                {
                    try
                    {
                        string processFilename = process.MainModule?.ModuleName;
                        if (string.IsNullOrEmpty(processFilename))
                            continue;

                        FileInfo fi = new FileInfo(processFilename);
                        if (fi.Name.IndexOf(ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            foundProcess = process;
                            break;
                        }
                    }
                    catch (Exception)
                    {
                        if (process.ProcessName.IndexOf(ProfilesLibrary.ProfileName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            task.FailMessage = "Unable to access the specified process";
                            task.StatusMessage = process.ProcessName;
                            task.State = SdkUpdateTaskState.CompletedFail;
                            return false;
                        }
                    }
                }

                if (foundProcess != null)
                {
                    while (foundProcess.MainWindowHandle == IntPtr.Zero)
                    {
                        if (task.CancelToken.IsCancellationRequested)
                            return false;
                        System.Threading.Thread.Sleep(TimeSpan.FromSeconds(1));
                    }

                    updateState.Process = foundProcess;
                    task.StatusMessage = foundProcess.ProcessName;
                    break;
                }
            }

            task.State = SdkUpdateTaskState.CompletedSuccessful;
            return true;
        }

        /// <summary>
        /// Locates the offset to the first type info object in the active games memory
        /// </summary>
        private bool OnFindTypeInfoOffset(SdkUpdateTask task, object state)
        {
            SdkUpdateState updateState = state as SdkUpdateState;
            long startAddress = updateState.Process.MainModule.BaseAddress.ToInt64();

            MemoryReader reader = new MemoryReader(updateState.Process, startAddress);
            if (reader == null)
            {
                task.State = SdkUpdateTaskState.CompletedFail;
                return false;
            }

            // [SDK fix] older games like DAI and SWBF2 need the earlier patterns back as fallbacks
            string[] patterns = new string[]
            {
                "48391D???????? ???? 488b4310",
                "488b05???????? 48894108 48890d???????? 48???? C3",
                "488b05???????? 48894108 48890d???????? C3",
                "488b05???????? 48894108 48890d????????",
                "488b05???????? 488905???????? 488d05???????? 488905???????? E9"
            };

            // [NFSU fix] Unbound needs the original 1.0.7 patterns, tried in their original order
            if (ProfilesLibrary.IsLoaded(ProfileVersion.NeedForSpeedUnbound))
            {
                patterns = new string[]
                {
                    "488b05???????? 48894108 48890d???????? 48???? C3",
                    "488b05???????? 48894108 48890d???????? C3",
                    "488b05???????? 48894108 48890d????????",
                    "488b05???????? 488905???????? 488d05???????? 488905???????? E9",
                    "48391D???????? ???? 488b4310"
                };
            }

            IList<long> offsets = null;
            foreach (var pattern in patterns)
            {
                if (task.CancelToken.IsCancellationRequested)
                    return false;

                reader.Position = startAddress;
                offsets = reader.scan(pattern);
                if (offsets.Count != 0)
                    break;
            }

            if (offsets.Count == 0)
            {
                task.State = SdkUpdateTaskState.CompletedFail;
                task.FailMessage = "Unable to find the first type info offset";
                return false;
            }

            reader.Position = offsets[0] + 3;
            int newValue = reader.ReadInt();
            reader.Position = offsets[0] + 3 + newValue + 4;
            updateState.TypeInfoOffset = reader.ReadLong();

            task.State = SdkUpdateTaskState.CompletedSuccessful;
            task.StatusMessage = string.Format("0x{0}", updateState.TypeInfoOffset.ToString("X8"));
            return true;
        }

        /// <summary>
        /// Gathers all type info objects from the active games memory
        /// </summary>
        private bool OnGatherTypesFromMemory(SdkUpdateTask task, object state)
        {
            SdkUpdateState updateState = state as SdkUpdateState;

            updateState.Creator = new ClassesSdkCreator(updateState);
            bool retCode = updateState.Creator.GatherTypeInfos(task);

            task.State = retCode ? SdkUpdateTaskState.CompletedSuccessful : SdkUpdateTaskState.CompletedFail;
            return retCode;
        }

        /// <summary>
        /// Uses the games assets to determine the final set of classes for the SDK
        /// </summary>
        private bool OnCrossReferenceAssets(SdkUpdateTask task, object state)
        {
            SdkUpdateState updateState = state as SdkUpdateState;
            bool retCode = updateState.Creator.CrossReferenceAssets(task);

            task.State = (retCode) ? SdkUpdateTaskState.CompletedSuccessful : SdkUpdateTaskState.CompletedFail;
            return retCode;
        }

        /// <summary>
        /// Produces the final Profile SDK DLL
        /// </summary>
        private bool OnCreateSdk(SdkUpdateTask task, object state)
        {
            SdkUpdateState updateState = state as SdkUpdateState;
            bool retCode = updateState.Creator.CreateSDK();

            task.State = (retCode) ? SdkUpdateTaskState.CompletedSuccessful : SdkUpdateTaskState.CompletedFail;
            return retCode;
        }
    }
}
