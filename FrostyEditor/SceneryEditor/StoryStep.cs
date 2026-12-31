using System;
using System.Collections.Generic;
using System.Linq;

namespace FrostyEditor.Scenery
{
    public enum PieceShown
    {
        Always,
        FromStep,
        UntilStep,
        Never
    }

    // a point in the story: every flag in it is set, and none of those that come too late for it
    public class StoryStep
    {
        // the game sets this one itself when Skyhold loads and either quest is done, and takes its own scaffolding down with it
        public static readonly Guid AdamantOrHalamshiral = new Guid("22459eea-cb7e-4b7f-b2a8-4fac30a90122");
        private static readonly Guid Adamant = new Guid("fae0e7ba-1667-413b-9680-10ea0a6f0165");
        private static readonly Guid Halamshiral = new Guid("e3740d05-32f5-48e5-b222-5a2a89060124");
        private static readonly Guid Mythal = new Guid("640c6b07-5338-42fd-b8b2-06f6896e0142");

        public static readonly IReadOnlyList<StoryStep> Known = new[]
        {
            new StoryStep("Adamant or Halamshiral done", "either", AdamantOrHalamshiral),
            new StoryStep("Adamant done", "Adamant", Adamant),
            new StoryStep("Halamshiral done", "Halamshiral", Halamshiral),
            new StoryStep("Adamant and Halamshiral done", "both", Adamant, Halamshiral),
            new StoryStep("Temple of Mythal done", "Mythal", Adamant, Halamshiral, Mythal)
        };

        public string Name { get; }

        // for narrow lists
        public string ShortName { get; }
        public IReadOnlyList<Guid> Flags { get; }
        public IReadOnlyList<Guid> NotYet { get; private set; } = new Guid[0];

        private StoryStep(string name, string shortName, params Guid[] flags)
        {
            Name = name;
            ShortName = shortName;
            Flags = flags;
        }

        public static StoryStep FromFlags(IEnumerable<Guid> flags, IEnumerable<Guid> notYet)
        {
            Guid[] wanted = flags.ToArray(), late = notYet.ToArray();
            StoryStep step = Known.FirstOrDefault(s => new HashSet<Guid>(s.Flags).SetEquals(wanted)) ?? new StoryStep("Plot flag " + string.Join(" + ", wanted), "a plot flag", wanted);
            if (late.Length == 0)
                return step;
            StoryStep end = Known.FirstOrDefault(s => late.Length == 1 && s.Flags.Contains(late[0]) && s.Flags.All(f => f == late[0] || wanted.Contains(f)));
            return new StoryStep(step.Name + ", until " + (end?.Name ?? "plot flag " + string.Join(" or ", late)), step.ShortName + " to " + (end?.ShortName ?? "a plot flag"), wanted) { NotYet = late };
        }

        public bool IsSame(StoryStep other) => new HashSet<Guid>(Flags).SetEquals(other.Flags) && new HashSet<Guid>(NotYet).SetEquals(other.NotYet);

        public bool IsAt(Func<Guid, bool?> isSet) => Flags.All(f => isSet(f) == true) && !NotYet.Any(f => isSet(f) == true);
        public bool IsAt(StoryMoment moment) => IsAt(moment.IsSet);

        public override string ToString() => Name;
    }

    // a time in the story the map can show
    public class StoryMoment
    {
        public static readonly IReadOnlyList<StoryMoment> All = new[]
        {
            new StoryMoment("Before Adamant and Halamshiral"),
            new StoryMoment("After Adamant", 0, 1),
            new StoryMoment("After Halamshiral", 0, 2),
            new StoryMoment("After Adamant and Halamshiral", 0, 1, 2),
            new StoryMoment("After the Temple of Mythal", 0, 1, 2, 4)
        };

        private readonly HashSet<Guid> flags;

        public string Name { get; }

        private StoryMoment(string name, params int[] steps)
        {
            Name = name;
            flags = new HashSet<Guid>(steps.SelectMany(s => StoryStep.Known[s].Flags));
        }

        // null for a flag that isn't about these quests
        public bool? IsSet(Guid flag) => flags.Contains(flag) ? true : StoryStep.Known.Any(s => s.Flags.Contains(flag)) ? false : (bool?)null;

        public override string ToString() => Name;
    }
}
