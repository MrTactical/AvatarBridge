// The deform's own bake read and frame recovery, run over a renderer's GPU skin, each
// vertex's recovered root written out for HeldShapeFrameProbe to hold against its CPU
// mirror. Every point lands on one pixel; the fragment stage writes the buffer.
Shader "Hidden/AvatarBridge/YapsRootReadback"
{
    Properties
    {
        _YAPS_Bake ("YAPS baked data", 2D) = "black" {}
    }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            #include "UnityCG.cginc"
            #include "../Yaps/yaps_deform.cginc"

            ByteAddressBuffer _Skin;
            float _Stride;
            RWStructuredBuffer<float4> _Roots : register(u1);

            struct v2f
            {
                float4 pos : SV_POSITION;
                nointerpolation float4 root : TEXCOORD0;
                nointerpolation uint id : TEXCOORD1;
            };

            v2f vert(uint id : SV_VertexID)
            {
                uint at = id * (uint) _Stride;
                float3 p = asfloat(_Skin.Load3(at));
                float3 n = asfloat(_Skin.Load3(at + 12));
                float3 t = asfloat(_Skin.Load3(at + 24));
                YapsVertex baked = YapsReadBaked(id - (uint) max(_YAPS_BakeFirst, 0));
                YapsRoot root = YapsRecoverRoot(baked, p, n, t);
                v2f o;
                o.pos = float4(0, 0, 0.5, 1);
                o.root = float4(root.position, root.recovered);
                o.id = id;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                _Roots[i.id] = i.root;
                return 0;
            }
            ENDCG
        }
    }
}
