using System;
using System.Windows.Media.Media3D;
using FrostySdk.Managers.Entries;

namespace FrostyEditor.Scenery
{
    public enum PieceSwitch
    {
        None,
        // a bool shows and hides it
        Visibility,
        // the game loads and unloads it
        Streaming,
        // an effect that starts and stops
        Effect,
        // wired in a way this editor doesn't know
        Other
    }

    // one row of the list, a snapshot of what is in the project
    public class Piece : SceneRow
    {
        public Guid Id { get; set; }
        public string ModelPath { get; set; }
        public PieceTransform Transform { get; set; }

        // the numbers of a loose one the way they are in the file, angles don't always come out the same
        public Matrix3D? Matrix { get; set; }
        public PieceShown Shown { get; set; }
        public StoryStep Step { get; set; }
        public PieceSwitch Switch { get; set; }

        // it also depends on other choices in the story, the step is only the main one
        public bool HasMoreChecks { get; set; }

        // the project has a link to a switch that isn't there
        public bool IsBroken { get; set; }

        // only its look is switched, somebody can still walk into it
        public bool StaysSolid { get; set; }
        public bool CastsSunShadow { get; set; }

        // another look of the model, null for the normal one
        public EbxAssetEntry Variation { get; set; }

        // the room whose files it is in
        public EbxAssetEntry Room { get; set; }

        // the one of them with the piece, or with what hides one of the room's fixed things
        public EbxAssetEntry File { get; set; }

        // the same room for one of the game's own things, null for what the project adds
        public EbxAssetEntry GameRoom { get; set; }
        public int Member { get; set; }
        public int Instance { get; set; }
        public bool IsGames => GameRoom != null;

        // what a copy that stands for it is marked with. Some loose things have an id that doesn't say which room they are in
        public Guid MarkId => IsGames && Member < 0 ? Surroundings.IdOf(GameRoom, unchecked((uint)Instance)) : Id;

        // it stands somewhere else itself, without a copy
        public bool IsMoved { get; set; }

        // the game's thing this one stands for somewhere else, hidden whenever this one is shown
        public Piece From { get; set; }

        // the other way round, when the one that stands for it is in the files of another room
        public Piece Copy { get; set; }

        // the game doesn't have its room loaded for someone who stands there
        public bool IsUnseen { get; set; }

        // only there because the game's own can't have a story step
        public bool IsInPlace => From != null && From.Member < 0 && Shown != PieceShown.Always && Transform.IsSame(From.Transform);

        // one of the game's things the project leaves as it is, straight from the map
        public MapItem Thing { get; set; }
        public bool IsUntouched => Thing != null && !Thing.IsNew;

        // the game's settings for its material, like clean stone. Null for the plain one
        public EbxAssetEntry Finish { get; set; }

        // nothing of its own that shows and hides it, a thing in the fixed group can't have that
        public bool CanFinish => Switch != PieceSwitch.Streaming && !HasMoreChecks && (Switch != PieceSwitch.Other || Finish != null);

        // an added fixed one that belongs to no piece, like one that is left when its layer was reverted
        public bool IsLeft { get; set; }

        // the game keeps track of it, like a barrel or a gate
        public bool CanBreak { get; set; }

        // why one of the game's things can't be hidden
        public string Problem { get; set; }

        // effects and spawned prefabs are listed too, but only models can be added or swapped
        public bool IsModel { get; set; } = true;
        public bool CanCopy => IsModel && !IsGames && Switch != PieceSwitch.Other && !HasMoreChecks;

        // a new one without a model, it isn't in the project yet
        public bool IsDraft { get; set; }

        // changed since the project was saved
        public bool IsUnsaved { get; set; }

        public string NameText => IsDraft ? "Choose a model" : Model + (IsUnsaved ? "*" : "");
        public override string RowName => NameText;
        public override string RowTip => ModelPath + "\n" + ShownText + "\nPosition " + PositionText + (IsGames ? "" : "\nRotation " + RotationText + "   Size " + SizeText);
        public override string RowIcon => KindOf(ModelPath);
        public override RowLook Look => IsDraft ? RowLook.Draft : IsUnsaved ? RowLook.Unsaved : IsUntouched ? RowLook.Normal : RowLook.Changed;
        public override int Indent => 28;
        public override string Eye => IsDraft || Copy != null ? "" : Shown == PieceShown.Never ? "EyeOff" : "Eye";
        public override bool IsEyeSpecial => Shown != PieceShown.Always;

