using System;
using System.Collections.Generic;

namespace Arture.Spatial
{
    public enum ChannelMode
    {
        /// <summary>A new indicator replaces the channel's current one.</summary>
        Replace,
        /// <summary>Indicators stack up to <see cref="ChannelPolicy.MaxCount"/>; the oldest goes first.</summary>
        Stack
    }

    /// <summary>Arbitration and lifetime rules for one channel.</summary>
    public sealed class ChannelPolicy
    {
        public ChannelMode Mode = ChannelMode.Replace;
        public int MaxCount = 1;
        public LifetimeMode Lifetime = LifetimeMode.Transient;
        public double DefaultSeconds = 15;
        public int Priority = 50;
    }

    public static class ChannelPolicies
    {
        public static readonly ChannelPolicy Default = new ChannelPolicy();

        private static readonly Dictionary<string, ChannelPolicy> Map = new Dictionary<string, ChannelPolicy>(StringComparer.OrdinalIgnoreCase)
        {
            // The machine card lifecycle (12 s auto clear, clear on speech, pinned step restore) is owned by MachineInteraction.
            [SpatialChannels.Answer] = new ChannelPolicy { Mode = ChannelMode.Replace, Lifetime = LifetimeMode.Pinned, Priority = 60 },
            [SpatialChannels.Tour] = new ChannelPolicy { Mode = ChannelMode.Replace, Lifetime = LifetimeMode.Pinned, Priority = 60 },
            [SpatialChannels.Procedure] = new ChannelPolicy { Mode = ChannelMode.Replace, Lifetime = LifetimeMode.Pinned, Priority = 70 },
            [SpatialChannels.Message] = new ChannelPolicy { Mode = ChannelMode.Replace, Lifetime = LifetimeMode.UntilSpeech, DefaultSeconds = 20, Priority = 50 },
            [SpatialChannels.Guidance] = new ChannelPolicy { Mode = ChannelMode.Stack, MaxCount = 4, Lifetime = LifetimeMode.Transient, DefaultSeconds = 25, Priority = 55 },
            [SpatialChannels.AnswerTags] = new ChannelPolicy { Mode = ChannelMode.Stack, MaxCount = 12, Lifetime = LifetimeMode.Pinned, Priority = 58 },
            [SpatialChannels.Marks] = new ChannelPolicy { Mode = ChannelMode.Stack, MaxCount = 10, Lifetime = LifetimeMode.Transient, DefaultSeconds = 30, Priority = 52 },
            [SpatialChannels.Notes] = new ChannelPolicy { Mode = ChannelMode.Stack, MaxCount = 3, Lifetime = LifetimeMode.UntilSpeech, DefaultSeconds = 30, Priority = 50 },
            [SpatialChannels.Media] = new ChannelPolicy { Mode = ChannelMode.Stack, MaxCount = 2, Lifetime = LifetimeMode.UntilDismissed, Priority = 40 },
            [SpatialChannels.Web] = new ChannelPolicy { Mode = ChannelMode.Stack, MaxCount = 2, Lifetime = LifetimeMode.UntilDismissed, Priority = 40 },
            [SpatialChannels.Confirm] = new ChannelPolicy { Mode = ChannelMode.Replace, Lifetime = LifetimeMode.Transient, DefaultSeconds = 30, Priority = 80 }
        };

        public static ChannelPolicy Get(string channel) =>
            !string.IsNullOrEmpty(channel) && Map.TryGetValue(channel, out var p) ? p : Default;
    }

    /// <summary>Visible-at-once budget per kind group. Pinned entries are never evicted by the budget.</summary>
    public static class IndicatorBudget
    {
        public const int Panels = 4;   // text + confirm
        public const int Symbols = 4;  // arrows, signs, hands
        public const int Surfaces = 2; // media + web
        public const int Marks = 10;   // tags + links (small, many are normal when comparing parts)

        public static int Group(IndicatorKind kind)
        {
            switch (kind)
            {
                case IndicatorKind.Text: case IndicatorKind.Confirm: return 0;
                case IndicatorKind.Media: case IndicatorKind.Web: return 2;
                case IndicatorKind.Tag: case IndicatorKind.Link: return 3;
                default: return 1;
            }
        }

        public static int Limit(int group) => group == 0 ? Panels : group == 1 ? Symbols : group == 2 ? Surfaces : Marks;
    }

    public sealed class LedgerEntry
    {
        public int Id;
        public string Channel;
        public IndicatorKind Kind;
        public int Priority;
        public LifetimeMode Lifetime;
        public double ShownAt;
        public double ExpiresAt = double.PositiveInfinity;
        public string Summary;
    }

    /// <summary>
    /// Unity-free bookkeeping for everything on screen: ids, channel replacement, per-kind budgets, expiry and
    /// clear-on-speech. The presenter mirrors every id it returns (create on Add, destroy on each evicted/expired id).
    /// </summary>
    public sealed class IndicatorLedger
    {
        /// <summary>A late VAD event right after something was shown must not clear it.</summary>
        public const double SpeechGraceSeconds = 0.25;

