using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Frosty.Hash;
using FrostySdk;
using FrostySdk.Ebx;
using FrostySdk.IO;

namespace FrostyEditor.Scenery
{
    // the story wiring in a room file, done the way the game switches its own pieces:
    // level is live -> check the plot flags -> set a bool -> the bool shows or hides the piece
    public class Wiring
    {
        private struct Part
        {
            public RoomFile File;
            public object Object;

            public PointerRef Link => File.LinkTo(Object);
        }

        internal const uint IdBits = 0x01FFFFFF;
        private const uint TakesEvents = 0x02000000;
        private const uint SendsEvents = 0x04000000;
        private const uint TakesValues = 0x18000000;
        private const uint HasConnections = 0x000F;

        internal static readonly int OnLevelLive = Fnv1.HashString("OnLevelLive");
        private static readonly int Check = Fnv1.HashString("Check");
        internal static readonly int OnTrue = Fnv1.HashString("OnTrue");
        internal static readonly int OnFalse = Fnv1.HashString("OnFalse");
        internal static readonly int SetTrue = Fnv1.HashString("SetTrue");
        internal static readonly int SetFalse = Fnv1.HashString("SetFalse");
        internal static readonly int StreamIn = Fnv1.HashString("StreamIn");
        internal static readonly int StreamOut = Fnv1.HashString("StreamOut");
        private static readonly int Start = Fnv1.HashString("Start");
        private static readonly int Stop = Fnv1.HashString("Stop");
        private static readonly int Value = Fnv1.HashString("Value");
        internal static readonly int Visible = Fnv1.HashString("Visible");
        private static readonly int Enabled = Fnv1.HashString("Enabled");

        private readonly RoomFile room;
        private readonly List<RoomFile> layers;
        private readonly RoomFile registry;

        private HashSet<EbxImportReference> wiredInLayers;

        private IEnumerable<IList> AllConnections => ConnectionsOf(room);

        public Wiring(RoomFile inRoom, List<RoomFile> inLayers, RoomFile inRegistry)
        {
            room = inRoom;
            layers = inLayers;
            registry = inRegistry;
        }

        // a thing in the fixed group of a room has no id, its place in the group is part of the field
        public static uint FieldOf(int member, int instance) => 0xFF000000 | (uint)instance << 13 | (uint)(member + 1) << 2;
        public static bool HasField(int member, int instance) => member + 1 < 0x800 && instance < 0x800;

        internal const uint VisibleBit = 2;
        // without physics there is nothing more to switch than the look
        private static uint[] BitsFor(bool isSolid) => isSolid ? new uint[] { 0, VisibleBit } : new[] { VisibleBit };

        #region -- Reading --

        private static IEnumerable<IList> ConnectionsOf(RoomFile file) => new IList[] { file.Root.PropertyConnections, file.Root.EventConnections, file.Root.LinkConnections };

        // a layer can have connections of its own, those are left alone
        private bool IsWiredInLayer(PointerRef target)
        {
            if (wiredInLayers == null)
            {
                wiredInLayers = new HashSet<EbxImportReference>();
                foreach (RoomFile layer in layers.Where(l => l.Asset.IsValid))
                {
                    foreach (dynamic connection in ConnectionsOf(layer).SelectMany(c => c.Cast<dynamic>()))
                    {
                        wiredInLayers.Add(AsExternal(layer, connection.Source).External);
                        wiredInLayers.Add(AsExternal(layer, connection.Target).External);
                    }
                }
            }
            return wiredInLayers.Contains(AsExternal(room, target).External);
        }

        private static PointerRef AsExternal(RoomFile file, PointerRef pointer) => pointer.Type == PointerRefType.Internal ? file.LinkTo(pointer.Internal) : pointer;

        private Part Resolve(PointerRef pointer)
        {
            if (pointer.Type == PointerRefType.Internal)
                return new Part { File = room, Object = pointer.Internal };
            RoomFile layer = pointer.Type == PointerRefType.External ? layers.FirstOrDefault(l => l.Asset.FileGuid == pointer.External.FileGuid) : null;
            return new Part { File = layer, Object = layer?.Find(pointer.External.ClassGuid) };
        }

        private static bool IsSame(PointerRef a, PointerRef b)
        {
            return a.Type == b.Type && (a.Type == PointerRefType.External ? a.External == b.External : ReferenceEquals(a.Internal, b.Internal));
        }

        private static List<dynamic> Into(IList connections, PointerRef target) => connections.Cast<object>().Where(c => IsSame(TargetOf(c), target)).ToList();

        private static List<dynamic> OutOf(IList connections, PointerRef source) => connections.Cast<object>().Where(c => IsSame(EndOf(c, "Source", Sources), source)).ToList();

        // a room has thousands of connections and every piece looks through them, dynamic is too slow for that
        private static readonly Dictionary<Type, Func<object, PointerRef>> Targets = new Dictionary<Type, Func<object, PointerRef>>();
        private static readonly Dictionary<Type, Func<object, PointerRef>> Sources = new Dictionary<Type, Func<object, PointerRef>>();

        private static PointerRef TargetOf(object connection) => EndOf(connection, "Target", Targets);

