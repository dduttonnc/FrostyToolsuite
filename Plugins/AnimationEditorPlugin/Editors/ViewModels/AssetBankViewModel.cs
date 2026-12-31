using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using AnimationEditorPlugin.Formats;
using AnimationEditorPlugin.Managers;
using Frosty.Core;
using Frosty.Core.Controls;

namespace AnimationEditorPlugin.Editors.ViewModels
{
    public class AssetBankViewModel : INotifyPropertyChanged
    {
        public List<AssetBankFileEntry> Entries => m_entries;
        public object Data
        {
            get => m_data;
            set
            {
                if (m_data != value)
                {
                    m_data = value;
                    NotifyPropertyChanged();
                }
            }
        }
        
        // [Fork] the list of the Unreal layout, where a click is enough to show the type
        public ViewPane<AssetBankFileEntry> Banks { get; }

        public RelayCommand OnDoubleClickedCommand => new RelayCommand(AssetExplorerDoubleClicked);
        
        private object m_data;
        private readonly List<AssetBankFileEntry> m_entries;
        private AssetBankFileEntry m_selectedAsset;
        
        private FrostyBaseEditor m_owner;
        
        public AssetBankViewModel(FrostyBaseEditor inOwner)
        {
            m_owner = inOwner;

            m_entries = new List<AssetBankFileEntry>();
            foreach (AssetBankFileEntry entry in App.AssetManager.EnumerateCustomAssets("assetbank"))
            {
                m_entries.Add(entry);
            }

            Banks = new ViewPane<AssetBankFileEntry>("animation bank", text => bank => bank.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) { NoneText = "The Animation Editor can't read the banks of this game yet." };
            Banks.Column("Name", bank => bank.Name).SetAll(m_entries);
            Banks.PickedChanged += () => ShowType(Banks.Picked);
        }

        private void AssetExplorerDoubleClicked(object args)
        {
            ShowType(((AssetDoubleClickedEventArgs)args).SelectedAsset as AssetBankFileEntry);
        }

        private void ShowType(AssetBankFileEntry asset)
        {
            // all temp just to show type properties
            Type assetBankType = asset?.Bank != null ? AssetBankTypeLibrary.GetType(asset.Bank.Name) : null;
            Data = assetBankType != null ? Activator.CreateInstance(assetBankType) : null;
        }
        
        #region -- INotifyPropertyChanged --
        public event PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] String propertyName = "")
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
        #endregion
    }
}