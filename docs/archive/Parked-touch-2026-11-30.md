# Parked: Touch, 2026-11-30

Joe tested the hand dent prop in game on 2026-11-30 and parked Touch: "it's not working the way I want, and
every time we get close, there's always issues with it that are just unfixable until WASM or scripting".
The limit is the input, not the shader. The player arrays give each hand one point and a gesture, with no
fingers and no hand rotation, so every other player's hand is a guess.

Revisit when ChilloutVR gives avatars scripting (WASM) or finger and hand rotation data.

The code is in git at `584816b6` and gone from the tree:
`git checkout 584816b6 -- Editor/Touch Editor/Touch.meta Dev/Probes/Touch` brings it back. The Toolkit
audit (step 0, 13 cards to 9) stays; it stands on its own. The plan below is as it stood, with what the
spikes found in section 12.

## Open from the dent's cold review (2026-11-30), not fixed yet

- `touch_dent.cginc` declares `CVRGlobalParams1` unless `yaps_resolve.cginc` came first; included the other way round
  they clash. Needs a guard in `yaps_resolve.cginc`, so a FreshCompileTimeTest run.
- Thin parts: a hand pressed in further than the part is thick pushes the skin out through the far side.
- The palm-facing blend switches at `lay` about 0.5; a hand coming down onto skin that faces it from above can flip there.
- Scale: the normal-tilt constant (0.01) and the maximum depth are metres, not eye heights; a tiny or huge avatar's dent
  bends light like a 1.55 m one.
- Tangents are not bent with the normal, so normal maps on a dent shade slightly wrong.
- Cost counts once per pass: ForwardAdd and shadow casters each run the dent again.
- The 4-hand cap: a fifth hand in reach is dropped at once, so a dent can pop when a hand enters or leaves a crowd.
- Crossed hands still put the guessed shoulder on the wrong side. The arrays carry no body facing, so a hand reaching
  forward while the other hangs at the side still leans the shoulder guess forward.

---

# Touch: attack plan

PLAN ONLY, 2026-11-30. Nothing here is built. Joe approves the plan and the decisions in section 8 before any spike starts.

Built from three sources: a fact sheet of every channel a ChilloutVR avatar has (each fact tagged proven in game, measured in the editor, or believed), the squash and live tissue lessons in `archive/Parked-squash-2026-11-29.md`, and today's YAPS code. An adversarial review of the first draft found 14 problems, and this version folds them in.

## 1. What it is

**One system**, not a set of features:

- **The contact field:** where every avatar's touchable parts are, and what is touching them.
- **The deformation pass:** how a mesh answers the field. Plugs bend, sockets open, soft flesh dents. It is kept apart from the user's shading as far as the patcher allows.
- **Reactions:** the wearer's animator gets standard parameters, so sounds, faces and toggles can answer a touch.

Plugs, sockets, soft flesh, haptics and a partner's hips are all just things that read or write the field. Squash comes back as one of them: what soft flesh does when the field says something presses it.

**Where it lives** (Joe, 2026-11-30: "AvatarBridge Touch"):

- **AvatarBridge Touch, in the Toolkit, in the public package:** the field, the deformation pass, reactions, and the SFW uses (hands pressing flesh, headpats).
- **YAPS stays the 18+ add-on, with the same name:** plugs, sockets, portals and haptics move onto the shared field instead of carrying their own. The add-on already ships the Toolkit's files, so add-on users get Touch with it.
- The public build stops pruning all of `Runtime`; it prunes only YAPS's runtime parts.

**Everything sleeps by default.** An avatar takes part only when something touchable or responsive is added. Each response is its own opt-in.

## 2. Step 0: the Toolkit audit

Touch must not land on dead weight. Before any spike, every Toolkit card gets a keep, merge or cut verdict, with the reason, checked against what ChilloutVR, CCK 4 and the converter do today, and against the other cards. Joe approves the list; nothing is removed before that.

