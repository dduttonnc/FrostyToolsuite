using Frosty.Controls;
using Frosty.Core.Managers;
using Frosty.Core.Windows;
using FrostySdk;
using FrostySdk.Interfaces;
using FrostySdk.IO;
using FrostySdk.Resources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FrostySdk.Managers.Entries;

namespace Frosty.Core.Controls
{
    public class ToolbarItem
    {
        public string Text { get; private set; }
        public string ToolTip { get; private set; }
        public ImageSource Icon { get; private set; }
        public RelayCommand Command { get; private set; }
        public bool IsEnabled { get; private set; }

        public bool IsAddedByPlugin { get; private set; }
        
        public ToolbarItem(string text, string tooltip, string icon, RelayCommand inCommand, bool isEnabled = true, bool isAddedByPlugin = false)
        {
            Text = text;
            ToolTip = tooltip;
            if (!string.IsNullOrEmpty(icon))
                Icon = new ImageSourceConverter().ConvertFromString("pack://application:,,,/" + icon) as ImageSource;
            Command = inCommand;
            IsEnabled = isEnabled;
            IsAddedByPlugin = isAddedByPlugin;
        }
    }

    public class FrostyAssetEditor : Control
    {
        #region -- Properties --

        #region -- RootObject --
        public object RootObject => asset.RootObject;
        public IEnumerable<object> RootObjects => asset.RootObjects;
        public IEnumerable<object> Objects => asset.Objects;

        #endregion

        #region -- AssetEntry --
        public static readonly DependencyProperty AssetEntryProperty = DependencyProperty.Register("AssetEntry", typeof(AssetEntry), typeof(FrostyAssetEditor), new FrameworkPropertyMetadata(null));
        public static readonly DependencyProperty IsReadOnlyProperty;
        public AssetEntry AssetEntry
        {
            get => (AssetEntry)GetValue(AssetEntryProperty);
            private set => SetValue(AssetEntryProperty, value);
        }
        #endregion

        #region -- Asset --
        public EbxAsset Asset => asset;

        #endregion

        #region -- AssetDirty --
        public static readonly DependencyProperty AssetModifiedProperty = DependencyProperty.Register("AssetModified", typeof(bool), typeof(FrostyAssetEditor), new UIPropertyMetadata(false, OnAssetModifiedChanged));
        public bool AssetModified
        {
            get => (bool)GetValue(AssetModifiedProperty);
            set => SetValue(AssetModifiedProperty, value);
        }
        private static void OnAssetModifiedChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            bool isModified = (bool)e.NewValue;
            if (isModified)
            {
                FrostyAssetEditor editor = o as FrostyAssetEditor;
                if (editor is FrostyAssetPanel panel)
                {
                    panel.Owner.AssetModified = true;
                    panel.AssetModified = false;
                    return;
                }

                editor.asset.Update();
                App.AssetManager.ModifyEbx(editor.AssetEntry.Name, editor.asset);

                // do any extra processing
                editor.InvokeOnAssetModified();
                editor.AssetModified = false;
            }
        }
        #endregion

        #endregion

        protected event RoutedEventHandler onAssetModified;
        public event RoutedEventHandler OnAssetModified
        {
            add => onAssetModified += value;
            remove => onAssetModified -= value;
        }
        
        public bool IsReadOnly
        {
            get => (bool)GetValue(IsReadOnlyProperty);
            set => SetValue(IsReadOnlyProperty, value);
        }

        public bool IsNotReadOnly => !IsReadOnly;

        protected ILogger logger;
        protected List<object> objects;
        protected List<object> rootObjects;
        protected Dictionary<Guid, EbxAsset> dependentObjects = new Dictionary<Guid, EbxAsset>();
        protected EbxAsset asset;

