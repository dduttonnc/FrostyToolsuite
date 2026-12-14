using Frosty.Core.Controls;
using FrostySdk.Converters;
using FrostySdk.Interfaces;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Shell;

namespace Frosty.Core.Windows
{
    public delegate void FrostyTaskCallback(FrostyTaskWindow owner);
    public delegate void FrostyTaskCancelCallback(FrostyTaskWindow owner);

    /// <summary>
    /// Interaction logic for FrostyTaskWindow.xaml
    /// </summary>
    public partial class FrostyTaskWindow : INotifyPropertyChanged
    {
        private FrostyTaskCallback _callback;

        private FrostyTaskCancelCallback _cancelCallback;

        private double progress;

        private string status;

        private string details = "";

        private readonly DetailsSizer detailsSizer = new DetailsSizer();

        private Exception error;

        private static int running;

        // [Editor fix] lets the autosave wait while a task is changing the project
        public static bool IsRunning => Volatile.Read(ref running) > 0;

        // [Editor fix] so callers don't report success after a task that threw
        public static bool LastTaskFailed { get; private set; }

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>
        /// The progress of the inner task.
        /// </summary>
        public double Progress {
            get {
                return progress;
            }
            set {
                if (value != progress)
                {
                    progress = value;
                    NotifyPropertyChanged();
                }
            }
        }

        /// <summary>
        /// The status of the inner task.
        /// </summary>
        public string Status {
            get {
                return status;
            }
            set {
                if (value != status)
                {
                    status = value;
                    NotifyPropertyChanged();
                }
            }
        }

        // [DAI fix] the Detailed progress view's extra lines
        public string Details {
            get {
                return details;
            }
            set {
                if (value != details)
                {
                    details = value ?? "";
                    if (detailsSizer.Grow(details))
                        NotifyPropertyChanged(nameof(DetailsRoom));
                    NotifyPropertyChanged();
                }
            }
        }

        public string DetailsRoom => detailsSizer.Text;

        public bool HasHeader { get; private set; }

        public ILogger TaskLogger { get; private set; }