        private static PointerRef EndOf(object connection, string name, Dictionary<Type, Func<object, PointerRef>> known)
        {
            Type type = connection.GetType();
            if (!known.TryGetValue(type, out Func<object, PointerRef> read))
            {
                ParameterExpression of = Expression.Parameter(typeof(object));
                known[type] = read = Expression.Lambda<Func<object, PointerRef>>(Expression.Property(Expression.Convert(of, type), name), of).Compile();
            }
            return read(connection);
        }

        public bool IsConnected(PointerRef target) => IsWiredInLayer(target) || AllConnections.Any(c => Into(c, target).Count + OutOf(c, target).Count != 0);

        // somebody can't see it but still walks into it, whatever the story says
        public bool IsLookOff(PointerRef target)
        {
            return !IsWiredInLayer(target) && Into((IList)room.Root.PropertyConnections, target).Any(c => (int)c.TargetFieldId == Visible && IsAlwaysFalse((PointerRef)c.Source));
        }

        // two hidden ones in the same place only differ in the order of their connections, the look of one with a twin comes first
        public bool IsLookFirst(PointerRef target) => (int)Into((IList)room.Root.PropertyConnections, target)[0].TargetFieldId == Visible;

        // fills in how a piece is switched and when it is there. One with a twin never has a look of its own, so there only the rest counts
        public void Read(PointerRef target, Piece piece, bool hasTwin = false)
        {
            piece.Switch = PieceSwitch.None;
            piece.Shown = PieceShown.Always;
            piece.Step = null;
            if (IsWiredInLayer(target))
            {
                piece.Switch = PieceSwitch.Other;
                return;
            }

            List<dynamic> properties = Into(room.Root.PropertyConnections, target);
            List<dynamic> events = Into(room.Root.EventConnections, target);
            if (hasTwin)
            {
                List<dynamic> rest = properties.Where(p => (int)p.TargetFieldId != Visible).ToList();
                if (events.Count + rest.Count != 0)
                    piece.Switch = PieceSwitch.Other;
                if (events.Count == 0 && rest.Count == 1 && (int)rest[0].TargetFieldId == Enabled && Resolve(rest[0].Source).Object?.GetType().Name == "BoolEntityData")
                    ReadBool(piece, rest[0].Source);
                return;
            }
            if (properties.Count + events.Count == 0)
            {
                object obj = Resolve(target).Object;
                if (obj?.GetType().Name == "EffectReferenceObjectData" && !(bool)((dynamic)obj).AutoStart)
                    piece.Shown = PieceShown.Never;
                return;
            }

            piece.Switch = PieceSwitch.Other;
            if (events.Count == 0)
            {
                object source = Resolve(properties[0].Source).Object;
                if (properties.Count == 2 && source?.GetType().Name == "BoolEntityData" && IsSame(properties[0].Source, properties[1].Source)
                    && new HashSet<int> { Visible, Enabled }.SetEquals(properties.Select(p => (int)p.TargetFieldId)))
                {
                    ReadBool(piece, properties[0].Source);
                }
            }
            else if (properties.Count == 0)
            {
                if (events.Any(e => (int)e.TargetEvent.Id == StreamIn))
                    ReadSwitch(piece, PieceSwitch.Streaming, events, StreamIn, StreamOut, null);
                else if (Resolve(target).Object is object obj && obj.GetType().Name == "EffectReferenceObjectData")
                    ReadSwitch(piece, PieceSwitch.Effect, events, Start, Stop, (bool)((dynamic)obj).AutoStart);
            }
        }

        private void ReadBool(Piece piece, PointerRef source)
        {
            if (IsAlwaysFalse(source))
            {
                piece.Switch = PieceSwitch.Visibility;
                piece.Shown = PieceShown.Never;
            }
            else
            {
                ReadSwitch(piece, PieceSwitch.Visibility, Into(room.Root.EventConnections, source), SetTrue, SetFalse, (bool)((dynamic)Resolve(source).Object).DefaultValue);
                if (piece.Switch == PieceSwitch.Other)
                    ReadChain(piece, source);
            }
        }

        // a bool that is only ever set to false
        private bool IsAlwaysFalse(PointerRef source) => IsNeverByCheck(source) || IsNeverByLevel(source);

        // how earlier builds wired "never", a save changes it to the check
        private bool IsNeverByLevel(PointerRef source)
        {
            List<dynamic> events = Into(room.Root.EventConnections, source);
            return events.Count == 1 && (int)events[0].SourceEvent.Id == OnLevelLive && (int)events[0].TargetEvent.Id == SetFalse && !(bool)((dynamic)Resolve(source).Object).DefaultValue;
        }

        private bool IsNeverByCheck(PointerRef source)
        {
            List<dynamic> events = Into(room.Root.EventConnections, source);
            return events.Count == 2 && events.All(e => (int)e.TargetEvent.Id == SetFalse) && IsSame(events[0].Source, events[1].Source) && new HashSet<int> { OnTrue, OnFalse }.SetEquals(events.Select(e => (int)e.SourceEvent.Id)) && IsTriggeredWhenLive(events[0].Source);
        }

        private static uint FieldIn(dynamic connection) => unchecked((uint)(int)connection.TargetFieldId);

        private static bool IsInto(object connection, PointerRef group, int member, int instance) => IsSame(TargetOf(connection), group) && (FieldIn(connection) & ~3u) == FieldOf(member, instance);

        private bool IsFromProject(PointerRef source)
        {
            Part part = Resolve(source);
            return part.Object != null && part.File.IsAdded(part.Object);
        }

