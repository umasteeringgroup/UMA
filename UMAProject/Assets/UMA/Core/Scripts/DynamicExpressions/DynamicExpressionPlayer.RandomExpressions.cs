using System;
using System.Collections.Generic;
using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Optional idle variety: every so often one entry of the random
    /// expression list eases its channels to their target values, holds, and
    /// eases back to the value each channel would otherwise have.
    /// </summary>
    public sealed partial class DynamicExpressionPlayer
    {
        /// <summary>One channel of a random expression and the value it goes to.</summary>
        [Serializable]
        public sealed class RandomExpressionChannel
        {
            [Tooltip("Expression ID to drive, as listed by the resolved Expression Group (case-insensitive). Used when no DNA is assigned.")]
            public string expressionId;

            [Tooltip("Expression DNA to drive. Any DNA asset works: when the resolved Expression Group has it, that channel is used; otherwise the player adds it as an extra channel while this list uses it. Takes precedence over the ID.")]
            public DNA dna;

            [Range(0f, 1f)]
            [Tooltip("Value the channel eases to at the peak. Two-sided channels are neutral at 0.5; one-sided channels such as visemes are neutral at 0.")]
            public float targetValue = 1f;
        }

        /// <summary>
        /// A group of channels that play together, in sync, when the entry is
        /// picked.
        /// </summary>
        [Serializable]
        public sealed class RandomExpressionEntry
        {
            [Tooltip("Name shown in the inspector. For your reference only.")]
            public string name = "Random Expression";

            [Tooltip("Expressions that play together, in sync. Each one eases to its own target value and back.")]
            public List<RandomExpressionChannel> expressions =
                new List<RandomExpressionChannel>();

            [Min(0f)]
            [Tooltip("Relative chance that this entry is picked. An entry with weight 2 is picked twice as often as one with weight 1; zero never picks it.")]
            public float weight = 1f;

            [Min(0f)]
            [Tooltip("Seconds to ease from the channel's current value up to the target.")]
            public float easeInSeconds = 0.35f;

            [Min(0f)]
            [Tooltip("Shortest time, in seconds, to hold the target before easing back.")]
            public float holdSecondsMin = 0.4f;

            [Min(0f)]
            [Tooltip("Longest time, in seconds, to hold the target before easing back. A hold time between Min and Max is picked each time.")]
            public float holdSecondsMax = 1.2f;

            [Min(0f)]
            [Tooltip("Seconds to ease back from the target to the value the channel would otherwise have.")]
            public float easeOutSeconds = 0.6f;

            [Range(0f, 1f)]
            [Tooltip("Smallest share of the way to the targets that a play reaches. With Min below Max each play reaches a random strength in between; 1 and 1 always reach the targets.")]
            public float strengthMin = 1f;

            [Range(0f, 1f)]
            [Tooltip("Largest share of the way to the targets that a play reaches.")]
            public float strengthMax = 1f;

            /// <summary>Total length of one play at the given hold time.</summary>
            public float GetDuration(float holdSeconds) =>
                Mathf.Max(0f, easeInSeconds) + Mathf.Max(0f, holdSeconds) +
                Mathf.Max(0f, easeOutSeconds);
        }

        [Header("Random Expressions")]
        [Tooltip("Plays an entry from Random Expressions every so often, for a little life in the face during idles. Off by default; an empty list does nothing.")]
        public bool EnableRandomExpressions;

        [Min(0.01f)]
        [Tooltip("Shortest wait, in seconds, after one random expression ends before the next one starts.")]
        public float RandomExpressionIntervalMin = 4f;

        [Min(0.01f)]
        [Tooltip("Longest wait, in seconds, after one random expression ends before the next one starts.")]
        public float RandomExpressionIntervalMax = 10f;

        [Tooltip("Expressions to randomly play. Each entry is one or more channels that ease to their targets together and then ease back.")]
        public List<RandomExpressionEntry> RandomExpressions =
            new List<RandomExpressionEntry>();

        private readonly List<int> _randomActiveIndices = new List<int>(4);
        private readonly HashSet<UMAExpressionDefinition> _randomDefinitions =
            new HashSet<UMAExpressionDefinition>();
        [NonSerialized] private int _randomEntryIndex = -1;
        [NonSerialized] private int _randomLastEntryIndex = -1;
        [NonSerialized] private float _randomElapsed;
        [NonSerialized] private float _randomHoldSeconds;
        [NonSerialized] private float _randomStrength;
        [NonSerialized] private float _randomEaseInSeconds;
        [NonSerialized] private float _randomEaseOutSeconds;
        [NonSerialized] private float _randomEaseOutFrom = -1f;
        [NonSerialized] private float _randomWeight;
        [NonSerialized] private float _randomCountdown = -1f;

        /// <summary>Index of the random expression entry playing now, or -1.</summary>
        public int ActiveRandomExpressionIndex => _randomEntryIndex;

        /// <summary>
        /// How far the playing random expression is toward its targets, 0 to 1.
        /// </summary>
        public float ActiveRandomExpressionWeight => _randomWeight;

        /// <summary>Seconds until the next random expression is picked.</summary>
        public float NextRandomExpressionDelay => _randomCountdown;

        /// <summary>
        /// Starts a random expression entry now. A different entry that is still
        /// playing stops at once. Returns false when the entry has no channel
        /// the resolved group knows.
        /// </summary>
        public bool PlayRandomExpression(int entryIndex)
        {
            Initialize();
            if (!CanPlayRandomEntry(entryIndex)) return false;
            // DNA added to the list since the last bind becomes a channel now.
            if (HasUnboundRandomDNA(RandomExpressions[entryIndex])) Rebind();
            if (!HasResolvedRandomChannel(RandomExpressions[entryIndex]))
                return false;
            ClearRandomChannels();
            RandomExpressionEntry entry = RandomExpressions[entryIndex];
            _randomEntryIndex = entryIndex;
            _randomLastEntryIndex = entryIndex;
            _randomElapsed = 0f;
            _randomEaseInSeconds = Mathf.Max(0f, entry.easeInSeconds);
            _randomEaseOutSeconds = Mathf.Max(0f, entry.easeOutSeconds);
            _randomHoldSeconds = UnityEngine.Random.Range(
                Mathf.Max(0f, Mathf.Min(entry.holdSecondsMin,
                    entry.holdSecondsMax)),
                Mathf.Max(0f, Mathf.Max(entry.holdSecondsMin,
                    entry.holdSecondsMax)));
            _randomStrength = Mathf.Clamp01(UnityEngine.Random.Range(
                Mathf.Min(entry.strengthMin, entry.strengthMax),
                Mathf.Max(entry.strengthMin, entry.strengthMax)));
            _randomEaseOutFrom = -1f;
            _randomWeight = 0f;
            BindRandomChannels();
            return true;
        }

        /// <summary>
        /// Stops the playing random expression. Unless immediate, it eases back
        /// from where it is over the entry's ease-out time.
        /// </summary>
        public void StopRandomExpression(bool immediate = false)
        {
            if (_randomEntryIndex < 0) return;
            if (immediate || _randomEaseOutSeconds <= 0f || _randomWeight <= 0f)
            {
                EndRandomExpression();
                return;
            }
            if (_randomEaseOutFrom >= 0f) return;
            _randomEaseOutFrom = _randomWeight;
            _randomElapsed = 0f;
        }

        /// <summary>
        /// Advances random expressions by deltaTime and applies the result, for
        /// custom player loops and tests. Update already does this each frame.
        /// </summary>
        public void AdvanceRandomExpressions(float deltaTime)
        {
            Initialize();
            UpdateRandomExpressions(Mathf.Max(0f, deltaTime));
            EvaluateValues(Mathf.Max(0f, deltaTime), false);
            if (_immediateDirty) ApplyImmediateEffects();
        }

        private void UpdateRandomExpressions(float deltaTime)
        {
            if (_randomEntryIndex >= 0)
            {
                // The list was edited while playing: ease out what is bound.
                if (RandomExpressions == null ||
                    _randomEntryIndex >= RandomExpressions.Count)
                    StopRandomExpression();
                StepRandomExpression(deltaTime);
                return;
            }

            if (!EnableRandomExpressions || RandomExpressions == null ||
                RandomExpressions.Count == 0)
            {
                _randomCountdown = -1f;
                return;
            }
            if (_randomCountdown < 0f) ScheduleNextRandomExpression();
            _randomCountdown -= deltaTime;
            if (_randomCountdown > 0f) return;

            int entry = PickRandomEntry();
            if (entry < 0 || !PlayRandomExpression(entry))
            {
                ScheduleNextRandomExpression();
                return;
            }
            // Start this frame, so the first frame already moves.
            StepRandomExpression(Mathf.Max(0f, -_randomCountdown));
        }

        private void StepRandomExpression(float deltaTime)
        {
            _randomElapsed += deltaTime;
            float weight;
            if (_randomEaseOutFrom >= 0f)
            {
                float p = _randomEaseOutSeconds > 0f
                    ? Mathf.Clamp01(_randomElapsed / _randomEaseOutSeconds) : 1f;
                weight = _randomEaseOutFrom * (1f - SmoothStep01(p));
                if (p >= 1f)
                {
                    EndRandomExpression();
                    return;
                }
            }
            else if (_randomElapsed < _randomEaseInSeconds)
            {
                weight = _randomStrength *
                    SmoothStep01(_randomElapsed / _randomEaseInSeconds);
            }
            else if (_randomElapsed < _randomEaseInSeconds + _randomHoldSeconds)
            {
                weight = _randomStrength;
            }
            else
            {
                float outTime = _randomElapsed - _randomEaseInSeconds -
                    _randomHoldSeconds;
                float p = _randomEaseOutSeconds > 0f
                    ? Mathf.Clamp01(outTime / _randomEaseOutSeconds) : 1f;
                weight = _randomStrength * (1f - SmoothStep01(p));
                if (p >= 1f)
                {
                    EndRandomExpression();
                    return;
                }
            }
            SetRandomWeight(weight);
        }

        private static float SmoothStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private void SetRandomWeight(float weight)
        {
            _randomWeight = Mathf.Clamp01(weight);
            for (int i = 0; i < _randomActiveIndices.Count; i++)
            {
                int index = _randomActiveIndices[i];
                if (index < 0 || index >= _runtimeExpressions.Count) continue;
                _runtimeExpressions[index].randomWeight = _randomWeight;
            }
        }

        private void EndRandomExpression()
        {
            ClearRandomChannels();
            _randomEntryIndex = -1;
            _randomWeight = 0f;
            _randomEaseOutFrom = -1f;
            _randomElapsed = 0f;
            ScheduleNextRandomExpression();
        }

        private void ClearRandomChannels()
        {
            for (int i = 0; i < _randomActiveIndices.Count; i++)
            {
                int index = _randomActiveIndices[i];
                if (index < 0 || index >= _runtimeExpressions.Count) continue;
                _runtimeExpressions[index].randomWeight = 0f;
            }
            _randomActiveIndices.Clear();
        }

        /// <summary>
        /// Resolves the playing entry's IDs against the current runtime
        /// channels. Called when an entry starts and after the group is rebound.
        /// </summary>
        private void BindRandomChannels()
        {
            _randomActiveIndices.Clear();
            if (_randomEntryIndex < 0 || RandomExpressions == null ||
                _randomEntryIndex >= RandomExpressions.Count) return;
            RandomExpressionEntry entry = RandomExpressions[_randomEntryIndex];
            if (entry == null || entry.expressions == null) return;
            for (int i = 0; i < entry.expressions.Count; i++)
            {
                RandomExpressionChannel channel = entry.expressions[i];
                if (!TryResolveRandomChannel(channel, out int index) ||
                    _randomActiveIndices.Contains(index)) continue;
                RuntimeExpression runtime = _runtimeExpressions[index];
                runtime.randomTarget = Mathf.Clamp01(channel.targetValue);
                runtime.randomWeight = _randomWeight;
                _randomActiveIndices.Add(index);
            }
        }

        private bool CanPlayRandomEntry(int entryIndex)
        {
            if (RandomExpressions == null || entryIndex < 0 ||
                entryIndex >= RandomExpressions.Count) return false;
            RandomExpressionEntry entry = RandomExpressions[entryIndex];
            if (entry == null || entry.expressions == null) return false;
            for (int i = 0; i < entry.expressions.Count; i++)
            {
                RandomExpressionChannel channel = entry.expressions[i];
                if (TryResolveRandomChannel(channel, out _) ||
                    (channel != null && channel.dna != null))
                    return true;
            }
            return false;
        }

        private bool HasResolvedRandomChannel(RandomExpressionEntry entry)
        {
            for (int i = 0; i < entry.expressions.Count; i++)
                if (TryResolveRandomChannel(entry.expressions[i], out _))
                    return true;
            return false;
        }

        private bool HasUnboundRandomDNA(RandomExpressionEntry entry)
        {
            for (int i = 0; i < entry.expressions.Count; i++)
            {
                RandomExpressionChannel channel = entry.expressions[i];
                if (channel != null && channel.dna != null &&
                    !HasRuntimeDNA(channel.dna)) return true;
            }
            return false;
        }

        private int PickRandomEntry()
        {
            // Avoid repeating the last entry when there is another choice.
            bool allowLast = RandomCandidateWeight(false) <= 0f;
            float total = RandomCandidateWeight(allowLast);
            if (total <= 0f) return -1;
            float roll = UnityEngine.Random.value * total;
            int lastCandidate = -1;
            for (int i = 0; i < RandomExpressions.Count; i++)
            {
                if (!IsRandomCandidate(i, allowLast)) continue;
                lastCandidate = i;
                roll -= RandomExpressions[i].weight;
                if (roll < 0f) return i;
            }
            return lastCandidate;
        }

        private float RandomCandidateWeight(bool allowLast)
        {
            float total = 0f;
            for (int i = 0; i < RandomExpressions.Count; i++)
                if (IsRandomCandidate(i, allowLast))
                    total += RandomExpressions[i].weight;
            return total;
        }

        private bool IsRandomCandidate(int index, bool allowLast)
        {
            RandomExpressionEntry entry = RandomExpressions[index];
            return entry != null && entry.weight > 0f &&
                (allowLast || index != _randomLastEntryIndex) &&
                CanPlayRandomEntry(index);
        }

        private void ScheduleNextRandomExpression() =>
            _randomCountdown = UnityEngine.Random.Range(
                Mathf.Max(0.01f, Mathf.Min(RandomExpressionIntervalMin,
                    RandomExpressionIntervalMax)),
                Mathf.Max(0.01f, Mathf.Max(RandomExpressionIntervalMin,
                    RandomExpressionIntervalMax)));

        private void ResetRandomExpressionState()
        {
            ClearRandomChannels();
            _randomEntryIndex = -1;
            _randomWeight = 0f;
            _randomEaseOutFrom = -1f;
            _randomElapsed = 0f;
            _randomCountdown = -1f;
        }

        /// <summary>
        /// Finds the runtime channel a random expression channel drives: by DNA
        /// when one is assigned, otherwise by ID.
        /// </summary>
        private bool TryResolveRandomChannel(RandomExpressionChannel channel,
            out int index)
        {
            index = -1;
            if (channel == null) return false;
            if (channel.dna != null)
            {
                for (int i = 0; i < _runtimeExpressions.Count; i++)
                    if (_runtimeExpressions[i].definition.dna == channel.dna)
                    {
                        index = i;
                        return true;
                    }
                return false;
            }
            return !string.IsNullOrWhiteSpace(channel.expressionId) &&
                _expressionLookup.TryGetValue(channel.expressionId, out index);
        }

        /// <summary>
        /// Adds a transient channel for each DNA the random list uses that the
        /// bound group does not have, so any expression DNA can be played.
        /// Called while the group is bound, before the channels are sorted.
        /// </summary>
        private void AddRandomExpressionDefinitions()
        {
            _randomDefinitions.Clear();
            if (RandomExpressions == null) return;
            for (int e = 0; e < RandomExpressions.Count; e++)
            {
                RandomExpressionEntry entry = RandomExpressions[e];
                if (entry == null || entry.expressions == null) continue;
                for (int c = 0; c < entry.expressions.Count; c++)
                {
                    DNA dna = entry.expressions[c] != null
                        ? entry.expressions[c].dna : null;
                    if (dna == null || HasRuntimeDNA(dna)) continue;
                    UMAExpressionDefinition definition =
                        new UMAExpressionDefinition
                        {
                            id = UniqueRandomExpressionId(dna),
                            displayName = RandomDNADisplayName(dna),
                            dna = dna,
                            roles = ExpressionRole.Custom,
                            affectedJoints = ExpressionJoint.Other,
                            priority = int.MaxValue,
                            blendMode = ExpressionBlendMode.Override
                        };
                    AddDefinition(definition);
                    _randomDefinitions.Add(definition);
                }
            }
        }

        private bool HasRuntimeDNA(DNA dna)
        {
            for (int i = 0; i < _runtimeExpressions.Count; i++)
                if (_runtimeExpressions[i].definition.dna == dna) return true;
            return false;
        }

        private string UniqueRandomExpressionId(DNA dna)
        {
            string id = dna.name;
            if (string.IsNullOrWhiteSpace(id)) id = "RandomExpressionDNA";
            if (!_expressionLookup.ContainsKey(id)) return id;
            for (int n = 2; ; n++)
            {
                string candidate = id + " (" + n + ")";
                if (!_expressionLookup.ContainsKey(candidate)) return candidate;
            }
        }

        /// <summary>The DNA a runtime channel applies.</summary>
        public DNA GetExpressionDNA(int index) =>
            index >= 0 && index < _runtimeExpressions.Count
                ? _runtimeExpressions[index].definition.dna : null;

        /// <summary>The roles of a runtime channel.</summary>
        public ExpressionRole GetExpressionRoles(int index) =>
            index >= 0 && index < _runtimeExpressions.Count
                ? _runtimeExpressions[index].definition.roles
                : ExpressionRole.None;

        /// <summary>The display name of a runtime channel.</summary>
        public string GetExpressionDisplayName(int index) =>
            index >= 0 && index < _runtimeExpressions.Count
                ? _runtimeExpressions[index].definition.DisplayName : null;

        /// <summary>
        /// True for a channel the player added because the random list uses
        /// DNA that the bound group does not have.
        /// </summary>
        public bool IsRandomExpressionExtraChannel(int index) =>
            index >= 0 && index < _runtimeExpressions.Count &&
            _randomDefinitions.Contains(_runtimeExpressions[index].definition);

        /// <summary>Name shown for a DNA asset: its display name, else its asset name.</summary>
        public static string RandomDNADisplayName(DNA dna) =>
            dna == null ? string.Empty :
            !string.IsNullOrWhiteSpace(dna.displayName) ? dna.displayName :
            dna.name;

        /// <summary>
        /// The expression phases a DNA asset's enabled effects can run in.
        /// None means the player cannot apply it.
        /// </summary>
        public static ExpressionEffectPhase GetDNAExpressionPhases(DNA dna)
        {
            ExpressionEffectPhase phases = ExpressionEffectPhase.None;
            if (dna == null || dna.effects == null) return phases;
            for (int i = 0; i < dna.effects.Count; i++)
            {
                DNAEffect effect = dna.effects[i];
                if (effect != null && effect.enabled)
                    phases |= effect.ExpressionPhases;
            }
            return phases;
        }

        private void ValidateRandomExpressions()
        {
            RandomExpressionIntervalMin = Mathf.Max(0.01f,
                RandomExpressionIntervalMin);
            RandomExpressionIntervalMax = Mathf.Max(
                RandomExpressionIntervalMin, RandomExpressionIntervalMax);
            if (RandomExpressions == null) return;
            for (int i = 0; i < RandomExpressions.Count; i++)
            {
                RandomExpressionEntry entry = RandomExpressions[i];
                if (entry == null) continue;
                entry.weight = Mathf.Max(0f, entry.weight);
                entry.easeInSeconds = Mathf.Max(0f, entry.easeInSeconds);
                entry.easeOutSeconds = Mathf.Max(0f, entry.easeOutSeconds);
                entry.holdSecondsMin = Mathf.Max(0f, entry.holdSecondsMin);
                entry.holdSecondsMax = Mathf.Max(entry.holdSecondsMin,
                    entry.holdSecondsMax);
                entry.strengthMin = Mathf.Clamp01(entry.strengthMin);
                entry.strengthMax = Mathf.Clamp(entry.strengthMax,
                    entry.strengthMin, 1f);
            }
        }

        /// <summary>
        /// Lays the random expression over the value the other sources resolve
        /// to, so easing back lands on that value. A procedural blink on the
        /// same channel still closes the eye from the layered value.
        /// </summary>
        private static float ApplyRandomLayer(RuntimeExpression expression)
        {
            const int blink = (int)ExpressionSource.ProceduralBlink;
            float layered = Mathf.Lerp(ResolveSourceLanes(expression, blink),
                expression.randomTarget, expression.randomWeight);
            if (!expression.sourceActive[blink] || BlinkOutranked(expression))
                return layered;
            float open = expression.definition.DefaultValue;
            float closed = expression.definition.blinkClosedValue;
            float amount = Mathf.Approximately(open, closed) ? 1f :
                Mathf.InverseLerp(open, closed,
                    expression.sourceValues[blink]);
            return Mathf.Lerp(layered, closed, amount);
        }

        private static bool BlinkOutranked(RuntimeExpression expression) =>
            expression.definition.blendMode == ExpressionBlendMode.Override &&
            (expression.sourceActive[(int)ExpressionSource.Manual] ||
             expression.sourceActive[(int)ExpressionSource.Animation]);
    }
}
