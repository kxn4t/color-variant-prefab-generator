#if CVG_HAS_NDMF
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using nadena.dev.ndmf.preview;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// NDMF preview filter that shows a Batch Generator variant on the base Prefab instance the user
    /// chose in the scene (an avatar is not required). It replaces the material slots of that
    /// instance's Renderers' preview proxies with the materials the generated Variant would have.
    /// </summary>
    /// <remarks>
    /// Coexistence with other NDMF previews:
    /// <list type="bullet">
    /// <item>Registered in the Resolving phase (see <see cref="ColorVariantPreviewPlugin"/>), ahead of
    /// the Transforming and Optimizing phases where Modular Avatar, TexTransTool, Meshia and Avatar
    /// Optimizer preview; they see the variant's materials as the starting point, the same as when
    /// the generated Variant is actually placed.</item>
    /// <item>Materials are applied in OnFrame, after NDMF copies the original Renderer to the proxy
    /// each frame, as Modular Avatar's Material Setter preview does. No Material is created and the
    /// original Renderer is never written.</item>
    /// <item>The swap is not registered in NDMF's ObjectRegistry: the variant materials are not a
    /// build-time replacement of the base materials, and registering them would make other tools
    /// treat them as the base materials, unlike in a real build of the Variant.</item>
    /// <item>WhatChanged is 0 when nothing changed, so downstream mesh filters (e.g. Meshia) are not
    /// recomputed needlessly.</item>
    /// <item>Only MeshRenderer / SkinnedMeshRenderer are returned and each Renderer at most once;
    /// NDMF drops all groups of a filter that violates either rule.</item>
    /// </list>
    /// Only APIs available in NDMF 1.11 are used (no RenderGroup.WithData).
    /// </remarks>
    internal sealed class ColorVariantPreviewFilter : IRenderFilter
    {
        // Static: NDMF creates fresh plugin and filter instances each time it resolves plugins,
        // and the preview settings window toggles the node it finds on its own instances
        private static readonly TogglablePreviewNode EnableNode = TogglablePreviewNode.Create(
            () => "Color Variant Batch Preview",
            qualifiedName: "net.kanameliser.color-variant-generator/BatchPreview",
            initialState: true);

        private static readonly PublishedValue<ColorVariantPreviewRequest> Request =
            new PublishedValue<ColorVariantPreviewRequest>(null, "ColorVariantBatchPreview");

        /// <summary>Publishes a new request; null clears the preview.</summary>
        internal static void Publish(ColorVariantPreviewRequest request)
        {
            Request.Value = request;
        }

        public IEnumerable<TogglablePreviewNode> GetPreviewControlNodes()
        {
            yield return EnableNode;
        }

        public bool IsEnabled(ComputeContext context)
        {
            return context.Observe(EnableNode.IsEnabled);
        }

        public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context)
        {
            try
            {
                var request = context.Observe(Request);
                if (request == null || request.IsEmpty) return ImmutableList<RenderGroup>.Empty;

                // Only the chosen instance, wherever it is: the Batch Generator is not specific to
                // avatar outfits, and NDMF previews any Renderer a filter returns. A target that was
                // destroyed previews nothing.
                if (request.Target == null) return ImmutableList<RenderGroup>.Empty;
                var candidates = context.GetComponentsInChildren<Renderer>(request.Target, true);

                // Each Renderer at most once, or NDMF drops every group of this filter
                var targets = new HashSet<Renderer>();
                foreach (var renderer in candidates)
                {
                    if (renderer == null || targets.Contains(renderer)) continue;
                    if (!RendererMatcher.IsMeshRenderer(renderer)) continue;

                    var materials = request.ResolveMaterials(renderer);
                    if (materials == null) continue;

                    // Skip Renderers that already look like the variant, so no proxy is created for them
                    var current = context.Observe(renderer, r => r.sharedMaterials, (a, b) => a.SequenceEqual(b));
                    if (!DiffersFrom(current, materials)) continue;

                    targets.Add(renderer);
                }

                return targets.Select(RenderGroup.For).ToImmutableList();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Color Variant Generator] Preview failed to collect target Renderers: {ex}");
                return ImmutableList<RenderGroup>.Empty;
            }
        }

        public Task<IRenderFilterNode> Instantiate(
            RenderGroup group,
            IEnumerable<(Renderer, Renderer)> proxyPairs,
            ComputeContext context)
        {
            // Resolve from the original Renderer: proxies have no Prefab connection
            var node = new Node(proxyPairs.First().Item1);
            return node.Refresh(Enumerable.Empty<(Renderer, Renderer)>(), context, 0);
        }

        private static bool DiffersFrom(Material[] current, Material[] desired)
        {
            int count = Math.Min(current.Length, desired.Length);
            for (int i = 0; i < count; i++)
            {
                if (current[i] != desired[i]) return true;
            }
            return false;
        }

        private sealed class Node : IRenderFilterNode
        {
            private readonly Renderer _original;
            private Material[] _materials = Array.Empty<Material>();

            public RenderAspects WhatChanged { get; private set; } = RenderAspects.Material;

            public Node(Renderer original)
            {
                _original = original;
            }

            public Task<IRenderFilterNode> Refresh(
                IEnumerable<(Renderer, Renderer)> proxyPairs,
                ComputeContext context,
                RenderAspects updatedAspects)
            {
                var request = context.Observe(Request);
                var materials = request?.ResolveMaterials(_original) ?? Array.Empty<Material>();

                if (materials.SequenceEqual(_materials))
                {
                    WhatChanged = 0;
                }
                else
                {
                    _materials = materials;
                    WhatChanged = RenderAspects.Material;
                }

                return Task.FromResult<IRenderFilterNode>(this);
            }

            public void OnFrame(Renderer original, Renderer proxy)
            {
                if (original == null || proxy == null || _materials.Length == 0) return;

                var materials = proxy.sharedMaterials;
                int count = Math.Min(materials.Length, _materials.Length);
                for (int i = 0; i < count; i++)
                {
                    materials[i] = _materials[i];
                }
                proxy.sharedMaterials = materials;
            }
        }
    }
}
#endif
