using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// Entry point for the Batch Generator's NDMF preview. Wraps every NDMF call so UI code does
    /// not use <c>#if CVG_HAS_NDMF</c> directly; without NDMF the preview is unavailable and all
    /// calls are no-ops.
    /// </summary>
    internal static class BatchPreview
    {
#if CVG_HAS_NDMF
        public static bool IsAvailable => true;
#else
        public static bool IsAvailable => false;
#endif

        // Last published materials and target; re-matching republishes on every change, so
        // identical content is skipped to avoid needless preview pipeline invalidations
        private static Dictionary<Renderer, Material[]> _lastShown;
        private static GameObject _lastTarget;

        /// <summary>
        /// Shows the given materials on the base Prefab instance <paramref name="target"/> (a scene
        /// object; its children included). Keys are base Prefab asset Renderers; values are their
        /// full material arrays. Null materials or target clear the preview.
        /// </summary>
        public static void Show(Dictionary<Renderer, Material[]> materialsByBaseRenderer, GameObject target)
        {
            if (materialsByBaseRenderer == null || target == null)
            {
                Clear();
                return;
            }
            if (target == _lastTarget && SameContent(_lastShown, materialsByBaseRenderer)) return;
            _lastShown = new Dictionary<Renderer, Material[]>(materialsByBaseRenderer);
            _lastTarget = target;

#if CVG_HAS_NDMF
            ColorVariantPreviewFilter.Publish(new ColorVariantPreviewRequest(materialsByBaseRenderer, target));
#endif
        }

        public static void Clear()
        {
            if (_lastShown == null) return;
            _lastShown = null;
            _lastTarget = null;

#if CVG_HAS_NDMF
            ColorVariantPreviewFilter.Publish(null);
#endif
        }

        private static bool SameContent(Dictionary<Renderer, Material[]> a, Dictionary<Renderer, Material[]> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            foreach (var kv in b)
            {
                if (!a.TryGetValue(kv.Key, out var materials)) return false;
                if (materials.Length != kv.Value.Length) return false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != kv.Value[i]) return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Counts Renderers under <paramref name="target"/> the preview can show on: active, enabled
        /// mesh Renderers that are instances of one of the base Renderers. Used to tell the user when
        /// nothing will be visible.
        /// </summary>
        public static int CountVisibleSceneTargets(Dictionary<Renderer, Material[]> materialsByBaseRenderer, GameObject target)
        {
            if (materialsByBaseRenderer == null || materialsByBaseRenderer.Count == 0 || target == null) return 0;

            var request = new ColorVariantPreviewRequest(materialsByBaseRenderer, target);
            int count = 0;
            foreach (var renderer in request.GetCandidateRenderers())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (!RendererMatcher.IsMeshRenderer(renderer)) continue;
                if (request.ResolveMaterials(renderer) == null) continue;
                count++;
            }
            return count;
        }
    }

    /// <summary>
    /// Immutable snapshot of what the preview should show: the full material array of each base
    /// Prefab Renderer, and the scene instance to show it on. A new instance is published for every
    /// change, so equality is by reference.
    /// </summary>
    internal sealed class ColorVariantPreviewRequest : IEquatable<ColorVariantPreviewRequest>
    {
        private const int MaxSourceChainDepth = 32;

        private readonly Dictionary<Renderer, Material[]> _materialsByBaseRenderer;

        // Scene Renderer → resolved materials (null = not an instance of a base Renderer)
        private readonly Dictionary<Renderer, Material[]> _resolved = new Dictionary<Renderer, Material[]>();

        public ColorVariantPreviewRequest(Dictionary<Renderer, Material[]> materialsByBaseRenderer, GameObject target)
        {
            _materialsByBaseRenderer = new Dictionary<Renderer, Material[]>(materialsByBaseRenderer);
            Target = target;
        }

        public bool IsEmpty => _materialsByBaseRenderer.Count == 0;

        /// <summary>Scene instance the preview is shown on (null once destroyed).</summary>
        public GameObject Target { get; }

        /// <summary>Renderers under the target, for checks made outside the NDMF pipeline.</summary>
        public IEnumerable<Renderer> GetCandidateRenderers() =>
            Target != null ? Target.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();

        /// <summary>
        /// Returns the preview materials for a scene Renderer, or null when it is not an instance of
        /// a base Renderer. Walks the Prefab source chain, so instances nested in an avatar Prefab
        /// and instances of Variants of the base (e.g. an earlier generated color) are found too.
        /// Must be given original scene Renderers, never preview proxies.
        /// </summary>
        public Material[] ResolveMaterials(Renderer sceneRenderer)
        {
            if (sceneRenderer == null) return null;
            if (_resolved.TryGetValue(sceneRenderer, out var cached)) return cached;

            Material[] result = null;
            Object current = sceneRenderer;
            for (int depth = 0; depth < MaxSourceChainDepth; depth++)
            {
                current = PrefabUtility.GetCorrespondingObjectFromSource(current);
                if (current == null) break;
                if (current is Renderer renderer && _materialsByBaseRenderer.TryGetValue(renderer, out var materials))
                {
                    result = materials;
                    break;
                }
            }

            _resolved[sceneRenderer] = result;
            return result;
        }

        public bool Equals(ColorVariantPreviewRequest other) => ReferenceEquals(this, other);

        public override bool Equals(object obj) => ReferenceEquals(this, obj);

        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
}
