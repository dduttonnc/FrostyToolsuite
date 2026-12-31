using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using FrostySdk.Ebx;
using FrostySdk.IO;
using static FrostyEditor.Scenery.Wiring;

namespace FrostyEditor.Scenery
{
    // when the wiring of a room shows its things. What can't be told from the wiring counts as shown
    public class StoryTimes
    {
        private class Link
        {
            public object Source;
            public int From;
            public int To;
        }

        private class ByReference : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private readonly Dictionary<Guid, RoomFile> files = new Dictionary<Guid, RoomFile>();
        private readonly Dictionary<Guid, Dictionary<Guid, object>> objects = new Dictionary<Guid, Dictionary<Guid, object>>();
        private readonly Dictionary<object, List<Link>> values = new Dictionary<object, List<Link>>(new ByReference());
        private readonly Dictionary<object, List<Link>> events = new Dictionary<object, List<Link>>(new ByReference());

        public StoryTimes(IEnumerable<RoomFile> inFiles)
        {
            foreach (RoomFile file in inFiles)
                files[file.Asset.FileGuid] = file;
            foreach (RoomFile file in files.Values)
            {
                foreach (dynamic connection in file.Root.PropertyConnections)
                    Add(values, connection, (int)connection.SourceFieldId, (int)connection.TargetFieldId);
                foreach (dynamic connection in file.Root.EventConnections)
                    Add(events, connection, (int)connection.SourceEvent.Id, (int)connection.TargetEvent.Id);
            }
        }

        // one for each story moment, null when it is always there
        public bool[] Of(object obj) => Of(obj, Visible);

        public bool[] OfMember(object group, int member, int instance) => Of(group, unchecked((int)(FieldOf(member, instance) | VisibleBit)));

        private bool[] Of(object target, int field)
        {
            List<Link> shows = Into(values, target).Where(v => v.To == field).ToList();
            bool isStreamed = Into(events, target).Any(e => e.To == StreamIn);
            if (shows.Count == 0 && !isStreamed)
                return null;
            bool[] times = StoryMoment.All.Select(m => shows.All(s => ValueOf(s.Source, m) != false) && (!isStreamed || StateOf(target, StreamIn, StreamOut, null, m) != false)).ToArray();
            return times.All(t => t) ? null : times;
        }

        private void Add(Dictionary<object, List<Link>> links, dynamic connection, int from, int to)
        {
            object target = Resolve(connection.Target);
            if (target == null)
                return;
            if (!links.TryGetValue(target, out List<Link> into))
                links[target] = into = new List<Link>();
            into.Add(new Link { Source = Resolve(connection.Source), From = from, To = to });
        }

        private object Resolve(PointerRef pointer)
        {
            if (pointer.Type == PointerRefType.Internal)
                return pointer.Internal;
            if (pointer.Type != PointerRefType.External || !files.TryGetValue(pointer.External.FileGuid, out RoomFile file))
                return null;
            if (!objects.TryGetValue(pointer.External.FileGuid, out Dictionary<Guid, object> known))
            {
                objects[pointer.External.FileGuid] = known = new Dictionary<Guid, object>();
                foreach (object obj in file.Asset.Objects)
                    known[RoomFile.IdOf(obj)] = obj;
            }
            return known.TryGetValue(pointer.External.ClassGuid, out object found) ? found : null;
        }

        private static List<Link> Into(Dictionary<object, List<Link>> links, object target) => links.TryGetValue(target, out List<Link> into) ? into : new List<Link>();

        private bool? ValueOf(object source, StoryMoment moment)
        {
            return source?.GetType().Name == "BoolEntityData" ? StateOf(source, SetTrue, SetFalse, (bool)((dynamic)source).DefaultValue, moment) : null;
        }

        // what the events leave behind at that time, null when that can't be told
        private bool? StateOf(object target, int on, int off, bool? start, StoryMoment moment)
        {
            List<bool> states = new List<bool>();
            foreach (Link e in Into(events, target).Where(e => e.To == on || e.To == off))
            {
                bool? comes = Comes(e, moment);
                if (comes == null)
                    return null;
                if (comes == true)
                    states.Add(e.To == on);
            }
            return states.Count == 0 ? start : states.All(s => s == states[0]) ? states[0] : (bool?)null;
        }

        private static bool? Comes(Link e, StoryMoment moment)
        {
            string type = e.Source?.GetType().Name;
            if (type == "LevelEventEntityData" && e.From == OnLevelLive)
                return true;
            if (type != "PlotConditionsEntityData" || e.From != OnTrue && e.From != OnFalse)
                return null;
            bool? result = Check(e.Source, moment);
            return e.From == OnTrue ? result : !result;
        }

        private static bool? Check(dynamic check, StoryMoment moment)
        {
            bool? all = true;
            foreach (dynamic condition in check.PlotConditions)
            {
                bool? isSet = ((object)condition.ConditionType).ToString() == "PlotConditionType_DefaultCheckBoolean" ? moment.IsSet((Guid)condition.PlotFlagReference.PlotFlagId.Guid) : null;
                if (isSet == null)
                    all = null;
                else if (isSet != (bool)condition.DesiredValue)
                    return false;
            }
            return all;
        }
    }
}
