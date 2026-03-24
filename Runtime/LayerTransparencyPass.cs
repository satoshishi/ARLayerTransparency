using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.Universal;

namespace ARKitSandbox.TransparentEffect
{
    /// <summary>
    /// 対象レイヤーを別RTへ描画し、メインカメラの描画結果（対象レイヤーなし）と合成する。
    ///
    /// src  = メインカメラの描画結果（対象レイヤーはCullingMaskで除外済み）
    ///         → 非対象レイヤーの仮想オブジェクトを含む正しい背景
    /// layer = 対象レイヤーのみを描画したRT
    /// result = lerp(src, layer, layer.a * alpha)
    /// </summary>
    public class LayerTransparencyCompositePass : ScriptableRenderPass
    {
        private static readonly int LayerTexId = Shader.PropertyToID("_LayerTex");
        private static readonly int AlphaId    = Shader.PropertyToID("_Alpha");

        private static readonly ShaderTagId ForwardTag = new ShaderTagId("UniversalForward");

        private readonly Material _compositeMaterial;

        public LayerTransparencyCompositePass(Material compositeMaterial)
        {
            _compositeMaterial = compositeMaterial;
            renderPassEvent    = RenderPassEvent.AfterRenderingTransparents;
        }

        private class RenderLayerData
        {
            public RendererListHandle RendererList;
        }

        private class BlitData
        {
            public TextureHandle SourceTex;
            public TextureHandle LayerTex;
            public Material      Material;
            public float         Alpha;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (!LayerTransparencyController.IsActive)        return;
            if (!LayerTransparencyController.HasCullResults)  return;
            if (_compositeMaterial == null)                   return;
            if (LayerTransparencyController.TargetLayerMask == 0) return;

            var cameraData   = frameData.Get<UniversalCameraData>();
            var resourceData = frameData.Get<UniversalResourceData>();

            var desc        = cameraData.cameraTargetDescriptor;
            var cameraColor = resourceData.activeColorTexture;

            // ---- レイヤー用カラーRT ----
            var layerColorDesc = desc;
            layerColorDesc.colorFormat     = RenderTextureFormat.ARGB32;
            layerColorDesc.depthBufferBits = 0;
            TextureHandle layerColorTex = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, layerColorDesc, "_LayerTransparencyLayerRT", false, FilterMode.Bilinear);

            // ---- シーンのDepthを共有（前後関係を正しく保つ）----
            TextureHandle sceneDepth = resourceData.activeDepthTexture;

            // ---- self-blit回避用テンポラリRT ----
            var tempDesc = desc;
            tempDesc.depthBufferBits = 0;
            TextureHandle tempTex = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, tempDesc, "_LayerTransparencyTempRT", false, FilterMode.Bilinear);

            // ---- RendererList（Controller が beginCameraRendering で保存した CullingResults を使用）----
            var rlDesc = new RendererListDesc(ForwardTag, LayerTransparencyController.LayerCullResults, cameraData.camera)
            {
                sortingCriteria  = SortingCriteria.CommonOpaque,
                renderQueueRange = RenderQueueRange.all,
                layerMask        = LayerTransparencyController.TargetLayerMask,
            };
            RendererListHandle rendererList = renderGraph.CreateRendererList(rlDesc);

            // ==================================================
            // Pass A: 対象レイヤーを layerColorTex へ描画
            //         sceneDepth を共有し非対象オブジェクトによる遮蔽を反映
            // ==================================================
            using (var builder = renderGraph.AddRasterRenderPass<RenderLayerData>(
                "LayerTransparency_RenderLayer", out var passData))
            {
                passData.RendererList = rendererList;
                builder.SetRenderAttachment(layerColorTex, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(sceneDepth, AccessFlags.ReadWrite);
                builder.UseRendererList(rendererList);

                builder.SetRenderFunc((RenderLayerData data, RasterGraphContext ctx) =>
                {
                    ctx.cmd.ClearRenderTarget(RTClearFlags.Color, Color.clear, 1, 0);
                    ctx.cmd.DrawRendererList(data.RendererList);
                });
            }

            // ==================================================
            // Pass B: cameraColor → tempTex へコピー（self-blit防止）
            // ==================================================
            using (var builder = renderGraph.AddRasterRenderPass<BlitData>(
                "LayerTransparency_CopyCamera", out var passData))
            {
                passData.SourceTex = cameraColor;
                builder.UseTexture(cameraColor, AccessFlags.Read);
                builder.SetRenderAttachment(tempTex, 0, AccessFlags.Write);

                builder.SetRenderFunc((BlitData data, RasterGraphContext ctx) =>
                {
                    Blitter.BlitTexture(ctx.cmd, data.SourceTex, new Vector4(1, 1, 0, 0), 0, false);
                });
            }

            // ==================================================
            // Pass C: 合成 → cameraColor へ書き戻す
            //   result = lerp(src, layerRT, layer.a * _Alpha)
            //   src = 対象レイヤーなしのシーン（非対象オブジェクト含む）
            // ==================================================
            using (var builder = renderGraph.AddRasterRenderPass<BlitData>(
                "LayerTransparency_Composite", out var passData))
            {
                passData.SourceTex = tempTex;
                passData.LayerTex  = layerColorTex;
                passData.Material  = _compositeMaterial;
                passData.Alpha     = LayerTransparencyController.TargetAlpha;

                builder.UseTexture(tempTex,      AccessFlags.Read);
                builder.UseTexture(layerColorTex, AccessFlags.Read);
                builder.SetRenderAttachment(cameraColor, 0, AccessFlags.Write);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc((BlitData data, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalTexture(LayerTexId, data.LayerTex);
                    ctx.cmd.SetGlobalFloat(AlphaId,      data.Alpha);
                    Blitter.BlitTexture(ctx.cmd, data.SourceTex, new Vector4(1, 1, 0, 0), data.Material, 0);
                });
            }
        }
    }
}