**DONE 2026-11-30, approved by Joe.** 13 cards became 9:
- **Cut: Height slider.** ChilloutVR scales every avatar itself since GS2 went stable (2026-11-23), and moving the card's slider switches that off. The converter's off-by-default option stays.
- **Merged: Free wins into What this avatar costs.** Its Fix it already ran the same tidy.
- **Merged: PhysBones to cloth and VRChat accessories into VRChat parts on this avatar.**
- **Merged: Audio limits and Mesh bounds into Runtime fixes,** one press. Sources tagged Long Range Audio now keep their 2D and their reach.
- **Also in this package** lost its Avatar Tester row (step 1 opens the tester). **Check before upload** stops repeating the survey's unused parameters on an avatar.
- **Kept:** Check before upload (it replaces the shared rules with the CCK's own on CCK 4, and checks swapped-in materials the CCK misses), What this avatar does, What this avatar costs, Store description, Stereo shaders, Face: visemes and blink, Merge animators (the weakest; first to cut if leaner is wanted).
- **Correction to the suspects:** Stereo shaders, Runtime fixes and Face are the only fixes an unconverted avatar gets. Setup mode does not run stereo, audio or bounds.

## 3. The field: what it carries

Two layers, read the same way by any consumer:

| Layer | Who publishes | What it carries | Cost |
|---|---|---|---|
| **Body points** | Every player, automatically: CVR's `_CVR_Player*Positions[255]` arrays. Index 0 is the viewer. | 8 points per player: root, head, chest, hips, both hands, both feet. Positions only. | Free to publish, and proven in game for hands. **Reading them per vertex is not free** (see S5). |
| **Shapes** | Touch avatars only, drawn into today's screen atlas. | Today: sockets (position, facing, kind, tags, owner). Added: plug tips, and optional surface patches (a point, a normal, a radius). | One named grab per camera, plus today's paint-back grab. |

A body point is a bone, not a surface. A hand point is the hand bone, not the palm, and the hips are one point with no direction. Each kind gets a radius and an offset measured in S6. A partner's hips will read as a ball unless patches are built (decision 6).

**Fingers.** Joe, 2026-11-30: people want deformation all the way down to the fingers. The arrays carry no fingers and no hand rotation, but each hand's w holds the player's gesture (synced like GestureLeft: -1 open, 0 to 1 relaxed to fist, 2 thumbs up, 3 gun, 4 point, 5 victory, 6 rock). So every player's hand is guessed: it points from an estimated shoulder through the wrist, its palm faces the skin it touches, and the gesture says which fingers are out. That gives three levels:
- **The toucher wears a Touch avatar (later, S10):** its real fingertips go into the atlas and correct the guess.
- **Everyone else:** a gesture-shaped print from the arrays: one fingertip for a point, palm and four fingers for an open hand, knuckles for a fist. The hand is data-built: each gesture's finger joints and where the shoulder sits are medians measured on 53 real avatar rigs, and the fingertips, finger thickness and a palm of four capsules come from those rigs' posed skin, all in eye heights, so it scales to each player's avatar. Its palm faces the skin when laid along it, and a relaxed arm's way (down and in) when pushed straight in. Wrong where the wrist bends or the fingers curl in a way the gesture does not say.
- **On every avatar,** a dent can be no finer than the skin's own vertex spacing. A low-poly chest with vertices 1 to 2 cm apart shows a soft hand print, not five fingers. The setup reports the spacing on each dented part.

A consumer asks with a point and a radius. It gets back up to 4 nearest contacts: position, normal (shapes only), kind, owner, and depth. "How hard" means depth only in v1.

## 4. Architecture: the recommendation

**Transport: body points for hands and bodies, the atlas for shapes, and the grab gated only if S1 says it must be.**

- Hands and bodies cost nothing to publish and cover every player, Touch or not.
- The atlas stays for sockets, plug tips and patches, which the arrays cannot express. Protocol 9, the DPS light digits, the SPS pointer names and the owner id all stay as they are.
- **The search runs once per plug, not once per vertex, but only if S3 proves it can.** A resolver renderer would run the 27-cell search once and write the answer into a margin row, so the plug's vertices read 1 or 2 values. The catch: a resolver reading the atlas before this camera's grab sees whatever the global held, possibly another camera's grab with a different layout. If S3 fails, the fallback is two named grabs with the resolver between them, costed against S1's per-grab slope. If that also fails, the per-vertex search stays.

**Deformation: a stateless dent, a new patcher role beside Plug and Socket.**

- Each vertex pushes out along a sphere or capsule around each nearby contact, so it wraps round and is never flat. Depth is the maximum over contacts, never a sum, and is clamped to the part's own radius.
- **There is no carried state:** no helper skin, no textures carried between frames, no parser, no Blitter. Every squash root cause in section 6 came from carried state.
- **The per-vertex player scan is the real cost.** 255 players times 8 points per vertex, on every pass (both eyes, caster, mirrors, portrait), is orders of magnitude above the old light dent. A loop that long is also cut by Shader Filtering at limit 128. So the dent first rejects players by distance once per part (from the object's position), then scans a fixed handful. S5 measures this before any dent is designed further.
- **Fingers make the resolver essential.** Reading ten fingertips per vertex out of the atlas would bring back the search the resolver exists to remove. So a dented part gets its own resolver: once per part, it writes the nearest fingertips (up to 16) into a margin row, and each vertex tests that fixed short list, unrolled. If S3 rules out every resolver, fingers fall back to the gesture guess, which needs no resolver.

**Reactions and haptics go through what already works.** CVR contacts fire on the wearer only, written straight to synced parameters (today's `YAPS/<socket>/Depth` pattern). OGB and OSC read the same names.

Two limits are stated plainly:
- A non-Touch player's hand dents flesh, from the arrays, but fires no reaction or haptic: it has no contact sender. Reactions need a Touch avatar on both ends.
- With the Cameras filter off, the arrays are gone, so the dent rests and the plugs fall back to lights.

**What gating can and cannot do.** Idle cost near zero is only possible in a room where every YAPS avatar has been rebuilt on Touch. An avatar built with 5.0.4 or older always grabs, and the grab is shared, so one old avatar puts everyone at full active cost. A gate must switch the writers too, or their dots show in void and transparent cameras. And a 1.5 m "near" contact on every avatar spends the instance's 512 overlapping pairs, which in a crowd can block real touches. So the gate is built only if S1 finds the grab expensive, and S7 counts pairs before it ships.

## 5. Weight budget

Proposed numbers; Joe sets the final ones (decision 3). Everything is measured on Joe's 4080 in game. A tester with a weak card (1070 or 1660 class) is recruited before S1, so the weak-card column is a real figure, not an estimate.

| Item | 4080 (Joe) | Weak card (tester) |
|---|---|---|
| Idle, nothing near, only rebuilt avatars present | ≤ 0.03 ms a VR frame | ≤ 0.08 ms |
| Active per camera: grabs, writers, resolvers | ≤ 0.15 ms | ≤ 1.0 ms |
| Dent per dented part (60k vertices), all passes | from S5, set then | from S5 |
| Plug after the resolver | ≤ 50% of today's plug on the same card | same |
| New sync bits | the gate bool (if built) plus Phase 4's names, listed per part and per avatar and checked against the 3200 cap | |
| Shader properties added per patched shader | ≤ 20 on top of today's ~124, counted for the dent's radius, clamp and per-kind settings | |
| Fresh fxc compile of a patched body | ≤ +15% over today's plug-only patch | |
| First-load hitch, new DXBC per avatar | ≤ 40 KB | |
| Upload size | ≤ +0.5 MB per avatar | |
| Shader Filtering at loop limit 128 | identical output, tested with more than 128 players faked | |

## 6. Squash's return, failure by failure

| Old failure | Root cause | Under Touch |
|---|---|---|
| Exploded in first person, and on remote copies | Frozen helper skin, carried state | No helper skin, no state |
| Shader Filtering gave loops one pass | Heavy `[loop]` | Per-part prefilter, fixed scan, tested at 128 |
| Flat one-sided push, drag slit | Summed shares, flat seam | Sphere or capsule per contact, max not sum |
| Cone stretch, a let-go hand threw the tissue | The push moved the part; carried speed | Dent only, clamped; a fist only changes radius |
| Bursts, flicker, `Squeeze` read 0 | Parser readback lag, coupled texels | No parser, no texels |
| Snap and teleport tore the tissue | Carried state | One frame of correct dent |
| 0-vertex `Jelly_Skin` | Asset saved empty | No generated mesh |
| 9 s load freeze, 6-minute upload, 128 to 143 s first compile | 44k-instruction step, heavy includes | No step shader; S4 times the dent's compile and hitch first |
| What Joe saw and the renders differed | Editor fakes | Judged in game only |
| Setup order confused testers | UI flow | Parts, then build, then test, from day one |
| **Out of v1:** wobble, jiggle after a slap, give-back, grip | All need state | Joe's call (decision 4) |

## 7. Spikes, in order

**Measuring in game.** Every spike uses the SteamVR frame graph (GPU ms) on a quiet machine. Each test avatar has an **amplifier** toggle that adds N copies of the thing measured. For grabs, each copy uses its own name, so each one really copies the screen. A 0.05 ms effect becomes 0.4 to 0.8 ms and stands clear of the graph's roughly 0.1 ms noise; the cost per unit is the slope. Anything about motion or timing is recorded, not judged by eye: a slow-motion capture, or a debug shader that flashes on each change, filmed.

Each spike lists: question, setup, pass bar (set now), and the move if it fails.

**S0. Toolkit audit.** Section 2. Joe approves the list.

**S1. The grab's cost in game, per camera.**
- **Setup:** toggles for 0, 4, 8 and 16 extra distinct named grabs. Joe reads the GPU ms standing still in a quiet world, then with a mirror in view, with the portrait open, and with MSAA at 2x and 4x. The weak-card tester repeats it.
- **Pass:** ≤ 0.10 ms per grab with no mirror on the 4080, and MSAA adds ≤ 50%.
- **Fail:** above 0.15 ms per grab makes gating (S7) mandatory, and the paint-back must go (S2).

**S2. The paint-back grab: its cost, and whether it is needed.**
- **Setup:** a toggle that turns the paint-back off. Joe reads the ms, then looks at the screen corner in a void world, in the portrait and in a transparent camera.
- **Pass:** it costs under 40% of one S1 grab, or the dots without it show only in void cameras.
- **Fail:** restore the rect only, or accept dots in void cameras.

**S3. Whose grab does a resolver read?**
- **Setup:** writers paint a colour that names the camera (left eye, mirror, portrait, by target size). A resolver drawn before the grab copies that pixel onto a quad above Joe's head. Mirror and portrait on and off, recorded.
- **Pass:** the read before the grab always comes from the same camera's previous frame, and that layout decodes.
- **Fail:** test the two-grab design (resolver between two named grabs) against S1's slope. If that costs more than the per-vertex search saves, the search stays.

**S4. Compile and hitch with the dent role.** Runs alongside the dent's first draft.
- **Setup:** an editor timing script on a patched body: fresh fxc compile and first-draw DXBC size.
- **Pass:** the section 5 budget.
- **Fail:** the dent leaves the shadow caster, or splits into its own variant.

**S5. The dent's per-vertex player scan.**
- **Setup:** an editor probe, GPU held busy, on a 60k body times every camera pass, with 255 fake players: full scan against the per-part prefilter. Then Filtering at 128 with more than 128 faked.
- **Pass:** the prefiltered dent fits a budget Joe accepts, and Filtering gives identical output.
- **Fail:** fewer points (hands only), or the dent dies (kill criterion K2).

**S6. Body-point precision and range.**
- **Setup:** a debug shader draws a dot at every array point and flashes on each update. Joe and a partner touch chests; recorded at 1 m, 10 m and, if possible, in a busy instance.
- **Pass:** hand dot within 4 cm of the palm, locally and remotely. At least 20 updates a second within 2 m, counted from the recording. No zeroed or frozen points for visible players.
- **Fail:** a fixed per-kind offset if the error is steady; the hands dent dies if it is noisy (K3).

**S7. The proximity gate.** Only if S1 is costly.
- **Setup:** a wearer contact writes a synced bool straight, with no animator driver (the clobber trap), and switches the clear, the grab and the writers. Joe reads the ms with a partner far and near, the partner walks in, recorded. The overlapping-pair count is read in a busy instance.
- **Pass:** idle within noise of no avatar; remote first-touch lag ≤ 300 ms; no visible pop at walking speed; the pair count does not crowd out real touches.
- **Fail:** a wider trigger, or no gate.

**S8. The resolver's saving.**
- **Setup:** an editor probe, GPU held busy: today's plug against the resolver plus 2-tap vertices. Then Joe moves a plug into a socket at 1 m/s, filmed in slow motion.
- **Pass:** plug GPU time cut by at least 50%, and no gap between plug and socket at 1 m/s.
- **Fail:** keep the search, and add a resolver "nothing here" flag that saves only the idle cost.

**S10. Fingertips.**
- **Setup:** a test avatar writes its ten fingertips into the atlas, and a dented test part runs its own resolver. Joe presses a partner's soft part with an open hand, then a squeeze, filmed from both screens. An editor probe loads 20 avatars of fingertips (200 shapes) for clashes and resolver cost.
- **Pass:** each finger leaves its own dent on a part dense enough to show it, on both screens. Clashes at most 1 per 1000 frames within range. Resolver plus finger tests within the dent budget.
- **Fail:** fingers fall back to the palm ball. If the resolver itself fails, see S3.

**S9. In-game checks, folded into the Phase 1 and 2 sessions.**
- **Remote match:** the dent's shape matches on both screens. Both are recorded with a visible clock, or only the shape is compared.
- **Own view:** the dent shows in first person, desktop and VR, and in the mirror.
- **Filters:** with the Cameras filter off or custom shaders blocked, the viewer sees the rest shape and lights-only plugs, with no explosion and no error spam.
- **Weight:** the weak-card tester reports no stutter.

**Order:** S0, then S1, S2 and S3 together (one avatar, one session; S3 now decides fingers too), then S8, then S4 and S5 with the dent's first draft, then S6, then S10, then S7 only if S1 was costly. S9 runs inside the phases.

## 8. Decisions for Joe (default in brackets)

1. **Where it lives.** DECIDED 2026-11-30: AvatarBridge Touch, in the Toolkit, public package; YAPS stays the 18+ add-on on top.
2. **What comes first.** [Phase 1, lighter plugs, before any new feature: weight was the worry, and it helps every user.]
3. **The weight budget numbers in section 5.** [As proposed, final after S1 and S5.]
4. **v1 is depth only:** no wobble, no velocity, no grip. [Yes; stateful ideas need their own plan.]
5. **Old avatars.** Idle cost is only reached when every YAPS avatar in the room is rebuilt. [Rebuild prompts in the setup window and release notes, no forced change.]
6. **Surface patches** for a partner's hips or belly, beyond the 8 body points. [Not until Phase 3 has been worn; hips read as a ball until then.] Fingertips are in scope (S10), at Joe's request.
7. **How many tuning rounds** before the dent is judged. [Two.]
8. **A one-frame plug lag** for about half the plug cost. [Yes, if S8 shows no gap at 1 m/s.]
9. **Android or standalone ChilloutVR viewers.** [Check whether any exist before Phase 2; they see the rest shape.]

Dropped from this plan: floors (the root point is the player's own feet, not the floor) and body-to-body patches beyond decision 6.

## 9. Phases after the spikes

**Phase 1: lighter plugs, nothing new.** The resolver (if S3 passes), gating (if S1 says so), and the paint-back decision.
- **Exit:** plug cost at or under S8's bar, idle at or under budget, reach and bend unchanged in a normal session, a light corpus clean (on Joe's order).

**Phase 2: hands and fingers dent flesh.** The dent role on one chosen part, with its own resolver. Fingertips from Touch avatars, a palm ball from everyone else. Setup order: parts, then build, then test.
- **Exit:** S9 and S10 pass; Joe judges it "flesh, not a plane" on his avatar and a partner's; within budget on both cards.

**Phase 3: shapes press flesh.** Plug tips dent flesh through the same resolver. Sockets open from the atlas plug tip, with lights kept as the fallback.
- **Exit:** a plug dents correctly on both screens, and an old lights-only avatar still opens.

**Phase 4: standard reaction names.** One documented set of synced wearer-contact parameters (depth, touched-by-hand, kind), with bits listed per part and per avatar against the 3200 cap.
- **Exit:** a creator wires a blush or a sound from the docs alone, and OGB and OSC read the same names.

## 10. Kill criteria (agreed before any result)

- **K1:** on the 4080, two grabs per VR frame cost more than 0.3 ms (0.6 ms on the weak card), and no gate brings idle under budget. The atlas cannot be the field. Fall back to body points plus lights, and drop shapes pressing flesh.
- **K2:** S5 finds no prefilter that fits the dent budget. The dent dies; Phase 1's plug saving alone continues.
- **K3:** remote hand points are off by more than 6 cm, or update fewer than 10 times a second within 2 m. The hands dent dies.
- **K4:** after the agreed tuning rounds, Joe judges the dent "a plane collider, not flesh". Touch stops at Phase 1, and squash stays parked until a stateful idea has its own plan.
- **K5:** Phase 1 cannot keep plug reach and bend identical. Roll back to the per-vertex search.
- **K6:** S10 fails and no resolver works (S3). Fingers are dropped and hands stay a palm ball; Touch goes on without them.

## 11. Open, not closed by this plan

- Whether the texture parser can ever drive synced parameters; reactions use wearer contacts until then.
- Whether the Koneko Sensor, NAK.Contacts or WASM ever ship in the CCK. If one does, the transport is re-planned around it.
- Velocity-based "how hard".
- Network IK culling: a frozen far point must read as stale, not as a touch.
- The dent's shadow: it stays at rest unless the caster dents too, which doubles the cost. S4 decides.

## 12. Spike log

**2026-11-30, hand dent, editor (Joe: "go ahead").** `Editor/Touch/touch_dent.cginc`, stateless, read from the player arrays only. Probes in `Dev/Probes/Touch`.
- **Cost (S5), RTX 4080, ns per vertex over the floor:** 0 players 0.003; 16 players far 0.13; 64 far 0.62; 255 far 1.48. With hands on the part the per-hand shapes are below the probe's noise (under 0.05). A 20k-vertex part: 2.6 us a pass at 16 players, 12.5 at 64, 30 at 255. The player scan is the cost, not the fingers.
- **Shader Filtering:** the scan is a short `[loop]` that keeps the first 4 hands in reach; the shapes after it are unrolled. Its cut point at limit 128 is not measured yet.
- **Look:** film `D:/Claude/scratch/touch-spike-2026-11-30/touch-dent-film.mp4` (point, open, fist, victory, gun, a stroke, and the 642-vertex ball). The open hand leaves palm and finger grooves on a dense ball.
- **Data-built hand (Joe: "do data built hand").** `Dev/Probes/Touch/TouchHandSurvey.cs` posed every avatar prefab in the corpus and Joe's projects in the 8 CCK gestures and measured finger joints, skin thickness and the shoulder; `touch_hand_template.py` takes medians into `Editor/Touch/touch_hand_template.cginc`. 53 rigs, 103 hands; 14 rigs left out with a hand under 0.6x or over 1.6x the median length. In eye heights: wrist to open middle fingertip 0.113, finger radius 0.0053 to 0.0102 (about 1 cm at 1.55 m), palm 0.027 thick, shoulder 0.112 up and 0.092 out from the Chest bone.
- **Two dent bugs found by printing the dent straight from the shader** (the probe's `prints/`, depth over a 20 cm patch round each contact, because the ghost hand hides it in the film). A finger pushed straight in stopped one finger radius deep (9 mm of a 25 mm press): the push treated every capsule as lying across the skin. And a finger pressed deeper than its own thickness left no mark: only vertices inside a shape moved. Now the skin drapes: each capsule is three balls on its axis (the point nearest the vertex's inward ray, both ends), a ray through a ball goes to its far side, one beside it to the ball's depth fading out by 0.6 r, and a shape counts only within 1.5 r of the vertex, so a hand inside a curved part or past a thin one does not dent the far skin. The palm facing no longer follows each vertex's normal on a poke, which turned the hand round its axis from vertex to vertex and missed with every finger.
- **After both:** point 19.1 mm deep, fist 20.3, victory 18.9, open hand laid 29.8 (soft limit 40). Cost with 4 hands on the part: 0.23 ns a vertex (4.5 us for a 20k part); the player scan without hands nearby is unchanged and varies run to run (64 players 0.17 to 0.93).
- **Refined against real skin (Joe: "refine it?").** The survey also writes each posed hand's skin as voxels 0.0015 eye heights apart (`<project>.skin.bin`), and `Dev/Probes/Touch/touch_hand_score.py` presses real hands and the template into the same surfaces (a plate, 30 and 18 cm balls, a 9 cm arm), palm first and front first: 64 cases. Reach: how far short of or past the real hand the template first touches. Shape: footprint overlap deeper than 1 mm, and depth error, each hand pressed 10 mm past its own first contact.
  - Fingertips, finger thickness and a palm of four capsules (one under each metacarpal) now come from the skin instead of the bones. Mean of the 64 cases, before and after: overlap 0.22 to 0.27, depth error 4.9 to 4.8 mm, reach bias -8.3 to -0.7 mm. The old fingertips stopped at the last joint, short of the skin. Palm radius ±15% and a 3 mm shift only trade fist against palm (0.28 to 0.30), so the measured palm stays.
  - The first bar, 80% overlap, was set before any real hand had been scored against another, and is withdrawn: real hands against each other reach only 0.1 to 0.6. Replaced by: overlap near the best single real hand, reach bias within 3 mm. On the plate: point 0.13 against 0.11, fist 0.44 against 0.53, open palm 0.08 against 0.13. The overall bias passes; four plate cases each still miss by 4.6 to 7 mm.
- **Two cold reviews of the dent, five fixes**, each shown by the prints before and after (`facing` is the least a bent normal still points the old way; below 0 it faces into the skin):
  - Bent normals turned into the skin wherever the soft limit held a vertex above a shape's axis: facing -1.00 on a 6 cm press and on a 2.5 cm open hand on the 18 cm ball. Now at least 0.65 on every print.
  - A shape counted only within 1.5 r of the vertex, so a finger pressed past its own thickness lost its print and fingers sloping under the skin were missing. Now each ball of a capsule counts if the inward ray meets it within the dent's maximum depth, fading out by twice that. A 6 cm point: 22.7 to 30.9 mm deep; a 6 cm open hand: 96 to 130 cm² over 2 mm. Weighing a capsule by one ball's depth and pushing by another's tore the skin into spikes; each ball now carries its own weight.
  - The shoulder guess flipped sides the moment a hand reached across the chest. It now follows the line from the other hand, so it holds until the hands cross.
  - More than 4 hands broke silently; now a compile error.
  - Cost: with 4 hands on a part, 0.25 to 0.41 ns a vertex (8.2 us for a 20k part), because more of the hand now reaches each vertex. The player scan is unchanged. On the 18 cm ball, the open hand's thumb, which the guess puts inside the ball, now grooves further round it.
  - Left open, in the work queue: the YAPS include order, thin parts, a palm-facing flip, metre-based tuning constants, tangents, per-pass cost, the 4-hand pop, crossed hands.
- **In game, owed:** a prop, `Assets/AvatarBridgeOutput/Touch spike/Touch test ball.prefab` (10242 vertices, 20 cm, a pickup; Joe chose a prop over an avatar part). Checks: own hands, a friend's gestures, both screens alike, gesture values arriving for remote players at all (the decompile says they do; never seen). A prop has no first-person copy, so the wearer's own view of a body part is checked when the dent goes onto an avatar.
