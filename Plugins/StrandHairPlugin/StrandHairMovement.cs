using FrostySdk.Ebx;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace StrandHairPlugin
{
    // the simulation settings that depend on the length of the hair
    internal class StrandHairMovement
    {
        // the most that the game's own hair uses
        private const int MaxSteps = 30;

        // in meters: from LongFrom on, loose hair that got longer goes towards the values below, and at LongAt it has them.
        // They are those of the game's longest loose hair, a_HAR_QN_LongStraight_01 with 0.89 m
        private const double LongFrom = 0.4;
        private const double LongAt = 0.9;

        // IsUp: only ever raised, otherwise only lowered
        private static readonly (string Name, float Value, bool IsUp)[] s_longValues =
        {
            ("HairMassMultiplier", 8, true),
            ("InternalFrictionFactor", 0.9f, true),
            ("Damping", 0.1f, true),
            ("LiftForceCoefficient", 0.1f, false),
            ("ShapeDragForceCoefficient", 0.5f, false),
            ("WindFactor", 0, false)
        };

        private readonly dynamic m_game;
        private readonly StrandHair m_hair;
        private readonly StrandHairChange m_change;
        private readonly Dictionary<int, double> m_before;

        // game is the game's asset with hair
        public StrandHairMovement(dynamic game, StrandHair hair, StrandHairChange change)
        {
            m_game = game;
            m_hair = hair;
            m_change = change;
            m_before = hair.GetLooseLengths();
        }

        // hair with longer pieces jumps around unless it's calculated in more steps
        public void SetSteps(dynamic root)
        {
            foreach (int[] groups in GetSharing(root))
            {
                int[] rods = groups.Where(m_hair.IsRod).ToArray();
                double growth = rods.Length > 0 ? rods.Max(GetRodGrowth) : groups.Max(type => GetLongest(type, GetGrowth));
                if (growth <= 1.01 || !(GetSimulation(root, groups[0]) is object simulation))
                    continue;
                uint steps = ((dynamic)simulation).DefaultIterationCount;
                ((dynamic)simulation).DefaultIterationCount = Math.Max(steps, (uint)Math.Min(MaxSteps, Math.Ceiling(steps * growth * growth)));
            }
        }

        // isLong: some values are on the way to those of long hair. hasOwn: some values were set by hand and stayed
        public void SetLongValues(dynamic root, out bool isLong, out bool hasOwn)
        {
            isLong = false;
            hasOwn = false;
            foreach (int[] groups in GetSharing(root))
            {
                if (groups.Any(m_hair.IsRod) || !(GetSimulation(root, groups[0]) is object simulation) || !(GetSimulation(m_game, groups[0]) is object own))
                    continue;
                List<(PropertyInfo Property, float Start, float End, double Way)> values = new List<(PropertyInfo, float, float, double)>();
                foreach ((string name, float end, bool isUp) in s_longValues)
                {
                    PropertyInfo property = simulation.GetType().GetProperty(name);
                    float start = (float)property.GetValue(own);
                    if (isUp ? start < end : start > end)
                        values.Add((property, start, end, ((float)property.GetValue(simulation) - start) / (end - start)));
                }
                // the last import set them all equally far, so a value that is somewhere else was set by hand
                double last = values.Select(v => v.Way).Where(w => w > 0 && w <= 1 && values.Count(v => IsSame(v.Way, w)) >= Math.Min(2, values.Count))
                    .Concat(new[] { 0.0 }).OrderByDescending(w => values.Count(v => IsSame(v.Way, w))).ThenBy(w => w).First();
                double way = groups.Max(type => GetLongest(type, GetWay));
                foreach ((PropertyInfo property, float start, float end, double current) in values)
                {
                    if (!IsSame(current, last))
                    {
                        hasOwn = true;
                        continue;
                    }
                    property.SetValue(simulation, (float)(start + (end - start) * way));
                    isLong |= way > 0;
                }
            }
        }

        public static object GetSimulation(dynamic root, int group)
        {
            object data = group < root.StrandGroups.Count ? GetSettings(root.StrandGroups[group]) : null;
            return data?.GetType().GetProperty("SimParams")?.GetValue(data);
        }

        private static object GetSettings(PointerRef group) => ((dynamic)group.Internal)?.MetaData.Internal;

        // groups can have their settings in common
        private static List<int[]> GetSharing(dynamic root)
        {
            object[] settings = ((IEnumerable)root.StrandGroups).Cast<PointerRef>().Select(GetSettings).ToArray();
            return Enumerable.Range(0, settings.Length).Where(i => settings[i] != null)
                .GroupBy(i => Array.FindIndex(settings, s => ReferenceEquals(s, settings[i]))).Select(g => g.ToArray()).ToList();
        }

        private static bool IsSame(double a, double b) => Math.Abs(a - b) < 1e-3;

        // deleted hair moves like the hair it lies on
        private double GetLongest(int type, Func<int, double> getValue)
        {
            return m_change.Covers.TryGetValue(type, out int[] covers) ? covers.Select(getValue).DefaultIfEmpty(0).Max() : getValue(type);
        }

        private double GetRodGrowth(int type) => m_change.Rods.Contains(type) && m_change.SegmentScales.TryGetValue(type, out double scale) ? scale : 1;

        private double GetGrowth(int type) => m_change.LooseLengths.TryGetValue(type, out double length) ? length / Math.Max(LongFrom, m_before[type]) : 1;

        // how far a group is on the way to the values of long hair
        private double GetWay(int type)
        {
            if (!m_change.LooseLengths.TryGetValue(type, out double length))
                return 0;
            double from = Math.Max(LongFrom, m_before[type]);
            if (length <= from * 1.01)
                return 0;
            return from < LongAt ? Math.Min(1, (length - from) / (LongAt - from)) : 1;
        }
    }
}
