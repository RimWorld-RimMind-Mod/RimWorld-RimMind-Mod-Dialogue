using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using RimMind.Application.Common.Helpers;
using RimMind.Domain.Common;

namespace RimMind.Dialogue.Core
{
    public sealed class DialogueCadenceEvaluator
    {
        private static int _rngSeedCounter = Environment.TickCount;
        private static readonly ThreadLocal<Random> ThreadRng = new ThreadLocal<Random>(() =>
        {
            int seed = Interlocked.Increment(ref _rngSeedCounter) ^ Guid.NewGuid().GetHashCode();
            return new Random(seed);
        });

        private readonly ConcurrentDictionary<(int, int), int> _lastPairDialogueTicks =
            new ConcurrentDictionary<(int, int), int>();

        public void RecordDialogue((int, int) pairKey, int tick)
        {
            _lastPairDialogueTicks.AddOrUpdate(pairKey, tick, (_, prev) => Math.Max(prev, tick));
        }

        public void RebuildFromEntries(IEnumerable<DialogueLogEntry>? entries)
        {
            _lastPairDialogueTicks.Clear();
            if (entries == null) return;
            foreach (var entry in entries)
            {
                if (entry == null || entry.recipientId <= 0 || entry.initiatorId <= 0) continue;
                var key = DialogueClassifier.MakePairKey(entry.initiatorId, entry.recipientId);
                _lastPairDialogueTicks.AddOrUpdate(key, entry.tick, (_, prev) => Math.Max(prev, entry.tick));
            }
        }

        public void Clear()
        {
            _lastPairDialogueTicks.Clear();
        }

        public int GetLastDialogueTick((int, int) pairKey)
        {
            return _lastPairDialogueTicks.TryGetValue(pairKey, out int tick) ? tick : -1;
        }

        /// <summary>
        /// Ensures a previously unseen pair has a deterministic staggered baseline tick so
        /// subsequent admission checks advance monotonically with game time.
        /// </summary>
        public int EnsurePairBaseline((int, int) pairKey, int currentTick, float targetCadenceDays)
        {
            if (_lastPairDialogueTicks.TryGetValue(pairKey, out int existing) && existing >= 0)
                return existing;

            int baseline = ComputeStaggeredBaselineTick(pairKey, currentTick, targetCadenceDays);
            return _lastPairDialogueTicks.GetOrAdd(pairKey, baseline);
        }

        /// <summary>
        /// Pure, side-effect-free admission probability [0, 1] for an interaction between pairKey at currentTick.
        /// </summary>
        public float CalculateProbability(
            (int, int) pairKey,
            int currentTick,
            float targetCadenceDays,
            float opinion)
        {
            if (targetCadenceDays <= 0.05f) return 1.0f;

            float targetTicks = targetCadenceDays * RimMindTime.TicksPerDay;
            int lastTick = _lastPairDialogueTicks.TryGetValue(pairKey, out int stored) && stored >= 0
                ? stored
                : ComputeStaggeredBaselineTick(pairKey, currentTick, targetCadenceDays);

            int elapsed = Math.Max(0, currentTick - lastTick);
            float minGracePeriod = targetTicks * 0.20f;
            if (elapsed < minGracePeriod)
            {
                return 0f;
            }

            float progress = (elapsed - minGracePeriod) / (targetTicks - minGracePeriod);
            float baseChance = Clamp01(progress);

            float opinionFactor = 1.0f + Clamp(opinion / 500f, -0.2f, 0.2f);
            return Clamp01(baseChance * opinionFactor);
        }

        public bool ShouldAdmit(
            (int, int) pairKey,
            int currentTick,
            float targetCadenceDays,
            float opinion,
            float? testRoll = null)
        {
            if (targetCadenceDays > 0.05f)
            {
                EnsurePairBaseline(pairKey, currentTick, targetCadenceDays);
            }

            float prob = CalculateProbability(pairKey, currentTick, targetCadenceDays, opinion);
            if (prob <= 0f) return false;
            if (prob >= 1f) return true;

            float roll = testRoll ?? NextThreadSafeFloat();
            return roll < prob;
        }

        private static int ComputeStaggeredBaselineTick((int, int) pairKey, int currentTick, float targetCadenceDays)
        {
            float targetTicks = Math.Max(1f, targetCadenceDays * RimMindTime.TicksPerDay);
            int staggerWindow = Math.Max(1, (int)(targetTicks * 0.75f));
            int staggerOffset = TickStagger.PhaseOffset((pairKey.Item1 * 397) ^ pairKey.Item2, staggerWindow);
            return Math.Max(0, currentTick - staggerOffset);
        }

        private static float NextThreadSafeFloat()
        {
            return (float)ThreadRng.Value!.NextDouble();
        }

        private static float Clamp01(float value) => Clamp(value, 0f, 1f);

        private static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value)) return min;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