        public static string KindOf(string path)
        {
            string name = path.Substring(path.LastIndexOf('/') + 1);
            return MapItem.IsTreeModel(name) || MapItem.IsPlantModel(path) ? "Plant"
                : path.IndexOf("/vfx", StringComparison.OrdinalIgnoreCase) != -1 || name.StartsWith("vfx", StringComparison.OrdinalIgnoreCase) ? "Light"
                : name.StartsWith("set_", StringComparison.OrdinalIgnoreCase) || name.Length > 1 && char.IsDigit(name[0]) ? "Wall" : "Prop";
        }

        // short enough for the Scene list
        public override string RowState
        {
            get
            {
                if (IsDraft)
                    return "no model yet";
                if (Switch == PieceSwitch.Other)
                    return "special";
                if (IsUnseen)
                    return "won't show";
                if (Thing != null)
                    return Thing.IsNew ? "added" : "";
                if (IsBroken)
                    return "lost switch";
                if (IsMoved || Copy != null)
                    return "moved";
                if (IsGames && Shown == PieceShown.Always)
                    return "";
                if (Shown == PieceShown.FromStep || Shown == PieceShown.UntilStep)
                    return (Shown == PieceShown.FromStep ? "from " : "until ") + Step.ShortName + (HasMoreChecks ? "…" : "");
                if (Shown == PieceShown.Never)
                    return IsGames || IsInPlace ? "hidden" : "off";
                return From != null ? "moved" : "added";
            }
        }
        public string Model => ModelPath.Substring(ModelPath.LastIndexOf('/') + 1);
        public string PositionText => Transform.Position.ToText("0.00");
        public string RotationText => IsGames ? "" : Transform.Rotation.ToText("0.#");
        public string SizeText => IsGames ? "" : Transform.Size.ToText("0.##");

        public string ShownText => (IsUnseen ? "Not loaded there, " : "") + StateText + (HasMoreChecks ? ", and it depends on other choices" : "");

        public bool IsShownAt(StoryMoment moment) => Shown == PieceShown.FromStep ? Step.IsAt(moment) : Shown == PieceShown.UntilStep ? !Step.IsAt(moment) : Shown == PieceShown.Always;

        private string StateText
        {
            get
            {
                if (IsDraft)
                    return "Not in the project yet";
                if (Switch == PieceSwitch.Other)
                    return "Special, change it in the room's own files";
                if (Thing != null)
                    return Thing.IsNew ? "Added in the room's own files" : "The game's own";
                if (IsBroken)
                    return "The game's own. Your project hides it, but the switch for that is missing";
                if (IsMoved)
                    return "The game's own, moved";
                if (Copy != null)
                    return "The game's own, moved to " + Copy.Room.Filename;
                if (IsGames && Shown != PieceShown.Always)
                    return Shown == PieceShown.Never ? "The game's own, hidden" : Shown == PieceShown.UntilStep ? "The game's own, hidden from: " + Step.Name : "The game's own, hidden until: " + Step.Name;
                if (IsGames)
                    return "The game's own";
                if (From != null && Shown != PieceShown.Never)
                    return (IsInPlace ? "The game's own" : "Moved") + (Shown == PieceShown.Always ? "" : (Shown == PieceShown.FromStep ? " from: " : " until: ") + Step.Name);
                switch (Shown)
                {
                    case PieceShown.FromStep: return "From: " + Step.Name;
                    case PieceShown.UntilStep: return "Until: " + Step.Name;
                    case PieceShown.Never: return "Never";
                    default: return "Always";
                }
            }
        }

        public void StartAt(StoryStep step)
        {
            Shown = PieceShown.FromStep;
            Step = step;
        }

        public bool IsSame(Piece other)
        {
            return IsLike(other) && HasSameStory(other);
        }

        public bool HasSameStory(Piece other) => Shown == other.Shown && (Step == null ? other.Step == null : other.Step != null && Step.IsSame(other.Step));

        // the same whenever it is there
        public bool IsLike(Piece other) => ModelPath == other.ModelPath && Transform.IsSame(other.Transform) && CastsSunShadow == other.CastsSunShadow && Variation == other.Variation && Finish == other.Finish;

        // null stands for a piece that isn't there, and so does one of the game's things that is always shown
        public static bool AreSame(Piece a, Piece b)
        {
            a = a?.IsGames == true && a.Shown == PieceShown.Always && !a.IsMoved ? null : a;
            b = b?.IsGames == true && b.Shown == PieceShown.Always && !b.IsMoved ? null : b;
            return a == null ? b == null : b != null && a.IsSame(b);
        }
    }
}
