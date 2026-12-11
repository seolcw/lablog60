// Lit pixel-art surface for the HD-2D stage: point-sampled texture, real-time lights and shadows, alpha cutout.
// The alpha channel of the render target receives eye depth / 100, which the post pass uses for depth of field and fog.
Shader "Lab/Hd2dLit"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        [HDR] _Emission ("Emission", Color) = (0,0,0,0)
        _Cutoff ("Cutoff", Range(0,1)) = 0.5
        _Flash ("Flash", Range(0,1)) = 0
        _SpriteNormal ("Face the camera (sprites)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert finalcolor:fin alphatest:_Cutoff addshadow fullforwardshadows keepalpha
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        half4 _Emission;
        half _Flash;
        half _SpriteNormal;

        struct Input
        {
            float2 uv_MainTex;
            fixed4 color : COLOR;
            float eyeDepth;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            // Sprite meshes have no normals: light them as a flat card facing the camera.
            if (_SpriteNormal > 0.5) v.normal = float3(0, 0, -1);
            COMPUTE_EYEDEPTH(o.eyeDepth);
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            c.rgb *= IN.color.rgb; // alpha stays out of it: the shadow pass has no vertex color and would clip everything
            // Hit flash: a flat near-white silhouette that ignores the lights, so it glows evenly without burning out.
            o.Albedo = c.rgb * (1.0 - _Flash);
            o.Emission = c.rgb * _Emission.rgb + _Flash * 0.96;
            o.Alpha = c.a;
        }

        void fin(Input IN, SurfaceOutput o, inout fixed4 color)
        {
            #ifdef UNITY_PASS_FORWARDADD
                color.a = 0; // additive light passes must not change the stored depth
            #else
                color.a = saturate(IN.eyeDepth / 100.0);
            #endif
        }
        ENDCG
    }
}