        // half of a room can be missing after an import. The switch was in a layer then that doesn't have it any more
        private bool IsLost(PointerRef source)
        {
            Part part = Resolve(source);
            return part.Object == null && part.File?.Asset.IsValid == true;
        }

        // connections to things of a layer that doesn't have them
        public bool HasLostEnds()
        {
            Dictionary<Guid, HashSet<Guid>> known = new Dictionary<Guid, HashSet<Guid>>();
            foreach (RoomFile layer in layers.Where(l => l.Asset.IsValid))
                known[layer.Asset.FileGuid] = new HashSet<Guid>(layer.Asset.Objects.Select(RoomFile.IdOf));
            bool IsMissing(PointerRef end) => end.Type == PointerRefType.External && known.TryGetValue(end.External.FileGuid, out HashSet<Guid> ids) && !ids.Contains(end.External.ClassGuid);
            return AllConnections.SelectMany(c => c.Cast<object>()).Any(c => IsMissing(TargetOf(c)) || IsMissing(EndOf(c, "Source", Sources)));
        }

        // switches the project added that nothing is connected to
        public bool HasUnusedBools() => layers.Any(l => l.Asset.Objects.Any(o => o.GetType().Name == "BoolEntityData" && l.IsAdded(o) && !IsConnected(l.LinkTo(o))));

        // the things of a fixed group that something in the project switches
        public HashSet<uint> SwitchedByProject(PointerRef group)
        {
            return new HashSet<uint>(Into((IList)room.Root.PropertyConnections, group).Where(c => (bool)IsFromProject(c.Source) || (bool)IsLost(c.Source)).Select(c => (uint)(FieldIn(c) & ~3u)));
        }

        public void ReadMember(PointerRef group, bool isSolid, Piece piece)
        {
            piece.Switch = PieceSwitch.None;
            piece.Shown = PieceShown.Always;
            List<dynamic> links = Members(group, piece.Member, piece.Instance);
            if (links.Count == 0)
                return;
            piece.IsBroken = links.All(l => (bool)IsLost(l.Source));
            if (piece.IsBroken)
                return;
            piece.Switch = PieceSwitch.Other;
            PointerRef source = links[0].Source;
            HashSet<uint> bits = new HashSet<uint>(links.Select(l => (uint)(FieldIn(l) & 3)));
            if (!IsFromProject(source) || Resolve(source).Object.GetType().Name != "BoolEntityData" || links.Any(l => !(bool)IsSame(l.Source, source))
                || links.Count != bits.Count || !bits.Contains(VisibleBit) || !bits.IsSubsetOf(BitsFor(true)))
                return;
            ReadBool(piece, source);
            piece.StaysSolid = isSolid && bits.Count == 1;
        }

        public bool IsSwitchedByGame(PointerRef group, int member, int instance) => Members(group, member, instance).Any(c => !(bool)IsFromProject(c.Source) && !(bool)IsLost(c.Source));

        private List<dynamic> Members(PointerRef group, int member, int instance)
        {
            return ((IList)room.Root.PropertyConnections).Cast<object>().Where(c => IsInto(c, group, member, instance)).ToList();
        }

        // the events of one plot check, for both of its results or only for the one that changes something
        private void ReadSwitch(Piece piece, PieceSwitch kind, List<dynamic> events, int on, int off, bool? start)
        {
            dynamic whenTrue = events.FirstOrDefault(e => (int)e.SourceEvent.Id == OnTrue);
            dynamic whenFalse = events.FirstOrDefault(e => (int)e.SourceEvent.Id == OnFalse);
            if (events.Count == 0 || events.Count != (whenTrue != null ? 1 : 0) + (whenFalse != null ? 1 : 0) || events.Count == 2 && !IsSame(whenTrue.Source, whenFalse.Source))
                return;

            PointerRef check = events[0].Source;
            StoryStep step = StepOf(Resolve(check).Object);
            bool? then = whenTrue != null ? StateFrom(whenTrue, on, off) : start, otherwise = whenFalse != null ? StateFrom(whenFalse, on, off) : start;
            if (step == null || step.Flags.Count == 0 || then == null || otherwise == null || (events.Count == 1 || then == otherwise) && !IsTriggeredWhenLive(check) || IsSetOffByCheck(check))
                return;

            piece.Switch = kind;
            piece.Shown = then == otherwise ? then == true ? PieceShown.Always : PieceShown.Never : then == true ? PieceShown.FromStep : PieceShown.UntilStep;
            piece.Step = then != otherwise ? step : null;
        }

        private bool IsSetOffByCheck(PointerRef check)
        {
            List<dynamic> triggers = Into(room.Root.EventConnections, check);
            return triggers.Any(t => (string)Resolve((PointerRef)t.Source).Object?.GetType().Name == "PlotConditionsEntityData");
        }

        private static bool? StateFrom(dynamic e, int on, int off)
        {
            int target = e.TargetEvent.Id;
            return target == on ? true : target == off ? false : (bool?)null;
        }

