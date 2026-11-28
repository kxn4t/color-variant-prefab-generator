using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// How strongly a source slot and a target slot are known to be the same part.
    /// Ordered from weakest to strongest.
    /// </summary>
    internal enum SlotEvidence
    {
        None = 0,

        /// <summary>Names share a base name once affixes common to the Renderer are stripped.</summary>
        SimilarName = 1,

        /// <summary>Names are equal (also after NormalizeName or stripping common affixes).</summary>
        SameName = 2,

        /// <summary>Both slots use the same Material asset.</summary>
        SameAsset = 3
    }

    /// <summary>
    /// A suggested target-oriented slot correspondence for one Renderer pair.
    /// </summary>
    internal class SlotMappingSuggestion
    {
        /// <summary>Source slot index per target slot (-1 = keep the base material).</summary>
        public int[] sourceSlotForTarget;

        /// <summary>True when the suggestion is better supported than plain index order.</summary>
        public bool differsFromIndexOrder;

        public int sourceSlotCount;

        /// <summary>True when both Renderers use the same mesh, so their slot order is identical by definition.</summary>
        public bool isSameMesh;

        private SlotEvidence[,] _evidence;

        public SlotMappingSuggestion(int[] sourceSlotForTarget, SlotEvidence[,] evidence, bool differsFromIndexOrder)
        {
            this.sourceSlotForTarget = sourceSlotForTarget;
            this.differsFromIndexOrder = differsFromIndexOrder;
            _evidence = evidence;
            sourceSlotCount = evidence.GetLength(0);
        }

        /// <summary>Evidence that source slot <paramref name="sourceIndex"/> is target slot <paramref name="targetIndex"/>.</summary>
        public SlotEvidence GetEvidence(int sourceIndex, int targetIndex)
        {
            if (sourceIndex < 0 || targetIndex < 0 ||
                sourceIndex >= _evidence.GetLength(0) || targetIndex >= _evidence.GetLength(1))
                return SlotEvidence.None;
            return _evidence[sourceIndex, targetIndex];
        }
    }

    /// <summary>
    /// Detects material slot order differences between a source Renderer and its matched target
    /// Renderer, and suggests a slot correspondence. Uses only structural evidence (Material asset
    /// identity and name patterns) — no dictionaries of part or color names.
    /// </summary>
    internal static class SlotMappingAnalyzer
    {
        /// <summary>
        /// Suggests a correspondence for a Renderer pair. Renderers sharing the same mesh have the
        /// same slot order by definition, so index order is returned without analysis.
        /// </summary>
        public static SlotMappingSuggestion Suggest(Renderer sourceRenderer, Renderer targetRenderer)
        {
            var sourceMaterials = sourceRenderer != null ? sourceRenderer.sharedMaterials : Array.Empty<Material>();
            var targetMaterials = targetRenderer != null ? targetRenderer.sharedMaterials : Array.Empty<Material>();

            var sourceMesh = RendererMatcher.GetSharedMesh(sourceRenderer);
            if (sourceMesh != null && sourceMesh == RendererMatcher.GetSharedMesh(targetRenderer))
            {
                var none = new SlotEvidence[sourceMaterials.Length, targetMaterials.Length];
                return new SlotMappingSuggestion(IndexOrder(sourceMaterials.Length, targetMaterials.Length), none, false)
                {
                    isSameMesh = true
                };
            }

            return Suggest(GetReferenceMaterials(sourceRenderer), sourceMaterials, targetMaterials);
        }

        /// <summary>
        /// Returns the source Renderer's materials before its own overrides: the materials of the
        /// Renderer it was derived from (Prefab Variant parent or nested Prefab), or its own
        /// materials when it has no source. For a color Variant these are the pre-recolor
        /// materials, which usually are the very assets the other avatar's base uses.
        /// </summary>
        public static Material[] GetReferenceMaterials(Renderer sourceRenderer)
        {
            if (sourceRenderer == null) return Array.Empty<Material>();
            var parent = PrefabUtility.GetCorrespondingObjectFromSource(sourceRenderer);
            return parent != null ? parent.sharedMaterials : sourceRenderer.sharedMaterials;
        }

        /// <summary>
        /// Suggests a correspondence from material arrays. Evidence for a (source, target) slot pair
        /// is the stronger of comparing the target material with the source's reference (pre-recolor)
        /// material and with its current material. Pairs are assigned greedily by evidence, preferring
        /// the same index on ties. Remaining slots fall back to the same index; when both sides have
        /// the same slot count the permutation is completed, otherwise they keep the base material.
        /// </summary>
        public static SlotMappingSuggestion Suggest(
            Material[] referenceMaterials,
            Material[] sourceMaterials,
            Material[] targetMaterials)
        {
            sourceMaterials ??= Array.Empty<Material>();
            targetMaterials ??= Array.Empty<Material>();
            referenceMaterials ??= sourceMaterials;

            int sourceCount = sourceMaterials.Length;
            int targetCount = targetMaterials.Length;
            var evidence = BuildEvidence(referenceMaterials, sourceMaterials, targetMaterials);

            var mapping = Enumerable.Repeat(-1, targetCount).ToArray();
            var sourceUsed = new bool[sourceCount];

            var candidates = new List<(int source, int target, SlotEvidence evidence)>();
            for (int i = 0; i < sourceCount; i++)
            for (int j = 0; j < targetCount; j++)
            {
                if (evidence[i, j] != SlotEvidence.None)
                    candidates.Add((i, j, evidence[i, j]));
            }

            foreach (var c in candidates
                         .OrderByDescending(c => c.evidence)
                         .ThenBy(c => Math.Abs(c.source - c.target))
                         .ThenBy(c => c.target)
                         .ThenBy(c => c.source))
            {
                if (mapping[c.target] >= 0 || sourceUsed[c.source]) continue;
                mapping[c.target] = c.source;
                sourceUsed[c.source] = true;
            }

            // Slots without evidence keep their index when that source slot is still free
            for (int j = 0; j < targetCount; j++)
            {
                if (mapping[j] >= 0 || j >= sourceCount || sourceUsed[j]) continue;
                mapping[j] = j;
                sourceUsed[j] = true;
            }

            // With equal slot counts the leftovers are forced by the permutation
            if (sourceCount == targetCount)
            {
                for (int j = 0; j < targetCount; j++)
                {
                    if (mapping[j] >= 0) continue;
                    int free = Array.IndexOf(sourceUsed, false);
                    if (free < 0) break;
                    mapping[j] = free;
                    sourceUsed[free] = true;
                }
            }

            var indexOrder = IndexOrder(sourceCount, targetCount);
            bool differs = !mapping.SequenceEqual(indexOrder) &&
                           Score(mapping, evidence) > Score(indexOrder, evidence);

            return new SlotMappingSuggestion(differs ? mapping : indexOrder, evidence, differs);
        }

        /// <summary>Index-order correspondence: target slot j takes source slot j when it exists.</summary>
        public static int[] IndexOrder(int sourceCount, int targetCount)
        {
            var order = new int[targetCount];
            for (int j = 0; j < targetCount; j++)
                order[j] = j < sourceCount ? j : -1;
            return order;
        }

        private static int Score(int[] mapping, SlotEvidence[,] evidence)
        {
            int score = 0;
            for (int j = 0; j < mapping.Length; j++)
            {
                if (mapping[j] >= 0) score += (int)evidence[mapping[j], j];
            }
            return score;
        }

        private static SlotEvidence[,] BuildEvidence(
            Material[] referenceMaterials,
            Material[] sourceMaterials,
            Material[] targetMaterials)
        {
            int sourceCount = sourceMaterials.Length;
            int targetCount = targetMaterials.Length;
            var evidence = new SlotEvidence[sourceCount, targetCount];

            var referenceStripped = StripCommonAffixes(referenceMaterials);
            var sourceStripped = StripCommonAffixes(sourceMaterials);
            var targetStripped = StripCommonAffixes(targetMaterials);

            for (int i = 0; i < sourceCount; i++)
            for (int j = 0; j < targetCount; j++)
            {
                var fromReference = i < referenceMaterials.Length
                    ? Compare(referenceMaterials[i], referenceStripped[i], targetMaterials[j], targetStripped[j])
                    : SlotEvidence.None;
                var fromSource = Compare(sourceMaterials[i], sourceStripped[i], targetMaterials[j], targetStripped[j]);
                evidence[i, j] = fromReference > fromSource ? fromReference : fromSource;
            }

            return evidence;
        }

        private static SlotEvidence Compare(Material a, string aStripped, Material b, string bStripped)
        {
            if (a == null || b == null) return SlotEvidence.None;
            if (a == b) return SlotEvidence.SameAsset;

            if (NamesEqual(a.name, b.name) || NamesEqual(aStripped, bStripped))
                return SlotEvidence.SameName;

            if (RendererMatcher.HasCommonBaseName(aStripped, bStripped))
                return SlotEvidence.SimilarName;

            return SlotEvidence.None;
        }

        private static bool NamesEqual(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(RendererMatcher.NormalizeName(a), RendererMatcher.NormalizeName(b), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Strips name tokens shared by every material of one Renderer (outfit or avatar affixes such
        /// as "Outfit_" or "_Kipfel"), so per-part names can be compared across avatar versions.
        /// Null slots map to null.
        /// </summary>
        private static string[] StripCommonAffixes(Material[] materials)
        {
            var result = new string[materials.Length];
            var names = new List<string>();
            var indices = new List<int>();
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null || string.IsNullOrEmpty(materials[i].name)) continue;
                names.Add(materials[i].name);
                indices.Add(i);
            }

            var stripped = VariantAnalyzer.StripCommonAffixTokens(names);
            for (int k = 0; k < indices.Count; k++)
                result[indices[k]] = stripped[k];
            return result;
        }
    }
}
