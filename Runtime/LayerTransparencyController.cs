using UnityEngine;
using UnityEngine.Rendering;

namespace ARKitSandbox.TransparentEffect
{
    /// <summary>
    /// 対象レイヤーの透明度を制御するコントローラー。
    ///
    /// 動作原理:
    ///   beginCameraRendering コールバックで以下を行う:
    ///     1. 対象レイヤーのみで ScriptableRenderContext.Cull() を呼び LayerCullResults を保存
    ///     2. メインカメラの cullingMask から対象レイヤーを除外
    ///        → シーンが「対象レイヤーなし」で描画される（これが合成の背景になる）
    ///   endCameraRendering で cullingMask を復元。
    ///
    ///   LayerTransparencyCompositePass が LayerCullResults を使って対象レイヤーを
    ///   別RTへ描画し、lerp(src, layerRT, layer.a * alpha) で合成する。
    ///   src には非対象レイヤーの仮想オブジェクトも含まれるため、
    ///   対象レイヤーの後ろの他オブジェクトも正しく半透明越しに見える。
    /// </summary>
    public class LayerTransparencyController : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("透明度を制御するレイヤー")]
        public LayerMask targetLayer;

        [Header("Alpha")]
        [Range(0f, 1f)]
        [Tooltip("透明度（0 = 完全透明 / 1 = 完全不透明）")]
        public float alpha = 1f;

        // LayerTransparencyCompositePass から参照される静的プロパティ
        public static bool           IsActive         { get; private set; }
        public static int            TargetLayerMask  { get; private set; }
        public static float          TargetAlpha      { get; private set; }
        public static CullingResults LayerCullResults { get; private set; }
        public static bool           HasCullResults   { get; private set; }

        private Camera _targetCamera;
        private int    _originalCullingMask;

        private void Awake()
        {
            _targetCamera = Camera.main;
        }

        private void OnEnable()
        {
            IsActive = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering   += OnEndCameraRendering;
            SyncStatic();
        }

        private void OnDisable()
        {
            IsActive = false;
            HasCullResults = false;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering   -= OnEndCameraRendering;
        }

        private void Update()
        {
            SyncStatic();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            SyncStatic();
        }
#endif

        /// <summary>対象レイヤーをインデックスで指定する（例: LayerMask.NameToLayer("MyLayer")）</summary>
        public void SetTargetLayer(int layerIndex)
        {
            targetLayer = 1 << layerIndex;
            SyncStatic();
        }

        /// <summary>透明度を設定する（0 = 完全透明, 1 = 完全不透明）</summary>
        public void SetAlpha(float value)
        {
            alpha = Mathf.Clamp01(value);
            SyncStatic();
        }

        private void SyncStatic()
        {
            TargetLayerMask = targetLayer.value;
            TargetAlpha     = alpha;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (cam != _targetCamera || TargetLayerMask == 0) return;

            // 1. 対象レイヤーのみで別途カリング → CompositePass で RendererList に使用
            if (cam.TryGetCullingParameters(out var layerCullParams))
            {
                layerCullParams.cullingMask = (uint)TargetLayerMask;
                LayerCullResults = context.Cull(ref layerCullParams);
                HasCullResults   = true;
            }

            // 2. メインカメラの描画から対象レイヤーを除外
            //    → シーンが「対象レイヤーなし」で描画され、そのままコンポジット用背景になる
            _originalCullingMask  = cam.cullingMask;
            cam.cullingMask      &= ~TargetLayerMask;
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (cam != _targetCamera || TargetLayerMask == 0) return;

            cam.cullingMask = _originalCullingMask;
            HasCullResults  = false;
        }
    }
}
