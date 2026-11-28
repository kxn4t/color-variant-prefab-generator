using NUnit.Framework;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator.Tests
{
    public class SlotMappingAnalyzerTests : TestObjectBase
    {
        [Test]
        public void ReorderedSlots_SharedAssets_SuggestsPermutation()
        {
            var knit = CreateMaterial("Knit_Black");
            var skirt = CreateMaterial("Skirt_Black");
            var button = CreateMaterial("Button");
            var knitRed = CreateMaterial("Knit_Red");

            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { knit, skirt, button },
                new[] { knitRed, skirt, button },
                new[] { skirt, knit, button });

            Assert.That(suggestion.differsFromIndexOrder, Is.True);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 1, 0, 2 }));
            Assert.That(suggestion.GetEvidence(0, 1), Is.EqualTo(SlotEvidence.SameAsset));
        }

        [Test]
        public void SameOrder_IsNotReported()
        {
            var knit = CreateMaterial("Knit_Black");
            var skirt = CreateMaterial("Skirt_Black");

            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { knit, skirt },
                new[] { CreateMaterial("Knit_Red"), skirt },
                new[] { knit, skirt });

            Assert.That(suggestion.differsFromIndexOrder, Is.False);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void DuplicateMaterials_TieKeepsIndexOrder()
        {
            var metal = CreateMaterial("Metal");

            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { metal, metal },
                new[] { metal, metal },
                new[] { metal, metal });

            Assert.That(suggestion.differsFromIndexOrder, Is.False);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void TargetHasExtraSlot_UnknownSlotKeepsBase()
        {
            var knit = CreateMaterial("Knit");
            var skirt = CreateMaterial("Skirt");

            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { knit, skirt },
                new[] { knit, skirt },
                new[] { skirt, CreateMaterial("Frill"), knit });

            Assert.That(suggestion.differsFromIndexOrder, Is.True);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 1, -1, 0 }));
        }

        [Test]
        public void SourceHasExtraSlot_LeavesItUnused()
        {
            var knit = CreateMaterial("Knit");
            var skirt = CreateMaterial("Skirt");
            var lace = CreateMaterial("Lace");

            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { knit, skirt, lace },
                new[] { knit, skirt, lace },
                new[] { skirt, knit });

            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 1, 0 }));
        }

        [Test]
        public void AvatarSpecificMaterials_MatchedByNameWithoutCommonSuffix()
        {
            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { CreateMaterial("Knit_Black"), CreateMaterial("Skirt_Black"), CreateMaterial("Button") },
                new[] { CreateMaterial("Knit_Red"), CreateMaterial("Skirt_Black"), CreateMaterial("Button") },
                new[] { CreateMaterial("Skirt_Black_Kipfel"), CreateMaterial("Knit_Black_Kipfel"), CreateMaterial("Button_Kipfel") });

            Assert.That(suggestion.differsFromIndexOrder, Is.True);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 1, 0, 2 }));
            Assert.That(suggestion.GetEvidence(1, 0), Is.EqualTo(SlotEvidence.SameName));
        }

        [Test]
        public void SharedOutfitPrefix_DoesNotHideReorder()
        {
            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { CreateMaterial("HonmeiKnit_Knit_red"), CreateMaterial("HonmeiKnit_Skirt_red") },
                new[] { CreateMaterial("HonmeiKnit_Knit_red"), CreateMaterial("HonmeiKnit_Skirt_red") },
                new[] { CreateMaterial("HonmeiKnit_Skirt_black"), CreateMaterial("HonmeiKnit_Knit_black") });

            Assert.That(suggestion.differsFromIndexOrder, Is.True);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 1, 0 }));
        }

        [Test]
        public void OpaqueNames_NoSuggestion()
        {
            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { CreateMaterial("Mat01"), CreateMaterial("Mat02") },
                new[] { CreateMaterial("Mat01"), CreateMaterial("Mat02") },
                new[] { CreateMaterial("Material"), CreateMaterial("Material2") });

            Assert.That(suggestion.differsFromIndexOrder, Is.False);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void EqualSlotCount_CompletesPermutation()
        {
            var a = CreateMaterial("PartA");
            var b = CreateMaterial("PartB");

            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { a, b, CreateMaterial("Mystery") },
                new[] { a, b, CreateMaterial("Mystery") },
                new[] { b, CreateMaterial("Unknown"), a });

            Assert.That(suggestion.differsFromIndexOrder, Is.True);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 1, 2, 0 }));
            Assert.That(suggestion.GetEvidence(2, 1), Is.EqualTo(SlotEvidence.None));
        }

        [Test]
        public void NullSlots_AreHandled()
        {
            var knit = CreateMaterial("Knit");
            var skirt = CreateMaterial("Skirt");

            var suggestion = SlotMappingAnalyzer.Suggest(
                new[] { knit, null, skirt },
                new[] { knit, null, skirt },
                new[] { skirt, null, knit });

            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 2, 1, 0 }));
        }

        [Test]
        public void SameMesh_IsNeverReported()
        {
            var root = CreateGameObject("Root");
            var mesh = CreateMesh("Body");
            var knit = CreateMaterial("Knit");
            var skirt = CreateMaterial("Skirt");
            var source = CreateSkinnedRenderer(root, "Source", mesh, knit, skirt);
            var target = CreateSkinnedRenderer(root, "Target", mesh, skirt, knit);

            var suggestion = SlotMappingAnalyzer.Suggest(source, target);

            Assert.That(suggestion.differsFromIndexOrder, Is.False);
            Assert.That(suggestion.isSameMesh, Is.True);
            Assert.That(suggestion.sourceSlotForTarget, Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void IndexOrder_MarksMissingSourceSlots()
        {
            Assert.That(SlotMappingAnalyzer.IndexOrder(2, 3), Is.EqualTo(new[] { 0, 1, -1 }));
            Assert.That(SlotMappingAnalyzer.IndexOrder(3, 2), Is.EqualTo(new[] { 0, 1 }));
        }
    }
}
