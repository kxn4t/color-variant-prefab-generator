using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// Kind of manual decision made on a Batch Generator match row.
    /// </summary>
    internal enum MatchDecisionKind
    {
        /// <summary>Force the source slot onto a specific target slot.</summary>
        Assign,

        /// <summary>Force the source slot to stay unmatched.</summary>
        Unassign,

        /// <summary>Drop the source slot from generation.</summary>
        Exclude
    }

    /// <summary>
    /// A manual decision for one source slot of a variant.
    /// </summary>
    internal class MatchDecision
    {
        public MaterialSlotIdentifier sourceSlot;
        public MatchDecisionKind kind;

        /// <summary>Target slot for <see cref="MatchDecisionKind.Assign"/>; null otherwise.</summary>
        public MaterialSlotIdentifier targetSlot;

        /// <summary>Source material at decision time, used to display excluded rows.</summary>
        public Material overrideMaterial;
    }

    /// <summary>
    /// Manual decisions of one Batch Generator variant entry. Decisions are re-applied on top of
    /// fresh automatic match results, so re-matching (adding/removing variants, changing slot
    /// mappings) does not discard the user's fixes.
    /// </summary>
    internal class MatchDecisionSet
    {
        private readonly List<MatchDecision> _decisions = new List<MatchDecision>();

        public int Count => _decisions.Count;

        public IEnumerable<MatchDecision> Excluded =>
            _decisions.Where(d => d.kind == MatchDecisionKind.Exclude);

        /// <summary>
        /// Records a decision. A source slot holds at most one decision (the latest wins), and a
        /// target slot is assigned to at most one source: assigning it again drops the older
        /// assignment so its source falls back to automatic matching.
        /// </summary>
        public void Set(MatchDecision decision)
        {
            if (decision?.sourceSlot == null) return;
            if (decision.kind == MatchDecisionKind.Assign && decision.targetSlot == null) return;

            _decisions.RemoveAll(d => d.sourceSlot.Equals(decision.sourceSlot));
            if (decision.kind == MatchDecisionKind.Assign)
            {
                _decisions.RemoveAll(d =>
                    d.kind == MatchDecisionKind.Assign && d.targetSlot.Equals(decision.targetSlot));
            }

            _decisions.Add(decision);
        }

        /// <summary>Removes the decision for the given source slot, if any.</summary>
        public void Remove(MaterialSlotIdentifier sourceSlot)
        {
            _decisions.RemoveAll(d => d.sourceSlot.Equals(sourceSlot));
        }

        public void Clear()
        {
            _decisions.Clear();
        }

        /// <summary>
        /// Applies the decisions to <paramref name="results"/> in the order they were made.
        /// Excluded rows are removed. An assignment moves the row onto its target slot; any other
        /// row that held that slot becomes unmatched so the conflict stays visible instead of
        /// producing two overrides for one slot. Decisions whose source slot is not in the results
        /// (e.g. its material no longer differs) are kept but skipped.
        /// </summary>
        public void Apply(List<RendererMatchResult> results, IReadOnlyList<ScannedMaterialSlot> targetSlots)
        {
            if (results == null) return;

            foreach (var decision in _decisions)
            {
                int index = results.FindIndex(r => r.sourceSlot.Equals(decision.sourceSlot));
                if (index < 0) continue;

                var result = results[index];
                switch (decision.kind)
                {
                    case MatchDecisionKind.Exclude:
                        results.RemoveAt(index);
                        break;

                    case MatchDecisionKind.Unassign:
                        SetUnmatched(result);
                        break;

                    case MatchDecisionKind.Assign:
                        var target = FindSlot(targetSlots, decision.targetSlot);
                        if (target == null) break;

                        foreach (var other in results)
                        {
                            if (other != result && other.targetSlot != null && other.targetSlot.Equals(target.identifier))
                                SetUnmatched(other);
                        }

                        result.targetSlot = target.identifier;
                        result.targetBaseMaterial = target.baseMaterial;
                        result.matchPriority = 0; // Manual match
                        break;
                }
            }
        }

        private static void SetUnmatched(RendererMatchResult result)
        {
            result.targetSlot = null;
            result.targetBaseMaterial = null;
            result.matchPriority = 0;
        }

        private static ScannedMaterialSlot FindSlot(IReadOnlyList<ScannedMaterialSlot> slots, MaterialSlotIdentifier identifier)
        {
            if (slots == null || identifier == null) return null;
            foreach (var slot in slots)
            {
                if (slot.identifier.Equals(identifier)) return slot;
            }
            return null;
        }
    }
}
