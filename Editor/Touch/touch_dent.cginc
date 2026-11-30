// AvatarBridge Touch: hands dent skin. Stateless: each vertex is moved from where it rests, every
// frame, by what is near it now. Nothing is carried between frames, so nothing can drift or stick.
//
// Every player's hands come from ChilloutVR's player arrays: the hand bone's position, and in w
// the gesture the player is making (synced like GestureLeft). The arrays carry no fingers and no
// hand rotation, so the hand is guessed: it points from an estimated shoulder through the wrist,
// its palm faces the skin it touches, and the gesture says which fingers are out. A point leaves
// one fingertip, an open hand a palm and four fingers, a fist its knuckles.
//
// Cost: one short loop over players keeps the first TOUCH_HANDS hands within reach of the vertex;
// the hand shapes are then tested unrolled. Shader Filtering cuts a [loop] by its instruction
// count, so the loop body stays small and the work after it is outside any loop.
#ifndef TOUCH_DENT_INCLUDED
#define TOUCH_DENT_INCLUDED

#ifndef TOUCH_HANDS
#define TOUCH_HANDS 4
#endif

// Declared at the client's capacity: Unity locks an array's size at first bind. The macros, not a
// bare cbuffer: a surface shader's analysis pass refuses the keyword.
CBUFFER_START(TouchPlayers)
float4 _CVR_PlayerRootPositions[255];
float4 _CVR_PlayerHeadPositions[255];
float4 _CVR_PlayerChestPositions[255];
float4 _CVR_PlayerLeftHandPositions[255];
float4 _CVR_PlayerRightHandPositions[255];
#ifndef YAPS_RESOLVE_INCLUDED
float4 CVRGlobalParams1;   // y: how many players the arrays hold
#endif
CBUFFER_END

// Root w is the player's viewpoint height; 1.55 m is an adult's.
float TouchScale(float4 root)
{
    return root.w > 0.05 ? clamp(root.w / 1.55, 0.15, 6.0) : 1.0;
}

// How far vertex p moves inward along -n to leave capsule a-b of radius r, plus a soft rim out to
// 1.6 r whose slope fades to zero, so the dent has no crease at its edge. q: the axis point used.
float TouchCapsulePush(float3 p, float3 n, float3 a, float3 b, float r, out float3 q)
{
    float3 ab = b - a;
    float u = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-9));
    q = a + ab * u;
    float3 o = p - q;
    float d2 = dot(o, o);
    float along = dot(o, -n);
    float hard = d2 < r * r ? sqrt(max(along * along - d2 + r * r, 0)) - along : 0;
    float soft2 = 2.56 * r * r;
    float rim = max(soft2 - d2, 0);
    float soft = 0.2 * rim * rim / (soft2 * r);
    return max(hard, soft);
}

void TouchKeep(float push, float3 q, inout float best, inout float3 bestQ)
{
    if (push > best) { best = push; bestQ = q; }
}

