// Post chain for the HD-2D stage: depth of field (tilt-shift look), bloom, distance fog, grading and vignette.
// Depth comes from a separate pass (Hd2dDepth) as eye depth / 100.
Shader "Hidden/Lab/Hd2dPost"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"

        sampler2D _MainTex;
        sampler2D _DepthTex; // eye depth / 100 from Hd2dDepth
        sampler2D _BlurSmall, _BlurBig, _Bloom;
        float4 _Dof;         // x focus distance, y sharp half-range, z falloff length, w strength
        float4 _Dir;         // xy blur step in uv
        float4 _BloomParams; // x threshold, y intensity
        float4 _FogColor;
        float4 _FogParams;   // x start, y end, z max amount
        float4 _Grade;       // x vignette, y contrast, z saturation, w exposure
        float4 _Tint;

        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

        v2f vert(appdata_img v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = v.texcoord;
            return o;
        }

        // 0 = sharp, 1 = fully blurred
        float Coc(float storedDepth)
        {
            float d = storedDepth * 100.0;
            float coc = saturate((abs(d - _Dof.x) - _Dof.y) / _Dof.z) * _Dof.w;
            // The far backdrop (mountains, moon, stars) keeps some shape instead of dissolving completely.
            return coc * lerp(1.0, 0.35, smoothstep(40.0, 70.0, d));
        }
        ENDCG

        // 0: downsample, blur amount into alpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(v2f i) : SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv);
                c.a = Coc(tex2D(_DepthTex, i.uv).r);
                return c;
            }
            ENDCG
        }

        // 1: one direction of a gaussian blur. Samples are weighted by their own blur amount,
        //    so sharp objects do not smear into the blurred background.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(v2f i) : SV_Target
            {
                static const float w[5] = { 0.227, 0.194, 0.122, 0.054, 0.016 };
                half3 sum = 0;
                float wsum = 0, asum = 0;
                for (int k = -4; k <= 4; k++)
                {
                    half4 c = tex2D(_MainTex, i.uv + _Dir.xy * k);
                    float g = w[abs(k)];
                    float ww = g * (c.a + 0.02);
                    sum += c.rgb * ww;
                    wsum += ww;
                    asum += c.a * g;
                }
                return half4(sum / wsum, asum);
            }
            ENDCG
        }

        // 2: keep only what is brighter than the threshold (for bloom)
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(v2f i) : SV_Target
            {
                half3 c = tex2D(_MainTex, i.uv).rgb;
                half br = max(c.r, max(c.g, c.b));
                half keep = max(br - _BloomParams.x, 0) / max(br, 1e-4);
                return half4(c * keep, 1);
            }
            ENDCG
        }

        // 3: composite
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(v2f i) : SV_Target
            {
                half4 s = tex2D(_MainTex, i.uv);
                s.a = tex2D(_DepthTex, i.uv).r;
                float coc = Coc(s.a);
                half3 small = tex2D(_BlurSmall, i.uv).rgb;
                half3 big = tex2D(_BlurBig, i.uv).rgb;
                half3 c = coc < 0.5 ? lerp(s.rgb, small, coc * 2.0) : lerp(small, big, coc * 2.0 - 1.0);

                float d = s.a * 100.0;
                float fog = saturate((d - _FogParams.x) / (_FogParams.y - _FogParams.x)) * _FogParams.z;
                c = lerp(c, _FogColor.rgb, fog);

                c += tex2D(_Bloom, i.uv).rgb * _BloomParams.y;
                c *= _Grade.w;

                // Soft shoulder: values under 0.8 stay as they are, brighter ones roll off instead of clipping.
                half3 over = max(c - 0.8, 0);
                c = min(c, 0.8) + over / (1.0 + over * 2.5);

                half lum = dot(c, half3(0.299, 0.587, 0.114));
                c = lerp(lum.xxx, c, _Grade.z);
                c = (c - 0.5) * _Grade.y + 0.5;
                c *= _Tint.rgb;

                float2 q = i.uv - 0.5;
                c *= saturate(1.0 - dot(q, q) * _Grade.x);
                return half4(saturate(c), 1);
            }
            ENDCG
        }
    }
}