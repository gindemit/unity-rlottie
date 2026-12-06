Shader "LottiePlugin/Sprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Flip ("Flip", Vector) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #include "UnitySprites.cginc"

            fixed4 Fragment(v2f input) : SV_Target
            {
                half4 color = tex2D(_MainTex, input.texcoord);
                // RLottie premultiplies in sRGB. Undo that operation before premultiplying in linear space.
                #if !defined(UNITY_COLORSPACE_GAMMA)
                half3 straight = saturate(LinearToGammaSpace(color.rgb) / max(color.a, 1.0 / 255.0));
                color.rgb = GammaToLinearSpace(straight) * color.a;
                #endif
                return half4(color.rgb * input.color.rgb * input.color.a, color.a * input.color.a);
            }
            ENDCG
        }
    }
}
