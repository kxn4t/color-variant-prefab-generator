using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kanameliser.ColorVariantGenerator
{
    internal partial class CreatorWindow
    {
        // ────────────────────────────────────────────────
        // Standard / Strict Mode state
        // ────────────────────────────────────────────────

        private Toggle _includePropertyChangesToggle;
        private Label _includePropertyChangesLabel;
        private VisualElement _standardOptionsContainer;
        private Label _strictIndicatorLabel;

        private StructuralChangeSummary _structuralSummary;

        private const string CreatorModeKey = "ColorVariantGenerator.CreatorMode";
        private const string IncludePropertyChangesKey = "ColorVariantGenerator.IncludePropertyChanges";

        private CreatorMode _creatorMode = CreatorMode.Standard;

        /// <summary>
        /// Restores persisted mode. Called early in CreateGUI.
        /// </summary>
        private void RestoreCreatorMode()
        {
            _creatorMode = (CreatorMode)EditorPrefs.GetInt(CreatorModeKey, (int)CreatorMode.Standard);
        }

        /// <summary>
        /// Builds StandardModeOptions from the current EditorPrefs state.
        /// EditorPrefs is the single source of truth for these options.
        /// </summary>
        private static StandardModeOptions BuildStandardModeOptions()
        {
            return new StandardModeOptions
            {
                includePropertyChanges = EditorPrefs.GetBool(IncludePropertyChangesKey, false)
            };
        }

        /// <summary>
        /// Creates the Standard mode option row inside the Output section:
        /// "Options: [ ] Include Transform/component changes", laid out like the Batch Generator's
        /// option row (row label, checkbox, then a clickable text). Hidden in Strict mode.
        /// </summary>
        private void CreateStandardModeOptions(VisualElement outputSection)
        {
            _standardOptionsContainer = new VisualElement();
            _standardOptionsContainer.AddToClassList("output-row");
            _standardOptionsContainer.style.display = _creatorMode == CreatorMode.Standard
                ? DisplayStyle.Flex : DisplayStyle.None;

            var rowLabel = new Label("creator.options");
            rowLabel.AddToClassList("output-label");
            rowLabel.AddToClassList("ndmf-tr");
            _standardOptionsContainer.Add(rowLabel);

            string tooltip = Localization.S("creator.standard.includePropertyChanges:tooltip");
            _includePropertyChangesToggle = new Toggle { tooltip = tooltip };
            _includePropertyChangesToggle.labelElement.style.display = DisplayStyle.None;
            _includePropertyChangesToggle.style.flexShrink = 0;
            _includePropertyChangesToggle.value = EditorPrefs.GetBool(IncludePropertyChangesKey, false);
            _includePropertyChangesToggle.RegisterValueChangedCallback(evt =>
            {
                EditorPrefs.SetBool(IncludePropertyChangesKey, evt.newValue);
                ApplyVariantParentLockState();
            });
            _standardOptionsContainer.Add(_includePropertyChangesToggle);

            _includePropertyChangesLabel = new Label(Localization.S("creator.standard.includePropertyChanges"))
            {
                tooltip = tooltip
            };
            _includePropertyChangesLabel.RegisterCallback<ClickEvent>(_ =>
                _includePropertyChangesToggle.value = !_includePropertyChangesToggle.value);
            _standardOptionsContainer.Add(_includePropertyChangesLabel);

            outputSection.Add(_standardOptionsContainer);
        }

        /// <summary>
        /// Rescans structural changes from the hierarchy instance.
        /// Called on base prefab change, hierarchy change, and manual refresh.
        /// </summary>
        private void RefreshStructuralChanges()
        {
            if (_creatorMode != CreatorMode.Standard) return;
            if (_baseInstance == null || _basePrefabAsset == null)
            {
                _structuralSummary = null;
                return;
            }

            _structuralSummary = PrefabModificationHelper.AnalyzeStructuralChanges(_baseInstance);
        }

        private void SetCreatorMode(CreatorMode mode)
        {
            _creatorMode = mode;
            EditorPrefs.SetInt(CreatorModeKey, (int)mode);

            // Toggle options visibility
            if (_standardOptionsContainer != null)
                _standardOptionsContainer.style.display = mode == CreatorMode.Standard
                    ? DisplayStyle.Flex : DisplayStyle.None;

            if (_strictIndicatorLabel != null)
                _strictIndicatorLabel.style.display = mode == CreatorMode.Strict
                    ? DisplayStyle.Flex : DisplayStyle.None;

            // Refresh structural changes when switching to Standard mode
            if (mode == CreatorMode.Standard)
                RefreshStructuralChanges();

            ApplyVariantParentLockState();
            RefreshMaterialSlotsUI();
        }
    }
}