        // null when the check asks for more than flags that are set or not
        private static StoryStep StepOf(object check)
        {
            if (check == null || check.GetType().Name != "PlotConditionsEntityData")
                return null;

            List<Guid> flags = new List<Guid>(), notYet = new List<Guid>();
            foreach (dynamic condition in ((dynamic)check).PlotConditions)
            {
                if (((object)condition.ConditionType).ToString() != "PlotConditionType_DefaultCheckBoolean")
                    return null;
                ((bool)condition.DesiredValue ? flags : notYet).Add((Guid)condition.PlotFlagReference.PlotFlagId.Guid);
            }
            return StoryStep.FromFlags(flags, notYet);
        }

        // checks that set off other checks
        private class ChainCheck
        {
            public StoryStep Step;
            public bool IsFirst;
            public readonly List<KeyValuePair<ChainCheck, bool>> After = new List<KeyValuePair<ChainCheck, bool>>();

            public bool Gives(bool result, Func<Guid, bool?> isSet) => Step.IsAt(isSet) == result && (IsFirst || After.Any(a => a.Key.Gives(a.Value, isSet)));
        }

        private const int MostOtherFlags = 8;

        // a bool behind several checks: the step is where it can change, also when that depends on more than the quests
        private void ReadChain(Piece piece, PointerRef source)
        {
            Dictionary<object, ChainCheck> checks = new Dictionary<object, ChainCheck>();
            List<KeyValuePair<KeyValuePair<ChainCheck, bool>, bool>> sets = new List<KeyValuePair<KeyValuePair<ChainCheck, bool>, bool>>();
            foreach (dynamic e in Into(room.Root.EventConnections, source))
            {
                if (!(StateFrom(e, SetTrue, SetFalse) is bool state) || !(ResultOf(e, checks) is KeyValuePair<ChainCheck, bool> result))
                    return;
                sets.Add(new KeyValuePair<KeyValuePair<ChainCheck, bool>, bool>(result, state));
            }
            if (sets.Count == 0 || checks.Values.Any(c => c == null) || Into(room.Root.PropertyConnections, source).Count != 0)
                return;

            bool start = ((dynamic)Resolve(source).Object).DefaultValue;
            List<Guid> others = checks.Values.SelectMany(c => c.Step.Flags.Concat(c.Step.NotYet)).Distinct().Where(f => StoryMoment.All[0].IsSet(f) == null).ToList();
            if (others.Count > MostOtherFlags)
                return;

            // one for each moment, null when it depends on the others
            List<bool?> shown = new List<bool?>();
            foreach (StoryMoment moment in StoryMoment.All)
            {
                HashSet<bool> states = new HashSet<bool>();
                for (int set = 0; set < 1 << others.Count; set++)
                {
                    int now = set;
                    List<bool> given = sets.Where(s => s.Key.Key.Gives(s.Key.Value, f => moment.IsSet(f) ?? (now >> others.IndexOf(f) & 1) != 0)).Select(s => s.Value).Distinct().ToList();
                    if (given.Count == 2)
                        return;
                    states.Add(given.Count == 1 ? given[0] : start);
                }
                shown.Add(states.Count == 1 ? states.First() : (bool?)null);
            }

            bool isSteady = shown.All(s => s != null && s == shown[0]);
            StoryStep step = StoryStep.Known.FirstOrDefault(k => StoryMoment.All.Select((m, i) => k.IsAt(m) == (shown[i] != shown[0])).All(same => same));
            if (shown[0] == null || step == null && !isSteady)
                return;
            piece.Switch = PieceSwitch.Visibility;
            piece.Shown = isSteady ? shown[0] == true ? PieceShown.Always : PieceShown.Never : shown[0] == true ? PieceShown.UntilStep : PieceShown.FromStep;
            piece.Step = step;
            piece.HasMoreChecks = shown.Contains(null);
        }

        // null when something else than a check sets it off
        private KeyValuePair<ChainCheck, bool>? ResultOf(dynamic e, Dictionary<object, ChainCheck> checks)
        {
            int result = e.SourceEvent.Id;
            object check = Resolve(e.Source).Object;
            if (check == null || result != OnTrue && result != OnFalse)
                return null;
            if (!checks.TryGetValue(check, out ChainCheck known))
            {
                // stays null when a check comes back to itself
                checks[check] = null;
                ChainCheck read = new ChainCheck { Step = StepOf(check) };
                foreach (dynamic trigger in Into(room.Root.EventConnections, e.Source))
                {
                    bool isLive = Resolve(trigger.Source).Object?.GetType().Name == "LevelEventEntityData" && (int)trigger.SourceEvent.Id == OnLevelLive;
                    read.IsFirst |= isLive;
                    if ((int)trigger.TargetEvent.Id != Check)
                        return null;
                    if (isLive)
                        continue;
                    if (!(ResultOf(trigger, checks) is KeyValuePair<ChainCheck, bool> after))
                        return null;
                    read.After.Add(after);
                }
                if (read.Step == null)
                    return null;
                checks[check] = known = read;
            }
            return known != null ? new KeyValuePair<ChainCheck, bool>(known, result == OnTrue) : (KeyValuePair<ChainCheck, bool>?)null;
        }

        #endregion

        #region -- Changing --

