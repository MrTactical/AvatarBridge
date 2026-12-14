// The deform's own mapping from a vertex to its bake entry (YapsBakeIndex), written per
// vertex, so a test can check it where no view draws: a second copy hides in every debug
// view. Lives in Assets/AvatarBridge/Editor/DevTools when deployed, hence the relative include.
Shader "Hidden/YapsBakeIndexProbe"
{
    SubShader
    {
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #pragma multi_compile_local _ YAPS_DUPLICATE
            #include "UnityCG.cginc"
            #include "../Yaps/yaps_deform.cginc"

            RWStructuredBuffer<float4> _YapsIndexOut : register(u1);

            struct appdata
            {
                float4 vertex : POSITION;
                uint id : SV_VertexID;
            };

            float4 vert(appdata v) : SV_POSITION
            {
                bool copy2;
                uint at = YapsBakeIndex(v.id, copy2);
                _YapsIndexOut[v.id] = float4(at, copy2 ? 1 : 0, 1, 0);
                return UnityObjectToClipPos(v.vertex);
            }

            float4 frag() : SV_Target { return 0; }
            ENDCG
        }
    }
}
