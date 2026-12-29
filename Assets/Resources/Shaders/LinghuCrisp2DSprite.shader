// Xuanming 2D/2.5D Crisp Sprite Shader (adapted from luyuan-cpp/xuanming-ai-workspace 2d-map-linear-camera-and-motion-clarity.md §3 & §6)
// Single-variant URP HLSL, WebGL2 (ES 3.0) & IL2CPP compatible:
// - 4-tier ddx/ddy premultiplied alpha box/tent supersampling eliminates Bilinear shimmer & mushy outlines when high-res PNGs scale down.
// - Subtle foreground clarity pop (saturation 1.07 / contrast 1.05 / brightness 1.02) matches approved master preview vibrancy.
Shader "Linghu/Crisp2DSprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _ForegroundSaturation ("Foreground Saturation", Range(0.5, 1.5)) = 1.07
        _ForegroundContrast ("Foreground Contrast", Range(0.5, 1.5)) = 1.05
        _ForegroundBrightness ("Foreground Brightness", Range(0.5, 1.5)) = 1.02
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
            "DisableBatching"="True"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "LINGHU_CRISP_SPRITE"
            Tags { "LightMode"="SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half4  color       : COLOR;
                float2 uv          : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half4  _Color;
                half   _ForegroundSaturation;
                half   _ForegroundContrast;
                half   _ForegroundBrightness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 SamplePremulTent(float2 uv)
            {
                float2 duvdx = ddx(uv);
                float2 duvdy = ddy(uv);
                float2 footprint = float2(
                    length(float2(duvdx.x, duvdy.x)),
                    length(float2(duvdx.y, duvdy.y)));
                float2 texelFootprint = footprint * _MainTex_TexelSize.zw;
                float maxFootprint = max(texelFootprint.x, texelFootprint.y);

                if (maxFootprint <= 1.25)
                    return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);

                float2 halfTexel = 0.5 * _MainTex_TexelSize.xy;
                float2 uvMin = halfTexel;
                float2 uvMax = 1.0 - halfTexel;

                half3 rgbSum = 0.0h;
                half  alphaSum = 0.0h;

                if (maxFootprint <= 3.6)
                {
                    float2 dx = duvdx * 0.25;
                    float2 dy = duvdy * 0.25;
                    half4 s0 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx - dy, uvMin, uvMax), 0);
                    half4 s1 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx - dy, uvMin, uvMax), 0);
                    half4 s2 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx + dy, uvMin, uvMax), 0);
                    half4 s3 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx + dy, uvMin, uvMax), 0);
                    rgbSum = s0.rgb * s0.a + s1.rgb * s1.a + s2.rgb * s2.a + s3.rgb * s3.a;
                    alphaSum = s0.a + s1.a + s2.a + s3.a;
                    half avgA = alphaSum * 0.25h;
                    return half4(alphaSum > 1e-4h ? rgbSum / alphaSum : 0.0h, avgA);
                }

                // 3x3 binomial tent supersampling (covers up to 6x+ downscale cleanly on WebGL2 & mobile)
                float2 sx = duvdx * (1.0 / 3.0);
                float2 sy = duvdy * (1.0 / 3.0);
                half wSum = 0.0h;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    half wy = (y == 0) ? 2.0h : 1.0h;
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        half wx = (x == 0) ? 2.0h : 1.0h;
                        half w = wx * wy;
                        half4 s = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + sx * (float)x + sy * (float)y, uvMin, uvMax), 0);
                        rgbSum += s.rgb * s.a * w;
                        alphaSum += s.a * w;
                        wSum += w;
                    }
                }
                half outA = alphaSum / wSum;
                return half4(alphaSum > 1e-4h ? rgbSum / alphaSum : 0.0h, outA);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SamplePremulTent(IN.uv);
                half3 rgb = tex.rgb * IN.color.rgb;
                half luma = dot(rgb, half3(0.2126h, 0.7152h, 0.0722h));
                rgb = lerp(luma.xxx, rgb, _ForegroundSaturation);
                rgb = saturate((rgb - 0.5h) * _ForegroundContrast + 0.5h);
                rgb = saturate(rgb * _ForegroundBrightness);
                return half4(rgb, tex.a * IN.color.a);
            }
            ENDHLSL
        }
    }
    Fallback "Sprites/Default"
}
