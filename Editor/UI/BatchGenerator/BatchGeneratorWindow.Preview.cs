using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Kanameliser.ColorVariantGenerator
{
    internal partial class BatchGeneratorWindow
    {
        // ────────────────────────────────────────────────
        // Section: Preview (below the variant list, NDMF only)
        //
        // UI structure:
        //   ▶ "Preview" (foldout, closed by default — the preview runs only while it is open)
        //     Target [ObjectField][▼]   ← scene instance of the base Prefab (or of a Variant of it)
        //     hint (until a valid target is set)
        //     [Base / {variant} (i/N) ▼] [◀][▶]   ← starts at the first variant
        //
        // The target shows the materials the generated Variant would have. The previewed row in
        // the variant list is highlighted. The preview is recomputed on every re-match and cleared
        // when the section closes, the target becomes invalid, or the window closes.
        // ────────────────────────────────────────────────

        private Foldout _previewFoldout;
        private Label _previewTargetLabel;
        private ObjectField _previewTargetField;
        private Button _previewPickButton;
        private Label _previewAlert;
        private Label _previewHintLabel;
        private Label _previewHiddenBox;
        private VisualElement _previewNavigationRow;
        private Button _previewPrevButton;
        private Button _previewNextButton;
        private VisualElement _previewDropdownSlot;

        private GameObject _previewTarget;

        /// <summary>True when the preview is active but none of the target's Renderers is visible.</summary>
        private bool _previewTargetHidden;

        /// <summary>Variant chosen for the preview; see <see cref="GetPreviewSelection"/>.</summary>
        private VariantEntry _previewEntry;

        /// <summary>True when the user explicitly chose the base (no recolor) instead of a variant.</summary>
        private bool _previewBaseSelected;

        // Snapshot behind the variant dropdown: choice 0 is the base, choice i is entry i - 1
        private List<VariantEntry> _previewChoiceEntries = new List<VariantEntry>();

        private void CreatePreviewSection(VisualElement container)
        {
            if (!BatchPreview.IsAvailable) return;

            _previewFoldout = new Foldout { value = false };
            _previewFoldout.AddToClassList("preview-foldout");
            // Nested elements bubble ChangeEvent<bool> up here, so only react to our own
            _previewFoldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != _previewFoldout) return;
                if (!evt.newValue) HideWarningBox(_previewAlert);
                UpdatePreview();
            });

            var targetRow = new VisualElement();
            targetRow.AddToClassList("output-row");

            _previewTargetLabel = new Label();
            _previewTargetLabel.AddToClassList("output-label");
            targetRow.Add(_previewTargetLabel);

            var fieldContainer = new VisualElement();
            fieldContainer.AddToClassList("preview-target-container");

            _previewTargetField = new ObjectField
            {
                objectType = typeof(GameObject),
                allowSceneObjects = true
            };
            _previewTargetField.AddToClassList("preview-target-field");
            _previewTargetField.RegisterValueChangedCallback(evt =>
                OnPreviewTargetChanged(evt.newValue as GameObject, evt.previousValue));
            RejectInvalidPreviewTargetDrops(_previewTargetField);
            fieldContainer.Add(_previewTargetField);

            // Attached to the field like Modular Avatar's material selector: Unity's own popup arrow
            _previewPickButton = new Button(OnPreviewPickClicked);
            _previewPickButton.AddToClassList("preview-pick-button");
            var arrow = new VisualElement();
            arrow.AddToClassList("unity-base-popup-field__arrow");
            _previewPickButton.Add(arrow);
            fieldContainer.Add(_previewPickButton);

            targetRow.Add(fieldContainer);
            _previewFoldout.Add(targetRow);

            _previewAlert = CreateWarningBox();
            _previewAlert.AddToClassList("preview-message");
            _previewFoldout.Add(_previewAlert);

            _previewHintLabel = new Label();
            _previewHintLabel.AddToClassList("preview-hint");
            _previewFoldout.Add(_previewHintLabel);

            // State rather than rejected input: shown for as long as the target is hidden
            _previewHiddenBox = CreateWarningBox();
            _previewHiddenBox.AddToClassList("preview-message");
            _previewFoldout.Add(_previewHiddenBox);

            _previewNavigationRow = new VisualElement();
            _previewNavigationRow.AddToClassList("preview-navigation-row");

            _previewDropdownSlot = new VisualElement();
            _previewDropdownSlot.AddToClassList("preview-dropdown-slot");
            _previewNavigationRow.Add(_previewDropdownSlot);

            // Small icon buttons, like Modular Avatar's quick swap arrows. Both sit to the right of
            // the dropdown, so stepping back and forth does not need the pointer to travel across it
            _previewPrevButton = new Button(() => StepPreview(-1));
            _previewPrevButton.AddToClassList("preview-step-button");
            _previewPrevButton.AddToClassList("preview-step-button--prev");
            _previewNavigationRow.Add(_previewPrevButton);

            _previewNextButton = new Button(() => StepPreview(1));
            _previewNextButton.AddToClassList("preview-step-button");
            _previewNextButton.AddToClassList("preview-step-button--next");
            _previewNavigationRow.Add(_previewNextButton);

            _previewFoldout.Add(_previewNavigationRow);
            container.Add(_previewFoldout);

            RefreshPreviewSection();
        }

        // ────────────────────────────────────────────────
        // Target
        // ────────────────────────────────────────────────

        /// <summary>
        /// Makes the field refuse drags of anything but a valid target, the way the variant fields
        /// refuse non-Prefabs: the cursor shows the drop is not allowed and nothing is assigned.
        /// Runs in the trickle-down phase so the ObjectField's own drag handling never sees them.
        /// </summary>
        private void RejectInvalidPreviewTargetDrops(ObjectField field)
        {
            field.RegisterCallback<DragUpdatedEvent>(evt =>
            {
                if (IsDraggingValidPreviewTarget()) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                evt.PreventDefault();
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);

            field.RegisterCallback<DragPerformEvent>(evt =>
            {
                if (IsDraggingValidPreviewTarget()) return;
                evt.PreventDefault();
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);
        }

        private bool IsDraggingValidPreviewTarget()
        {
            var dragged = DragAndDrop.objectReferences.OfType<GameObject>().FirstOrDefault();
            return dragged != null && IsValidPreviewTarget(dragged);
        }

        private void OnPreviewTargetChanged(GameObject target, Object previous)
        {
            // Drops are filtered already, but the ObjectField's own picker (⊙) can still select
            // anything; reject it, since an invalid target would silently show nothing
            if (target != null && !IsValidPreviewTarget(target))
            {
                _previewTargetField.SetValueWithoutNotify(previous);
                ShowWarningBox(_previewAlert, _newBasePrefab == null ? "batch.preview.noBase" : "batch.preview.invalidTarget");
                return;
            }

            HideWarningBox(_previewAlert);
            _previewTarget = target;
            UpdatePreview();
        }

        private void OnPreviewPickClicked()
        {
            if (_newBasePrefab == null)
            {
                ShowWarningBox(_previewAlert, "batch.preview.noBase");
                return;
            }

            var candidates = FindPreviewTargetCandidates();
            if (candidates.Count == 0)
            {
                ShowWarningBox(_previewAlert, "batch.preview.noInstances");
                return;
            }

            HideWarningBox(_previewAlert);
            SceneInstancePickerWindow.Show(_previewTargetField.worldBound, candidates,
                picked => _previewTargetField.value = picked);
        }

        /// <summary>
        /// True when <paramref name="target"/> is the root of a scene instance of the base Prefab or
        /// of a Prefab derived from it (e.g. an earlier generated Variant). Instances nested in
        /// another Prefab, such as an avatar, qualify. Uses the nearest-root path comparison the
        /// rest of the package uses, so Nested Prefab roots are accepted.
        /// </summary>
        private bool IsValidPreviewTarget(GameObject target)
        {
            if (target == null || _newBasePrefab == null) return false;
            if (EditorUtility.IsPersistent(target)) return false;
            if (PrefabUtility.GetNearestPrefabInstanceRoot(target) != target) return false;

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(
                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target));
            return asset != null &&
                   PrefabVariantGenerator.IsPrefabOrAncestorPath(asset, AssetDatabase.GetAssetPath(_newBasePrefab));
        }

        private List<GameObject> FindPreviewTargetCandidates()
        {
            var candidates = new List<GameObject>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;

                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (IsValidPreviewTarget(transform.gameObject))
                            candidates.Add(transform.gameObject);
                    }
                }
            }
            return candidates;
        }

        /// <summary>
        /// Refreshes the section when the scene changes, so a deleted target (or a closed scene)
        /// does not leave the navigation showing, and the hidden-target warning follows the scene.
        /// Cheap: an unchanged preview is not republished.
        /// </summary>
        private void OnHierarchyChangedForPreview()
        {
            if (_previewFoldout == null || !_previewFoldout.value) return;
            UpdatePreview();
        }

        /// <summary>
        /// Follows a base Prefab change: a warning about the previous state (e.g. no base set yet)
        /// no longer applies, and the target is dropped when it is not an instance of the new base.
        /// </summary>
        private void OnBaseChangedForPreview()
        {
            HideWarningBox(_previewAlert);
            if (_previewTarget == null || IsValidPreviewTarget(_previewTarget)) return;
            _previewTarget = null;
            _previewTargetField?.SetValueWithoutNotify(null);
        }

        // ────────────────────────────────────────────────
        // Variant navigation
        // ────────────────────────────────────────────────

        private List<VariantEntry> GetPreviewableEntries() =>
            _variantEntries.Where(e => e.variantPrefab != null && e.matchResults != null).ToList();

        /// <summary>
        /// The variant to preview: null for the base. Until the user picks the base, the first
        /// variant is shown so setting a target shows a change right away; a removed variant also
        /// falls back to the first one.
        /// </summary>
        private VariantEntry GetPreviewSelection(List<VariantEntry> entries)
        {
            if (_previewBaseSelected) return null;
            if (_previewEntry != null && entries.Contains(_previewEntry)) return _previewEntry;
            return entries.Count > 0 ? entries[0] : null;
        }

        /// <summary>Selects choice <paramref name="index"/>: 0 is the base, i is entry i - 1.</summary>
        private void SelectPreviewChoice(List<VariantEntry> entries, int index)
        {
            _previewBaseSelected = index <= 0 || index > entries.Count;
            _previewEntry = _previewBaseSelected ? null : entries[index - 1];
            UpdatePreview();
        }

        private void StepPreview(int delta)
        {
            var entries = GetPreviewableEntries();
            int count = entries.Count + 1;
            var selection = GetPreviewSelection(entries);
            int current = selection != null ? entries.IndexOf(selection) + 1 : 0;
            SelectPreviewChoice(entries, ((current + delta) % count + count) % count);
        }

        /// <summary>Text shown in the dropdown field: the variant name with its position.</summary>
        private string FormatPreviewSelected(int index)
        {
            if (index <= 0 || index > _previewChoiceEntries.Count)
                return Localization.S("batch.preview.base");
            return Localization.S("batch.preview.variantOption",
                GetPreviewChoiceName(index), index, _previewChoiceEntries.Count);
        }

        /// <summary>
        /// Text of a dropdown menu item: the name only. The position "(1/2)" would contain '/',
        /// which the editor menu turns into submenus.
        /// </summary>
        private string FormatPreviewListItem(int index)
        {
            if (index <= 0 || index > _previewChoiceEntries.Count)
                return Localization.S("batch.preview.base");
            return EditorUIUtility.ToMenuItemText(GetPreviewChoiceName(index));
        }

        private string GetPreviewChoiceName(int index)
        {
            string name = _previewChoiceEntries[index - 1].EffectiveVariantName;
            return string.IsNullOrEmpty(name) ? Localization.S("batch.matching.unnamed") : name;
        }

        // ────────────────────────────────────────────────
        // Preview state
        // ────────────────────────────────────────────────

        /// <summary>
        /// Publishes the previewed variant's materials on the target, or clears the preview when the
        /// section is closed or there is no valid target.
        /// </summary>
        private void UpdatePreview()
        {
            var selection = GetPreviewSelection(GetPreviewableEntries());
            bool active = _previewFoldout != null && _previewFoldout.value && IsValidPreviewTarget(_previewTarget);
            var materials = active ? BuildPreviewMaterials(selection) : null;
            if (materials == null)
            {
                BatchPreview.Clear();
            }
            else
            {
                BatchPreview.Show(materials, _previewTarget);
            }

            // Not an error, so it is shown as a warning below the field for as long as it lasts
            _previewTargetHidden = materials != null &&
                                   BatchPreview.CountVisibleSceneTargets(materials, _previewTarget) == 0;

            RefreshPreviewSection();
            UpdateVariantPreviewHighlight(active ? selection : null);
        }

        /// <summary>
        /// Builds the full material array of every base Renderer as the generated Variant would have
        /// it: the base Prefab's materials with the variant's overrides applied (none for the base
        /// choice). Full arrays keep the preview faithful when the target already carries other
        /// material changes, e.g. an instance of an earlier generated Variant.
        /// </summary>
        private Dictionary<Renderer, Material[]> BuildPreviewMaterials(VariantEntry entry)
        {
            if (_newBasePrefab == null) return null;

            var materials = new Dictionary<Renderer, Material[]>();
            foreach (var slot in _newBaseSlots)
            {
                var renderer = slot.identifier.renderer;
                if (renderer == null || !RendererMatcher.IsMeshRenderer(renderer) || materials.ContainsKey(renderer))
                    continue;
                materials[renderer] = renderer.sharedMaterials;
            }

            if (entry?.matchResults == null) return materials;

            foreach (var result in entry.matchResults)
            {
                if (!IsAppliedOverride(result)) continue;
                var renderer = result.targetSlot.renderer;
                if (renderer == null || !materials.TryGetValue(renderer, out var slots)) continue;

                int index = result.targetSlot.slotIndex;
                if (index >= 0 && index < slots.Length)
                    slots[index] = result.overrideMaterial;
            }

            return materials;
        }

        private void RefreshPreviewSection()
        {
            if (_previewFoldout == null) return;

            bool hasTarget = IsValidPreviewTarget(_previewTarget);
            _previewHintLabel.text = Localization.S(_newBasePrefab == null ? "batch.preview.noBase" : "batch.preview.hint");
            _previewHintLabel.style.display = hasTarget ? DisplayStyle.None : DisplayStyle.Flex;

            _previewHiddenBox.text = Localization.S("batch.preview.targetHidden");
            _previewHiddenBox.style.display = hasTarget && _previewTargetHidden ? DisplayStyle.Flex : DisplayStyle.None;

            _previewNavigationRow.style.display = hasTarget ? DisplayStyle.Flex : DisplayStyle.None;
            _previewChoiceEntries = GetPreviewableEntries();
            bool canStep = _previewChoiceEntries.Count > 0;
            _previewPrevButton.SetEnabled(canStep);
            _previewNextButton.SetEnabled(canStep);

            // Rebuilt every time: the choices follow the variant list
            var entries = _previewChoiceEntries;
            var choices = Enumerable.Range(0, entries.Count + 1).ToList();
            var selection = GetPreviewSelection(entries);
            int current = selection != null ? entries.IndexOf(selection) + 1 : 0;
            var dropdown = EditorUIUtility.CreateIntPopupField(choices, current, FormatPreviewSelected, FormatPreviewListItem);
            dropdown.AddToClassList("preview-variant-dropdown");
            dropdown.RegisterValueChangedCallback(evt => SelectPreviewChoice(entries, evt.newValue));
            _previewDropdownSlot.Clear();
            _previewDropdownSlot.Add(dropdown);

            RefreshPreviewTexts();
        }

        /// <summary>Static texts of the preview section, also refreshed on language change.</summary>
        private void RefreshPreviewTexts()
        {
            if (_previewFoldout == null) return;

            _previewFoldout.text = Localization.S("batch.preview");
            RefreshWarningBox(_previewAlert);
            _previewTargetLabel.text = Localization.S("batch.preview.target");
            _previewTargetField.tooltip = Localization.S("batch.preview.target.tooltip");
            _previewPickButton.tooltip = Localization.S("batch.preview.pick.tooltip");
            _previewPrevButton.tooltip = Localization.S("batch.preview.prev.tooltip");
            _previewNextButton.tooltip = Localization.S("batch.preview.next.tooltip");
        }

        /// <summary>Highlights the row of the previewed variant; null clears the highlight.</summary>
        private void UpdateVariantPreviewHighlight(VariantEntry previewed)
        {
            if (_variantListContainer == null) return;

            for (int i = 0; i < _variantEntries.Count && i < _variantListContainer.childCount; i++)
            {
                _variantListContainer[i].EnableInClassList("variant-row--previewing",
                    previewed != null && _variantEntries[i] == previewed);
            }
        }
    }
}