        public void SetStory(RoomFile layer, object obj, PieceShown shown, StoryStep step, bool hadTwin = false, bool hasTwin = false)
        {
            PointerRef target = layer.LinkTo(obj);
            Piece now = new Piece();
            Read(target, now, hadTwin);
            bool hasStep = shown == PieceShown.FromStep || shown == PieceShown.UntilStep;
            bool isOld = shown == PieceShown.Never && now.Switch == PieceSwitch.Visibility && IsNeverByLevel(Into((IList)room.Root.PropertyConnections, target)[0].Source);
            if (now.Shown == shown && !isOld && hadTwin == hasTwin && (!hasStep || now.Step.IsSame(step)))
                return;
            if (now.Switch == PieceSwitch.Other)
                throw new PieceException("This piece is wired in its own way, so its story step can only be changed in the room's files.");

            layer.Change();
            dynamic piece = obj;
            bool isEffect = obj.GetType().Name == "EffectReferenceObjectData";
            if (shown != PieceShown.Always && !isEffect && obj.GetType().Name != "ObjectReferenceObjectData")
                throw new PieceException("Only models and effects can be hidden or follow the story here.");

            if (hasStep && now.Switch == PieceSwitch.Streaming)
            {
                Reconnect(layer, target, shown, step);
                return;
            }

            PieceSwitch was = hadTwin ? PieceSwitch.Visibility : now.Switch;
            DisconnectStory(target, was);
            uint flags = (uint)piece.Flags & ~FlagsFor(was);
            if (OutOf(room.Root.EventConnections, target).Count != 0)
                flags |= SendsEvents;
            if (now.Switch == PieceSwitch.Streaming)
                SetEnum(obj, "StreamRealm", "StreamRealm_None");
            if (isEffect)
                piece.AutoStart = shown == PieceShown.Always;

            if (shown == PieceShown.Always && !hasTwin || isEffect && shown == PieceShown.Never)
            {
                piece.Flags = flags;
            }
            else if (isEffect)
            {
                PointerRef check = FindOrAddCheck(layer, step);
                Connect(check, target, shown, Start, Stop, "NetworkedClient");
                piece.Flags = flags | TakesEvents;
            }
            else
            {
                if (hasTwin)
                    AddProperty(FindOrAddBool(layer, PieceShown.Never, null, false), target, Visible);
                if (shown != PieceShown.Always)
                    AddProperty(FindOrAddBool(layer, shown, step, false), target, Enabled);
                if (!hasTwin)
                    AddProperty(FindOrAddBool(layer, shown, step, false), target, Visible);
                piece.Flags = flags | TakesValues;
            }
        }

        public void SetMember(RoomFile layer, PointerRef group, int member, int instance, bool isSolid, PieceShown shown, StoryStep step)
        {
            // one that stays solid does so at another step too
            uint[] switched = Members(group, member, instance).Where(l => !(bool)IsLost(l.Source)).Select(l => (uint)(FieldIn(l) & 3)).Distinct().ToArray();
            foreach (PointerRef source in Disconnect(room, (IList)room.Root.PropertyConnections, c => IsInto(c, group, member, instance)))
                RemoveIfUnused(source);
            if (shown != PieceShown.Always)
            {
                PointerRef shows = FindOrAddBool(layer, shown, step, true);
                foreach (uint bit in switched.Length != 0 ? switched : BitsFor(isSolid))
                    AddProperty(shows, group, unchecked((int)(FieldOf(member, instance) | bit)));
            }

            // the game sets these on exactly the groups that something is connected to
            dynamic fixedGroup = group.Internal;
            uint flags = (uint)fixedGroup.Flags & ~TakesValues;
            fixedGroup.Flags = Into((IList)room.Root.PropertyConnections, group).Count != 0 ? flags | TakesValues : flags;
        }

        private static bool IsFixed(object connection) => FieldIn(connection) >= 0xFF000000;

        // after one went out of the group the ones behind it move up
        public void CloseGap(PointerRef group, int member, int instance, bool isMemberGone)
        {
            foreach (dynamic connection in Into((IList)room.Root.PropertyConnections, group).Where(c => (bool)IsFixed(c)))
            {
                uint field = FieldIn(connection);
                int itsMember = (int)(field >> 2 & 0x7FF) - 1, itsInstance = (int)(field >> 13 & 0x7FF);
                if (itsMember == member && itsInstance > instance)
                    itsInstance--;
                else if (isMemberGone && itsMember > member)
                    itsMember--;
                else
                    continue;
                room.Change();
                // a new number alone would be lost, the connection keeps the old one as text
                connection.TargetField = "0x" + (FieldOf(itsMember, itsInstance) | field & 3).ToString("x8");
            }
        }

        // the bools that hide fixed things from the start and are false already then. Only the way this window wires them, whoever made something else had a reason
        private List<KeyValuePair<RoomFile, object>> OldHides()
        {
            return layers.SelectMany(file => file.Asset.Objects.Where(o => IsOldHide(file, o)).Select(o => new KeyValuePair<RoomFile, object>(file, o))).ToList();
        }

        private bool IsOldHide(RoomFile file, object obj)
        {
            if (obj.GetType().Name != "BoolEntityData" || (bool)((dynamic)obj).DefaultValue || !file.IsAdded(obj))
                return false;
            PointerRef shows = file.LinkTo(obj);
            return !IsWiredInLayer(shows) && OutOf((IList)room.Root.PropertyConnections, shows).Any(IsFixed) && Into((IList)room.Root.PropertyConnections, shows).Count == 0
                && OutOf((IList)room.Root.EventConnections, shows).Count == 0 && HideOf(shows) != null;
        }

