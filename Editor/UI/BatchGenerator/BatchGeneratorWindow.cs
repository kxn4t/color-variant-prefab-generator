using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// Batch generator window: takes source Prefabs with different materials,
    /// compares them against a base Prefab, and generates Prefab Variants in bulk
    /// with only the differing materials as overrides.
    /// </summary>
    internal partial class BatchGeneratorWindow : EditorWindow
    {
        private ObjectField _newBasePrefabField;
        private VisualElement _variantListSection;
        private VisualElement _variantListContainer;
        private Label _variantListPlaceholder;
        private Button _addVariantButton;
        private VisualElement _matchResultsContainer;
        private Label _matchEmptyLabel;
        private Foldout _matchResultsFoldout;
        private TextField _outputPathField;
        private TextField _namingTemplateField;
        private Label _outputPreviewLabel;
        private Button _generateButton;
        private ScrollView _mainScroll;

        private GameObject _newBasePrefab;
        private List<ScannedMaterialSlot> _newBaseSlots = new List<ScannedMaterialSlot>();
        private List<VariantEntry> _variantEntries = new List<VariantEntry>();
        private List<RendererMatchResult> _allMatchResults = new List<RendererMatchResult>();
        private bool _allowEmptyOverrides;

        /// <summary>
        /// Holds per-variant state: the source prefab, its match results, and naming info.
        /// customVariantName takes priority over autoVariantName (derived from the prefab name).
        /// </summary>
        private class VariantEntry
        {
            public GameObject variantPrefab;
            public List<RendererMatchResult> matchResults;
            public string customVariantName;
            public bool isNameManuallyEdited;
            public string autoVariantName;

            /// <summary>Manual row fixes, re-applied after every re-match.</summary>
            public readonly MatchDecisionSet decisions = new MatchDecisionSet();

            /// <summary>Source Renderer of this variant for each slot mapping key, from the last match.</summary>
            public readonly Dictionary<SlotMappingKey, Renderer> pairSources = new Dictionary<SlotMappingKey, Renderer>();

            /// <summary>Foldout states remembered across Matching Results rebuilds.</summary>
            public FoldoutMemory groupFoldout;
            public FoldoutMemory matchedFoldout;
            public FoldoutMemory excludedFoldout;

            public string EffectiveVariantName =>
                !string.IsNullOrEmpty(customVariantName) ? customVariantName
                : autoVariantName ?? "";

            /// <summary>Forgets everything derived from the current source prefab.</summary>
            public void ResetSourceState()
            {
                decisions.Clear();
                groupFoldout = default;
                matchedFoldout = default;
                excludedFoldout = default;
            }
        }

        /// <summary>
        /// A Foldout state the user chose, remembered across UI rebuilds. The choice is dropped when
        /// the warning state it was made under changes, so newly unmatched rows still auto-expand.
        /// </summary>
        private struct FoldoutMemory
        {
            private bool _hasValue;
            private bool _open;
            private bool _warning;

            public bool Resolve(bool warning, bool defaultOpen) =>
                _hasValue && _warning == warning ? _open : defaultOpen;

            public void Remember(bool open, bool warning)
            {
                _hasValue = true;
                _open = open;
                _warning = warning;
            }
        }

        [MenuItem("Tools/Color Variant Prefab Generator/Batch Generator", priority = 1001)]
        public static void ShowWindow()
        {
            var window = GetWindow<BatchGeneratorWindow>();
            window.titleContent = new GUIContent("CV Batch Generator");
            window.minSize = new Vector2(700, 500);
        }

        /// <summary>
        /// Opens the window and replaces its inputs with the given base and source Prefabs.
        /// Used by the development test fixture menu.
        /// </summary>
        internal static void OpenWith(GameObject basePrefab, IReadOnlyList<GameObject> sources)
        {
            ShowWindow();
            GetWindow<BatchGeneratorWindow>().ReplaceInputsWhenReady(basePrefab, sources, 10);
        }

        private void ReplaceInputsWhenReady(GameObject basePrefab, IReadOnlyList<GameObject> sources, int attemptsLeft)
        {
            // CreateGUI may not have run yet for a freshly opened window
            if (_newBasePrefabField == null)
            {
                if (attemptsLeft > 0)
                {
                    EditorApplication.delayCall += () =>
                    {
                        if (this != null) ReplaceInputsWhenReady(basePrefab, sources, attemptsLeft - 1);
                    };
                }
                return;
            }

            _variantEntries.Clear();
            _variantListContainer.Clear();
            _previewEntry = null;
            _previewBaseSelected = false;
            UpdateVariantListPlaceholder();

            // Clearing first guarantees a rescan even when the same base is set again
            _newBasePrefabField.value = null;
            _newBasePrefabField.value = basePrefab;

            foreach (var source in sources)
            {
                AddVariantRow(source);
            }
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;

            var commonStyleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Packages/net.kanameliser.color-variant-generator/Editor/UI/Common.uss");
            if (commonStyleSheet != null)
            {
                root.styleSheets.Add(commonStyleSheet);
            }

            var styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Packages/net.kanameliser.color-variant-generator/Editor/UI/BatchGenerator/BatchGeneratorWindow.uss");
            if (styleSheet != null)
            {
                root.styleSheets.Add(styleSheet);
            }

            _mainScroll = new ScrollView(ScrollViewMode.Vertical);
            _mainScroll.AddToClassList("main-container");
            root.Add(_mainScroll);

            // Language switcher at top
            var langSwitcher = new IMGUIContainer(Localization.ShowLanguageUI);
            langSwitcher.AddToClassList("language-switcher");
            _mainScroll.Add(langSwitcher);

            CreateNewBaseSection(_mainScroll);
            CreateVariantListSection(_mainScroll);
            CreateSlotMappingSection(_mainScroll);
            CreateMatchResultsSection(_mainScroll);
            CreateOutputSection(_mainScroll);
            CreateActionSection(_mainScroll);

            UpdateGenerateButtonState();

            // Localize ndmf-tr elements
            Localization.LocalizeUIElements(root);

            // Update dynamic text on language change
            Localization.RegisterLanguageChangeCallback(this, w =>
            {
                w.RefreshSlotMappingUI();
                w.RefreshMatchResultsUI();
                w.UpdateOutputPreview();
                w.UpdateVariantOverrideLabels();
                w.UpdateVariantRowTooltips();
                w.RefreshPreviewSection();
                w._newBasePrefabField.tooltip = Localization.S("batch.basePrefabField.tooltip");
                EditorUIUtility.RefreshNamingTooltips(w.rootVisualElement);
            });
        }

        private void OnEnable()
        {
            EditorApplication.hierarchyChanged += OnHierarchyChangedForPreview;
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= OnHierarchyChangedForPreview;

            // Closing the window (or a domain reload) must not leave a preview behind
            BatchPreview.Clear();
        }

        // ────────────────────────────────────────────────
        // Section: New Base Prefab
        // ────────────────────────────────────────────────

        private void CreateNewBaseSection(VisualElement container)
        {
            var section = new VisualElement();
            section.AddToClassList("section-container");

            var label = new Label("batch.newBasePrefab");
            label.AddToClassList("section-label");
            label.AddToClassList("ndmf-tr");
            section.Add(label);

            var helpBox = new Label("batch.newBasePrefab.help");
            helpBox.AddToClassList("info-box");
            helpBox.AddToClassList("ndmf-tr");
            section.Add(helpBox);

            var row = new VisualElement();
            row.AddToClassList("base-prefab-row");

            _newBasePrefabField = new ObjectField
            {
                objectType = typeof(GameObject),
                allowSceneObjects = false,
                tooltip = Localization.S("batch.basePrefabField.tooltip")
            };
            _newBasePrefabField.AddToClassList("base-prefab-field");
            _newBasePrefabField.RegisterValueChangedCallback(OnNewBasePrefabChanged);
            row.Add(_newBasePrefabField);

            section.Add(row);
            container.Add(section);
        }

        private void OnNewBasePrefabChanged(ChangeEvent<Object> evt)
        {
            _newBasePrefab = evt.newValue as GameObject;
            _newBaseSlots.Clear();

            if (_newBasePrefab != null)
            {
                // Verify it's a prefab asset (not a scene object)
                if (!PrefabUtility.IsPartOfPrefabAsset(_newBasePrefab))
                {
                    Debug.LogWarning("[Color Variant Generator] Selected object is not a Prefab asset.");
                    _newBasePrefab = null;
                }
                else
                {
                    _newBaseSlots = PrefabScanner.ScanRenderers(_newBasePrefab);
                    Debug.Log($"[Color Variant Generator] New base '{_newBasePrefab.name}': {_newBaseSlots.Count} material slots scanned.");
                }
            }

            // Manual fixes and slot mappings point at the previous base's slots, so they no longer apply
            foreach (var entry in _variantEntries)
            {
                entry.decisions.Clear();
            }
            _slotMappings.Clear();
            RebuildTargetSlotChoices();
            OnBaseChangedForPreview();

            // Re-run matching for all existing variants
            RunAllMatching();
            UpdateGenerateButtonState();
        }

        // ────────────────────────────────────────────────
        // Shared Utilities
        // ────────────────────────────────────────────────

        private void UpdateGenerateButtonState()
        {
            if (_generateButton == null) return;

            // Require: base prefab set, at least one valid variant,
            // and either at least one matched slot or empty-override mode enabled
            bool hasValidEntry = _variantEntries.Any(e => e.variantPrefab != null && e.matchResults != null);
            bool hasMatchedSlot = _allMatchResults.Any(IsAppliedOverride);
            bool canGenerate = _newBasePrefab != null
                && hasValidEntry
                && (hasMatchedSlot || _allowEmptyOverrides);

            _generateButton.SetEnabled(canGenerate);
        }

        /// <summary>
        /// True when the result turns into a material override at generation time.
        /// Matched rows without a source material are skipped by the generator, so they must not
        /// be counted as overrides either.
        /// </summary>
        private static bool IsAppliedOverride(RendererMatchResult result) =>
            result.targetSlot != null && result.overrideMaterial != null;

        /// <summary>
        /// Creates an inline warning box, hidden until shown. Rejected input is reported with it next
        /// to where it happened, in the same style as CV Creator's Base Prefab warning, rather than
        /// with a modal dialog that interrupts the operation.
        /// </summary>
        private static Label CreateWarningBox()
        {
            var box = new Label();
            box.AddToClassList("warning-box");
            box.style.display = DisplayStyle.None;
            return box;
        }

        /// <summary>Shows the box; the message key is kept so the text follows language changes.</summary>
        private static void ShowWarningBox(Label box, string messageKey)
        {
            if (box == null) return;
            box.userData = messageKey;
            box.text = Localization.S(messageKey);
            box.style.display = DisplayStyle.Flex;
        }

        private static void HideWarningBox(Label box)
        {
            if (box == null) return;
            box.userData = null;
            box.style.display = DisplayStyle.None;
        }

        private static void RefreshWarningBox(Label box)
        {
            if (box?.userData is string messageKey)
                box.text = Localization.S(messageKey);
        }

        private static void RemoveLastChildBottomBorder(VisualElement container)
        {
            for (int i = 0; i < container.childCount; i++)
            {
                container[i].style.borderBottomWidth = i == container.childCount - 1 ? 0 : 1;
            }
        }
    }
}
