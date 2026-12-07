// HDRP custom pass for the painted look: copies the finished frame (after post-processing) to a temporary buffer
// and redraws it through Starfall/PaintedFilter. The copy is needed because the shader reads many neighbouring
// pixels of the same image it writes.
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.World
{
    [System.Serializable]
    public sealed class PaintedPass : CustomPass
    {
        public Material material;
        RTHandle copy;
        static readonly int SrcId = Shader.PropertyToID("_PaintSrc");

        protected override void Setup(ScriptableRenderContext renderContext, CommandBuffer cmd)
        {
            copy = RTHandles.Alloc(Vector2.one, TextureXR.slices, dimension: TextureXR.dimension,
                colorFormat: GraphicsFormat.R16G16B16A16_SFloat, useDynamicScale: true, name: "Starfall painted copy");
        }

        protected override void Execute(CustomPassContext ctx)
        {
            if (material == null || copy == null) return;
            CustomPassUtils.Copy(ctx, ctx.cameraColorBuffer, copy);
            ctx.propertyBlock.SetTexture(SrcId, copy);
            CoreUtils.SetRenderTarget(ctx.cmd, ctx.cameraColorBuffer, ClearFlag.None);
            CoreUtils.DrawFullScreen(ctx.cmd, material, ctx.propertyBlock, shaderPassId: 0);
        }

        protected override void Cleanup() { copy?.Release(); copy = null; }
    }
}
