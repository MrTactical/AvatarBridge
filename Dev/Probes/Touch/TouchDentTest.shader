// A plain lit material with the hand dent, for the Touch spike: the probe's films and a test
// part worn in game. The shadow caster dents too, so a press shades itself.
Shader "AvatarBridge/Touch Dent Test"
{
    Properties
    {
        _Color ("Color", Color) = (0.86, 0.66, 0.6, 1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0, 1)) = 0.35
        _TouchMaxDepth ("Deepest dent (m)", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow fullforwardshadows
        #pragma target 5.0
        #include "Assets/AvatarBridge/Editor/Touch/touch_dent.cginc"

        sampler2D _MainTex;
        fixed4 _Color;
        half _Glossiness;
        float _TouchMaxDepth;

        struct Input { float2 uv_MainTex; };

        void vert(inout appdata_full v)
        {
            float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 n = UnityObjectToWorldNormal(v.normal);
            TouchDent(p, n, _TouchMaxDepth);
            v.vertex.xyz = mul(unity_WorldToObject, float4(p, 1)).xyz;
            v.normal = normalize(mul(n, (float3x3) unity_ObjectToWorld));
        }

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, i.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
