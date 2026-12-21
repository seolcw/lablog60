// A portal surface for the HD-2D stage. It shows a picture that a second camera rendered,
// looked up at the place where this surface lands on the screen of the camera given in _PortalVP.
// With the player's own camera in _PortalVP the picture lines up with the world behind the door;
// with a fixed camera it turns into a flat poster. Alpha receives eye depth / 100 like Hd2dLit.
Shader "Lab/Hd2dPortal"
{
    Properties
    {
        _MainTex ("Portal picture", 2D) = "black" {}
        [HDR] _Color ("Color", Color) = (1,1,1,1)
        _Cutoff ("Cutoff", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            half4 _Color;
            float4x4 _PortalVP; // projection * view of the camera whose screen the picture was made for

            struct v2f { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float depth : TEXCOORD1; };

            v2f vert(appdata_full v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.depth = -UnityObjectToViewPos(v.vertex).z;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float4 clip = mul(_PortalVP, float4(i.world, 1.0));
                float2 uv = clip.xy / clip.w * 0.5 + 0.5;
                half3 c = tex2D(_MainTex, uv).rgb * _Color.rgb;
                return half4(c, saturate(i.depth / 100.0));
            }
            ENDCG
        }
    }
}