        private Piece HideOf(PointerRef shows)
        {
            if (IsAlwaysFalse(shows))
                return new Piece { Shown = PieceShown.Never };
            Piece found = new Piece();
            List<dynamic> events = Into((IList)room.Root.EventConnections, shows);
            if (events.Count == 2)
                ReadSwitch(found, PieceSwitch.Visibility, events, SetTrue, SetFalse, false);
            return found.Switch == PieceSwitch.Visibility && found.Shown == PieceShown.FromStep && IsTriggeredWhenLive(events[0].Source) && (bool)((dynamic)Resolve(events[0].Source).Object).TriggerOnValueChange ? found : null;
        }

        // how many things they hide
        public int CountOldHides()
        {
            return OldHides().SelectMany(h => OutOf((IList)room.Root.PropertyConnections, h.Key.LinkTo(h.Value))).Where(c => (bool)IsFixed(c)).Select(c => (uint)(FieldIn(c) & ~3u)).Distinct().Count();
        }

        public void RepairHides()
        {
            foreach (KeyValuePair<RoomFile, object> old in OldHides())
            {
                PointerRef shows = old.Key.LinkTo(old.Value);
                List<dynamic> links = OutOf((IList)room.Root.PropertyConnections, shows);
                if (links.All(c => (bool)IsFixed(c)) && !IsNeverByLevel(shows))
                {
                    old.Key.Change();
                    ((dynamic)old.Value).DefaultValue = true;
                    continue;
                }
                Piece hide = HideOf(shows);
                PointerRef fresh = FindOrAddBool(old.Key, hide.Shown, hide.Step, true);
                room.Change();
                foreach (dynamic link in links.Where(c => (bool)IsFixed(c)))
                    link.Source = fresh;
                RemoveIfUnused(shows);
            }
        }

        private static uint FlagsFor(PieceSwitch kind)
        {
            switch (kind)
            {
                case PieceSwitch.Visibility: return TakesValues;
                case PieceSwitch.Effect: return TakesEvents;
                case PieceSwitch.Streaming: return TakesEvents | SendsEvents;
                default: return 0;
            }
        }

        // a piece the game loads and unloads keeps that, only the check behind it changes
        private void Reconnect(RoomFile layer, PointerRef target, PieceShown shown, StoryStep step)
        {
            room.Change();
            List<dynamic> events = Into(room.Root.EventConnections, target);
            PointerRef oldCheck = events[0].Source;
            List<dynamic> triggers = Into(room.Root.EventConnections, oldCheck);

            PointerRef check = Checks(step).Where(c => IsTriggeredLike(c, triggers)).DefaultIfEmpty().First();
            if (check.Type == PointerRefType.Null)
            {
                check = AddCheck(layer, step);
                foreach (dynamic trigger in triggers)
                    AddEvent(trigger.Source, (int)trigger.SourceEvent.Id, check, (int)trigger.TargetEvent.Id, ((object)trigger.TargetType).ToString());
            }

            foreach (dynamic e in events)
            {
                e.Source = check;
                e.TargetEvent = EventSpec((int)e.SourceEvent.Id == OnTrue == (shown == PieceShown.FromStep) ? StreamIn : StreamOut);
            }
            RemoveIfUnused(oldCheck);
        }

        // takes out every connection of an object, and the checks and bools nothing uses any more
        public void DisconnectAll(PointerRef target)
        {
            if (IsWiredInLayer(target))
            {
                foreach (RoomFile layer in layers.Where(l => l.Asset.IsValid))
                {
                    foreach (IList connections in ConnectionsOf(layer))
                        Disconnect(layer, connections, c => IsSame(AsExternal(layer, c.Target), target) || IsSame(AsExternal(layer, c.Source), target));
                }
                wiredInLayers = null;
            }

            List<PointerRef> sources = AllConnections.SelectMany(connections => Disconnect(room, connections, c => IsSame(c.Target, target) || IsSame(c.Source, target))).ToList();
            Unregister(target);
            foreach (PointerRef source in sources)
                RemoveIfUnused(source);
        }

        // only what shows and hides the piece, somebody may have connected it to other things too
        private void DisconnectStory(PointerRef target, PieceSwitch kind)
        {
            if (kind == PieceSwitch.None)
                return;
            List<PointerRef> sources = Disconnect(room, (IList)room.Root.PropertyConnections, c => IsSame(c.Target, target));
            sources.AddRange(Disconnect(room, (IList)room.Root.EventConnections, c => IsSame(c.Target, target)));
            if (kind == PieceSwitch.Streaming)
            {
                Disconnect(room, (IList)room.Root.LinkConnections, c => IsSame(c.Target, target) && ((PointerRef)c.Source).Type == PointerRefType.Null);
                Unregister(target);
            }
            foreach (PointerRef source in sources)
                RemoveIfUnused(source);
        }

        // gives back where the removed ones came from
        private static List<PointerRef> Disconnect(RoomFile file, IList connections, Func<dynamic, bool> which)
        {
            List<PointerRef> sources = new List<PointerRef>();
            for (int i = connections.Count - 1; i >= 0; i--)
            {
                dynamic connection = connections[i];
                if (!which(connection))
                    continue;
                file.Change();
                sources.Add(connection.Source);
                connections.RemoveAt(i);
            }
            return sources;
        }

