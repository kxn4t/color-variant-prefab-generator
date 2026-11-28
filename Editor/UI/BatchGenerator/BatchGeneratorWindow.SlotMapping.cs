using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kanameliser.ColorVariantGenerator
{
    internal partial class BatchGeneratorWindow
    {
        private enum SlotMappingStatus
        {
            /// <summary>Index order looks right; nothing to confirm.</summary>
            NoDifference,

            /// <summary>A different slot order was detected and awaits the user's decision.</summary>
            Pending,

            /// <summary>The suggested correspondence is in use.</summary>
            Applied,

            /// <summary>The user chose to keep index order.</summary>
            Dismissed,

            /// <summary>The user edited the correspondence by hand.</summary>
            Manual
        }

        /// <summary>
        /// Slot correspondence state of one Renderer pair, shared by every variant whose source
        /// Renderer uses the same mesh (see <see cref="SlotMappingKey"/>).
        /// </summary>
        private class SlotMappingState
        {
            public SlotMappingKey key;
            public int order;

            /// <summary>Source Renderer of the first variant using this pair, used for labels.</summary>
            public Renderer sourceRenderer;

            public SlotMappingSuggestion suggestion;
            public SlotMappingStatus status;

            /// <summary>Correspondence in use (Applied / Manual); null otherwise.</summary>
            public int[] mapping;

            public readonly List<VariantEntry> entries = new List<VariantEntry>();
            public FoldoutMemory foldout;

            public bool IsMappingActive =>
                status == SlotMappingStatus.Applied || status == SlotMappingStatus.Manual;

            public int TargetSlotCount => key.targetRenderer != null ? key.targetRenderer.sharedMaterials.Length : 0;

            public int SourceSlotCount => sourceRenderer != null ? sourceRenderer.sharedMaterials.Length : 0;

            /// <summary>Correspondence shown in the table: the one in use, else the pending suggestion, else index order.</summary>
            public int[] DisplayedMapping =>
                IsMappingActive ? mapping
                : status == SlotMappingStatus.Pending ? suggestion.sourceSlotForTarget
                : SlotMappingAnalyzer.IndexOrder(SourceSlotCount, TargetSlotCount);
        }

        private readonly Dictionary<SlotMappingKey, SlotMappingState> _slotMappings =
            new Dictionary<SlotMappingKey, SlotMappingState>();

        private VisualElement _slotMappingSection;
        private Label _slotMappingLabel;
        private Label _slotMappingEmptyLabel;
        private Foldout _slotMappingFoldout;
        private VisualElement _slotMappingContainer;
        private FoldoutMemory _slotMappingSummaryFoldout;
        private bool _slotMappingSummaryWarning;

        // ────────────────────────────────────────────────
        // Slot mapping state
        // ────────────────────────────────────────────────

        /// <summary>Mappings to pass to <see cref="RendererMatcher.CompareRenderers"/>.</summary>
        private Dictionary<SlotMappingKey, int[]> GetActiveSlotMappings()
        {
            return _slotMappings.Values
                .Where(s => s.IsMappingActive && s.mapping != null)
                .ToDictionary(s => s.key, s => s.mapping);
        }

        private void BeginSlotMappingCollection()
        {
            foreach (var state in _slotMappings.Values)
            {
                state.entries.Clear();
            }

            foreach (var entry in _variantEntries)
            {
                entry.pairSources.Clear();
            }
        }

        /// <summary>
        /// Records the Renderer pairs found for a variant. A pair seen for the first time is analyzed
        /// once; detected slot order differences start as Pending until the user decides.
        /// </summary>
        private void RegisterRendererPairs(VariantEntry entry, List<RendererPair> pairs)
        {
            foreach (var pair in pairs)
            {
                if (!_slotMappings.TryGetValue(pair.key, out var state))
                {
                    var suggestion = SlotMappingAnalyzer.Suggest(pair.sourceRenderer, pair.targetRenderer);
                    state = new SlotMappingState
                    {
                        key = pair.key,
                        order = _slotMappings.Count,
                        suggestion = suggestion,
                        status = suggestion.differsFromIndexOrder ? SlotMappingStatus.Pending : SlotMappingStatus.NoDifference
                    };
                    _slotMappings[pair.key] = state;
                }

                if (state.entries.Count == 0)
                    state.sourceRenderer = pair.sourceRenderer;
                if (!state.entries.Contains(entry))
                    state.entries.Add(entry);

                entry.pairSources[pair.key] = pair.sourceRenderer;
            }
        }

        private int CountPendingSlotMappings()
        {
            return _slotMappings.Values.Count(s => s.status == SlotMappingStatus.Pending && s.entries.Count > 0);
        }

        private void ApplySlotMappingSuggestion(SlotMappingState state)
        {
            // Keep the table open so the applied correspondence stays visible
            state.foldout.Remember(true, false);
            SetSlotMapping(state, (int[])state.suggestion.sourceSlotForTarget.Clone(), SlotMappingStatus.Applied);
        }

        private void KeepSlotIndexOrder(SlotMappingState state)
        {
            SetSlotMapping(state, null, state.suggestion.differsFromIndexOrder
                ? SlotMappingStatus.Dismissed
                : SlotMappingStatus.NoDifference);
        }

        private void SetMappedSourceSlot(SlotMappingState state, int targetIndex, int sourceIndex)
        {
            var mapping = (int[])state.DisplayedMapping.Clone();
            if (targetIndex < 0 || targetIndex >= mapping.Length) return;
            mapping[targetIndex] = sourceIndex;

            // Editing usually spans several rows; don't collapse the table after each change
            state.foldout.Remember(true, false);
            SetSlotMapping(state, mapping, SlotMappingStatus.Manual);
        }

        private void SetSlotMapping(SlotMappingState state, int[] mapping, SlotMappingStatus status)
        {
            // A correspondence equal to index order needs no mapping: falling back to automatic
            // matching keeps the result identical to not having touched the pair at all
            if (mapping != null &&
                mapping.SequenceEqual(SlotMappingAnalyzer.IndexOrder(state.SourceSlotCount, mapping.Length)))
            {
                mapping = null;
                status = state.suggestion.differsFromIndexOrder ? SlotMappingStatus.Dismissed : SlotMappingStatus.NoDifference;
            }

            var previous = state.mapping;
            state.mapping = mapping;
            state.status = status;

            // The user is working in the list: keep it open even when nothing is pending any more
            _slotMappingSummaryFoldout.Remember(true,
                _slotMappings.Values.Any(s => s.status == SlotMappingStatus.Pending && s.entries.Count > 0));

            // Row-level fixes the change makes meaningless are dropped; an unchanged correspondence
            // (e.g. keeping index order for a pending pair) keeps them all
            foreach (var entry in state.entries)
            {
                entry.pairSources.TryGetValue(state.key, out var sourceRenderer);
                entry.decisions.RemoveInvalidatedBySlotMapping(sourceRenderer, state.key.targetRenderer, previous, mapping);
            }

            OnMatchDecisionChanged();
        }

        // ────────────────────────────────────────────────
        // Section: Slot Mapping
        //
        // UI structure, mirroring Matching Results:
        //   "Slot Mapping" (fixed label)
        //   "No Renderer pairs to map..." (empty label, shown until a Renderer pair exists)
        //   ▶ summary foldout: pending count in warning color (auto-expanded), or "no differences"
        //     ▶ "{source} → {target} ({status}, N variants)" for every pair (Pending pairs auto-expand)
        //       target slot rows: "[j] material ← [source slot dropdown] evidence"
        //       unused source slots / action buttons
        // ────────────────────────────────────────────────

        private void CreateSlotMappingSection(VisualElement container)
        {
            _slotMappingSection = new VisualElement();
            _slotMappingSection.AddToClassList("section-container");
            _slotMappingSection.AddToClassList("slot-mapping-section");

            // The label's tooltip says what this section decides, and that it applies to every variant
            _slotMappingLabel = new Label("batch.slotMapping")
            {
                tooltip = Localization.S("batch.slotMapping.help")
            };
            _slotMappingLabel.AddToClassList("section-label");
            _slotMappingLabel.AddToClassList("ndmf-tr");
            _slotMappingSection.Add(_slotMappingLabel);

            _slotMappingEmptyLabel = new Label("batch.slotMapping.empty");
            _slotMappingEmptyLabel.AddToClassList("match-empty-label");
            _slotMappingEmptyLabel.AddToClassList("ndmf-tr");
            _slotMappingSection.Add(_slotMappingEmptyLabel);

            // Every pair lives in the summary foldout; it opens by itself only when something
            // needs confirmation, and can be opened to adjust any pair by hand
            _slotMappingFoldout = new Foldout { value = false };
            _slotMappingFoldout.AddToClassList("slot-mapping-summary");
            _slotMappingFoldout.style.display = DisplayStyle.None;
            // Nested foldouts bubble their ChangeEvent<bool> up here, so only react to our own
            _slotMappingFoldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != _slotMappingFoldout) return;
                _slotMappingSummaryFoldout.Remember(evt.newValue, _slotMappingSummaryWarning);
            });
            _slotMappingSection.Add(_slotMappingFoldout);

            _slotMappingContainer = new VisualElement();
            _slotMappingContainer.AddToClassList("slot-mapping-container");
            _slotMappingFoldout.Add(_slotMappingContainer);

            container.Add(_slotMappingSection);
        }

        private void RefreshSlotMappingUI()
        {
            if (_slotMappingSection == null) return;
            _slotMappingLabel.tooltip = Localization.S("batch.slotMapping.help");
            _slotMappingContainer.Clear();

            var states = _slotMappings.Values
                .Where(s => s.entries.Count > 0)
                .OrderBy(s => s.order)
                .ToList();

            if (states.Count == 0)
            {
                _slotMappingEmptyLabel.style.display = DisplayStyle.Flex;
                _slotMappingFoldout.style.display = DisplayStyle.None;
                return;
            }

            _slotMappingEmptyLabel.style.display = DisplayStyle.None;
            _slotMappingFoldout.style.display = DisplayStyle.Flex;

            int pending = states.Count(s => s.status == SlotMappingStatus.Pending);
            bool anyDetected = states.Any(s => s.status != SlotMappingStatus.NoDifference);
            bool warning = pending > 0;
            _slotMappingSummaryWarning = warning;
            _slotMappingFoldout.text = warning
                ? WithWarningIcon(Localization.S("batch.slotMapping.pendingSummary", pending), true)
                : Localization.S(anyDetected ? "batch.slotMapping.allResolved" : "batch.slotMapping.noDifference", states.Count);
            _slotMappingFoldout.SetValueWithoutNotify(_slotMappingSummaryFoldout.Resolve(warning, warning));
            _slotMappingFoldout.EnableInClassList("slot-mapping-summary--warning", warning);

            foreach (var state in states)
            {
                _slotMappingContainer.Add(CreateSlotMappingFoldout(state));
            }

            RemoveLastChildBottomBorder(_slotMappingContainer);
        }

        private VisualElement CreateSlotMappingFoldout(SlotMappingState state)
        {
            bool warning = state.status == SlotMappingStatus.Pending;
            var foldout = new Foldout
            {
                text = WithWarningIcon(Localization.S("batch.slotMapping.title",
                    state.sourceRenderer != null ? state.sourceRenderer.name : "?",
                    state.key.targetRenderer != null ? state.key.targetRenderer.name : "?",
                    Localization.S(GetSlotMappingStatusKey(state.status)),
                    state.entries.Count), warning),
                value = state.foldout.Resolve(warning, warning)
            };
            foldout.AddToClassList("slot-mapping-foldout");
            if (warning)
                foldout.AddToClassList("slot-mapping-foldout--warning");
            foldout.tooltip = $"{GetRendererPath(state.sourceRenderer)} {EditorUIUtility.Arrow} {GetRendererPath(state.key.targetRenderer)}";

            // Tables are built on first expand: avatars can have many Renderer pairs
            bool built = false;
            void EnsureBuilt()
            {
                if (built) return;
                built = true;
                BuildSlotMappingContent(foldout, state);
            }

            if (foldout.value) EnsureBuilt();
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != foldout) return;
                state.foldout.Remember(evt.newValue, warning);
                if (evt.newValue) EnsureBuilt();
            });

            return foldout;
        }

        private void BuildSlotMappingContent(Foldout foldout, SlotMappingState state)
        {
            if (state.status == SlotMappingStatus.Pending)
            {
                var info = new Label(Localization.S("batch.slotMapping.pendingInfo"));
                info.AddToClassList("slot-mapping-info");
                foldout.Add(info);
            }

            var header = new VisualElement();
            header.AddToClassList("slot-mapping-row");
            header.AddToClassList("slot-mapping-header");
            var targetHeader = new Label(Localization.S("batch.slotMapping.targetColumn"));
            targetHeader.AddToClassList("slot-mapping-target-label");
            header.Add(targetHeader);
            var sourceHeader = new Label(Localization.S("batch.slotMapping.sourceColumn"));
            sourceHeader.AddToClassList("slot-mapping-source-header");
            header.Add(sourceHeader);
            foldout.Add(header);

            var targetMaterials = state.key.targetRenderer != null
                ? state.key.targetRenderer.sharedMaterials
                : new Material[0];
            var referenceMaterials = SlotMappingAnalyzer.GetReferenceMaterials(state.sourceRenderer);
            int sourceCount = state.SourceSlotCount;

            var sourceChoices = new List<int> { -1 };
            var sourceLabels = new string[sourceCount];
            for (int i = 0; i < sourceCount; i++)
            {
                var material = i < referenceMaterials.Length ? referenceMaterials[i] : null;
                sourceLabels[i] = $"{i}: {(material != null ? material.name : "None")}";
                sourceChoices.Add(i);
            }

            string FormatSource(int index) => index >= 0 && index < sourceLabels.Length
                ? sourceLabels[index]
                : Localization.S("batch.slotMapping.keepBase");

            var displayed = state.DisplayedMapping;
            for (int j = 0; j < targetMaterials.Length; j++)
            {
                int targetIndex = j;
                int sourceIndex = j < displayed.Length && displayed[j] < sourceCount ? displayed[j] : -1;

                var row = new VisualElement();
                row.AddToClassList("slot-mapping-row");

                var targetLabel = new Label($"[{j}] {(targetMaterials[j] != null ? targetMaterials[j].name : "None")}");
                targetLabel.AddToClassList("slot-mapping-target-label");
                row.Add(targetLabel);

                var arrow = new Label(EditorUIUtility.LeftArrow);
                arrow.AddToClassList("match-arrow");
                row.Add(arrow);

                var dropdown = EditorUIUtility.CreateIntPopupField(sourceChoices, sourceIndex, FormatSource,
                    i => EditorUIUtility.ToMenuItemText(FormatSource(i)));
                dropdown.AddToClassList("slot-mapping-dropdown");
                dropdown.RegisterValueChangedCallback(evt => SetMappedSourceSlot(state, targetIndex, evt.newValue));
                row.Add(dropdown);

                // Same-mesh pairs are never analyzed, so "no evidence" marks would only mislead
                row.Add(CreateEvidenceLabel(sourceIndex < 0 || state.suggestion.isSameMesh
                    ? (SlotEvidence?)null
                    : state.suggestion.GetEvidence(sourceIndex, targetIndex)));

                foldout.Add(row);
            }

            var unused = Enumerable.Range(0, sourceCount).Where(i => !displayed.Contains(i)).ToList();
            if (unused.Count > 0)
            {
                var unusedLabel = new Label(Localization.S("batch.slotMapping.unusedSources",
                    string.Join(", ", unused.Select(i => sourceLabels[i]))));
                unusedLabel.AddToClassList("slot-mapping-info");
                foldout.Add(unusedLabel);
            }

            AddSlotMappingButtons(foldout, state);
        }

        private static Label CreateEvidenceLabel(SlotEvidence? evidence)
        {
            var label = new Label();
            label.AddToClassList("slot-mapping-evidence");
            switch (evidence)
            {
                case null:
                    break;
                case SlotEvidence.SameAsset:
                    label.text = EditorUIUtility.Check;
                    label.tooltip = Localization.S("batch.slotMapping.evidence.sameAsset");
                    break;
                case SlotEvidence.SameName:
                case SlotEvidence.SimilarName:
                    label.text = EditorUIUtility.Approx;
                    label.tooltip = Localization.S("batch.slotMapping.evidence.name");
                    break;
                default:
                    label.text = "?";
                    label.tooltip = Localization.S("batch.slotMapping.evidence.none");
                    break;
            }
            return label;
        }

        private void AddSlotMappingButtons(Foldout foldout, SlotMappingState state)
        {
            var row = new VisualElement();
            row.AddToClassList("slot-mapping-buttons");

            void AddButton(string key, string tooltipKey, System.Action action)
            {
                var button = new Button(action)
                {
                    text = Localization.S(key),
                    tooltip = Localization.S(tooltipKey)
                };
                button.AddToClassList("slot-mapping-button");
                row.Add(button);
            }

            switch (state.status)
            {
                case SlotMappingStatus.Pending:
                    AddButton("batch.slotMapping.apply", "batch.slotMapping.apply.tooltip", () => ApplySlotMappingSuggestion(state));
                    AddButton("batch.slotMapping.keepIndex", "batch.slotMapping.keepIndex.tooltip", () => KeepSlotIndexOrder(state));
                    break;
                case SlotMappingStatus.Dismissed:
                    if (state.suggestion.differsFromIndexOrder)
                        AddButton("batch.slotMapping.apply", "batch.slotMapping.apply.tooltip", () => ApplySlotMappingSuggestion(state));
                    break;
                case SlotMappingStatus.Applied:
                case SlotMappingStatus.Manual:
                    AddButton("batch.slotMapping.resetIndex", "batch.slotMapping.resetIndex.tooltip", () => KeepSlotIndexOrder(state));
                    break;
            }

            if (row.childCount > 0) foldout.Add(row);
        }

        private static string GetSlotMappingStatusKey(SlotMappingStatus status)
        {
            switch (status)
            {
                case SlotMappingStatus.Pending: return "batch.slotMapping.status.pending";
                case SlotMappingStatus.Applied: return "batch.slotMapping.status.applied";
                case SlotMappingStatus.Dismissed: return "batch.slotMapping.status.dismissed";
                case SlotMappingStatus.Manual: return "batch.slotMapping.status.manual";
                default: return "batch.slotMapping.status.noDifference";
            }
        }

        private static string GetRendererPath(Renderer renderer)
        {
            if (renderer == null) return "?";
            string path = PrefabScanner.GetRelativePathFromRoot(renderer.transform, renderer.transform.root);
            return string.IsNullOrEmpty(path) ? renderer.name : path;
        }
    }
}
