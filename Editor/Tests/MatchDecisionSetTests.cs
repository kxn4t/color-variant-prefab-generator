using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator.Tests
{
    public class MatchDecisionSetTests : TestObjectBase
    {
        // Identifiers without a Renderer compare by path, which keeps these tests free of scene objects
        private static MaterialSlotIdentifier Slot(string path, int index) => new MaterialSlotIdentifier
        {
            rendererPath = path,
            objectName = path,
            slotIndex = index,
            rendererType = "SkinnedMeshRenderer"
        };

        // Slot mapping changes are resolved per Renderer, so those tests need real Renderers
        private static MaterialSlotIdentifier Slot(Renderer renderer, int index) => new MaterialSlotIdentifier
        {
            rendererPath = renderer.name,
            objectName = renderer.name,
            slotIndex = index,
            rendererType = "SkinnedMeshRenderer",
            renderer = renderer
        };

        private Renderer CreateRenderer(string name) =>
            CreateGameObject(name).AddComponent<SkinnedMeshRenderer>();

        private static MatchDecision Exclude(MaterialSlotIdentifier source, MaterialSlotIdentifier anchor = null) =>
            new MatchDecision { sourceSlot = source, kind = MatchDecisionKind.Exclude, anchorTargetSlot = anchor };

        private static MatchDecision Assign(MaterialSlotIdentifier source, MaterialSlotIdentifier target) =>
            new MatchDecision { sourceSlot = source, kind = MatchDecisionKind.Assign, targetSlot = target };

        private static List<ScannedMaterialSlot> TargetSlots(params MaterialSlotIdentifier[] slots) =>
            slots.Select(s => new ScannedMaterialSlot { identifier = s }).ToList();

        private static RendererMatchResult Result(MaterialSlotIdentifier source, MaterialSlotIdentifier target,
            bool fromMapping = false) => new RendererMatchResult
        {
            sourceSlot = source,
            targetSlot = target,
            matchPriority = target != null ? 1 : 0,
            isFromSlotMapping = fromMapping,
            isSlotRemapped = fromMapping
        };

        [Test]
        public void Exclude_RemovesRow_AndRemoveRestoresIt()
        {
            var set = new MatchDecisionSet();
            var decision = new MatchDecision { sourceSlot = Slot("Hat", 0), kind = MatchDecisionKind.Exclude };
            set.Set(decision);

            var results = new List<RendererMatchResult> { Result(Slot("Hat", 0), Slot("Hat", 0)) };
            set.Apply(results, TargetSlots(Slot("Hat", 0)));
            Assert.That(results, Is.Empty);

            set.Remove(decision);
            results = new List<RendererMatchResult> { Result(Slot("Hat", 0), Slot("Hat", 0)) };
            set.Apply(results, TargetSlots(Slot("Hat", 0)));
            Assert.That(results.Count, Is.EqualTo(1));
        }

        [Test]
        public void Assign_MovesRow_AndDisplacedRowBecomesUnmatched()
        {
            var set = new MatchDecisionSet();
            set.Set(new MatchDecision { sourceSlot = Slot("Skirt", 0), kind = MatchDecisionKind.Assign, targetSlot = Slot("Hat", 0) });

            var hat = Result(Slot("Hat", 0), Slot("Hat", 0));
            var skirt = Result(Slot("Skirt", 0), null);
            var results = new List<RendererMatchResult> { hat, skirt };
            set.Apply(results, TargetSlots(Slot("Hat", 0)));

            Assert.That(skirt.targetSlot, Is.EqualTo(Slot("Hat", 0)));
            Assert.That(skirt.matchPriority, Is.EqualTo(0));
            Assert.That(hat.targetSlot, Is.Null);
        }

        [Test]
        public void Assign_SameTargetAgain_DropsOlderAssignment()
        {
            var set = new MatchDecisionSet();
            set.Set(new MatchDecision { sourceSlot = Slot("A", 0), kind = MatchDecisionKind.Assign, targetSlot = Slot("T", 0) });
            set.Set(new MatchDecision { sourceSlot = Slot("B", 0), kind = MatchDecisionKind.Assign, targetSlot = Slot("T", 0) });

            Assert.That(set.Count, Is.EqualTo(1));
        }

        [Test]
        public void Unassign_ForcesUnmatched()
        {
            var set = new MatchDecisionSet();
            set.Set(new MatchDecision { sourceSlot = Slot("Hat", 0), kind = MatchDecisionKind.Unassign });

            var hat = Result(Slot("Hat", 0), Slot("Hat", 0));
            set.Apply(new List<RendererMatchResult> { hat }, TargetSlots(Slot("Hat", 0)));

            Assert.That(hat.targetSlot, Is.Null);
        }

        [Test]
        public void Assign_CannotTakeSlotFilledByMapping()
        {
            var set = new MatchDecisionSet();
            set.Set(new MatchDecision { sourceSlot = Slot("Ribbon", 0), kind = MatchDecisionKind.Assign, targetSlot = Slot("Body", 1) });

            var mapped = Result(Slot("Body", 0), Slot("Body", 1), fromMapping: true);
            var ribbon = Result(Slot("Ribbon", 0), null);
            set.Apply(new List<RendererMatchResult> { mapped, ribbon }, TargetSlots(Slot("Body", 1)));

            Assert.That(mapped.targetSlot, Is.EqualTo(Slot("Body", 1)));
            Assert.That(ribbon.targetSlot, Is.Null);
        }

        [Test]
        public void AnchoredExclude_OnlyAffectsThatMappedRow()
        {
            // A mapping may feed one source slot into two target slots
            var set = new MatchDecisionSet();
            set.Set(new MatchDecision
            {
                sourceSlot = Slot("Body", 0),
                kind = MatchDecisionKind.Exclude,
                anchorTargetSlot = Slot("Body", 2)
            });

            var first = Result(Slot("Body", 0), Slot("Body", 1), fromMapping: true);
            var second = Result(Slot("Body", 0), Slot("Body", 2), fromMapping: true);
            var results = new List<RendererMatchResult> { first, second };
            set.Apply(results, TargetSlots(Slot("Body", 1), Slot("Body", 2)));

            Assert.That(results, Is.EqualTo(new[] { first }));
        }

        [Test]
        public void UnanchoredDecision_IgnoresMappedRows()
        {
            var set = new MatchDecisionSet();
            set.Set(new MatchDecision { sourceSlot = Slot("Body", 0), kind = MatchDecisionKind.Exclude });

            var mapped = Result(Slot("Body", 0), Slot("Body", 1), fromMapping: true);
            var results = new List<RendererMatchResult> { mapped };
            set.Apply(results, TargetSlots(Slot("Body", 1)));

            Assert.That(results.Count, Is.EqualTo(1));
        }

        [Test]
        public void AnchoredAssign_IsRejected()
        {
            var set = new MatchDecisionSet();
            set.Set(new MatchDecision
            {
                sourceSlot = Slot("Body", 0),
                kind = MatchDecisionKind.Assign,
                targetSlot = Slot("Body", 0),
                anchorTargetSlot = Slot("Body", 1)
            });

            Assert.That(set.Count, Is.EqualTo(0));
        }

        [Test]
        public void RestoringMappedRow_DropsAssignmentThatTookItsSlot()
        {
            var set = new MatchDecisionSet();
            var exclusion = Exclude(Slot("Body", 0), anchor: Slot("Body", 1));
            set.Set(exclusion);
            set.Set(Assign(Slot("Ribbon", 0), Slot("Body", 1)));

            set.Remove(exclusion);

            // The mapping takes the slot back; the assignment would otherwise linger without effect
            Assert.That(set.Count, Is.EqualTo(0));
            var mapped = Result(Slot("Body", 0), Slot("Body", 1), fromMapping: true);
            var ribbon = Result(Slot("Ribbon", 0), null);
            set.Apply(new List<RendererMatchResult> { mapped, ribbon }, TargetSlots(Slot("Body", 1)));
            Assert.That(mapped.targetSlot, Is.EqualTo(Slot("Body", 1)));
        }

        [Test]
        public void SlotMappingUnchanged_KeepsDecisions()
        {
            // e.g. "Keep Index Order" on a pending pair: no mapping before, none after
            var source = CreateRenderer("SourceBody");
            var target = CreateRenderer("TargetBody");
            var set = new MatchDecisionSet();
            set.Set(Exclude(Slot(source, 0)));
            set.Set(Assign(Slot(source, 1), Slot(target, 0)));

            set.RemoveInvalidatedBySlotMapping(source, target, null, null);
            set.RemoveInvalidatedBySlotMapping(source, target, new[] { 1, 0 }, new[] { 1, 0 });

            Assert.That(set.Count, Is.EqualTo(2));
        }

        [Test]
        public void SlotMappingApplied_DropsOnlyDecisionsItOverrules()
        {
            var source = CreateRenderer("SourceBody");
            var target = CreateRenderer("TargetBody");
            var ribbon = CreateRenderer("TargetRibbon");
            var set = new MatchDecisionSet();
            var unusedSlotFix = Assign(Slot(source, 2), Slot(ribbon, 0));
            set.Set(Exclude(Slot(source, 0)));                       // source slot 0 is now used by the mapping
            set.Set(unusedSlotFix);                                  // source slot 2 is not
            set.Set(Assign(Slot(CreateRenderer("Hat"), 0), Slot(target, 1))); // the mapping now fills target slot 1

            set.RemoveInvalidatedBySlotMapping(source, target, null, new[] { 1, 0 });

            Assert.That(set.Count, Is.EqualTo(1));
            var results = new List<RendererMatchResult> { Result(Slot(source, 2), null) };
            set.Apply(results, TargetSlots(Slot(ribbon, 0)));
            Assert.That(results[0].targetSlot, Is.EqualTo(Slot(ribbon, 0)));
        }

        [Test]
        public void SlotMappingRowEdited_KeepsExclusionsOfUnchangedRows()
        {
            var source = CreateRenderer("SourceBody");
            var target = CreateRenderer("TargetBody");
            var set = new MatchDecisionSet();
            set.Set(Exclude(Slot(source, 1), anchor: Slot(target, 0)));
            set.Set(Exclude(Slot(source, 2), anchor: Slot(target, 2)));

            set.RemoveInvalidatedBySlotMapping(source, target, new[] { 1, 0, 2 }, new[] { 1, 0, -1 });

            Assert.That(set.Excluded.Single().anchorTargetSlot, Is.EqualTo(Slot(target, 0)));
        }

        [Test]
        public void SlotMappingReset_DropsMappedRowExclusions_KeepsOtherFixes()
        {
            var source = CreateRenderer("SourceBody");
            var target = CreateRenderer("TargetBody");
            var ribbon = CreateRenderer("TargetRibbon");
            var set = new MatchDecisionSet();
            set.Set(Exclude(Slot(source, 0), anchor: Slot(target, 1)));
            set.Set(Assign(Slot(source, 2), Slot(ribbon, 0)));

            set.RemoveInvalidatedBySlotMapping(source, target, new[] { 1, 0 }, null);

            Assert.That(set.Count, Is.EqualTo(1));
            Assert.That(set.Excluded, Is.Empty);
        }
    }
}