        private FrostyTaskWindow(Window owner, string task, string initialStatus, FrostyTaskCallback callback, bool showCancelButton, FrostyTaskCancelCallback cancelCallback = null, UIElement header = null)
        {
            InitializeComponent();

            // [DAI fix] a banner (e.g. the splash's) in place of the task name
            if (header != null)
            {
                HasHeader = true;
                NotifyPropertyChanged(nameof(HasHeader));
                headerPresenter.Content = header;
                headerPresenter.Visibility = Visibility.Visible;
                titlePanel.Visibility = Visibility.Collapsed;
            }

            taskTextBlock.Text = task;
            Progress = 0.0;
            Status = initialStatus;

            _callback = callback;
            _cancelCallback = cancelCallback;

            Owner = owner;
            TaskLogger = new FrostyTaskLogger(this);
            Loaded += FrostyTaskWindow_Loaded;

            // [DAI fix] also holds the height if a line comes out taller than the hidden ones
            detailsPanel.SizeChanged += (s, e) => detailsPanel.MinHeight = Math.Max(detailsPanel.MinHeight, e.NewSize.Height);

            // [DAI fix] stay centered while the details make the window grow
            SizeChanged += (s, e) =>
            {
                if (e.PreviousSize.Width > 0 && e.PreviousSize.Height > 0)
                {
                    Left -= (e.NewSize.Width - e.PreviousSize.Width) / 2;
                    Top -= (e.NewSize.Height - e.PreviousSize.Height) / 2;
                }
            };

            Application.Current.MainWindow.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Normal;

            BindingOperations.SetBinding(Application.Current.MainWindow.TaskbarItemInfo, TaskbarItemInfo.ProgressValueProperty, new Binding("Progress")
            {
                Converter = new DelegateBasedValueConverter(),
                ConverterParameter = new Func<object, object>(delegate (object value) {
                    return (double)value / 100.0;
                }),
                Source = this,
            });

            if (showCancelButton)
            {
                cancelButton.Visibility = Visibility.Visible;
                if (_cancelCallback != null)
                {
                    cancelButton.Click += CancelButton_Click;

                    // register the "Esc" keybinding to the cancel button click event
                    CommandBindings.RegisterKeyBindings(new Dictionary<KeyGesture, ExecutedRoutedEventHandler>
                    {
                        { new KeyGesture(Key.Escape), CancelButton_Click }
                    });
                }
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            // [DAI fix] Esc still came here after the button was disabled
            if (!cancelButton.IsEnabled)
                return;

            cancelButton.IsEnabled = false;
            _cancelCallback(this);
        }

        // [DAI fix] for a cancel callback that asked first and was told no
        public void EnableCancel()
        {
            cancelButton.IsEnabled = true;
        }

        private async void FrostyTaskWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Interlocked.Increment(ref running);
            try
            {
                await Task.Run(() =>
                {
                    // [Editor fix] an error in the task no longer closes the Editor
                    if (!App.IsEditor)
                    {
                        _callback(this);
                        return;
                    }
                    try
                    {
                        _callback(this);
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                });
            }
            finally
            {
                Interlocked.Decrement(ref running);
            }

            Application.Current.MainWindow.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None;

            // [DAI fix] its animation would keep running after the window closes
            taskProgressBar.IsIndeterminate = false;

            Close();
        }

        public void Update(string status = null, double? progress = null)
        {
            // null is reserved for preserving the current status
            if (status != null)
            {
                Status = status;
            }

            if (progress.HasValue)
            {
                Progress = progress.Value;
            }
        }

        public void SetIndeterminate(bool newIndeterminate)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                taskProgressBar.IsIndeterminate = newIndeterminate;
                Application.Current.MainWindow.TaskbarItemInfo.ProgressState = (newIndeterminate) ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.Normal;
            });
        }

        public static void Show(Window owner, string task, string initialStatus, FrostyTaskCallback callback, bool showCancelButton = false, FrostyTaskCancelCallback cancelCallback = null)
        {
            FrostyTaskWindow win = new FrostyTaskWindow(owner, task, initialStatus, callback, showCancelButton, cancelCallback);
            win.ShowDialog();
            LastTaskFailed = win.error != null;
            win.ReportError();
        }

        public static void Show(string task, string initialStatus, FrostyTaskCallback callback, bool showCancelButton = false, FrostyTaskCancelCallback cancelCallback = null)
        {
            Show(Application.Current.MainWindow, task, initialStatus, callback, showCancelButton, cancelCallback);
        }

        // [DAI fix] new overload so plugins built against the old Show still load
        public static void ShowWithHeader(string task, string initialStatus, UIElement header, FrostyTaskCallback callback, bool showCancelButton = false, FrostyTaskCancelCallback cancelCallback = null)
        {
            FrostyTaskWindow win = new FrostyTaskWindow(Application.Current.MainWindow, task, initialStatus, callback, showCancelButton, cancelCallback, header);
            win.ShowDialog();
            LastTaskFailed = win.error != null;
            win.ReportError();
        }

        private void ReportError()
        {
            if (error == null)
                return;

            Exception e = error is AggregateException ae && ae.InnerExceptions.Count == 1 ? ae.InnerException : error;
            if (e is OperationCanceledException)
            {
                App.Logger.Log("{0}: cancelled", taskTextBlock.Text);
                return;
            }

            App.Logger.LogError("{0} failed: {1}. The Editor is still open. Check what this task was changing before you save.", taskTextBlock.Text, e.Message.TrimEnd('.'));
            FrostyExceptionBox.Show(e, "Universal Frosty Editor", taskTextBlock.Text + " failed. The Editor is still open.");
        }

        private void NotifyPropertyChanged([CallerMemberName] string propertyName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
