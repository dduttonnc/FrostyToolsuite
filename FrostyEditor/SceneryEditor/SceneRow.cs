using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    public enum RowLook
    {
        Normal,
        Changed,
        Unsaved,
        Draft
    }

    // a line of the Scene list: the level, a room, or a thing in the picked room
    public abstract class SceneRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public abstract string RowName { get; }

        // the name in the files, where the row shows a nicer one
        public virtual string RowPath => "";
        public abstract string RowState { get; }
        public abstract string RowTip { get; }
        public abstract string RowIcon { get; }
        public virtual RowLook Look => RowLook.Normal;
        public virtual int Indent => 0;

        // an open eye, a crossed out one, or nothing
        public virtual string Eye => "";
        public virtual bool IsEyeSpecial => false;

        // the arrow that folds what is under it
        public virtual string Arrow => "";
        public virtual bool IsPickedRoom => false;

        // after anything in it changed
        public void Tell() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    }

    public class LevelRow : SceneRow
    {
        private readonly Level level;

        public LevelRow(Level inLevel)
        {
            level = inLevel;
        }

        public override string RowName => level.Name;
        public override string RowState => "";
        public override string RowTip => "Click to see all of " + level.Name + " from above";
        public override string RowIcon => "Folder";
        public override string Arrow => "Down";
    }

    public class RoomRow : SceneRow
    {
        public EbxAssetEntry Entry { get; set; }
        public int PieceCount { get; set; }

        public string Name => Entry.Filename;
        public string FriendlyName => Level.FriendlyName(Entry.Filename);
        public bool HasFriendlyName => FriendlyName != "";
        public string BestName => HasFriendlyName ? FriendlyName : Name;
        public bool HasPieces => PieceCount != 0;

        // those in it that stand for a thing of another room
        public List<Piece> Guests { get; set; } = new List<Piece>();

        // how many things in it the search found
        public int Found { get; set; }

        // changed since the project was saved
        public List<Guid> Unsaved { get; set; } = new List<Guid>();
        public bool IsUnsaved => Unsaved.Count != 0;

        // the game's own ones behind those, they don't count as another change
        public List<Guid> Behind { get; set; } = new List<Guid>();

        public bool IsPicked { get; set; }

        // its things are listed under it while it is picked
        public bool IsOpen { get; set; }

        public override string RowName => BestName + (IsUnsaved ? "*" : "");
        public override string RowPath => HasFriendlyName ? Name : "";
        public override string RowState => Found != 0 ? Found + " found" : HasPieces ? PieceCount + " changed" : "";
        public override string RowTip => Name + (HasPieces ? "\nYour project adds, moves or hides " + PieceCount + (PieceCount == 1 ? " thing here" : " things here") : "") + (Found != 0 ? "\nThe search found " + Found + (Found == 1 ? " thing here" : " things here") : "");
        public override string RowIcon => "Folder";
        public override RowLook Look => IsUnsaved ? RowLook.Unsaved : HasPieces ? RowLook.Changed : RowLook.Normal;
        public override int Indent => 14;
        public override string Arrow => IsPicked && IsOpen ? "Down" : "Right";
        public override bool IsPickedRoom => IsPicked;
    }

    // an indent as a margin
    public class LeftMargin : IValueConverter
    {
        public static readonly LeftMargin Instance = new LeftMargin();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => new Thickness((int)value, 0, 0, 0);
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
