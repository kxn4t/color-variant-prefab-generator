using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// Small popup listing scene objects to pick from, opened from a ▼ button next to an
    /// ObjectField. Mirrors Kanameliser Editor Plus's TransformSelectorWindow (AO Bounds Setter)
    /// without the search field. Closes on pick, Escape, or focus loss.
    /// </summary>
    internal class SceneInstancePickerWindow : EditorWindow
    {
        private const float WindowWidth = 320f;
        private const float MaxWindowHeight = 320f;
        private const float RowHeight = 40f;
        private const float WindowPadding = 4f;
        private static readonly Color ListBorderColor = new Color(0.2f, 0.2f, 0.2f);
        private static readonly Color HoverColor = new Color(0.3f, 0.5f, 0.8f, 0.5f);
        private static readonly Color PathColor = new Color(1f, 1f, 1f, 0.45f);

        private List<GameObject> _candidates;
        private Action<GameObject> _onPick;
        private bool _openedAbove;

        // Screen rect computed in Show. Reading position right after ShowPopup can return a rect
        // that is not applied yet, which would move the popup to the screen's top-left corner.
        private Rect _screenRect;

        /// <summary>Opens the popup below <paramref name="fieldWorldBound"/>, right-aligned to it.</summary>
        public static void Show(Rect fieldWorldBound, List<GameObject> candidates, Action<GameObject> onPick)
        {
            var window = CreateInstance<SceneInstancePickerWindow>();
            window._candidates = candidates;
            window._onPick = onPick;

            var size = new Vector2(WindowWidth,
                Mathf.Min(MaxWindowHeight, candidates.Count * RowHeight + WindowPadding * 2 + 2));
            Vector2 screenPosition = GUIUtility.GUIToScreenPoint(
                new Vector2(fieldWorldBound.xMax - size.x, fieldWorldBound.yMax));

            // Keep the popup on screen; flip above the field when there is no room below
            float screenWidth = Screen.currentResolution.width;
            float screenHeight = Screen.currentResolution.height;
            screenPosition.x = Mathf.Clamp(screenPosition.x, 0, Mathf.Max(0, screenWidth - size.x));
            if (screenPosition.y + size.y > screenHeight)
            {
                screenPosition.y = GUIUtility.GUIToScreenPoint(new Vector2(fieldWorldBound.x, fieldWorldBound.y)).y - size.y;
                window._openedAbove = true;
            }

            window._screenRect = new Rect(screenPosition, size);
            window.position = window._screenRect;
            window.ShowPopup();
            window.Focus();
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.paddingTop = WindowPadding;
            root.style.paddingBottom = WindowPadding;
            root.style.paddingLeft = WindowPadding;
            root.style.paddingRight = WindowPadding;

            var list = new ScrollView();
            list.style.flexGrow = 1;
            list.style.borderTopWidth = 1;
            list.style.borderBottomWidth = 1;
            list.style.borderLeftWidth = 1;
            list.style.borderRightWidth = 1;
            list.style.borderTopColor = ListBorderColor;
            list.style.borderBottomColor = ListBorderColor;
            list.style.borderLeftColor = ListBorderColor;
            list.style.borderRightColor = ListBorderColor;
            root.Add(list);

            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                evt.StopPropagation();
                Close();
            }, TrickleDown.TrickleDown);

            // Candidates are not serialized; after a domain reload there is nothing to show
            if (_candidates == null) return;

            // Same-named instances (e.g. one avatar placed twice) share a path; number them
            var paths = new List<string>();
            var seen = new Dictionary<string, int>();
            foreach (var candidate in _candidates)
            {
                if (candidate == null) continue;
                string path = GetHierarchyPath(candidate.transform);
                seen[path] = seen.TryGetValue(path, out int n) ? n + 1 : 1;
                paths.Add(path);
            }
            var counts = new Dictionary<string, int>(seen);
            seen.Clear();
            int index = 0;
            foreach (var candidate in _candidates)
            {
                if (candidate == null) continue;
                string path = paths[index++];
                seen[path] = seen.TryGetValue(path, out int n) ? n + 1 : 1;
                list.Add(CreateItem(candidate, counts[path] > 1 ? $"{path} ({seen[path]})" : path));
            }

            // Fit the height to the actual rows, so a short list does not show a scroll bar
            list.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => FitHeightToContent(list));
        }

        private void FitHeightToContent(ScrollView list)
        {
            float border = list.resolvedStyle.borderTopWidth + list.resolvedStyle.borderBottomWidth;
            float desired = Mathf.Min(MaxWindowHeight,
                list.contentContainer.layout.height + border + WindowPadding * 2);
            if (float.IsNaN(desired) || Mathf.Abs(_screenRect.height - desired) < 1f) return;

            var rect = _screenRect;
            if (_openedAbove) rect.y += rect.height - desired;
            rect.height = desired;
            _screenRect = rect;
            position = rect;
        }

        private VisualElement CreateItem(GameObject candidate, string path)
        {
            var item = new VisualElement();
            item.style.flexDirection = FlexDirection.Row;
            item.style.alignItems = Align.Center;
            item.style.paddingTop = 3;
            item.style.paddingBottom = 3;
            item.style.paddingLeft = 4;
            item.style.paddingRight = 4;
            if (!candidate.activeInHierarchy) item.style.opacity = 0.5f;

            var icon = new Image { image = EditorGUIUtility.ObjectContent(candidate, typeof(GameObject)).image };
            icon.style.width = 16;
            icon.style.height = 16;
            icon.style.marginRight = 4;
            icon.style.flexShrink = 0;
            item.Add(icon);

            // Name plus the hierarchy path, which tells same-named instances (e.g. one per avatar) apart
            var texts = new VisualElement();
            texts.style.flexGrow = 1;
            texts.style.flexShrink = 1;
            texts.style.minWidth = 0;

            var nameLabel = new Label(candidate.name);
            nameLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            texts.Add(nameLabel);

            var pathLabel = new Label(path);
            pathLabel.style.fontSize = 10;
            pathLabel.style.color = PathColor;
            pathLabel.style.overflow = Overflow.Hidden;
            pathLabel.style.textOverflow = TextOverflow.Ellipsis;
            pathLabel.style.whiteSpace = WhiteSpace.NoWrap;
            texts.Add(pathLabel);

            item.Add(texts);

            item.RegisterCallback<MouseEnterEvent>(_ => item.style.backgroundColor = HoverColor);
            item.RegisterCallback<MouseLeaveEvent>(_ => item.style.backgroundColor = Color.clear);
            item.RegisterCallback<MouseDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                _onPick?.Invoke(candidate);
                Close();
            });

            return item;
        }

        private static string GetHierarchyPath(Transform transform)
        {
            var parts = new List<string>();
            for (var current = transform; current != null; current = current.parent)
                parts.Add(current.name);
            parts.Reverse();
            return $"{transform.gameObject.scene.name}: {string.Join("/", parts)}";
        }

        private void OnLostFocus()
        {
            Close();
        }
    }
}
