using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// Matches Renderer slots between a source prefab and a target prefab using a 5-tier algorithm.
    /// Used by the batch generator to map material overrides from one avatar base to another.
    /// All tiers require slotIndex + rendererType match as a hard filter.
    /// P1: Exact path+name, P2: Same depth+name, P3: Name (any depth),
    /// P4: Case-insensitive name, P5: Similar name (scored)
    /// </summary>
    internal static class RendererMatcher
    {
        // Scoring constants for PathSegmentScore
        private const float ExactSegmentScore = 100f;
        private const float NormalizedSegmentScore = 75f;
        private const float FuzzySegmentScore = 50f;
        private const float SegmentWeightDecay = 0.7f;
        private const float GapPenalty = -5f;

        // Fuzzy tier constants
        private const int EligibilityMinTokenLength = 3;
        private const int RankingMinTokenLength = 1;
        private const float NormalizedNameScore = 100f;
        private const float FuzzyNameScore = 60f;

        private static readonly char[] NameSeparators = { '_', '-', '.', ' ' };

        // NormalizeName suffix patterns (applied in order, first match per pass, then restart)
        private static readonly Regex NumericSuffix = new Regex(@"[_\-\s]\d+$", RegexOptions.Compiled);
        private static readonly Regex ParenthesizedSuffix = new Regex(@"\s*\(\d+\)$", RegexOptions.Compiled);
        private static readonly Regex BlenderSuffix = new Regex(@"\.\d{3}$", RegexOptions.Compiled);
        private static readonly Regex VersionSuffix = new Regex(@"[_\-\s]v(?:er)?\d+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex CopySuffix = new Regex(@"[_\-\s](?:copy|variant)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex TrailingSeparators = new Regex(@"[_\-\.\s]+$", RegexOptions.Compiled);

        /// <summary>
        /// Matches source material overrides to target prefab renderer slots.
        /// Returns a list of match results, one per source override.
        /// </summary>
        /// <remarks>
        /// Not currently called by the built-in UI (replaced by <see cref="CompareRenderers"/>),
        /// but retained for future features that work with
        /// pre-extracted <see cref="MaterialOverrideInfo"/> lists.
        /// </remarks>
        public static List<RendererMatchResult> MatchRenderers(
            List<MaterialOverrideInfo> sourceOverrides,
            GameObject targetPrefab)
        {
            var results = new List<RendererMatchResult>();
            if (sourceOverrides == null || targetPrefab == null) return results;

            var targetSlots = PrefabScanner.ScanRenderers(targetPrefab);
            var matchedTargetKeys = new HashSet<string>();

            foreach (var sourceOverride in sourceOverrides)
            {
                var matchResult = new RendererMatchResult
                {
                    sourceSlot = sourceOverride.slot,
                    overrideMaterial = sourceOverride.overrideMaterial,
                    targetSlot = null,
                    matchPriority = 0
                };

                var match = TryMatch(sourceOverride.slot, sourceOverride.baseMaterial, targetSlots, matchedTargetKeys);
                if (match.HasValue)
                {
                    matchResult.targetSlot = match.Value.slot;
                    matchResult.matchPriority = match.Value.priority;
                    matchedTargetKeys.Add(GetTargetLookupKey(match.Value.slot));
                }

                results.Add(matchResult);
            }

            return results;
        }

        /// <summary>
        /// Compares two sets of scanned renderer slots and returns match results
        /// only for slots where the material differs between source and target.
        /// Used by both the Batch Generator and Creator Import.
        /// </summary>
        /// <param name="slotMappings">
        /// Optional slot correspondences (target slot index → source slot index, -1 = keep base)
        /// for Renderer pairs whose slot order differs. A mapping replaces the index-based pairing
        /// of its pair before the material diff is taken. Null keeps the automatic pairing only.
        /// </param>
        /// <param name="rendererPairs">
        /// Optional output list that receives the Renderer pairs found by automatic matching
        /// (before any mapping is applied), so callers can offer mappings for them.
        /// </param>
        public static List<RendererMatchResult> CompareRenderers(
            List<ScannedMaterialSlot> sourceSlots,
            List<ScannedMaterialSlot> targetSlots,
            IReadOnlyDictionary<SlotMappingKey, int[]> slotMappings = null,
            List<RendererPair> rendererPairs = null)
        {
            var results = new List<RendererMatchResult>();
            if (sourceSlots == null || targetSlots == null) return results;

            var matches = MatchSlots(sourceSlots, targetSlots);

            if (rendererPairs != null || (slotMappings != null && slotMappings.Count > 0))
            {
                var pairs = BuildRendererPairs(matches);
                rendererPairs?.AddRange(pairs);
                if (slotMappings != null && slotMappings.Count > 0)
                    matches = ApplySlotMappings(matches, pairs, sourceSlots, targetSlots, slotMappings);
            }

            // Build a lookup for O(1) access to target slot data by key
            var targetSlotLookup = new Dictionary<string, ScannedMaterialSlot>(targetSlots.Count);
            foreach (var ts in targetSlots)
            {
                var key = GetTargetLookupKey(ts.identifier);
                if (!targetSlotLookup.ContainsKey(key))
                    targetSlotLookup[key] = ts;
            }

            foreach (var match in matches)
            {
                var sourceSlot = match.source;
                if (match.target == null)
                {
                    // Unmatched source slot — include only if it has a material
                    if (sourceSlot.baseMaterial != null)
                    {
                        results.Add(new RendererMatchResult
                        {
                            sourceSlot = sourceSlot.identifier,
                            targetSlot = null,
                            matchPriority = 0,
                            overrideMaterial = sourceSlot.baseMaterial,
                            targetBaseMaterial = null
                        });
                    }
                    continue;
                }

                // Find the target's current material
                if (!targetSlotLookup.TryGetValue(GetTargetLookupKey(match.target), out var targetSlot))
                    continue;

                // Only include if materials differ
                if (sourceSlot.baseMaterial != targetSlot.baseMaterial)
                {
                    results.Add(new RendererMatchResult
                    {
                        sourceSlot = sourceSlot.identifier,
                        targetSlot = match.target,
                        matchPriority = match.priority,
                        overrideMaterial = sourceSlot.baseMaterial,
                        targetBaseMaterial = targetSlot.baseMaterial,
                        isFromSlotMapping = match.isFromSlotMapping,
                        isSlotRemapped = match.isFromSlotMapping &&
                                         match.target.slotIndex != sourceSlot.identifier.slotIndex
                    });
                }
            }

            return results;
        }

        /// <summary>
        /// Slot-level pairing before the material diff is taken.
        /// </summary>
        private struct SlotMatch
        {
            public ScannedMaterialSlot source;

            /// <summary>Null when the source slot is unmatched.</summary>
            public MaterialSlotIdentifier target;

            public int priority;
            public bool isFromSlotMapping;
        }

        /// <summary>
        /// Runs <see cref="TryMatch"/> for every source slot in order, preventing multiple sources
        /// from claiming the same target slot.
        /// </summary>
        private static List<SlotMatch> MatchSlots(
            List<ScannedMaterialSlot> sourceSlots,
            List<ScannedMaterialSlot> targetSlots)
        {
            var matches = new List<SlotMatch>(sourceSlots.Count);

            // Track already-matched targets to prevent multiple sources mapping to the same slot
            var matchedTargetKeys = new HashSet<string>();

            foreach (var sourceSlot in sourceSlots)
            {
                var match = TryMatch(sourceSlot.identifier, sourceSlot.baseMaterial, targetSlots, matchedTargetKeys);
                if (match.HasValue)
                    matchedTargetKeys.Add(GetTargetLookupKey(match.Value.slot));

                matches.Add(new SlotMatch
                {
                    source = sourceSlot,
                    target = match?.slot,
                    priority = match?.priority ?? 0
                });
            }

            return matches;
        }

        /// <summary>
        /// Derives Renderer pairs from slot matches: each source Renderer is paired with the target
        /// Renderer most of its slots landed on (ties go to the one reached first). A target Renderer
        /// keeps only the source Renderer that contributed the most slots. Only mesh Renderers with a
        /// mesh on both sides form pairs, since other Renderer types have fixed slot semantics.
        /// </summary>
        private static List<RendererPair> BuildRendererPairs(List<SlotMatch> matches)
        {
            var stats = new Dictionary<(Renderer source, Renderer target), (int count, int priority, int first)>();
            for (int i = 0; i < matches.Count; i++)
            {
                var source = matches[i].source.identifier.renderer;
                var target = matches[i].target?.renderer;
                if (source == null || target == null) continue;

                var key = (source, target);
                stats[key] = stats.TryGetValue(key, out var s)
                    ? (s.count + 1, s.priority, s.first)
                    : (1, matches[i].priority, i);
            }

            var dominantBySource = new Dictionary<Renderer, ((Renderer source, Renderer target) key, int count, int priority, int first)>();
            foreach (var kv in stats)
            {
                if (!dominantBySource.TryGetValue(kv.Key.source, out var best) || IsBetter(kv.Value.count, kv.Value.first, best.count, best.first))
                    dominantBySource[kv.Key.source] = (kv.Key, kv.Value.count, kv.Value.priority, kv.Value.first);
            }

            var bestByTarget = new Dictionary<Renderer, ((Renderer source, Renderer target) key, int count, int priority, int first)>();
            foreach (var candidate in dominantBySource.Values)
            {
                var target = candidate.key.target;
                if (!bestByTarget.TryGetValue(target, out var best) || IsBetter(candidate.count, candidate.first, best.count, best.first))
                    bestByTarget[target] = candidate;
            }

            var pairs = new List<RendererPair>();
            foreach (var candidate in bestByTarget.Values.OrderBy(c => c.first))
            {
                var (source, target) = candidate.key;
                if (!IsMeshRenderer(source) || !IsMeshRenderer(target)) continue;

                var sourceMesh = GetSharedMesh(source);
                if (sourceMesh == null || GetSharedMesh(target) == null) continue;

                pairs.Add(new RendererPair
                {
                    sourceRenderer = source,
                    targetRenderer = target,
                    priority = candidate.priority,
                    key = new SlotMappingKey(target, sourceMesh)
                });
            }

            return pairs;

            static bool IsBetter(int count, int first, int bestCount, int bestFirst) =>
                count > bestCount || (count == bestCount && first < bestFirst);
        }

        /// <summary>
        /// Replaces the automatic pairing of every Renderer pair that has a slot mapping.
        /// The mapping governs all slots of its target Renderer: matches of the pair's source
        /// Renderer onto that target are rebuilt from the mapping (in target slot order), and
        /// matches of other source Renderers onto it become unmatched. Source slots the mapping
        /// takes over but does not use become unmatched too, so their material is not dropped
        /// silently and can still be assigned elsewhere or excluded.
        /// </summary>
        private static List<SlotMatch> ApplySlotMappings(
            List<SlotMatch> matches,
            List<RendererPair> pairs,
            List<ScannedMaterialSlot> sourceSlots,
            List<ScannedMaterialSlot> targetSlots,
            IReadOnlyDictionary<SlotMappingKey, int[]> slotMappings)
        {
            var mappedBySource = new Dictionary<Renderer, (RendererPair pair, int[] mapping)>();
            var mappedTargets = new HashSet<Renderer>();
            foreach (var pair in pairs)
            {
                if (!slotMappings.TryGetValue(pair.key, out var mapping) || mapping == null) continue;
                mappedBySource[pair.sourceRenderer] = (pair, mapping);
                mappedTargets.Add(pair.targetRenderer);
            }
            if (mappedBySource.Count == 0) return matches;

            // Slots of a mapped source Renderer that are unmatched or matched onto its mapped
            // target; matches onto other targets are kept as they are
            bool IsTakenOver(SlotMatch match, out (RendererPair pair, int[] mapping) mapped)
            {
                mapped = default;
                var renderer = match.source.identifier.renderer;
                return renderer != null && mappedBySource.TryGetValue(renderer, out mapped) &&
                       (match.target == null || match.target.renderer == mapped.pair.targetRenderer);
            }

            var takenOver = new Dictionary<Renderer, List<ScannedMaterialSlot>>();
            foreach (var match in matches)
            {
                if (!IsTakenOver(match, out var mapped)) continue;
                if (!takenOver.TryGetValue(mapped.pair.sourceRenderer, out var slots))
                    takenOver[mapped.pair.sourceRenderer] = slots = new List<ScannedMaterialSlot>();
                slots.Add(match.source);
            }

            var emitted = new HashSet<Renderer>();
            var result = new List<SlotMatch>(matches.Count);
            foreach (var match in matches)
            {
                var sourceRenderer = match.source.identifier.renderer;
                var targetRenderer = match.target?.renderer;

                if (IsTakenOver(match, out var mapped))
                {
                    // Emit the whole mapped Renderer once, where its first slot appeared
                    if (!emitted.Add(sourceRenderer)) continue;

                    var mappedMatches = BuildMappedMatches(mapped.pair, mapped.mapping, sourceSlots, targetSlots).ToList();
                    result.AddRange(mappedMatches);
                    foreach (var slot in takenOver[sourceRenderer])
                    {
                        if (!mappedMatches.Any(m => m.source.identifier.slotIndex == slot.identifier.slotIndex))
                            result.Add(new SlotMatch { source = slot, target = null, priority = 0 });
                    }
                    continue;
                }

                if (targetRenderer != null && mappedTargets.Contains(targetRenderer))
                {
                    result.Add(new SlotMatch { source = match.source, target = null, priority = 0 });
                    continue;
                }

                result.Add(match);
            }

            return result;
        }

        /// <summary>
        /// Builds the slot matches a mapping defines. Iterates the target Renderer's scanned slots
        /// and skips slots that keep their base material or whose mapped source slot does not exist
        /// (variants sharing a mesh can still differ in material count).
        /// </summary>
        private static IEnumerable<SlotMatch> BuildMappedMatches(
            RendererPair pair,
            int[] mapping,
            List<ScannedMaterialSlot> sourceSlots,
            List<ScannedMaterialSlot> targetSlots)
        {
            var sourceByIndex = new Dictionary<int, ScannedMaterialSlot>();
            foreach (var slot in sourceSlots)
            {
                if (slot.identifier.renderer == pair.sourceRenderer && !sourceByIndex.ContainsKey(slot.identifier.slotIndex))
                    sourceByIndex[slot.identifier.slotIndex] = slot;
            }

            foreach (var targetSlot in targetSlots.Where(s => s.identifier.renderer == pair.targetRenderer)
                         .OrderBy(s => s.identifier.slotIndex))
            {
                int targetIndex = targetSlot.identifier.slotIndex;
                if (targetIndex < 0 || targetIndex >= mapping.Length) continue;

                int sourceIndex = mapping[targetIndex];
                if (sourceIndex < 0 || !sourceByIndex.TryGetValue(sourceIndex, out var sourceSlot)) continue;

                yield return new SlotMatch
                {
                    source = sourceSlot,
                    target = targetSlot.identifier,
                    priority = pair.priority,
                    isFromSlotMapping = true
                };
            }
        }

        /// <summary>True for Renderer types whose material slots follow mesh submesh order.</summary>
        internal static bool IsMeshRenderer(Renderer renderer) =>
            renderer is SkinnedMeshRenderer || renderer is MeshRenderer;

        /// <summary>
        /// Returns the mesh that defines a Renderer's slot order: SkinnedMeshRenderer.sharedMesh,
        /// or the MeshFilter's sharedMesh for a MeshRenderer. Null for other Renderer types.
        /// </summary>
        internal static Mesh GetSharedMesh(Renderer renderer)
        {
            switch (renderer)
            {
                case SkinnedMeshRenderer skinned:
                    return skinned.sharedMesh;
                case MeshRenderer _:
                    var filter = renderer.GetComponent<MeshFilter>();
                    return filter != null ? filter.sharedMesh : null;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Tries to find a matching target slot using 5 priority levels.
        /// P1-P4 require slotIndex + rendererType to match.
        /// P5 first tries with rendererType, then falls back to cross-type matching.
        /// Returns (slot, priority) or null if no match found.
        /// </summary>
        private static (MaterialSlotIdentifier slot, int priority)? TryMatch(
            MaterialSlotIdentifier sourceSlot,
            Material baseMaterial,
            List<ScannedMaterialSlot> targetSlots,
            HashSet<string> matchedTargetKeys)
        {
            // Inline candidate filtering — avoids allocating a new list per call
            bool IsAvailable(ScannedMaterialSlot s) => !matchedTargetKeys.Contains(GetTargetLookupKey(s.identifier));

            // If the source is a Prefab Variant of the target base, Unity can tell us
            // the exact parent Renderer even when copied nested Prefabs have similar
            // names. Prefer that correspondence before falling back to path/name tiers.
            var prefabSourceMatch = TryMatchByPrefabSource(sourceSlot, targetSlots, IsAvailable);
            if (prefabSourceMatch.HasValue)
                return prefabSourceMatch.Value;

            // Common hard filters: slotIndex + rendererType
            bool HasSlotAndType(ScannedMaterialSlot c) =>
                c.identifier.slotIndex == sourceSlot.slotIndex &&
                c.identifier.rendererType == sourceSlot.rendererType;

            // P1: Exact relative path + exact object name + slotIndex + rendererType
            var p1 = targetSlots.Where(c => IsAvailable(c) && HasSlotAndType(c) &&
                c.identifier.rendererPath == sourceSlot.rendererPath &&
                c.identifier.objectName == sourceSlot.objectName).ToList();
            if (p1.Count == 1)
            {
                return (p1[0].identifier, 1);
            }
            if (p1.Count > 1)
            {
                var best = SelectBestCandidate(p1, sourceSlot, baseMaterial);
                return (best.identifier, 1);
            }

            // P2: Same hierarchy depth + exact name + slotIndex + rendererType
            var p2 = targetSlots.Where(c => IsAvailable(c) && HasSlotAndType(c) &&
                c.identifier.hierarchyDepth == sourceSlot.hierarchyDepth &&
                c.identifier.objectName == sourceSlot.objectName).ToList();
            if (p2.Count > 0)
            {
                var best = SelectBestCandidate(p2, sourceSlot, baseMaterial);
                return (best.identifier, 2);
            }

            // P3: Exact name (any depth) + slotIndex + rendererType
            var p3 = targetSlots.Where(c => IsAvailable(c) && HasSlotAndType(c) &&
                c.identifier.objectName == sourceSlot.objectName).ToList();
            if (p3.Count > 0)
            {
                var best = SelectBestCandidate(p3, sourceSlot, baseMaterial);
                return (best.identifier, 3);
            }

            // P4: Case-insensitive name + slotIndex + rendererType
            var p4 = targetSlots.Where(c => IsAvailable(c) && HasSlotAndType(c) &&
                string.Equals(c.identifier.objectName, sourceSlot.objectName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (p4.Count > 0)
            {
                var best = SelectBestCandidate(p4, sourceSlot, baseMaterial);
                return (best.identifier, 4);
            }

            // P5: Similar name (scored) + slotIndex + rendererType
            string sourceNormalized = NormalizeName(sourceSlot.objectName);
            var p5 = targetSlots.Where(c => IsAvailable(c) && HasSlotAndType(c) &&
                IsFuzzyEligible(sourceSlot.objectName, sourceNormalized, c.identifier.objectName)).ToList();
            if (p5.Count > 0)
            {
                var best = SelectBestFuzzyCandidate(p5, sourceSlot, sourceNormalized, baseMaterial);
                return (best.identifier, 5);
            }

            // P5 cross-type fallback: Fuzzy + slotIndex only (relax rendererType)
            // Catches cross-renderer-type matches (e.g. MeshRenderer ↔ SkinnedMeshRenderer)
            // when source and target use different renderer types for the same logical mesh.
            var p5CrossType = targetSlots.Where(c => IsAvailable(c) &&
                c.identifier.slotIndex == sourceSlot.slotIndex &&
                c.identifier.rendererType != sourceSlot.rendererType &&
                IsFuzzyEligible(sourceSlot.objectName, sourceNormalized, c.identifier.objectName)).ToList();
            if (p5CrossType.Count > 0)
            {
                var best = SelectBestFuzzyCandidate(p5CrossType, sourceSlot, sourceNormalized, baseMaterial);
                return (best.identifier, 5);
            }

            return null;
        }

        /// <summary>
        /// Matches via Unity's Prefab correspondence chain. This is especially important when
        /// a Batch source is already a Variant of the selected base and the base contains
        /// multiple instances of the same nested Prefab.
        /// </summary>
        private static (MaterialSlotIdentifier slot, int priority)? TryMatchByPrefabSource(
            MaterialSlotIdentifier sourceSlot,
            List<ScannedMaterialSlot> targetSlots,
            Func<ScannedMaterialSlot, bool> isAvailable)
        {
            if (sourceSlot.renderer == null) return null;

            var current = sourceSlot.renderer;
            while (true)
            {
                current = PrefabUtility.GetCorrespondingObjectFromSource(current) as Renderer;
                if (current == null) return null;

                var candidates = targetSlots.Where(c =>
                    isAvailable(c) &&
                    c.identifier.slotIndex == sourceSlot.slotIndex &&
                    c.identifier.renderer == current).ToList();

                if (candidates.Count > 0)
                    return (candidates[0].identifier, 1);
            }
        }

        private static string GetTargetLookupKey(MaterialSlotIdentifier slot)
        {
            if (slot?.renderer != null)
            {
                int rendererHash = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(slot.renderer);
                return $"{rendererHash}|{slot.slotIndex}";
            }

            return slot?.GetLookupKey() ?? "";
        }

        /// <summary>
        /// Determines whether a target name is eligible for the P5 fuzzy tier.
        /// Eligible if normalized names match or names share a common base name.
        /// </summary>
        private static bool IsFuzzyEligible(string sourceName, string sourceNormalized, string targetName)
        {
            string targetNormalized = NormalizeName(targetName);
            if (string.Equals(sourceNormalized, targetNormalized, StringComparison.OrdinalIgnoreCase)) return true;
            if (HasCommonBaseName(sourceName, targetName, EligibilityMinTokenLength)) return true;
            return false;
        }

        /// <summary>
        /// Returns true if the candidate's base material name matches the given material.
        /// </summary>
        private static bool HasMatchingMaterialName(ScannedMaterialSlot candidate, Material baseMaterial)
        {
            return baseMaterial != null &&
                   candidate.baseMaterial != null &&
                   candidate.baseMaterial.name == baseMaterial.name;
        }

        /// <summary>
        /// Narrows candidates to those with a matching base material name if possible.
        /// Returns the narrowed list if exactly one or more match, otherwise returns candidates unchanged.
        /// </summary>
        private static List<ScannedMaterialSlot> NarrowByMaterialName(
            List<ScannedMaterialSlot> candidates, Material baseMaterial)
        {
            if (baseMaterial == null) return candidates;

            var byMaterial = candidates.Where(c => HasMatchingMaterialName(c, baseMaterial)).ToList();
            return byMaterial.Count > 0 ? byMaterial : candidates;
        }

        /// <summary>
        /// Selects the best candidate from multiple matches (P1-P4) using material name,
        /// path segment scoring, depth proximity, and Levenshtein distance.
        /// </summary>
        private static ScannedMaterialSlot SelectBestCandidate(
            List<ScannedMaterialSlot> candidates,
            MaterialSlotIdentifier sourceSlot,
            Material baseMaterial)
        {
            if (candidates.Count == 1) return candidates[0];

            candidates = NarrowByMaterialName(candidates, baseMaterial);
            if (candidates.Count == 1) return candidates[0];

            // Score by hierarchy path similarity, then depth proximity, then Levenshtein distance
            string sourcePath = sourceSlot.rendererPath ?? "";
            int sourceDepth = sourceSlot.hierarchyDepth;
            candidates = candidates
                .OrderByDescending(c => PathSegmentScore(sourcePath, c.identifier.rendererPath ?? ""))
                .ThenBy(c => Math.Abs(c.identifier.hierarchyDepth - sourceDepth))
                .ThenBy(c => LevenshteinDistance(sourcePath, c.identifier.rendererPath ?? ""))
                .ToList();

            return candidates[0];
        }

        /// <summary>
        /// Selects the best candidate for the P5 fuzzy tier using a composite score
        /// of name similarity and hierarchy path similarity.
        /// </summary>
        private static ScannedMaterialSlot SelectBestFuzzyCandidate(
            List<ScannedMaterialSlot> candidates,
            MaterialSlotIdentifier sourceSlot,
            string sourceNormalized,
            Material baseMaterial)
        {
            if (candidates.Count == 1) return candidates[0];

            string sourcePath = sourceSlot.rendererPath ?? "";
            int sourceDepth = sourceSlot.hierarchyDepth;

            // Compute TotalScore = NameScore + PathSegmentScore for each candidate
            var scored = candidates.Select(c =>
            {
                string targetNormalized = NormalizeName(c.identifier.objectName);
                float nameScore = string.Equals(sourceNormalized, targetNormalized, StringComparison.OrdinalIgnoreCase)
                    ? NormalizedNameScore
                    : FuzzyNameScore;

                float pathScore = PathSegmentScore(sourcePath, c.identifier.rendererPath ?? "");

                return new
                {
                    slot = c,
                    totalScore = nameScore + pathScore,
                    materialMatch = HasMatchingMaterialName(c, baseMaterial),
                    depthDiff = Math.Abs(c.identifier.hierarchyDepth - sourceDepth),
                    levenshtein = LevenshteinDistance(sourcePath, c.identifier.rendererPath ?? "")
                };
            }).ToList();

            // Sort: highest TotalScore, then material match, then smaller depth diff, then smaller Levenshtein
            scored = scored
                .OrderByDescending(x => x.totalScore)
                .ThenByDescending(x => x.materialMatch)
                .ThenBy(x => x.depthDiff)
                .ThenBy(x => x.levenshtein)
                .ToList();

            return scored[0].slot;
        }

        #region Name Normalization and Matching Utilities

        /// <summary>
        /// Strips trailing structural suffixes repeatedly until stable.
        /// Handles numeric, parenthesized, Blender, version, and copy/variant suffixes.
        /// Never strips if the result would be empty.
        /// After pattern stripping, trims trailing separators.
        /// </summary>
        internal static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name ?? "";

            string current = name;

            // Repeatedly strip suffixes until stable
            while (true)
            {
                string previous = current;

                // Try each pattern in order; on first match, restart the loop
                if (TryStripSuffix(current, NumericSuffix, out string stripped) ||
                    TryStripSuffix(current, ParenthesizedSuffix, out stripped) ||
                    TryStripSuffix(current, BlenderSuffix, out stripped) ||
                    TryStripSuffix(current, VersionSuffix, out stripped) ||
                    TryStripSuffix(current, CopySuffix, out stripped))
                {
                    current = stripped;
                }

                if (current == previous) break;
            }

            // Trim trailing separators
            string trimmed = TrailingSeparators.Replace(current, "");
            if (trimmed.Length > 0)
                current = trimmed;

            // Never return empty — fall back to original name
            return string.IsNullOrEmpty(current) ? name : current;
        }

        /// <summary>
        /// Attempts to strip a regex suffix from the name.
        /// Returns false if stripping would produce an empty result.
        /// </summary>
        private static bool TryStripSuffix(string input, Regex pattern, out string result)
        {
            var match = pattern.Match(input);
            if (match.Success)
            {
                string candidate = input.Substring(0, match.Index);
                if (!string.IsNullOrEmpty(candidate))
                {
                    result = candidate;
                    return true;
                }
            }
            result = input;
            return false;
        }

        /// <summary>
        /// Determines whether two names share a common base name using token-based matching.
        /// Returns true if:
        /// - Both strings are non-empty and equal, OR
        /// - Both have at least 2 tokens and their first tokens match, OR
        /// - One name is a single token that equals the first token of the other multi-token name
        ///   (e.g. "Shoes" matches "Shoes_red").
        /// In both cases the matching token must be >= minTokenLength.
        /// Separators: '_', '-', '.', space.
        /// </summary>
        internal static bool HasCommonBaseName(string a, string b, int minTokenLength = 3)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (a == b) return true;

            string[] partsA = a.Split(NameSeparators, StringSplitOptions.RemoveEmptyEntries);
            string[] partsB = b.Split(NameSeparators, StringSplitOptions.RemoveEmptyEntries);

            // Both have 2+ tokens: compare first tokens
            if (partsA.Length >= 2 && partsB.Length >= 2 &&
                partsA[0] == partsB[0] &&
                partsA[0].Length >= minTokenLength)
                return true;

            // One is a single token matching the other's first token
            // e.g. "Shoes" ↔ "Shoes_red"
            if (partsA.Length == 1 && partsB.Length >= 2 &&
                partsA[0].Length >= minTokenLength && partsA[0] == partsB[0])
                return true;
            if (partsB.Length == 1 && partsA.Length >= 2 &&
                partsB[0].Length >= minTokenLength && partsB[0] == partsA[0])
                return true;

            return false;
        }

        #endregion

        #region Path and Distance Utilities

        /// <summary>
        /// Computes a path similarity score by aligning segments from the leaf side.
        /// Uses 3-level scoring per segment: exact match, NormalizeName match, HasCommonBaseName match.
        /// Weight decreases for segments further from the leaf.
        /// Includes a gap penalty for segment count differences.
        /// </summary>
        internal static float PathSegmentScore(string sourcePath, string targetPath)
        {
            string[] sourceSegments = string.IsNullOrEmpty(sourcePath)
                ? Array.Empty<string>() : sourcePath.Split('/');
            string[] targetSegments = string.IsNullOrEmpty(targetPath)
                ? Array.Empty<string>() : targetPath.Split('/');

            if (sourceSegments.Length == 0 && targetSegments.Length == 0)
                return 0f;

            float score = 0f;
            float weight = 1.0f;
            int alignCount = Math.Min(sourceSegments.Length, targetSegments.Length);

            // Compare segments from the leaf upward
            for (int i = 0; i < alignCount; i++)
            {
                string s = sourceSegments[sourceSegments.Length - 1 - i];
                string t = targetSegments[targetSegments.Length - 1 - i];

                if (s == t)
                {
                    score += ExactSegmentScore * weight;
                }
                else if (string.Equals(NormalizeName(s), NormalizeName(t), StringComparison.OrdinalIgnoreCase))
                {
                    score += NormalizedSegmentScore * weight;
                }
                else if (HasCommonBaseName(s, t, RankingMinTokenLength))
                {
                    score += FuzzySegmentScore * weight;
                }
                // else: mismatch, adds nothing

                weight *= SegmentWeightDecay;
            }

            // Penalty for unmatched segments at the top
            int extraSegments = Math.Abs(sourceSegments.Length - targetSegments.Length);
            score += extraSegments * GapPenalty;

            return score;
        }

        /// <summary>
        /// Computes the Levenshtein (edit) distance between two strings.
        /// Used as a tiebreaker in candidate selection.
        /// </summary>
        internal static int LevenshteinDistance(string s, string t)
        {
            if (s == null) s = "";
            if (t == null) t = "";

            int sLen = s.Length;
            int tLen = t.Length;

            if (sLen == 0) return tLen;
            if (tLen == 0) return sLen;

            // Use single-row optimization to reduce memory usage
            var prev = new int[tLen + 1];
            var curr = new int[tLen + 1];

            for (int j = 0; j <= tLen; j++)
                prev[j] = j;

            for (int i = 1; i <= sLen; i++)
            {
                curr[0] = i;
                for (int j = 1; j <= tLen; j++)
                {
                    int cost = s[i - 1] == t[j - 1] ? 0 : 1;
                    curr[j] = Math.Min(
                        Math.Min(curr[j - 1] + 1, prev[j] + 1),
                        prev[j - 1] + cost);
                }

                // Swap rows
                var temp = prev;
                prev = curr;
                curr = temp;
            }

            return prev[tLen];
        }

        #endregion
    }
}
