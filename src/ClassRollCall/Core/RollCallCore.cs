using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace ClassRollCall.Core
{
    public sealed class AddResult
    {
        public int AddedCount { get; private set; }
        public int DuplicateCount { get; private set; }
        public AddResult(int addedCount, int duplicateCount)
        {
            AddedCount = addedCount;
            DuplicateCount = duplicateCount;
        }
    }

    public static class RosterRules
    {
        private static readonly char[] NameSeparators = { '\r', '\n', ',', '，', '、' };

        public static List<string> ParseNames(string text)
        {
            var names = new List<string>();
            if (string.IsNullOrEmpty(text)) return names;
            string[] parts = text.Split(NameSeparators, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in parts)
            {
                string name = Clean(raw);
                if (name.Length > 0) names.Add(name);
            }
            return names;
        }

        public static AddResult Merge(IList<string> roster, string text)
        {
            return MergeNames(roster, ParseNames(text));
        }

        public static AddResult MergeNames(IList<string> roster, IEnumerable<string> names)
        {
            if (roster == null) throw new ArgumentNullException("roster");
            if (names == null) throw new ArgumentNullException("names");
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in roster) existing.Add(name);
            int added = 0;
            int duplicates = 0;
            foreach (string raw in names)
            {
                string name = Clean(raw);
                if (name.Length == 0) continue;
                if (existing.Add(name))
                {
                    roster.Add(name);
                    added++;
                }
                else
                {
                    duplicates++;
                }
            }
            return new AddResult(added, duplicates);
        }

        private static string Clean(string raw)
        {
            if (raw == null) return string.Empty;
            return raw.Trim().Trim('\uFEFF').Trim();
        }
    }

    public sealed class DrawnCandidate
    {
        public string Name { get; private set; }
        public int Ordinal { get; private set; }
        public DrawnCandidate(string name, int ordinal)
        {
            Name = name;
            Ordinal = ordinal;
        }
    }

    public sealed class RoundState
    {
        private readonly HashSet<string> _drawn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public int DrawCount { get; private set; }
        public string LastName { get; private set; }
        public int LastOrdinal { get; private set; }
        public int DrawnCount { get { return _drawn.Count; } }

        public bool HasDrawn(string name)
        {
            return !string.IsNullOrEmpty(name) && _drawn.Contains(name);
        }

        public List<DrawnCandidate> GetCandidates(IList<string> roster, bool excludeDrawn)
        {
            if (roster == null) throw new ArgumentNullException("roster");
            var result = new List<DrawnCandidate>();
            for (int i = 0; i < roster.Count; i++)
            {
                string name = roster[i];
                if (!excludeDrawn || !_drawn.Contains(name))
                {
                    result.Add(new DrawnCandidate(name, i + 1));
                }
            }
            return result;
        }

        public void Record(DrawnCandidate candidate)
        {
            if (candidate == null) throw new ArgumentNullException("candidate");
            DrawCount++;
            LastName = candidate.Name;
            LastOrdinal = candidate.Ordinal;
            _drawn.Add(candidate.Name);
        }

        public void Reset()
        {
            DrawCount = 0;
            LastName = null;
            LastOrdinal = 0;
            _drawn.Clear();
        }
    }

    public static class WeightRules
    {
        public const int DefaultWeight = 100;
        public const int MinWeight = 0;
        public const int MaxWeight = 9999;

        public static int Clamp(int weight)
        {
            if (weight < MinWeight) return MinWeight;
            if (weight > MaxWeight) return MaxWeight;
            return weight;
        }

        public static int ForName(IDictionary<string, int> weights, string name)
        {
            int value;
            if (weights != null && name != null && weights.TryGetValue(name, out value)) return Clamp(value);
            return DefaultWeight;
        }
    }

    public static class WeightedPicker
    {
        // The random integer is uniform over the total weight range, with rejection removing modulo bias.
        public static DrawnCandidate Pick(IList<DrawnCandidate> candidates, IDictionary<string, int> weights, RandomNumberGenerator generator)
        {
            if (candidates == null) throw new ArgumentNullException("candidates");
            if (weights == null) throw new ArgumentNullException("weights");
            if (generator == null) throw new ArgumentNullException("generator");
            if (candidates.Count == 0) return null;

            ulong total = 0;
            int positiveCount = 0;
            DrawnCandidate onlyPositive = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                int weight = WeightRules.ForName(weights, candidates[i].Name);
                if (weight <= 0) continue;
                total += (ulong)weight;
                positiveCount++;
                onlyPositive = candidates[i];
            }
            if (positiveCount == 0) return null;
            if (positiveCount == 1) return onlyPositive;

            ulong draw = NextBelow(total, generator);
            ulong cumulative = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                int weight = WeightRules.ForName(weights, candidates[i].Name);
                if (weight == 0) continue;
                cumulative += (ulong)weight;
                if (draw < cumulative) return candidates[i];
            }
            return null;
        }

        private static ulong NextBelow(ulong exclusiveUpper, RandomNumberGenerator generator)
        {
            if (exclusiveUpper <= 1) return 0;
            ulong limit = ulong.MaxValue - (ulong.MaxValue % exclusiveUpper);
            byte[] bytes = new byte[8];
            ulong value;
            do
            {
                generator.GetBytes(bytes);
                value = (ulong)bytes[0] | ((ulong)bytes[1] << 8) | ((ulong)bytes[2] << 16) | ((ulong)bytes[3] << 24)
                    | ((ulong)bytes[4] << 32) | ((ulong)bytes[5] << 40) | ((ulong)bytes[6] << 48) | ((ulong)bytes[7] << 56);
            } while (value >= limit);
            return value % exclusiveUpper;
        }
    }

    public static class RandomIndexPicker
    {
        // Rejection sampling removes modulo bias from the 32-bit random value.
        public static int Next(int count, RandomNumberGenerator generator)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException("count");
            if (generator == null) throw new ArgumentNullException("generator");
            if (count == 1) return 0;
            uint range = (uint)count;
            uint limit = uint.MaxValue - (uint.MaxValue % range);
            byte[] bytes = new byte[4];
            uint value;
            do
            {
                generator.GetBytes(bytes);
                value = (uint)(bytes[0] | (bytes[1] << 8) | (bytes[2] << 16) | (bytes[3] << 24));
            } while (value >= limit);
            return (int)(value % range);
        }
    }
}