#if CVG_HAS_NDMF
using nadena.dev.ndmf;

[assembly: ExportsPlugin(typeof(Kanameliser.ColorVariantGenerator.ColorVariantPreviewPlugin))]

namespace Kanameliser.ColorVariantGenerator
{
    /// <summary>
    /// Registers the Batch Generator preview with NDMF. NDMF only accepts preview filters attached to
    /// a build pass, so the pass itself does nothing: the Batch Generator writes Prefab Variants on
    /// its own and never takes part in avatar builds.
    /// </summary>
    internal class ColorVariantPreviewPlugin : Plugin<ColorVariantPreviewPlugin>
    {
        public override string QualifiedName => "net.kanameliser.color-variant-generator";
        public override string DisplayName => "Color Variant Prefab Generator";

        protected override void Configure()
        {
            // Resolving comes before Transforming and Optimizing, where Modular Avatar, TexTransTool,
            // Meshia and Avatar Optimizer register their previews, so this preview applies upstream
            // of them. Only FirstChance and PlatformInit (where NDMF has them) run earlier.
            // A fresh filter instance per Configure: NDMF before 1.13 does not reject duplicates.
            InPhase(BuildPhase.Resolving)
                .Run("Batch Generator preview (no build-time effect)", _ => { })
                .PreviewingWith(new ColorVariantPreviewFilter());
        }
    }
}
#endif
