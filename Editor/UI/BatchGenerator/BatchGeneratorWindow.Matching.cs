using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace Kanameliser.ColorVariantGenerator
{
    internal partial class BatchGeneratorWindow
    {
        /// <summary>Dropdown value meaning "no target slot".</summary>
        private const int UnmatchedChoice = -1;

        // Target slot dropdown model: indices into _newBaseSlots (plus UnmatchedChoice).
        // Indices rather than display strings keep same-named Renderers distinguishable.
        private readonly List<int> _targetSlotChoices = new List<int> { UnmatchedChoice };
        private string[] _targetSlotLabels = Array.Empty<string>();

        private Label _matchAlert;
        private Label _matchSectionLabel;
        private FoldoutMemory _summaryFoldout;
        private bool _summaryHasWarning;

        // ────────────────────────────────────────────────
        // Matching
        // ────────────────────────────────────────────────

        /// <summary>
        /// Re-scans all variant entries, compares each against the new base prefab using the
        /// active slot mappings, re-applies manual decisions, and rebuilds the aggregated match
        /// results list, the UI and the preview.
        /// </summary>
        private void RunAllMatching()
        {
            // A rejected assignment is reported until the next change
            HideWarningBox(_matchAlert);
            _allMatchResults.Clear();
            BeginSlotMappingCollection();

            // New pairs found below start as Pending or NoDifference, never active,
            // so the mappings can be collected once up front
            var activeMappings = GetActiveSlotMappings();
            var pairs = new List<RendererPair>();

            foreach (var entry in _variantEntries)
            {
                entry.matchResults = null;
                if (entry.variantPrefab == null || _newBasePrefab == null) continue;

                var sourceSlots = PrefabScanner.ScanRenderers(entry.variantPrefab);
                pairs.Clear();
                entry.matchResults = RendererMatcher.CompareRenderers(sourceSlots, _newBaseSlots, activeMappings, pairs);
                RegisterRendererPairs(entry, pairs);
                entry.decisions.Apply(entry.matchResults, _newBaseSlots);
                _allMatchResults.AddRange(entry.matchResults);
            }

            RefreshSlotMappingUI();
            RefreshMatchResultsUI();
            UpdateVariantOverrideLabels();
            UpdateOutputPreview();
            UpdatePreview();
        }

        private void OnMatchDecisionChanged()
        {
            RunAllMatching();
            UpdateGenerateButtonState();
        }

        /// <summary>
        /// Rebuilds the target slot dropdown labels for the current base prefab. Slots whose
        /// display name collides with another slot fall back to the full hierarchy path.
        /// </summary>
        private void RebuildTargetSlotChoices()
        {
            _targetSlotChoices.Clear();
            _targetSlotChoices.Add(UnmatchedChoice);

            var displayNameCounts = _newBaseSlots
                .GroupBy(s => s.identifier.DisplayName)
                .ToDictionary(g => g.Key, g => g.Count());

            _targetSlotLabels = new string[_newBaseSlots.Count];
            for (int i = 0; i < _newBaseSlots.Count; i++)
            {
                var slot = _newBaseSlots[i];
                var id = slot.identifier;
                string name = displayNameCounts[id.DisplayName] > 1 && !string.IsNullOrEmpty(id.rendererPath)
                    ? $"{id.rendererPath}/{id.slotIndex}"
                    : id.DisplayName;
                _targetSlotLabels[i] = $"{name} [{slot.baseMaterial?.name ?? "None"}]";
                _targetSlotChoices.Add(i);
            }
        }

        private string FormatTargetSlotChoice(int index)
        {
            if (index >= 0 && index < _targetSlotLabels.Length) return _targetSlotLabels[index];
            return Localization.S("batch.matching.unmatchedChoice");
        }

        /// <summary>Prefixes a foldout title with the warning icon when it needs attention.</summary>
        private static string WithWarningIcon(string text, bool warning) =>
            warning ? $"{EditorUIUtility.Warning} {text}" : text;

        private void UpdateVariantOverrideLabels()
        {
            for (int i = 0; i < _variantEntries.Count && i < _variantListContainer.childCount; i++)
            {
                var entry = _variantEntries[i];
                var row = _variantListContainer[i];
                var overrideLabel = row.Q<Label>(className: "variant-override-label");
                if (overrideLabel == null) continue;

                if (entry.matchResults != null && entry.matchResults.Count > 0)
                {
                    int count = entry.matchResults.Count(IsAppliedOverride);
                    overrideLabel.text = Localization.S("batch.variantList.overrides", count);
                    overrideLabel.tooltip = Localization.S("batch.variantList.overridesTooltip", count);
                }
                else
                {
                    overrideLabel.text = "";
                    overrideLabel.tooltip = "";
                }
            }
        }

        // ────────────────────────────────────────────────
        // Section: Matching Results
        //
        // UI structure:
        //   "Matching Results" (fixed label)
        //   "No matching results yet..." (empty label, shown when no results)
        //   ▶ "N/M variants fully matched" (summary foldout, hidden when no results, auto-expand when unmatched)
        //     ▶ "{variantName} (N/M matched)" (per-variant foldout)
        //       "N manual change(s) [Reset]" (only when the variant has manual decisions)
        //       ⚠ Unmatched (N) + unmatched rows (if any)
        //       ▶ Matched (N) sub-foldout (only when mixed; all-matched shows rows directly)
        //       ▶ Excluded (N) sub-foldout (only when rows were excluded)
        //
        // Foldout states are remembered across rebuilds (see FoldoutMemory).
        // ────────────────────────────────────────────────

        private void CreateMatchResultsSection(VisualElement container)
        {
            var section = new VisualElement();
            section.AddToClassList("section-container");
            section.AddToClassList("match-results-section");

            // The label's tooltip says what this section shows, and that it can be adjusted per variant
            _matchSectionLabel = new Label("batch.matching")
            {
                tooltip = Localization.S("batch.matching.help")
            };
            _matchSectionLabel.AddToClassList("section-label");
            _matchSectionLabel.AddToClassList("ndmf-tr");
            section.Add(_matchSectionLabel);

            _matchAlert = CreateWarningBox();
            section.Add(_matchAlert);

            _matchEmptyLabel = new Label("batch.matching.empty");
            _matchEmptyLabel.AddToClassList("match-empty-label");
            _matchEmptyLabel.AddToClassList("ndmf-tr");
            section.Add(_matchEmptyLabel);

            _matchResultsFoldout = new Foldout { value = false };
            _matchResultsFoldout.AddToClassList("match-results-foldout");
            _matchResultsFoldout.style.display = DisplayStyle.None;
            // Nested foldouts bubble their ChangeEvent<bool> up here, so only react to our own
            _matchResultsFoldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != _matchResultsFoldout) return;
                _summaryFoldout.Remember(evt.newValue, _summaryHasWarning);
            });
            section.Add(_matchResultsFoldout);

            _matchResultsContainer = new VisualElement();
            _matchResultsContainer.AddToClassList("match-results-container");
            _matchResultsFoldout.Add(_matchResultsContainer);

            container.Add(section);
        }

        private void RefreshMatchResultsUI()
        {
            _matchSectionLabel.tooltip = Localization.S("batch.matching.help");
            RefreshWarningBox(_matchAlert);
            _matchResultsContainer.Clear();

            // Keep variants whose rows were all excluded, so the exclusions can still be restored
            var variantsWithResults = _variantEntries
                .Where(e => e.matchResults != null && (e.matchResults.Count > 0 || e.decisions.Count > 0))
                .ToList();

            if (variantsWithResults.Count == 0)
            {
                _matchEmptyLabel.style.display = DisplayStyle.Flex;
                _matchResultsFoldout.style.display = DisplayStyle.None;
                _matchResultsFoldout.RemoveFromClassList("match-summary-warning");
                return;
            }

            _matchEmptyLabel.style.display = DisplayStyle.None;
            _matchResultsFoldout.style.display = DisplayStyle.Flex;

            int totalVariants = variantsWithResults.Count;
            int fullyMatchedVariants = variantsWithResults.Count(e =>
                e.matchResults.All(r => r.targetSlot != null));

            bool hasUnmatched = fullyMatchedVariants < totalVariants;
            _summaryHasWarning = hasUnmatched;
            _matchResultsFoldout.text = WithWarningIcon(
                Localization.S("batch.matching.summary", fullyMatchedVariants, totalVariants), hasUnmatched);
            _matchResultsFoldout.SetValueWithoutNotify(_summaryFoldout.Resolve(hasUnmatched, hasUnmatched));
            if (hasUnmatched)
                _matchResultsFoldout.AddToClassList("match-summary-warning");
            else
                _matchResultsFoldout.RemoveFromClassList("match-summary-warning");

            foreach (var entry in variantsWithResults)
            {
                var group = CreateVariantMatchGroup(entry);
                _matchResultsContainer.Add(group);
            }

            RemoveLastChildBottomBorder(_matchResultsContainer);
        }

        private VisualElement CreateVariantMatchGroup(VariantEntry entry)
        {
            int matched = entry.matchResults.Count(r => r.targetSlot != null);
            int total = entry.matchResults.Count;
            bool isFullyMatched = matched == total;
            string variantName = entry.EffectiveVariantName;
            if (string.IsNullOrEmpty(variantName)) variantName = Localization.S("batch.matching.unnamed");

            // Auto-expand foldout when there are unmatched items to draw attention
            bool warning = !isFullyMatched;
            var foldout = new Foldout
            {
                text = WithWarningIcon(Localization.S("batch.matching.variantSummary", variantName, matched, total), warning),
                value = entry.groupFoldout.Resolve(warning, warning)
            };
            foldout.AddToClassList("variant-match-foldout");
            if (warning)
                foldout.AddToClassList("variant-match-foldout--warning");
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != foldout) return;
                entry.groupFoldout.Remember(evt.newValue, warning);
            });

            AddManualChangesRow(foldout, entry);
            AddUnmatchedSection(foldout, entry);
            AddMatchedSection(foldout, entry, isFullyMatched);
            AddExcludedSection(foldout, entry);
            RemoveTrailingRowBorder(foldout);

            return foldout;
        }

        /// <summary>
        /// Drops the bottom border of the last match row in a variant group, following nested
        /// sub-foldouts (Matched / Excluded), so it does not double up with the group's separator.
        /// </summary>
        private static void RemoveTrailingRowBorder(Foldout foldout)
        {
            var content = foldout.contentContainer;
            while (content.childCount > 0)
            {
                var last = content[content.childCount - 1];
                if (last is Foldout nested)
                {
                    content = nested.contentContainer;
                    continue;
                }

                if (last.ClassListContains("match-row"))
                    last.style.borderBottomWidth = 0;
                return;
            }
        }

        private void AddManualChangesRow(Foldout foldout, VariantEntry entry)
        {
            if (entry.decisions.Count == 0) return;

            var row = new VisualElement();
            row.AddToClassList("manual-changes-row");

            var label = new Label(Localization.S("batch.matching.manualChanges", entry.decisions.Count));
            label.AddToClassList("manual-changes-label");
            row.Add(label);

            var resetBtn = new Button(() =>
            {
                entry.decisions.Clear();
                OnMatchDecisionChanged();
            })
            {
                text = Localization.S("batch.matching.resetManual"),
                tooltip = Localization.S("batch.matching.resetManualTooltip")
            };
            resetBtn.AddToClassList("match-row-button");
            row.Add(resetBtn);

            foldout.Add(row);
        }

        private void AddUnmatchedSection(Foldout foldout, VariantEntry entry)
        {
            var unmatchedResults = entry.matchResults.Where(r => r.targetSlot == null).ToList();
            if (unmatchedResults.Count == 0) return;

            var unmatchedHeader = new Label($"{EditorUIUtility.Warning} {Localization.S("batch.matching.unmatched", unmatchedResults.Count)}");
            unmatchedHeader.AddToClassList("unmatched-header");
            foldout.Add(unmatchedHeader);

            foreach (var result in unmatchedResults)
            {
                foldout.Add(CreateUnmatchedRow(entry, result));
            }
        }

        private void AddMatchedSection(Foldout foldout, VariantEntry entry, bool isFullyMatched)
        {
            var matchedResults = entry.matchResults.Where(r => r.targetSlot != null).ToList();
            if (matchedResults.Count == 0) return;

            if (isFullyMatched)
            {
                // All matched — show rows directly without sub-foldout
                foreach (var result in matchedResults)
                {
                    foldout.Add(CreateMatchedRow(entry, result));
                }
            }
            else
            {
                // Mixed — wrap matched items in a collapsed sub-foldout
                var matchedFoldout = new Foldout
                {
                    text = Localization.S("batch.matching.matched", matchedResults.Count),
                    value = entry.matchedFoldout.Resolve(false, false)
                };
                matchedFoldout.AddToClassList("matched-foldout");
                matchedFoldout.RegisterValueChangedCallback(evt =>
                {
                    if (evt.target != matchedFoldout) return;
                    entry.matchedFoldout.Remember(evt.newValue, false);
                });

                foreach (var result in matchedResults)
                {
                    matchedFoldout.Add(CreateMatchedRow(entry, result));
                }

                foldout.Add(matchedFoldout);
            }
        }

        private void AddExcludedSection(Foldout foldout, VariantEntry entry)
        {
            var excluded = entry.decisions.Excluded.ToList();
            if (excluded.Count == 0) return;

            var excludedFoldout = new Foldout
            {
                text = Localization.S("batch.matching.excluded", excluded.Count),
                value = entry.excludedFoldout.Resolve(false, false)
            };
            excludedFoldout.AddToClassList("excluded-foldout");
            excludedFoldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != excludedFoldout) return;
                entry.excludedFoldout.Remember(evt.newValue, false);
            });

            foreach (var decision in excluded)
            {
                excludedFoldout.Add(CreateExcludedRow(entry, decision));
            }

            foldout.Add(excludedFoldout);
        }

        private VisualElement CreateUnmatchedRow(VariantEntry entry, RendererMatchResult result)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            row.AddToClassList("match-row-unmatched");

            // Source info
            var sourceLabel = new Label($"{result.sourceSlot.DisplayName} ({result.overrideMaterial?.name ?? "?"})");
            sourceLabel.AddToClassList("match-source-label");
            row.Add(sourceLabel);

            var arrow = new Label(EditorUIUtility.Arrow);
            arrow.AddToClassList("match-arrow");
            row.Add(arrow);

            // Dropdown to manually assign a target slot from the new base prefab
            row.Add(CreateTargetSlotDropdown(entry, result));
            row.Add(CreateExcludeButton(entry, result));

            return row;
        }

        private VisualElement CreateMatchedRow(VariantEntry entry, RendererMatchResult result)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            row.AddToClassList("match-row-matched");

            var sourceLabel = new Label(result.sourceSlot.DisplayName);
            sourceLabel.AddToClassList("match-source-label");
            row.Add(sourceLabel);

            var arrow = new Label(EditorUIUtility.Arrow);
            arrow.AddToClassList("match-arrow");
            row.Add(arrow);

            // Matched rows stay editable so wrong automatic matches (e.g. a P5 similar name) can be fixed.
            // Rows from a slot mapping are edited in the Slot Mapping section instead.
            var dropdown = CreateTargetSlotDropdown(entry, result);
            if (result.isFromSlotMapping)
            {
                dropdown.SetEnabled(false);
                dropdown.tooltip = Localization.S("batch.matching.mappedTooltip");
            }
            row.Add(dropdown);

            // Show material change and match priority (P1=exact path, P2=depth+name, P3=name, P4=case-insensitive, P5=similar name)
            string baseName = result.targetBaseMaterial?.name ?? "?";
            string overrideName = result.overrideMaterial?.name ?? "?";
            string priority = result.matchPriority > 0
                ? $"P{result.matchPriority}"
                : Localization.S("batch.matching.manual");
            if (result.isSlotRemapped)
                priority += $" {EditorUIUtility.SwapArrows}";
            var materialLabel = new Label($"[{baseName} {EditorUIUtility.Arrow} {overrideName}] ({priority})");
            materialLabel.AddToClassList("match-priority-label");
            if (result.isSlotRemapped)
                materialLabel.tooltip = Localization.S("batch.matching.remappedTooltip");
            row.Add(materialLabel);

            row.Add(CreateExcludeButton(entry, result));

            return row;
        }

        private VisualElement CreateExcludedRow(VariantEntry entry, MatchDecision decision)
        {
            var row = new VisualElement();
            row.AddToClassList("match-row");
            row.AddToClassList("match-row-excluded");

            string target = decision.anchorTargetSlot != null
                ? $" {EditorUIUtility.Arrow} {decision.anchorTargetSlot.DisplayName}"
                : "";
            var sourceLabel = new Label($"{decision.sourceSlot.DisplayName}{target} ({decision.overrideMaterial?.name ?? "?"})");
            sourceLabel.AddToClassList("match-source-label");
            row.Add(sourceLabel);

            var restoreBtn = new Button(() =>
            {
                entry.decisions.Remove(decision);
                OnMatchDecisionChanged();
            })
            {
                text = Localization.S("batch.matching.restore"),
                tooltip = Localization.S("batch.matching.restoreTooltip")
            };
            restoreBtn.AddToClassList("match-row-button");
            row.Add(restoreBtn);

            return row;
        }

        private PopupField<int> CreateTargetSlotDropdown(VariantEntry entry, RendererMatchResult result)
        {
            int currentIndex = result.targetSlot != null
                ? _newBaseSlots.FindIndex(s => s.identifier.Equals(result.targetSlot))
                : UnmatchedChoice;

            var dropdown = EditorUIUtility.CreateIntPopupField(
                _targetSlotChoices, currentIndex, FormatTargetSlotChoice,
                i => EditorUIUtility.ToMenuItemText(FormatTargetSlotChoice(i)));
            dropdown.AddToClassList("match-target-dropdown");

            var sourceSlot = result.sourceSlot;
            dropdown.RegisterValueChangedCallback(evt =>
            {
                // A slot filled by a slot mapping belongs to the mapping; taking it from here
                // would silently drop the mapped override
                if (evt.newValue != UnmatchedChoice &&
                    MatchDecisionSet.IsFilledBySlotMapping(entry.matchResults, _newBaseSlots[evt.newValue].identifier))
                {
                    dropdown.SetValueWithoutNotify(evt.previousValue);
                    ShowWarningBox(_matchAlert, "batch.matching.slotOwnedByMapping");
                    return;
                }

                entry.decisions.Set(evt.newValue == UnmatchedChoice
                    ? new MatchDecision { sourceSlot = sourceSlot, kind = MatchDecisionKind.Unassign }
                    : new MatchDecision
                    {
                        sourceSlot = sourceSlot,
                        kind = MatchDecisionKind.Assign,
                        targetSlot = _newBaseSlots[evt.newValue].identifier
                    });
                OnMatchDecisionChanged();
            });

            return dropdown;
        }

        private Button CreateExcludeButton(VariantEntry entry, RendererMatchResult result)
        {
            var excludeBtn = new Button(() =>
            {
                entry.decisions.Set(new MatchDecision
                {
                    sourceSlot = result.sourceSlot,
                    kind = MatchDecisionKind.Exclude,
                    anchorTargetSlot = result.isFromSlotMapping ? result.targetSlot : null,
                    overrideMaterial = result.overrideMaterial
                });
                OnMatchDecisionChanged();
            })
            {
                text = Localization.S("batch.matching.exclude"),
                tooltip = Localization.S("batch.matching.excludeTooltip")
            };
            excludeBtn.AddToClassList("match-row-button");
            return excludeBtn;
        }
    }
}