        private readonly List<LedgerEntry> _entries = new List<LedgerEntry>();
        private int _nextId = 1;

        public IReadOnlyList<LedgerEntry> Entries => _entries;

        public LedgerEntry Find(int id)
        {
            foreach (var e in _entries) if (e.Id == id) return e;
            return null;
        }

        /// <summary>Adds an entry. <paramref name="evicted"/> lists ids the caller must remove from the scene.</summary>
        public LedgerEntry Add(string channel, IndicatorKind kind, double now, out List<int> evicted,
            LifetimeMode? lifetime = null, double? seconds = null, int? priority = null, string summary = null)
        {
            evicted = new List<int>();
            channel = string.IsNullOrWhiteSpace(channel) ? "default" : channel.Trim();
            var policy = ChannelPolicies.Get(channel);

            // 1. Channel rule.
            var sameChannel = _entries.FindAll(e => string.Equals(e.Channel, channel, StringComparison.OrdinalIgnoreCase));
            int keep = policy.Mode == ChannelMode.Replace ? 0 : Math.Max(0, policy.MaxCount - 1);
            sameChannel.Sort((a, b) => a.ShownAt.CompareTo(b.ShownAt));
            for (int i = 0; i < sameChannel.Count - keep; i++) RemoveInto(sameChannel[i].Id, evicted);

            var entry = new LedgerEntry
            {
                Id = _nextId++,
                Channel = channel,
                Kind = kind,
                Priority = priority ?? policy.Priority,
                Lifetime = lifetime ?? policy.Lifetime,
                ShownAt = now,
                Summary = summary ?? string.Empty
            };
            entry.ExpiresAt = ComputeExpiry(entry.Lifetime, now, seconds ?? policy.DefaultSeconds);

            // 2. Budget for the kind group: evict lowest priority, then oldest; pinned entries are exempt.
            int group = IndicatorBudget.Group(kind);
            int limit = IndicatorBudget.Limit(group);
            while (true)
            {
                var inGroup = _entries.FindAll(e => IndicatorBudget.Group(e.Kind) == group);
                if (inGroup.Count < limit) break;
                LedgerEntry victim = null;
                foreach (var e in inGroup)
                {
                    if (e.Lifetime == LifetimeMode.Pinned) continue;
                    if (victim == null || e.Priority < victim.Priority || (e.Priority == victim.Priority && e.ShownAt < victim.ShownAt))
                        victim = e;
                }
                if (victim == null || victim.Priority > entry.Priority) break; // only pinned or more important left: allow over budget
                RemoveInto(victim.Id, evicted);
            }

            _entries.Add(entry);
            return entry;
        }

        /// <summary>Content of an entry changed: restart its timer.</summary>
        public void Touch(int id, double now, double? seconds = null)
        {
            var e = Find(id);
            if (e == null) return;
            e.ShownAt = now;
            e.ExpiresAt = ComputeExpiry(e.Lifetime, now, seconds ?? ChannelPolicies.Get(e.Channel).DefaultSeconds);
        }

        public bool Remove(int id) => _entries.RemoveAll(e => e.Id == id) > 0;

        public List<int> RemoveChannel(string channel)
        {
            var ids = new List<int>();
            foreach (var e in _entries.ToArray())
                if (string.Equals(e.Channel, channel, StringComparison.OrdinalIgnoreCase)) RemoveInto(e.Id, ids);
            return ids;
        }

        public List<int> RemoveAll(bool includePinned)
        {
            var ids = new List<int>();
            foreach (var e in _entries.ToArray())
                if (includePinned || e.Lifetime != LifetimeMode.Pinned) RemoveInto(e.Id, ids);
            return ids;
        }

        /// <summary>Returns (and removes) entries whose time is up.</summary>
        public List<int> Tick(double now)
        {
            var ids = new List<int>();
            foreach (var e in _entries.ToArray())
                if (now >= e.ExpiresAt) RemoveInto(e.Id, ids);
            return ids;
        }

        /// <summary>User started speaking: returns (and removes) UntilSpeech entries older than the grace period.</summary>
        public List<int> OnUserSpeech(double now)
        {
            var ids = new List<int>();
            foreach (var e in _entries.ToArray())
                if (e.Lifetime == LifetimeMode.UntilSpeech && now - e.ShownAt >= SpeechGraceSeconds) RemoveInto(e.Id, ids);
            return ids;
        }

        private void RemoveInto(int id, List<int> sink)
        {
            if (Remove(id)) sink.Add(id);
        }

        private static double ComputeExpiry(LifetimeMode lifetime, double now, double seconds)
        {
            if (lifetime == LifetimeMode.Pinned || lifetime == LifetimeMode.UntilDismissed) return double.PositiveInfinity;
            return now + Math.Max(1.0, seconds);
        }
    }
}