        static FrostyAssetEditor()
        {
            IsReadOnlyProperty = DependencyProperty.Register("IsReadOnly", typeof(bool), typeof(FrostyAssetEditor), new FrameworkPropertyMetadata(false));
            
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyAssetEditor), new FrameworkPropertyMetadata(typeof(FrostyAssetEditor)));
        }

        public FrostyAssetEditor(ILogger inLogger)
        {
            logger = inLogger;
        }

        // [Fork] the editor of the asset that a control belongs to, also from a panel or a window outside of the editor's tab
        public static FrostyAssetEditor Of(DependencyObject element)
        {
            for (DependencyObject parent = element; parent != null; parent = (parent as FrostyDockableWindow)?.WindowParent ?? VisualTreeHelper.GetParent(parent))
            {
                if (parent is FrostyAssetPanel panel)
                    return panel.Owner;
                if (parent is FrostyAssetEditor editor)
                    return editor;
            }
            return null;
        }

        public void ShareAsset(FrostyAssetEditor owner)
        {
            asset = owner.asset;
            dependentObjects = owner.dependentObjects;
            AssetEntry = owner.AssetEntry;
        }

        public void AddDependentObject(Guid guid)
        {
            if (asset.AddDependency(guid))
            {
                // add new dependent object if its not already in the list
                if (!dependentObjects.ContainsKey(guid))
                    dependentObjects.Add(guid, App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(guid)));
            }
        }

        public virtual EbxAsset RefreshDependentObject(Guid guid)
        {
            if (!dependentObjects.ContainsKey(guid))
                return null;
            dependentObjects[guid] = App.AssetManager.GetEbx(App.AssetManager.GetEbxEntry(guid));
            return dependentObjects[guid];
        }

        public virtual EbxAsset GetDependentObject(Guid guid)
        {
            if (!dependentObjects.ContainsKey(guid))
                return null;
            return dependentObjects[guid];
        }

        public virtual void AddObject(object obj)
        {
            asset.AddObject(obj);
        }

        public virtual void RemoveObject(object obj)
        {
            asset.RemoveObject(obj);
        }

        public class AssetNullException : Exception
        {
            public AssetNullException() : base() { }
        }

        public int SetAsset(AssetEntry entry, bool openUnmodifiedData = false)
        {
            if (entry.IsAdded && !entry.HasModifiedData)
            {
                throw new AssetNullException();
            }

            if (entry is EbxAssetEntry)
            {
                Exception error = null;
                FrostyTaskWindow.Show("Opening Asset", "", (task) =>
                {
                    // [Editor fix] the caller handles a failed open, so the error is passed back to it
                    try
                    {
                        Open(task);
                    }
                    catch (Exception e)
                    {
                        error = e;
                    }
                });
                if (error != null)
                    ExceptionDispatchInfo.Capture(error).Throw();

                if (asset != null && asset.HasReadErrors && !openUnmodifiedData)
                {
                    App.Logger.LogWarning("{0} was not read completely, so its changes aren't saved and it can't be exported: {1}", entry.Name, string.Join("; ", asset.ReadErrors));
                    FrostyMessageBox.Show(
                        string.Format("Part of {0} could not be read. Frosty won't write it again, because the values it couldn't read would be written as defaults.\n\nChanges you make to it are not saved, and a mod export stops with an error until it is reverted. The log has the details.", entry.Name),
                        "Universal Frosty Editor");
                }

                void Open(FrostyTaskWindow task)
                {
                    asset = LoadAsset(entry as EbxAssetEntry);
                    if (!openUnmodifiedData)
                        ProjectHistory.Current?.Know(asset);

                    if (openUnmodifiedData)
                    {
                        asset = App.AssetManager.GetEbx((EbxAssetEntry)entry, true);
                        
                        Dispatcher.Invoke(delegate
                        {
                            IsReadOnly = true;
                        });
                    }

                    int totalCount = asset.Dependencies.Count();
                    int index = 0;

                    task.Update("Loading dependencies");
                    foreach (Guid guid in asset.Dependencies)
                    {
                        EbxAssetEntry dependentEntry = App.AssetManager.GetEbxEntry(guid);

                        task.Update(progress: (index++ / (double)totalCount) * 100.0d);

                        if (dependentEntry != null)
                            dependentObjects.Add(guid, App.AssetManager.GetEbx(dependentEntry));
                    }
                }
            }

            // now set entry
            AssetEntry = entry;
            return 0;
        }

        protected virtual EbxAsset LoadAsset(EbxAssetEntry entry) 
        {
            return App.AssetManager.GetEbx(entry);
        }

        // [Editor fix] reads what the view shows, before its tab opens. If it throws, the asset opens with only its values
        public virtual void LoadData()
        {
        }

        protected static T LoadRes<T>(ulong resRid) where T : Resource, new()
        {
            return App.AssetManager.GetResAs<T>(App.AssetManager.GetResEntry(resRid)) ?? throw new InvalidDataException("its data was not found");
        }

        protected virtual void InvokeOnAssetModified()
        {
            onAssetModified?.Invoke(this, new RoutedEventArgs());
        }

        public virtual void Closed()
        {
        }

        // [Fork] shows the values of the open asset after Undo or Redo changed them. False when the tab has to be opened again for that
        public virtual bool ShowRestored()
        {
            if (GetType().Assembly != typeof(FrostyAssetEditor).Assembly)
                return false;
            RefreshValues();
            return true;
        }

        protected void RefreshValues()
        {
            FrostyPropertyGrid.RefreshAll(asset);
            InvokeOnAssetModified();
        }

        // [Fork] turns Compare on as soon as the asset is loaded, for editors that have it
        public virtual void StartCompare()
        {
        }

        // [Fork] what else the view can show, for Find Anything
        public virtual IEnumerable<KeyValuePair<string, Action>> GetViewModes() => new KeyValuePair<string, Action>[0];

        // [Fork] starts the import of an editor without an Import button in the toolbar. Over is what the file was dropped on inside the editor
        public virtual bool ImportDropped(object over) => false;

        // [Fork] text that only goes into the asset with a button, so this tab doesn't close along with others
        public virtual bool IsUnfinished => false;

        public virtual List<ToolbarItem> RegisterToolbarItems()
        {
            return new List<ToolbarItem>() { new ToolbarItem("View Instances", "View class instances", null, new RelayCommand(ViewInstances_Click, ViewInstances_CanClick)) };
        }

        private void ViewInstances_Click(object state)
        {
            if (!(GetTemplateChild("PART_AssetPropertyGrid") is FrostyPropertyGrid pg))
            {
                return;
            }

            AssetInstancesWindow win = new AssetInstancesWindow(asset.RootObjects, pg.SelectedClass, Asset, (EbxAssetEntry)AssetEntry, IsReadOnly);
            bool result = win.ShowDialog() == true;

            // regardless of result, process any newly created objects, and any delete requests
            foreach (dynamic obj in win.NewlyCreatedObjects)
            {
                if (TypeLibrary.IsSubClassOf(obj, "Asset"))
                {
                    // set the name to match the name of the root asset
                    obj.Name = AssetEntry.Name;
                }
                asset.AddRootObject(obj);
            }
            foreach (object obj in win.DeletedObjects)
            {
                if (obj == pg.Object)
                    pg.Object = RootObject;

                // [Editor fix] each call only takes one off the link count, and nothing links to it any more
                while (asset.Objects.Contains(obj))
                    asset.RemoveObject(obj);
            }

            // now modify asset
            if (win.Modified)
            {
                // [Editor fix] each update only drops one level of what the deleted instances used
                int count;
                do
                {
                    count = asset.Objects.Count();
                    asset.Update();
                } while (asset.Objects.Count() < count);

                AssetModified = true;
            }

            if (result)
                pg.SetClass(win.SelectedItem);

            // [Editor fix] edits to an instance that is gone would not be saved
            if (win.Modified && !asset.Objects.Contains(pg.Object))
                pg.Object = RootObject;
        }

        private bool ViewInstances_CanClick(object state) => true;
    }
}