// One guessed hand against vertex p. side: 0 left, 1 right.
void TouchHand(float3 p, float3 n, float4 hand, float4 root, float4 head, float4 chest, float side,
               inout float best, inout float3 bestQ)
{
    float s = TouchScale(root);
    float3 w = hand.xyz;

    float3 up = head.xyz - chest.xyz;
    up = dot(up, up) > 1e-6 ? normalize(up) : float3(0, 1, 0);
    float3 out_ = w - chest.xyz;
    float3 lateral = out_ - up * dot(out_, up);
    float latLen = length(lateral);
    float3 shoulder = chest.xyz + up * (0.12 * s) + (latLen > 1e-4 ? lateral / latLen : 0) * (0.16 * s);
    float3 a = w - shoulder;
    a = dot(a, a) > 1e-8 ? normalize(a) : -up;

    // Palm toward the skin: the skin's own facing, square to the hand.
    float3 pd = -n - a * dot(-n, a);
    pd = dot(pd, pd) > 1e-6 ? normalize(pd) : normalize(cross(a, abs(a.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
    float3 b = cross(a, pd);
    float3 thumb = side > 0.5 ? -b : b;

    // Gesture: -1 open, 0 to 1 relaxed to fist, 2 thumbs up, 3 gun, 4 point, 5 victory, 6 rock.
    float g = hand.w;
    int named = (int) round(g);
    float curl = g < -0.5 ? 0 : (g <= 1.5 ? lerp(0.25, 1.0, saturate(g)) : 1.0);
    float4 outFinger = named == 3 ? float4(1, 0, 0, 0)    // index, middle, ring, pinky
                     : named == 4 ? float4(1, 0, 0, 0)
                     : named == 5 ? float4(1, 1, 0, 0)
                     : named == 6 ? float4(1, 0, 0, 1) : 0;
    float thumbOut = named == 2 || named == 3 ? 1 : 1 - curl;

    float3 q;
    float3 knuckles = w + a * (0.095 * s);

    // Palm: two capsules side by side, wrist to knuckles.
    float palmR = 0.019 * s;
    float3 palmA = w + a * (0.025 * s), palmB = knuckles - a * (0.008 * s);
    TouchKeep(TouchCapsulePush(p, n, palmA + thumb * (0.016 * s), palmB + thumb * (0.016 * s), palmR, q), q, best, bestQ);
    TouchKeep(TouchCapsulePush(p, n, palmA - thumb * (0.016 * s), palmB - thumb * (0.016 * s), palmR, q), q, best, bestQ);

    // A closed hand's front: the folded fingers, across the knuckles.
    float fistR = 0.021 * s * curl;
    if (fistR > 0.004 * s)
    {
        float3 front = knuckles + a * (0.012 * s) + pd * (0.01 * s * curl);
        TouchKeep(TouchCapsulePush(p, n, front + thumb * (0.026 * s), front - thumb * (0.026 * s), fistR, q), q, best, bestQ);
    }

    // Fingers: index on the thumb side. Each shortens as the hand closes, unless the gesture holds it out.
    float fingerR = 0.0085 * s;
    float4 length_ = float4(0.075, 0.085, 0.080, 0.065) * s;
    float4 offset = float4(0.027, 0.009, -0.009, -0.027) * s;
    float4 back = float4(0, 0, 0.003, 0.010) * s;
    [unroll]
    for (int f = 0; f < 4; f++)
    {
        float len = length_[f] * max(outFinger[f], 1 - curl);
        if (len < fingerR) continue;
        float3 base = knuckles + thumb * offset[f] - a * back[f];
        TouchKeep(TouchCapsulePush(p, n, base, base + a * (len - fingerR), fingerR, q), q, best, bestQ);
    }

    float thumbLen = 0.06 * s * thumbOut;
    if (thumbLen > fingerR)
    {
        float3 tb = w + a * (0.03 * s) + thumb * (0.03 * s);
        float3 td = normalize(a * 0.6 + thumb * 0.8);
        TouchKeep(TouchCapsulePush(p, n, tb, tb + td * thumbLen, 0.0095 * s, q), q, best, bestQ);
    }
}

// Moves world-space vertex p inward along its normal n, by every player's hands near it, never
// deeper than maxDepth. Returns how far it moved; n is tilted to the dent's slope for lighting.
float TouchDent(inout float3 p, inout float3 n, float maxDepth)
{
    int count = min((int) round(CVRGlobalParams1.y), 255);
    float4 found = -1;
    int kept = 0;

    [loop]
    for (int i = 0; i < count && kept < TOUCH_HANDS; i++)
    {
        float s = TouchScale(_CVR_PlayerRootPositions[i]);
        float reach2 = 0.0784 * s * s;   // 0.28 m: wrist to fingertip, with the rim
        float3 l = _CVR_PlayerLeftHandPositions[i].xyz;
        float3 r = _CVR_PlayerRightHandPositions[i].xyz;
        float3 dl = l - p, dr = r - p;
        // A select, not found[kept]: writing a vector at a loop index forces fxc to unroll the loop.
        if (dot(l, l) > 1e-6 && dot(dl, dl) < reach2) { found = int4(0, 1, 2, 3) == kept ? i * 2 : found; kept++; }
        if (kept < TOUCH_HANDS && dot(r, r) > 1e-6 && dot(dr, dr) < reach2) { found = int4(0, 1, 2, 3) == kept ? i * 2 + 1 : found; kept++; }
    }

    float best = 0;
    float3 bestQ = p;
    [unroll]
    for (int k = 0; k < TOUCH_HANDS; k++)
    {
        if (found[k] < 0) continue;
        int pl = (int) found[k] >> 1;
        float side = (float) ((int) found[k] & 1);
        float4 hand = side > 0.5 ? _CVR_PlayerRightHandPositions[pl] : _CVR_PlayerLeftHandPositions[pl];
        TouchHand(p, n, hand, _CVR_PlayerRootPositions[pl], _CVR_PlayerHeadPositions[pl],
                  _CVR_PlayerChestPositions[pl], side, best, bestQ);
    }

    // Soft limit: deep presses flatten out instead of pushing through the body.
    float push = maxDepth * (1 - exp(-best / max(maxDepth, 1e-5)));
    if (push > 1e-6)
    {
        float3 moved = p - n * push;
        float3 toAxis = bestQ - moved;
        float lean = saturate(push / (0.01 + push));
        n = normalize(lerp(n, dot(toAxis, toAxis) > 1e-10 ? normalize(toAxis) : n, lean));
        p = moved;
    }
    return push;
}

#endif
