using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ARKitSandbox.TransparentEffect
{
    /// <summary>
    /// URP ScriptableRendererFeature。
    /// Mobile_Renderer.asset / PC_Renderer.asset の Renderer Features に追加して使用する。
    /// </summary>
    public class LayerTransparencyFeature : ScriptableRendererFeature
    {
        [SerializeField]
        [Tooltip("LayerComposite シェーダーをここに割り当てる。ビルド時の自動インクルードに必要。")]
        private Shader compositeShader;

        private LayerTransparencyCompositePass _compositePass;
        private Material _compositeMaterial;

        public override void Create()
        {
            var shader = compositeShader != null
                ? compositeShader
                : Shader.Find("Hidden/ARKitSandbox/LayerComposite");

            if (shader == null)
            {
                Debug.LogWarning("[LayerTransparency] Composite shader が見つかりません。" +
                                 "LayerTransparencyFeature の compositeShader フィールドに " +
                                 "LayerComposite.shader を割り当ててください。");
                return;
            }

            _compositeMaterial = CoreUtils.CreateEngineMaterial(shader);
            _compositePass     = new LayerTransparencyCompositePass(_compositeMaterial);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (_compositePass == null) return;
            if (renderingData.cameraData.cameraType != CameraType.Game) return;

            renderer.EnqueuePass(_compositePass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_compositeMaterial);
            base.Dispose(disposing);
        }
    }
}
