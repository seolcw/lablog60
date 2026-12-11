// Replacement shader: draws every cutout object of the HD-2D stage as eye depth / 100.
// The post pass reads this for depth of field and fog. Glows (RenderType Transparent) are skipped on purpose.
Shader "Hidden/Lab/Hd2dDepth"
{
    Properties { _MainTex ("", 2D) = "white" {} _Cutoff ("", Float) = 0.5 }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half _Cutoff;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float depth : TEXCOORD1; fixed alpha : TEXCOORD2; };

            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.depth = -UnityObjectToViewPos(v.vertex).z;
                o.alpha = v.color.a;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                clip(tex2D(_MainTex, i.uv).a * i.alpha - _Cutoff);
                float d = saturate(i.depth / 100.0);
                return float4(d, d, d, 1);
            }
            ENDCG
        }
    }
}