// AvatarBridge Touch: hands dent skin. Stateless: each vertex is moved from where it rests, every
// frame, by what is near it now. Nothing is carried between frames, so nothing can drift or stick.
//
// Every player's hands come from ChilloutVR's player arrays: the hand bone's position, and in w
// the gesture the player is making (synced like GestureLeft). The arrays carry no fingers and no
// hand rotation, so the hand is guessed: it points from an estimated shoulder through the wrist,
// its palm faces the skin it touches, and the gesture picks the finger joints. The joints, the
// shoulder and the skin thickness are medians measured from real avatar rigs in each gesture
// (touch_hand_template.cginc), in eye heights, so every player's hand is scaled to their avatar.
//
// Cost: one short loop over players keeps the first TOUCH_HANDS hands within reach of the vertex;
// the hand shapes are then tested unrolled. Shader Filtering cuts a [loop] by its instruction
// count, so the loop body stays small and the work after it is outside any loop.
#ifndef TOUCH_DENT_INCLUDED
#define TOUCH_DENT_INCLUDED

#ifndef TOUCH_HANDS
#define TOUCH_HANDS 4
#endif
#if TOUCH_HANDS > 4
#error TOUCH_HANDS is at most 4: the hands found are kept in one float4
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

#include "touch_hand_template.cginc"

// Root w is the player's viewpoint height, the unit the hand template is measured in.
float TouchScale(float4 root)
{
    return root.w > 0.05 ? clamp(root.w, 0.23, 9.3) : 1.55;
}

// How deep the skin at p goes for a ball of radius r round c, along the inward ray d. A ray through
// the ball goes to its far side; one passing beside it goes to c's depth, fading out by m, so the
// skin drapes over the ball with no crease at the dent's edge. Only if the ray meets the ball within
// `under` of the skin, fading out by twice that: one it first meets deeper, past a thin part or
// round a curved one, is on the far side and not this vertex's to wrap. Each ball by its own depth,
// or a neighbour's shallow edge would switch a deep ball on from one vertex to the next.
float TouchBallPush(float3 p, float3 d, float3 c, float r, float m, float under)
{
    float3 o = c - p;
    float t = dot(o, d);
    float side2 = max(dot(o, o) - t * t, 0);
    float halfChord = sqrt(max(r * r - side2, 0));
    float x = saturate((sqrt(side2) - r) / m);
    float push = side2 < r * r ? t + halfChord : max(t, 0) * (1 - x) * (1 - x);
    return push * saturate(2 - (t - halfChord) / under);
}

// How far vertex p moves inward along -n for capsule a-b of radius r: the deepest of three balls on
// its axis, the point nearest the inward ray and both ends. The ends matter for a finger pushed
// straight in, where the tip is deepest. Shapes already under the skin count, or a finger pressed
// in deeper than its own thickness would leave no mark, within the reach TouchBallPush allows.
// q: the axis point used.
float TouchCapsulePush(float3 p, float3 n, float3 a, float3 b, float r, float under, out float3 q)
{
    float3 d = -n, ba = b - a, w0 = p - a;
    float baba = max(dot(ba, ba), 1e-9);
    q = p;
    // Past this no ball on the axis both reaches p's ray and begins within 2 * under of it.
    float gap = length(w0 - ba * saturate(dot(w0, ba) / baba)) - r;
    if (gap >= 2 * under + 1.6 * r) return 0;
    float along = dot(d, ba), k2 = baba - along * along;
    float u = k2 > 1e-6 * baba ? saturate((dot(ba, w0) - along * dot(d, w0)) / k2) : (along > 0 ? 1 : 0);
    q = a + ba * u;
    float m = 0.6 * r;
    return max(TouchBallPush(p, d, q, r, m, under), max(TouchBallPush(p, d, a, r, m, under), TouchBallPush(p, d, b, r, m, under)));
}

void TouchKeep(float push, float3 q, inout float best, inout float3 bestQ)
{
    if (push > best) { best = push; bestQ = q; }
}

