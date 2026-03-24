Shader "Hidden/ARKitSandbox/LayerComposite"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "LayerComposite"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            // sampler_LinearClamp は Samplers.hlsl (Blit.hlsl 経由) で定義済み

            TEXTURE2D_X(_LayerTex);
            float _Alpha;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                // _BlitTexture = メインカメラの描画結果（対象レイヤーはCullingMaskで除外済み）
                //                非対象レイヤーの仮想オブジェクトも含む正しい背景
                half4 src   = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half4 layer = SAMPLE_TEXTURE2D_X(_LayerTex,    sampler_LinearClamp, uv);

                // layer.a=0 : 対象レイヤーなし → 変化なし
                // layer.a=1, _Alpha=1 : 通常描画と同じ
                // layer.a=1, _Alpha=0 : 対象レイヤーが完全透明（背景が透けて見える）
                half3 result = lerp(src.rgb, layer.rgb, layer.a * _Alpha);
                return half4(result, src.a);
            }
            ENDHLSL
        }
    }
}
