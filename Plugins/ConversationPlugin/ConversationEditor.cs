using FrostySdk.Ebx;
using FrostySdk.Interfaces;
using FrostySdk.Managers;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Frosty.Core.Controls;
using Frosty.Core;
using System.Windows.Input;
using System.Windows.Threading;
using FrostySdk.Managers.Entries;

namespace ConversationPlugin
{
    class ConversationLineInfo
    {
        public string Speaker { get; private set; }
        public string Line { get; private set; }
        public string ToolTip { get; private set; }
        public object Data { get; private set; }
        public IEnumerable<ConversationLineInfo> Children => GetChildren();

        public ConversationLineInfo(dynamic data)
        {
            Data = data;
            Type type = data.GetType();

            if (type.Name == "Conversation")
            {
                Line = "Conversation";
                Speaker = "";
            }
            else if (type.Name == "ConversationLink")
            {
                Line = "Link";
                Speaker = "";
            }
            else
            {
                PointerRef pr = data.TextReference.Speaker;
                EbxAssetEntry entry = App.AssetManager.GetEbxEntry(pr.External.FileGuid);
                Speaker = (entry != null) ? entry.Filename : "No-one";

                Line = LocalizedStringDatabase.Current.GetString((uint)data.TextReference.String.StringId);
                ToolTip = Line;

                Line = Line.Replace("\r", "").Replace("\n", "").Replace("\t", "");
            }
        }

        private IEnumerable<ConversationLineInfo> GetChildren()
        {
            dynamic data = Data;
            Type type = data.GetType();

            if (type.Name == "ConversationLink")
            {
                dynamic linkedLine = data.LinkedLine.Internal;
                foreach (PointerRef convLineRef in linkedLine.ChildNodes)
                {
                    dynamic convLine = convLineRef.Internal;
                    yield return new ConversationLineInfo(convLine);
                }
            }
            else
            {
                foreach (PointerRef convLineRef in data.ChildNodes)
                {
                    dynamic convLine = convLineRef.Internal;
                    yield return new ConversationLineInfo(convLine);
                }
            }
        }
    }

    [TemplatePart(Name = PART_ConvLinesTreeView, Type = typeof(TreeView))]
    public class ConversationEditor : FrostyAssetEditor
    {
        private const string PART_ConvLinesTreeView = "PART_ConvLinesTreeView";
        private TreeView convListTreeView;
        private bool firstTimeLoad = true;
        private ListBox linesList;

        // [Fork] the lines as one list, for the Unreal layout
        private ConversationView view;
        public ConversationView View => view ?? (view = new ConversationView(() => asset.RootObject, ShowProperties));

        static ConversationEditor()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(ConversationEditor), new FrameworkPropertyMetadata(typeof(ConversationEditor)));
        }

        public ConversationEditor(ILogger inLogger)
            : base(inLogger)
        {
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            convListTreeView = GetTemplateChild(PART_ConvLinesTreeView) as TreeView;
            convListTreeView.SelectedItemChanged += ConvListTreeView_SelectedItemChanged;
            Loaded += DAIConversationEditor_Loaded;

            linesList = GetTemplateChild("lines") as ListBox;
            linesList.PreviewKeyDown += LinesList_PreviewKeyDown;
            linesList.MouseDoubleClick += LinesList_MouseDoubleClick;
            linesList.SelectionChanged += (o, e) => ScrollToPicked();
            OnAssetModified += (o, e) => ShowLines();
        }

        private void ShowProperties(object data)
        {
            (GetTemplateChild("PART_AssetPropertyGrid") as FrostyPropertyGrid)?.SetClass(data);
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != EditorLook.IsUnrealProperty)
                return;
            ShowLines();
            if ((bool)e.NewValue || convListTreeView == null)
                return;
            object data = (convListTreeView.SelectedItem as ConversationLineInfo)?.Data ?? asset.RootObject;
            View.PickedData = data;
            ShowProperties(data);
        }

        private void ShowLines()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (IsLoaded && EditorLook.GetIsUnreal(this))
                    View.Load();
            }));
        }

        private void ScrollToPicked()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (linesList.SelectedItem != null)
                    linesList.ScrollIntoView(linesList.SelectedItem);
            }));
        }

        private void LinesList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            ConversationRow row = linesList.SelectedItem as ConversationRow;
            if (row == null || Keyboard.Modifiers != ModifierKeys.None)
                return;

            if (e.Key == Key.Right && row.HasChildren && !row.IsOpen)
                View.SetOpen(row, true);
            else if (e.Key == Key.Left && row.HasChildren && row.IsOpen)
                View.SetOpen(row, false);
            else if (e.Key == Key.Left)
                View.GoToParent(row);
            else if (e.Key != Key.Enter || !View.GoToTarget(row))
                return;
            e.Handled = true;
            FocusPicked();
        }

        private void LinesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || !((e.OriginalSource as FrameworkElement)?.DataContext is ConversationRow row))
                return;
            if (!View.GoToTarget(row))
                View.SetOpen(row, !row.IsOpen);
            FocusPicked();
        }

        // the arrow keys go on from the picked line after the list changed
        private void FocusPicked()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                linesList.UpdateLayout();
                (linesList.ItemContainerGenerator.ContainerFromItem(linesList.SelectedItem) as ListBoxItem)?.Focus();
            }));
        }

        private void ConvListTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            ConversationLineInfo info = convListTreeView.SelectedItem as ConversationLineInfo;
            if (info == null)
                return;

            FrostyPropertyGrid pg = GetTemplateChild("PART_AssetPropertyGrid") as FrostyPropertyGrid;
            pg.SetClass(info.Data);
            View.PickedData = info.Data;
        }

        private void DAIConversationEditor_Loaded(object sender, RoutedEventArgs e)
        {
            if (firstTimeLoad)
            {
                ConversationLineInfo rootLine = new ConversationLineInfo(asset.RootObject);
                convListTreeView.ItemsSource = new ConversationLineInfo[] { rootLine };

                firstTimeLoad = false;
            }
            ShowLines();
        }
    }
}
