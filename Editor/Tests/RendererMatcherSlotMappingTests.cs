using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator.Tests
{
    public class RendererMatcherSlotMappingTests : TestObjectBase
    {
        private Material _knitBlack;
        private Material _knitRed;
        private Material _skirtBlack;
        private Material _button;

        [SetUp]
        public void CreateMaterials()
        {
            _knitBlack = CreateMaterial("Knit_Black");
            _knitRed = CreateMaterial("Knit_Red");
            _skirtBlack = CreateMaterial("Skirt_Black");
            _button = CreateMaterial("Button");
        }

        /// <summary>
        /// Source (red color) uses slot order [Knit, Skirt, Button];
        /// the target avatar's mesh has [Skirt, Knit, Button].
        /// </summary>
        private (List<ScannedMaterialSlot> source, List<ScannedMaterialSlot> target, SkinnedMeshRenderer sourceBody, SkinnedMeshRenderer targetBody)
            CreateReorderedPair()
        {
            var sourceRoot = CreateGameObject("Outfit_Airi");
            var sourceBody = CreateSkinnedRenderer(sourceRoot, "Body", CreateMesh("Body_Airi"), _knitRed, _skirtBlack, _button);

            var targetRoot = CreateGameObject("Outfit_Manuka");
            var targetBody = CreateSkinnedRenderer(targetRoot, "Body", CreateMesh("Body_Manuka"), _skirtBlack, _knitBlack, _button);

            return (PrefabScanner.ScanRenderers(sourceRoot), PrefabScanner.ScanRenderers(targetRoot), sourceBody, targetBody);
        }

        [Test]
        public void WithoutMapping_PairsByIndex()
        {
            // Documents the index-based behavior the slot mapping exists to correct
            var (source, target, _, _) = CreateReorderedPair();

            var results = RendererMatcher.CompareRenderers(source, target);

            Assert.That(results.Count, Is.EqualTo(2));
            Assert.That(results.Select(r => (r.sourceSlot.slotIndex, r.targetSlot.slotIndex)),
                Is.EqualTo(new[] { (0, 0), (1, 1) }));
            Assert.That(results.All(r => !r.isFromSlotMapping && !r.isSlotRemapped), Is.True);
        }

        [Test]
        public void RendererPairs_AreReported()
        {
            var (source, target, sourceBody, targetBody) = CreateReorderedPair();
            var pairs = new List<RendererPair>();

            RendererMatcher.CompareRenderers(source, target, null, pairs);

            Assert.That(pairs.Count, Is.EqualTo(1));
            Assert.That(pairs[0].sourceRenderer, Is.SameAs(sourceBody));
            Assert.That(pairs[0].targetRenderer, Is.SameAs(targetBody));
            Assert.That(pairs[0].priority, Is.EqualTo(1));
            Assert.That(pairs[0].key, Is.EqualTo(new SlotMappingKey(targetBody, sourceBody.sharedMesh)));
        }

        [Test]
        public void Mapping_ReplacesIndexPairingBeforeDiff()
        {
            var (source, target, sourceBody, targetBody) = CreateReorderedPair();
            var mappings = new Dictionary<SlotMappingKey, int[]>
            {
                [new SlotMappingKey(targetBody, sourceBody.sharedMesh)] = new[] { 1, 0, 2 }
            };

            var results = RendererMatcher.CompareRenderers(source, target, mappings);

            // Skirt and Button are unchanged in the red color, so only Knit needs an override
            Assert.That(results.Count, Is.EqualTo(1));
            var knit = results[0];
            Assert.That(knit.sourceSlot.slotIndex, Is.EqualTo(0));
            Assert.That(knit.targetSlot.slotIndex, Is.EqualTo(1));
            Assert.That(knit.targetSlot.renderer, Is.SameAs(targetBody));
            Assert.That(knit.overrideMaterial, Is.SameAs(_knitRed));
            Assert.That(knit.targetBaseMaterial, Is.SameAs(_knitBlack));
            Assert.That(knit.matchPriority, Is.EqualTo(1));
            Assert.That(knit.isFromSlotMapping, Is.True);
            Assert.That(knit.isSlotRemapped, Is.True);
        }

        [Test]
        public void Mapping_KeepBaseAndMissingSourceSlots_MatchNothing()
        {
            var (source, target, sourceBody, targetBody) = CreateReorderedPair();
            var mappings = new Dictionary<SlotMappingKey, int[]>
            {
                // Slot 0 keeps its base material, slot 1 points at a source slot that does not exist
                [new SlotMappingKey(targetBody, sourceBody.sharedMesh)] = new[] { -1, 5, 0 }
            };

            var results = RendererMatcher.CompareRenderers(source, target, mappings);

            var matched = results.Where(r => r.targetSlot != null).ToList();
            Assert.That(matched.Count, Is.EqualTo(1));
            Assert.That(matched[0].sourceSlot.slotIndex, Is.EqualTo(0));
            Assert.That(matched[0].targetSlot.slotIndex, Is.EqualTo(2));
            // Source slots 1 and 2 are not used by the mapping
            Assert.That(results.Where(r => r.targetSlot == null).Select(r => r.sourceSlot.slotIndex),
                Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void Mapping_ShorterThanTarget_IgnoresExtraTargetSlots()
        {
            var (source, target, sourceBody, targetBody) = CreateReorderedPair();
            var mappings = new Dictionary<SlotMappingKey, int[]>
            {
                [new SlotMappingKey(targetBody, sourceBody.sharedMesh)] = new[] { 1, 0 }
            };

            var results = RendererMatcher.CompareRenderers(source, target, mappings);

            Assert.That(results.Single(r => r.targetSlot != null).targetSlot.slotIndex, Is.EqualTo(1));
            Assert.That(results.Single(r => r.targetSlot == null).overrideMaterial, Is.SameAs(_button));
        }

        [Test]
        public void Mapping_UnusedSourceSlot_BecomesUnmatchedRow()
        {
            // The color variant has a ribbon slot the new base's Body does not have
            var ribbonRed = CreateMaterial("Ribbon_Red");
            var sourceRoot = CreateGameObject("Outfit_Airi");
            var sourceBody = CreateSkinnedRenderer(sourceRoot, "Body", CreateMesh("Body_Airi"), _knitRed, _skirtBlack, ribbonRed);

            var targetRoot = CreateGameObject("Outfit_Manuka");
            var targetBody = CreateSkinnedRenderer(targetRoot, "Body", CreateMesh("Body_Manuka"), _skirtBlack, _knitBlack);

            var mappings = new Dictionary<SlotMappingKey, int[]>
            {
                [new SlotMappingKey(targetBody, sourceBody.sharedMesh)] = new[] { 1, 0 }
            };
            var results = RendererMatcher.CompareRenderers(
                PrefabScanner.ScanRenderers(sourceRoot), PrefabScanner.ScanRenderers(targetRoot), mappings);

            // Instead of being dropped silently, the ribbon shows up as unmatched so it can be
            // assigned elsewhere or excluded; it is a regular row, not a mapping row
            var ribbon = results.Single(r => r.overrideMaterial == ribbonRed);
            Assert.That(ribbon.targetSlot, Is.Null);
            Assert.That(ribbon.isFromSlotMapping, Is.False);
            Assert.That(results.Single(r => r.overrideMaterial == _knitRed).targetSlot.slotIndex, Is.EqualTo(1));
        }

        [Test]
        public void Mapping_ForOtherMesh_IsIgnored()
        {
            var (source, target, _, targetBody) = CreateReorderedPair();
            var mappings = new Dictionary<SlotMappingKey, int[]>
            {
                [new SlotMappingKey(targetBody, CreateMesh("Unrelated"))] = new[] { 1, 0, 2 }
            };

            var results = RendererMatcher.CompareRenderers(source, target, mappings);

            Assert.That(results.Select(r => (r.sourceSlot.slotIndex, r.targetSlot.slotIndex)),
                Is.EqualTo(new[] { (0, 0), (1, 1) }));
        }

        [Test]
        public void Mapping_OtherSourceOnMappedTarget_BecomesUnmatched()
        {
            // Target "Body" has 3 slots. Source "Body" (1 slot) takes target slot 0 by exact path;
            // source "Sub/Body" (3 slots) takes slots 1 and 2 by name, so it is the dominant pair.
            var lace = CreateMaterial("Lace");
            var sourceRoot = CreateGameObject("Source");
            CreateSkinnedRenderer(sourceRoot, "Body", CreateMesh("Small"), lace);
            var sub = CreateGameObject("Sub", sourceRoot);
            var subBody = CreateSkinnedRenderer(sub, "Body", CreateMesh("Large"), _knitRed, _skirtBlack, _button);

            var targetRoot = CreateGameObject("Target");
            var targetBody = CreateSkinnedRenderer(targetRoot, "Body", CreateMesh("Target"), _skirtBlack, _knitBlack, _button);

            var sourceSlots = PrefabScanner.ScanRenderers(sourceRoot);
            var targetSlots = PrefabScanner.ScanRenderers(targetRoot);
            var pairs = new List<RendererPair>();
            RendererMatcher.CompareRenderers(sourceSlots, targetSlots, null, pairs);
            Assert.That(pairs.Single().sourceRenderer, Is.SameAs(subBody));

            var mappings = new Dictionary<SlotMappingKey, int[]>
            {
                [pairs[0].key] = new[] { 1, 0, 2 }
            };
            var results = RendererMatcher.CompareRenderers(sourceSlots, targetSlots, mappings);

            var laceResult = results.Single(r => r.overrideMaterial == lace);
            Assert.That(laceResult.targetSlot, Is.Null);
            var knit = results.Single(r => r.overrideMaterial == _knitRed);
            Assert.That(knit.targetSlot.slotIndex, Is.EqualTo(1));
        }

        [Test]
        public void MeshRendererWithoutMesh_FormsNoPair()
        {
            var sourceRoot = CreateGameObject("Source");
            var sourceRenderer = CreateGameObject("Plate", sourceRoot).AddComponent<MeshRenderer>();
            sourceRenderer.sharedMaterials = new[] { _knitRed };

            var targetRoot = CreateGameObject("Target");
            var targetRenderer = CreateGameObject("Plate", targetRoot).AddComponent<MeshRenderer>();
            targetRenderer.sharedMaterials = new[] { _knitBlack };

            var pairs = new List<RendererPair>();
            var results = RendererMatcher.CompareRenderers(
                PrefabScanner.ScanRenderers(sourceRoot), PrefabScanner.ScanRenderers(targetRoot), null, pairs);

            Assert.That(pairs, Is.Empty);
            Assert.That(results.Count, Is.EqualTo(1));
        }

        [Test]
        public void MeshRendererWithMeshFilter_FormsPair()
        {
            var sourceRoot = CreateGameObject("Source");
            var sourceObject = CreateGameObject("Plate", sourceRoot);
            sourceObject.AddComponent<MeshFilter>().sharedMesh = CreateMesh("PlateA");
            sourceObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { _knitRed };

            var targetRoot = CreateGameObject("Target");
            var targetObject = CreateGameObject("Plate", targetRoot);
            targetObject.AddComponent<MeshFilter>().sharedMesh = CreateMesh("PlateB");
            targetObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { _knitBlack };

            var pairs = new List<RendererPair>();
            RendererMatcher.CompareRenderers(
                PrefabScanner.ScanRenderers(sourceRoot), PrefabScanner.ScanRenderers(targetRoot), null, pairs);

            Assert.That(pairs.Count, Is.EqualTo(1));
            Assert.That(pairs[0].key.sourceMesh.name, Is.EqualTo("PlateA"));
        }
    }
}
