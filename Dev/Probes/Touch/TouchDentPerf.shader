// What the hand dent costs per vertex. Pass 0 runs TouchDent for every vertex of a 0.3 m square
// grid at the probe's fake hands, as a body part's vertex stage would; pass 1 runs nothing and is
// the floor to subtract. Every point lands behind the far plane, so nothing rasterises, but its
// position depends on the push, so the dent cannot be compiled out. Pass 2 is the print: the push
// and the bent normal over a 20 cm patch round a contact on a ball, or on a plate when the radius
// is 0, one point per pixel of a 256 square. Lives in
// Assets/AvatarBridge/Editor/DevTools when deployed, hence the relative include.
Shader "Hidden/TouchDentPerf"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        CGINCLUDE
        #pragma target 5.0
        #include "UnityCG.cginc"
        #include "../Touch/touch_dent.cginc"

        float3 _PerfOrigin;

        struct v2f { float4 pos : SV_POSITION; };

        v2f vertDent(uint id : SV_VertexID)
        {
            float3 p = _PerfOrigin + float3((id & 1023) / 1024.0 * 0.3 - 0.15, ((id >> 10) & 1023) / 1024.0 * 0.3 - 0.15, 0);
            float3 n = float3(0, 0, -1);
            float push = TouchDent(p, n, 0.04);
            v2f o;
            o.pos = float4((push + p.x + n.y) * 1e-9 + id * 1e-12, 0, 2, 1);
            return o;
        }

        v2f vertFloor(uint id : SV_VertexID)
        {
            v2f o;
            o.pos = float4(id * 1e-12, 0, 2, 1);
            return o;
        }

        fixed4 frag(v2f i) : SV_Target { return 0; }

        float4 _PrintCentre;   // the ball: centre, radius
        float3 _PrintDir, _PrintT1, _PrintT2;

        struct v2fPrint { float4 pos : SV_POSITION; float push : TEXCOORD0; float facing : TEXCOORD1; };

        v2fPrint vertPrint(uint id : SV_VertexID)
        {
            float2 uv = (float2(id & 255, id >> 8) + 0.5) / 256.0;
            float2 t = (uv * 2 - 1) * 0.1;
            bool flat = _PrintCentre.w <= 0;
            float3 n = flat ? _PrintDir : normalize(_PrintDir * _PrintCentre.w + _PrintT1 * t.x + _PrintT2 * t.y);
            float3 p = flat ? _PrintCentre.xyz + _PrintT1 * t.x + _PrintT2 * t.y : _PrintCentre.xyz + n * _PrintCentre.w;
            float3 n0 = n;
            v2fPrint o;
            o.push = TouchDent(p, n, 0.04);
            o.facing = dot(n, n0);
            o.pos = float4(uv * 2 - 1, 0.5, 1);
            return o;
        }

        // r: the push, g: how far the dented normal still faces the old one.
        float4 fragPrint(v2fPrint i) : SV_Target { return float4(i.push, i.facing, 0, 0); }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vertDent
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vertFloor
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vertPrint
            #pragma fragment fragPrint
            ENDCG
        }
    }
}