// One guessed hand against vertex p. side: 0 left, 1 right. other: the same player's other hand.
void TouchHand(float3 p, float3 n, float4 hand, float3 other, float4 root, float4 head, float4 chest, float side,
               float under, inout float best, inout float3 bestQ)
{
    float h = TouchScale(root);
    float3 w = hand.xyz;

    float3 up = head.xyz - chest.xyz;
    up = dot(up, up) > 1e-6 ? normalize(up) : float3(0, 1, 0);
    // This hand's side of the body, from the other hand: the wrist's way from the chest flips the
    // moment a hand reaches across, the other hand's way only when the hands cross, and a reach
    // forward mostly cancels in it. Hands close together say nothing, so there the chest takes over.
    float3 across = dot(other, other) > 1e-6 ? w - other : 0;
    across -= up * dot(across, up);
    float3 own = w - chest.xyz;
    own -= up * dot(own, up);
    float3 lateral = across + own * saturate(1 - length(across) / (0.1 * h));
    float latLen = length(lateral);
    float3 shoulder = chest.xyz + up * (TouchShoulder.x * h) + (latLen > 1e-4 ? lateral / latLen : 0) * (TouchShoulder.y * h);
    float3 a = w - shoulder;
    a = dot(a, a) > 1e-8 ? normalize(a) : -up;

    // Palm facing. A hand laid along the skin puts its palm on it; a hand pushed straight in keeps a
    // relaxed arm's facing, down and in. The skin's facing alone would turn a poking hand round its
    // own axis from one vertex to the next, and every finger would miss.
    float3 rest = -up - (latLen > 1e-4 ? lateral / latLen : 0);
    float3 pdRest = rest - a * dot(rest, a);
    pdRest = dot(pdRest, pdRest) > 1e-6 ? normalize(pdRest) : normalize(cross(a, abs(a.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
    float3 pd = -n - a * dot(-n, a);
    float lay = smoothstep(0.5, 0.85, length(pd));   // 0 pushed straight in, 1 within 30 degrees of flat
    pd = lerp(pdRest, dot(pd, pd) > 1e-6 ? normalize(pd) : pdRest, lay);
    pd = dot(pd, pd) > 1e-6 ? normalize(pd) : pdRest;
    float3 b = cross(a, pd);
    float3 thumb = side > 0.5 ? -b : b;
    // Template rows to world: along the hand, toward the thumb, toward the palm.
    float3x3 frame = float3x3(a, thumb, pd) * h;

    // Gesture: -1 open, 0 to 1 relaxed to fist (the trigger), 2 thumbs up, 3 gun, 4 point, 5 victory, 6 rock.
    float g = hand.w;
    bool squeeze = g > -0.5 && g < 1.5;
    int g0 = squeeze ? 1 : clamp((int) round(g) + 1, 0, 7);
    int g1 = squeeze ? 2 : g0;
    float t = squeeze ? saturate(g) : 0;

    float3 q;

    // Palm: one capsule under each metacarpal, heel to knuckle, as thick as the measured skin there.
    [unroll]
    for (int m = 0; m < 4; m++)
    {
        float4 c = TouchPalm[m];
        TouchKeep(TouchCapsulePush(p, n, w + mul(c.xzw, frame), w + mul(c.yzw, frame), TouchPalmRadius[m] * h, under, q), q, best, bestQ);
    }

    // Fingers, thumb to little: proximal to intermediate to distal to tip, as the gesture holds them.
    [unroll]
    for (int f = 0; f < 5; f++)
    {
        float3 r = TouchFingerRadius[f] * h;
        int k0 = g0 * 20 + f * 4, k1 = g1 * 20 + f * 4;
        float3 j0 = w + mul(lerp(TouchHandJoint[k0], TouchHandJoint[k1], t), frame);
        float3 j1 = w + mul(lerp(TouchHandJoint[k0 + 1], TouchHandJoint[k1 + 1], t), frame);
        float3 j2 = w + mul(lerp(TouchHandJoint[k0 + 2], TouchHandJoint[k1 + 2], t), frame);
        float3 j3 = w + mul(lerp(TouchHandJoint[k0 + 3], TouchHandJoint[k1 + 3], t), frame);
        // The tip point is the skin's end; the capsule's round cap must not reach past it.
        float3 tipDir = j3 - j2;
        j3 -= tipDir * (r.z / max(length(tipDir), r.z * 1.5));
        TouchKeep(TouchCapsulePush(p, n, j0, j1, r.x, under, q), q, best, bestQ);
        TouchKeep(TouchCapsulePush(p, n, j1, j2, r.y, under, q), q, best, bestQ);
        TouchKeep(TouchCapsulePush(p, n, j2, j3, r.z, under, q), q, best, bestQ);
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
        float h = TouchScale(_CVR_PlayerRootPositions[i]);
        float reach2 = 0.0324 * h * h;   // 0.18 eye heights: wrist to fingertip, with the rim
        float3 l = _CVR_PlayerLeftHandPositions[i].xyz;
        float3 r = _CVR_PlayerRightHandPositions[i].xyz;
        float3 dl = l - p, dr = r - p;
        // A select, not found[kept]: writing a vector at a loop index forces fxc to unroll the loop.
        if (dot(l, l) > 1e-6 && dot(dl, dl) < reach2) { found = int4(0, 1, 2, 3) == kept ? i * 2 : found; kept++; }
        if (kept < TOUCH_HANDS && dot(r, r) > 1e-6 && dot(dr, dr) < reach2) { found = int4(0, 1, 2, 3) == kept ? i * 2 + 1 : found; kept++; }
    }

    float under = max(maxDepth, 1e-5);
    float best = 0;
    float3 bestQ = p;
    [unroll]
    for (int k = 0; k < TOUCH_HANDS; k++)
    {
        if (found[k] < 0) continue;
        int pl = (int) found[k] >> 1;
        float side = (float) ((int) found[k] & 1);
        float4 hand = side > 0.5 ? _CVR_PlayerRightHandPositions[pl] : _CVR_PlayerLeftHandPositions[pl];
        float3 other = side > 0.5 ? _CVR_PlayerLeftHandPositions[pl].xyz : _CVR_PlayerRightHandPositions[pl].xyz;
        TouchHand(p, n, hand, other, _CVR_PlayerRootPositions[pl], _CVR_PlayerHeadPositions[pl],
                  _CVR_PlayerChestPositions[pl], side, under, best, bestQ);
    }

    // Soft limit: deep presses flatten out instead of pushing through the body.
    float push = maxDepth * (1 - exp(-best / under));
    if (push > 1e-6)
    {
        float3 moved = p - n * push;
        // Toward the shape's axis, but never past flat: a deep press holds the vertex above the
        // axis, and the whole way to it would turn the normal into the skin.
        float3 toAxis = bestQ - moved;
        float3 slope = toAxis - n * dot(toAxis, n) + n * max(dot(toAxis, n), 0.5 * push);
        float lean = saturate(push / (0.01 + push));
        n = normalize(lerp(n, normalize(slope), lean));
        p = moved;
    }
    return push;
}

#endif