        private void Unregister(PointerRef target)
        {
            if (registry != null)
            {
                IList known = registry.Root.Objects;
                for (int i = known.Count - 1; i >= 0; i--)
                {
                    if (!IsSame((PointerRef)known[i], target))
                        continue;
                    registry.Change();
                    known.RemoveAt(i);
                }
            }
        }

        private void RemoveIfUnused(PointerRef pointer)
        {
            Part part = Resolve(pointer);
            string type = part.Object?.GetType().Name;
            if (type != "BoolEntityData" && type != "PlotConditionsEntityData" && type != "LevelEventEntityData")
                return;
            if (!part.File.IsAdded(part.Object) || IsWiredInLayer(pointer) || AllConnections.Any(c => OutOf(c, pointer).Count != 0))
                return;

            part.File.Take(part.Object);
            DisconnectAll(pointer);
        }

        // the room says whether it has connections at all
        public void SetRoomFlags()
        {
            if (!room.IsChanged)
                return;
            dynamic original = Frosty.Core.App.AssetManager.GetEbx(room.Entry, true)?.RootObject;
            bool asOriginal = original != null && room.Root.PropertyConnections.Count == original.PropertyConnections.Count
                && room.Root.EventConnections.Count == original.EventConnections.Count
                && room.Root.LinkConnections.Count == original.LinkConnections.Count;
            uint flags = asOriginal ? (uint)original.Flags : (uint)room.Root.Flags | HasConnections;
            room.Root.Flags = (dynamic)Convert.ChangeType(flags, ((object)room.Root.Flags).GetType());
        }

        private PointerRef FindOrAddBool(RoomFile layer, PieceShown shown, StoryStep step, bool isFixed)
        {
            // the game leaves a fixed thing there until its bool changes, so one that hides it from the start has to be true before that
            bool start = isFixed && (shown == PieceShown.Never || shown == PieceShown.FromStep);
            foreach (RoomFile file in layers)
            {
                foreach (object obj in file.Asset.Objects.Where(o => o.GetType().Name == "BoolEntityData" && file.IsAdded(o) && ((object)((dynamic)o).Realm).ToString() == "Realm_ClientAndServer"))
                {
                    if ((bool)((dynamic)obj).DefaultValue != start || IsWiredInLayer(file.LinkTo(obj)))
                        continue;
                    if (shown == PieceShown.Never)
                    {
                        if (IsNeverByCheck(file.LinkTo(obj)))
                            return file.LinkTo(obj);
                        continue;
                    }
                    Piece found = new Piece();
                    List<dynamic> events = Into(room.Root.EventConnections, file.LinkTo(obj));
                    ReadSwitch(found, PieceSwitch.Visibility, events, SetTrue, SetFalse, start);
                    if (found.Switch == PieceSwitch.Visibility && found.Shown == shown && found.Step.IsSame(step) && IsTriggeredWhenLive(events[0].Source) && (bool)((dynamic)Resolve(events[0].Source).Object).TriggerOnValueChange)
                        return file.LinkTo(obj);
                }
            }

            dynamic added = Create(layer, "BoolEntityData", TakesEvents | SendsEvents);
            SetEnum(added, "Realm", "Realm_ClientAndServer");
            added.DefaultValue = start;
            layer.Put(added);
            PointerRef shows = layer.LinkTo(added);
            // the game never sets a bool straight from the level event, so "never" goes through a check too and does the same for both results
            if (shown == PieceShown.Never)
                Connect(FindOrAddCheck(layer, StoryStep.Known[0]), shows, shown, SetFalse, SetFalse, "NetworkedClientAndServer");
            else
                Connect(FindOrAddCheck(layer, step), shows, shown, SetTrue, SetFalse, "NetworkedClientAndServer");
            return shows;
        }

        private PointerRef FindOrAddCheck(RoomFile layer, StoryStep step)
        {
            PointerRef found = Checks(step).Where(IsTriggeredWhenLive).DefaultIfEmpty().First();
            if (found.Type != PointerRefType.Null)
                return found;

            PointerRef check = AddCheck(layer, step);
            AddEvent(FindOrAddLevelEvent(layer), OnLevelLive, check, Check, "Server");
            return check;
        }

        private IEnumerable<PointerRef> Checks(StoryStep step)
        {
            return layers.SelectMany(file => file.Asset.Objects
                .Where(o => o.GetType().Name == "PlotConditionsEntityData" && file.IsAdded(o) && (bool)((dynamic)o).TriggerOnValueChange && StepOf(o)?.IsSame(step) == true)
                .Select(file.LinkTo));
        }

        private bool IsTriggeredWhenLive(PointerRef check)
        {
            List<dynamic> triggers = Into(room.Root.EventConnections, check);
            return triggers.Count == 1 && (int)triggers[0].SourceEvent.Id == OnLevelLive && (int)triggers[0].TargetEvent.Id == Check;
        }

        private bool IsTriggeredLike(PointerRef check, List<dynamic> triggers)
        {
            List<dynamic> own = Into(room.Root.EventConnections, check);
            return own.Count == triggers.Count && own.All(o => triggers.Any(t => IsSame(t.Source, o.Source) && (int)t.SourceEvent.Id == (int)o.SourceEvent.Id && (int)t.TargetEvent.Id == (int)o.TargetEvent.Id));
        }

