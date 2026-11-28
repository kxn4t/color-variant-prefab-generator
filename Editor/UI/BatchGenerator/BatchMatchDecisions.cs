using System;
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

        /// <summary>
        /// Target slot of the row the decision was made on, set only for rows produced by a slot
        /// mapping. A mapping can feed one source slot into several target slots, so those rows are
        /// identified by source and target together. Only exclusions are made on such rows.
        /// </summary>
        public MaterialSlotIdentifier anchorTargetSlot;

        /// <summary>Source material at decision time, used to display excluded rows.</summary>
        public Material overrideMaterial;

        /// <summary>True when both decisions refer to the same match row.</summary>
        public bool IsSameRow(MatchDecision other) =>
            other != null &&
            sourceSlot.Equals(other.sourceSlot) &&
            (anchorTargetSlot == null
                ? other.anchorTargetSlot == null
                : anchorTargetSlot.Equals(other.anchorTargetSlot));

        /// <summary>True when the decision was made on <paramref name="result"/>'s row.</summary>
        public bool AppliesTo(RendererMatchResult result)
        {
            if (!result.sourceSlot.Equals(sourceSlot)) return false;
            return anchorTargetSlot == null
                ? !result.isFromSlotMapping
                : result.isFromSlotMapping && result.targetSlot != null && result.targetSlot.Equals(anchorTargetSlot);
        }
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
        /// Records a decision. A row holds at most one decision (the latest wins), and a target
        /// slot is assigned to at most one source: assigning it again drops the older assignment so
        /// its source falls back to automatic matching. Rows produced by a slot mapping only accept
        /// exclusions, since the mapping itself decides their targets.
        /// </summary>
        public void Set(MatchDecision decision)
        {
            if (decision?.sourceSlot == null) return;
            if (decision.kind == MatchDecisionKind.Assign && decision.targetSlot == null) return;
            if (decision.anchorTargetSlot != null && decision.kind != MatchDecisionKind.Exclude) return;

            _decisions.RemoveAll(d => d.IsSameRow(decision));
            if (decision.kind == MatchDecisionKind.Assign)
            {
                _decisions.RemoveAll(d =>
                    d.kind == MatchDecisionKind.Assign && d.targetSlot.Equals(decision.targetSlot));
            }

            _decisions.Add(decision);
        }

        /// <summary>
        /// Removes the given decision, if present. Restoring an excluded slot mapping row gives its
        /// target slot back to the mapping, so an assignment that took the slot meanwhile is dropped
        /// too (its source falls back to automatic matching) rather than left without effect.
        /// </summary>
        public void Remove(MatchDecision decision)
        {
            if (decision == null) return;
            _decisions.RemoveAll(d => d.IsSameRow(decision));

            if (decision.kind == MatchDecisionKind.Exclude && decision.anchorTargetSlot != null)
            {
                _decisions.RemoveAll(d =>
                    d.kind == MatchDecisionKind.Assign && d.targetSlot.Equals(decision.anchorTargetSlot));
            }
        }

        /// <summary>
        /// Drops the decisions that a change of the slot mapping of the Renderer pair
        /// (<paramref name="sourceRenderer"/>, <paramref name="targetRenderer"/>) leaves without a
        /// row or overrules. Mappings are target slot → source slot arrays (-1 = keep base); null
        /// means automatic matching. Dropped are exclusions of mapping rows and assignments onto
        /// target slots whose correspondence changed, and decisions on source slots the new mapping
        /// starts to use (their own rows are replaced by mapping rows). Everything else is kept, e.g.
        /// an assignment of a source slot the mapping does not use onto another Renderer.
        /// </summary>
        public void RemoveInvalidatedBySlotMapping(
            Renderer sourceRenderer, Renderer targetRenderer, int[] oldMapping, int[] newMapping)
        {
            if (oldMapping == null ? newMapping == null : newMapping != null && oldMapping.SequenceEqual(newMapping))
                return;

            bool IsChanged(int targetIndex) =>
                oldMapping == null || newMapping == null ||
                SourceAt(oldMapping, targetIndex) != SourceAt(newMapping, targetIndex);

            bool IsNewlyUsed(int sourceIndex) =>
                newMapping != null && Array.IndexOf(newMapping, sourceIndex) >= 0 &&
                (oldMapping == null || Array.IndexOf(oldMapping, sourceIndex) < 0);

            _decisions.RemoveAll(d =>
                (d.anchorTargetSlot != null && d.anchorTargetSlot.renderer == targetRenderer &&
                 IsChanged(d.anchorTargetSlot.slotIndex)) ||
                (d.kind == MatchDecisionKind.Assign && d.targetSlot.renderer == targetRenderer &&
                 IsChanged(d.targetSlot.slotIndex)) ||
                (d.anchorTargetSlot == null && sourceRenderer != null && d.sourceSlot.renderer == sourceRenderer &&
                 IsNewlyUsed(d.sourceSlot.slotIndex)));
        }

        private static int SourceAt(int[] mapping, int targetIndex) =>
            targetIndex >= 0 && targetIndex < mapping.Length ? mapping[targetIndex] : -1;

        public void Clear()
        {
            _decisions.Clear();
        }

        /// <summary>
        /// Applies the decisions to <paramref name="results"/> in the order they were made.
        /// Excluded rows are removed. An assignment moves the row onto its target slot; any other
        /// row that held that slot becomes unmatched so the conflict stays visible instead of
        /// producing two overrides for one slot. A slot filled by a slot mapping cannot be taken
        /// over, because the mapping governs its Renderer. Decisions whose row is not in the
        /// results (e.g. its material no longer differs) are kept but skipped.
        /// </summary>
        public void Apply(List<RendererMatchResult> results, IReadOnlyList<ScannedMaterialSlot> targetSlots)
        {
            if (results == null) return;

            foreach (var decision in _decisions)
            {
                int index = results.FindIndex(decision.AppliesTo);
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
                        if (target == null || IsFilledBySlotMapping(results, target.identifier)) break;

                        foreach (var other in results)
                        {
                            if (other != result && other.targetSlot != null && other.targetSlot.Equals(target.identifier))
                                SetUnmatched(other);
                        }

                        result.targetSlot = target.identifier;
                        result.targetBaseMaterial = target.baseMaterial;
                        result.matchPriority = 0; // Manual match
                        result.isSlotRemapped = false;
                        break;
                }
            }
        }

        /// <summary>True when a row produced by a slot mapping already targets <paramref name="slot"/>.</summary>
        public static bool IsFilledBySlotMapping(IEnumerable<RendererMatchResult> results, MaterialSlotIdentifier slot)
        {
            if (results == null || slot == null) return false;
            return results.Any(r => r.isFromSlotMapping && r.targetSlot != null && r.targetSlot.Equals(slot));
        }

        private static void SetUnmatched(RendererMatchResult result)
        {
            result.targetSlot = null;
            result.targetBaseMaterial = null;
            result.matchPriority = 0;
            result.isFromSlotMapping = false;
            result.isSlotRemapped = false;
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