        private PointerRef AddCheck(RoomFile layer, StoryStep step)
        {
            dynamic check = Create(layer, "PlotConditionsEntityData", SendsEvents);
            check.TriggerOnValueChange = true;
            foreach (Guid flag in step.Flags.Concat(step.NotYet))
            {
                dynamic condition = TypeLibrary.CreateObject("PlotConditionReference");
                dynamic reference = TypeLibrary.CreateObject("PlotFlagReference");
                dynamic id = TypeLibrary.CreateObject("PlotFlagId");
                id.Guid = flag;
                reference.PlotFlagId = id;
                condition.PlotFlagReference = reference;
                condition.DesiredValue = step.Flags.Contains(flag);
                SetEnum(condition, "ConditionType", "PlotConditionType_DefaultCheckBoolean");
                check.PlotConditions.Add(condition);
            }
            layer.Put(check);
            return layer.LinkTo(check);
        }

        private PointerRef FindOrAddLevelEvent(RoomFile layer)
        {
            foreach (RoomFile file in layers)
            {
                object found = file.Asset.Objects.FirstOrDefault(o => o.GetType().Name == "LevelEventEntityData" && file.IsAdded(o));
                if (found != null)
                    return file.LinkTo(found);
            }

            object added = Create(layer, "LevelEventEntityData", 0);
            layer.Put(added);
            return layer.LinkTo(added);
        }

        // the id of a moved piece says which of the game's things it was
        private static byte[] MarkOf(Guid gameId)
        {
            byte[] id = gameId.ToByteArray();
            return id.Skip(4).Take(8).Concat(id.Take(4)).ToArray();
        }

        public static bool IsFrom(Guid id, Guid gameId) => id.ToByteArray().Skip(4).SequenceEqual(MarkOf(gameId));

        // the game's id again, without its last four bytes
        public static byte[] GameIdIn(Guid id)
        {
            byte[] mark = id.ToByteArray();
            return mark.Skip(12).Concat(mark.Skip(4).Take(8)).ToArray();
        }

        // whether it sets something else off, or something else holds on to it
        public bool IsTied(PointerRef piece) => AllConnections.Any(c => OutOf(c, piece).Count != 0) || Into((IList)room.Root.LinkConnections, piece).Any(c => ((PointerRef)c.Source).Type != PointerRefType.Null);

        public object Create(RoomFile layer, string type, uint flags, Guid movedFrom = default(Guid), Guid wanted = default(Guid))
        {
            Guid id = NewId(wanted);
            if (movedFrom != Guid.Empty)
                id = new Guid(id.ToByteArray().Take(4).Concat(MarkOf(movedFrom)).ToArray());
            uint number = BitConverter.ToUInt32(id.ToByteArray(), 0);
            dynamic obj = TypeLibrary.CreateObject(type);
            obj.SetInstanceGuid(new AssetClassGuid(id, -1));
            obj.StableSaveId = number;
            obj.Flags = number & IdBits | flags;
            return obj;
        }

        // the game tells objects apart by the first four bytes, the flags hold a part of them
        private Guid NewId(Guid wanted)
        {
            HashSet<uint> taken = new HashSet<uint>(layers.Concat(new[] { room }).SelectMany(f => f.Asset.Objects).Where(RoomFile.HasSaveId).Select(o => (uint)((dynamic)o).StableSaveId & IdBits));
            Guid id = wanted != Guid.Empty ? wanted : Guid.NewGuid();
            while (taken.Contains(BitConverter.ToUInt32(id.ToByteArray(), 0) & IdBits))
                id = Guid.NewGuid();
            return id;
        }

        private void Connect(PointerRef check, PointerRef target, PieceShown shown, int on, int off, string targetType)
        {
            bool fromStep = shown == PieceShown.FromStep;
            AddEvent(check, OnTrue, target, fromStep ? on : off, targetType);
            AddEvent(check, OnFalse, target, fromStep ? off : on, targetType);
        }

        private void AddEvent(PointerRef source, int sourceEvent, PointerRef target, int targetEvent, string targetType)
        {
            const string prefix = "EventConnectionTargetType_";
            room.Change();
            dynamic connection = TypeLibrary.CreateObject("EventConnection");
            connection.Source = source;
            connection.Target = target;
            connection.SourceEvent = EventSpec(sourceEvent);
            connection.TargetEvent = EventSpec(targetEvent);
            SetEnum(connection, "TargetType", targetType.StartsWith(prefix) ? targetType : prefix + targetType);
            room.Root.EventConnections.Add(connection);
        }

        private static dynamic EventSpec(int id)
        {
            dynamic spec = TypeLibrary.CreateObject("EventSpec");
            spec.Id = id;
            return spec;
        }

        private void AddProperty(PointerRef source, PointerRef target, int field)
        {
            room.Change();
            dynamic connection = TypeLibrary.CreateObject("PropertyConnection");
            connection.Source = source;
            connection.Target = target;
            connection.SourceFieldId = Value;
            connection.TargetFieldId = field;
            connection.ShouldNetworkValue = false;
            room.Root.PropertyConnections.Add(connection);
        }

        public static void SetEnum(object obj, string property, string value)
        {
            System.Reflection.PropertyInfo info = obj.GetType().GetProperty(property);
            info.SetValue(obj, Enum.Parse(info.PropertyType, value));
        }

        #endregion
    }
}
