# Parked: squash and live tissue, 2026-11-29

Joe took squash and live tissue out of YAPS on 2026-11-29 to revisit them (item 68 in
`Unfinished.md`). These records left the queue that day, verbatim, so the revisit starts from
what was known. The code they name is in git at `d4a5e3fd`; the files are gone from the tree.

## In-game checks from item 56

- **(45) Editor, 2022.3.58f1:** press Squash and a row's Customise in the YAPS setup window; the
  Console stays free of the `SerializedObjectBindingToBaseField` NullReferenceException.
- **(32.6) A user's own shader below target 4.5 on YAPS Standard:** the squash still moves with
  the cloth.
- **(30.1) The wearer's own hand pressing once, not twice:** press your own live tissue with your
  own hand; the dent is one hand deep, not doubled.
- **(30.4) The press's lighting on a smooth-shaded avatar:** no ring round a dent with the slope
  on (only toon ramps have been looked at).
- **(31.6) Hands that carry only a MagicaCloth collider,** with Other Colliders on and a second player
  who shares colliders: turn on **Jelly probes (debug)**; a marker moved and red is a pass, moved and
  white means the step never read it, unmoved means the client gave the probes no collider.
- **(31.8) A top-and-bottom squeeze with the breast cloths' full-size balls,** seen by a viewer who shares
  colliders: the part does not ring on ("one touch answered twice").
- **(48) Shader Filtering on, a live tissue avatar:** the region draws at rest, not torn, when the
  filter cuts the lattice corners' rolled loop short.
- **(49) Walking and running with live tissue:** a part nobody touches does not stretch; a hand, your
  own hand, a grip or the pair pressing wakes it; nothing at landing after fast flight.

## Records

### 35. A big part's lattice by its volume. Joe, 2026-11-10. SHIPPED in 5.0.0, Joe to judge in game
**Check:** a big part on the finer lattice feels and settles as tuned, not softer or slower.

The lattice aims at 2 cm cells, 600 up to 2400 (record and the cost table in
`archive/Closed-2026-11.md`); Kar's breasts went 10x10x10 at 4.6 cm to 15x14x15 at 3.0 cm.
- **Open, watch in game:** the step's fixed iterations spread a press fewer metres a frame on a
  finer lattice, so a big part may feel softer or settle slower than tuned.

### 34. A hard squeeze: the palm's dish and the flatten. Joe, 2026-11-10. SHIPPED in 5.0.0, Joe to judge in game
**Check:** two players squeezing: a palm dents as a dish with a ring and the pair closes in; slaps, pokes and grabs look right.

Built 2026-11-10 and approved on film (record in `archive/Closed-2026-11.md`): a palm dents as a
dish with a raised ring (`YapsJellyDish`), the whole flattens along the palms' line (`_Squeeze`
0.6), the pair closes in under a squeeze (`_PairKeep` 0.55). Since item 51 (2026-11-17) `_Squeeze`
is 0 on a part carried on cloth, so the flatten runs only on a part no cloth carries; the dish is
on every part.
- **Open:** Joe in game, two players squeezing. The slaps, poke, one hand pushing and grabs changed
  too (same palm path) and were judged only on film.
- The step's fresh fxc compile time was not measured after this change.
- The jelly prop's check limits may be keyed to the old dent.

### 36. The jellied body's compile and the awake step's cost: the looks it left. Joe, 2026-11-10/11. SHIPPED in 5.0.0, Joe to check in game
**Check:** a jellied body in a foggy world, at mid distance, and at 120 and 144 fps looks the same as near at 90.

Everything built is in 5.0.0 and recorded in `archive/Closed-2026-11.md`, with what was priced and
not built (the sparse lattice, one chain for every part, half-precision state) and what was
rejected outright, so none is proposed again. Left:
- **Fog in the pixel program:** a look in a foggy world (FogCutProbe matched 144 shader families to
  the pixel in the editor).
- **`_Mid` 45, the mid-distance rate:** Joe in game at mid distance. On film he said "looks
  basically the same, nice cost saving"; the squeeze was a little more uneven (1.14 against 1.03).
- **`_Cap` 72:** every other frame steps at 120 and 144 fps; on film only the slaps' ringing showed
  it (uneven 1.03 to 1.21). Not looked at in a headset at those rates.
- **Re-time the awake step on the RTX 4080 on a quiet machine:** the last cut read within noise
  with ChilloutVR open (iGPU 0.862 to 0.806 ms at 90 fps, 1.273 to 1.235 at 60).
- One chain for every part is worth reopening only if the CPU side (a provider and a parser
  readback a part in the client, which the probe does not see) proves dear.

### 47. A remote hand held in live tissue made it jump and stretch up the arm. Joe in game on rc16, 2026-11-16. PART FIXED, SHIPPED in 5.0.0, never reproduced, Joe to retest in game
**Check:** reconverted on 5.0.0, a hand held still in a remote player's tissue: no jump, no stretch up the arm.

Joe, desktop, holding his hand still in a remote player's breast: "it just jumps and jitters up my
arm ... something to do with the grab". The stab harness (`-jellyHandIn` and the rest in
`JellySpikeBuilder`) put a generated remote hand in Kar's first breast for 300 frames.
- **Fixed (256c6653, 7a4d2163):** a gesture flickering between open and fist with the hand 6 cm in
  started a grip on every close and moved the part 32 mm in a frame; opening a fist inside moved
  it 47-62 mm; a deep grip letting go threw the tissue 36 mm. Now the slot's gesture eases at 5 a
  second (a flicker under ~0.15 s never grips) and a let-go hand's plow eases in over 0.2 s:
  4.3-9 mm a frame at worst. Full verify unchanged (grip pull 88.4 mm, ring 16.3 mm).
- **Not reproduced:** a steady open hand, 4 to 10 cm in, still or swaying 1 cm, sliding in and
  out, arm 60 degrees off, a smaller player, a second player's hand shifting the slots, uneven
  frame times, a MagicaCloth capsule on the hand with and without Other Colliders' probes, the hand
  fixed in the world while the avatar bobs 1-2 cm in 10 Hz packet steps or smoothly: all 0 to
  1.7 mm a frame, no grips. Desktop gestures change only on a keyboard combo
  (`CVRInputModule_Keyboard.Update_Emotes`), so his gesture was steady and the flicker fix is
  probably not his case.
- **Rechecked on the dent-only tissue (2026-11-18):** a steady hand at 6 to 10 cm, bobbing in 10 Hz packets, swaying,
  with a MagicaCloth capsule, or sweeping in and out moved the part 0.5 to 4.7 mm a frame; a flickering fist 7.1 mm.
  Still not reproduced. The dent-only change (item 51) took out the hand's push up the arm, the likeliest match.
- Next: Joe retests on 5.0.0, reconverted (it carries the rc18 fixes and item 51's dent-only hand).
  If it still jumps, record his own hand's values in game (the provider's
  `_CVR_PlayerLeftHandPositions[0]`, w the gesture, and the root's w, his avatar's height) and the
  slot texels 0 to 15 and 112 to 119 while it jumps.

### 29. The jelly on every part of the skin. Joe, 2026-10-31. SHIPPED in 5.0.0 as the live tissue (BETA), Joe to check in game
**Check:** seat, thighs (seated and crossed) and a belly: a squeeze and a poke dent the spot and do not sink the whole part (S26.5).

Built: any painted or found part goes on the live tissue, four parts an avatar (a fifth is refused
by name), one-sided parts too, a preset and eight knobs a part, the Avatar Tester's fist, slap and
twitch. Every batch check passes (run s5i, 2026-11-07: breasts, seat, thighs, thighs seated, belly,
eight random patches, the probe prop). Joe on the films, 2026-11-07: "they look good"; the presets
stay. The record is in `docs/archive/Closed-2026-11.md` ("The jelly on every part of the skin").

**Open: Joe in game.** Parts other than breasts and the presets have only been judged on film
(`Dev/Release/ingame-checklist-5.0.0.md` S26.5): the seat's squeeze and dent, the thighs seated and
crossed, a belly alone, and that a poke dents and no longer sinks the whole part.

**Known and left as built:**
- A poke past 7.9 cm on the seat still sinks: the skin holds a hand at a third of the tissue.
- A quick slap by another player's collider can pass between probes on a big part: 24 probes a
  part is the state row's room (texels 88 to 111).
- The homes reach about 0.9 of `_Solid` at 0.7, not all of it, less across than in depth.
- Thighs this thick ride 38 degrees up to cross in the film; the film's pose, not the tissue.

**Not done:**
- The painted fit reads weld-averaged shares (the one finding of the 2026-10-31 review left
  unfixed).
- The Avatar Tester's twitch against a running animator: the `PreLateUpdate` order is read from the
  CCK, not measured.

### 18. Squash in game, reported by other users, 2026-10-23. SHIPPED in 5.0.0, no fix seen in game yet
**Check:** turning in place does not press the pair's middle, nothing explodes for other players, and it holds with Shader Filtering on.

Four causes fixed on 2026-10-23/26; the record is in `archive/Closed-2026-11.md`. Builds from before
keep the old shader code until rebuilt (patched shaders inline the include). On humanoid avatars the
pairs are on the live tissue now (item 29), which carries the same `skin [FPR]` helper name.

In game, each still to be seen:
1. **Turning in place no longer presses the pair's middle** (the wearer's first-person copy froze the
   skinned buffer; the helper is `skin [FPR]` now). Still open by design: the buffer is two skinning
   passes old, so a very fast turn can shift the contact a little (a LastFrame provider could
   compensate).
2. **The squashed mesh no longer explodes for other players.** The cause on a remote copy is NOT
   proven (a client binding a disposed or reused buffer, or NetIK order); the shader now falls back to
   the matrices when any skinned slot is off or NaN. If it shows again, what decides the cause: the
   viewer's client branch, and whether it happens with that one avatar alone.
3. **Poiyomi 10 Pro Tessellated reads the right vertex.** Not proven to be the testers' explosion:
   ask whether the exploding material was on Poiyomi 10 Tessellated.
4. **Shader Filtering on.** Squash: a part no longer flies apart at any Loop Limit; a press by
   another player's hand is lost under the filter (README says so). Plugs: with the unrolled walk the
   marker-light route bends as unfiltered at 2048; at 128 one light case of two passes; **the atlas
   route is still straight at 128 and 2048** (the atlas scan cannot fit any limit as a loop), and
   shape keys past the first are lost at 128. README: the limit at 2048 or the filter off; older
   plugs need converting again. The editor never filters an imported shader, so in game it can only
   be worse than measured. Left: the bend tester for Joe's eye on the new walk, then in game.

### 41. The live tissue under hitches, snap turns and bad numbers. Joe, 2026-11-14: "make it very stable". SHIPPED in 5.0.0, Joe to check in game
**Check:** a snap turn, a teleport, a hitch and under 30 fps leave the tissue whole; watch the belly's stop after a glide.

Each failure reproduced on purpose in batch (`VerifyBreasts -jellyStab`, a tsv a frame) on the code before
and after, 16 cases. Before: a 60 fps snap turn, teleport or hitch tore the tissue over a metre for a
frame (tear 37 spacings), shipped in every build with the jelly; a 90 ms hitch at 5 m/s flung it 134 mm
(62 mm is the glide's own trail); one bad particle hid a breast for 200 frames. After: 31 to 117 mm and
intact, 87 mm, and one frame with nothing visible. What fixed it:
- A snapped step runs one predicted pass. Two whole passes fit each particle to neighbours the jump left
  uncarried and pulled it most of the way back (the tear).
- The pair push skips a snapped step: it read the partner's mass from before the jump and shoved this
  one 6 cm, the real cause of the hitch fling. The old code hid it by snapping twice by accident.
- The step takes the time that really passed; a gap past 2.5 held steps (at least 1/30 s) is carried,
  so under 30 fps is no longer one long hitch.
- Velocity changes smoothed over 0.06 s on every copy alike (remote copies move in packet steps);
  landings still measured against the raw speed, or every speed-up rang.
- NaN guards by exponent bits (fxc folds `!(x < k)`), a watchdog that halves a runaway's own speed and
  resets it after eight hot steps, own speed capped at 4 m/s at the anchor's scale, a turn past 12 rad/s
  carried.
Costs: step variants +8 to 10% instructions, compile time unchanged. Trade-offs: a 6 m/s kick swings
124 mm instead of 142 (the cap); an 8 degree turn in one frame is carried; uneven frame rates settle
slower because the old clock ran 1.3x fast there. The speed patch from item 40 ships with it (Joe,
2026-11-15: "keep it"). Against the last commit at a 5 m/s glide: the breasts trail 123 to 62 mm and
stop dead 133 to 126 mm; the belly trails 80 to 95 mm and stops dead 54 to 138 mm, OPEN: the belly's
stop is worse, the patch's cost, not the guards' (the guards alone took it 179 to 138). Upside down the
step before the guards (with the speed patch) went NaN, eight checks failed; now 0.9 mm off rest. Unchanged within 0.5 mm: still,
60 fps, seated thighs, the probe prop. Open: Joe in game, the belly's stop, a remote-copy replay harness.
- **[Minor] A per-slot `_YAPS_JellyOn` scalar.** A toggle that animates the jelly off keys all four
  components of the lattice vector today (keying one zeroes the rest in the renderer's block and tears
  the skin). One float to switch it would make that toggle safe; the plush session would move its
  toggles onto it.

### 51. Live tissue drawn out into a cone along a hand held deep in it. A tester (fluffybat), 2026-11-17, rc21. SHIPPED in 5.0.0 (harness only); the tester has rc23, Joe to check in game
**Check:** a hand pushed in deep and held dents round the arm, no cone; the tester's answer on rc23.

"insane stretching when the hand in breast", "when I nudge it slowly, almost stretching past breaking": a breast drawn
2-3 times its length along the arm while a hand is pushed in deep and held. Their avatar: two 0.1 litre breasts on
10x11x9 lattices, a hand radius as big as the part, one MagicaCloth rooted on an unsided Boob_Root. Joe's rule for it:
the cloth's colliders move the bones, the tissue only dents the mesh; a hand never moves the whole.
Found (a five-agent read plus 10 harness runs, synthesis in the session scratch):
- **The hand moved and reshaped the whole.** `_Give` 0.525 leaned the mass 61 mm and `_Squeeze` flattened it along
  the hand: lattice 1.30x its depth outward, steady through a 2.5 s hold (str-arm45); both 0: 0.32 spacings, the
  dent kept. Now `CarriedGive` 0 and no squeeze on a carried part; Give, Swing and Spring back leave the feel UI.
  Joe would have kept some push if it could stay unstretched: the push without its outward part still reached
  15.2-15.3 of 14 spacings at 0.525 and 15.0-15.2 at 0.25 (bar 14.75), so it stays off.
- **The cloth was never recognised**: `PairCloth` took only roots on a sided bone, so a cloth on `Boob_Root` left the
  tissue riding the bone above the swung one. A root naming the part above the sided chains counts now.
- **The cloth no longer shrinks its balls**: other players' hands (added to the cloth at runtime) move the bones
  through it, as on the source; the tissue dents. The avatar's own colliders still leave the cloth's lists and only
  dent: left in, the own-forearm run threw the cloth about (furthest 577 mm, snap guard every frame). Old builds'
  marks still put the size back on a rebuild.
- **Nothing bounded the draw**: the clamp was twice the part's depth. The skin is now drawn within its depth of
  where the bones hold it, a quarter of that outward.
- **The tester's depth map was all 0xCD** in 8 of 8 of their outputs (rewritten about 4 minutes after converting; not
  reproduced here by any save, unload or reload, DepthSaveProbe). The step reads a value outside the box as no
  map; the map is written as a new texture copied over the old and saved at once, as the squash's are; the upload
  check reads it back.
- **Proof on e42bf610**, Kar with a hand at the tester's proportions (`-jellyHandTall 6.4 -jellyStabSet _Deepest=0.48`,
  slow push in four steps, each held 150 frames), lattice front in rest spacings of 14 (was on rc21):
  45 degree arm 14.32 max (18.26), outward 0.53 (4.26), dent -5.10 kept; hand collider 14.27 (outward 4.91 before);
  80 degree arm 14.52, one back particle 1.19 out under the hand; straight 13.98. Films: dented round the arm, no cone.
  Own forearm: tear 5.80, furthest 144 mm (5.77, 139.6). Walk, run and 25 fps: tear 1.00-1.01, nothing left over.
  Hand dents keep their depth (65.9 mm, 106.9 mm at 10 cm), tear up from 1.41 to 1.51 and 1.85 to 2.11: the whole
  no longer gives, so the particles take all of it. FreshCompileTimeTest PASS.
- **The wake jump, FIXED on dev (harness), not in game.** A part held on its bones and touched let go in one frame,
  so whatever was already in it moved the lattice at once: a hand arriving during a 4 m/s glide 77.7 mm in a frame
  (tear 5.53), the wearer's own forearm reaching in 80.5 mm (tear 5.80). Now it lets go over 0.12 s, eased at both
  ends (Ease negative while it does, the share still held home). Bar set before the runs: at most 15 mm between
  frames after the wake. Handrun 14.0 mm, tear 4.27. Own forearm: the wake itself spread over 11 frames (1.8 to 17.0
  mm a frame), the skin's film steady through it (pixels changed per frame 2160-2415, rc22 3063 at the wake); a
  27.9 mm step remains in the lattice two frames before the let go ends, as rc22's 22.5 mm one two frames after
  its wake, with no matching change on the skin, so the literal bar fails on own there. Tear 5.77 (the forearm
  lies through the lattice; the harness's IK puts it through from behind). Regressions unchanged to the first
  decimal (arm 45 and 80, collider, deep hand, dents 65.9 and 106.9 mm, walk, run, 25 fps).
- **Own forearm live/held at one depth:** the deep own run settles asleep with the arm inside (lattice still, 92.7
  mm, nothing on the skin); not a stretch.
- **Open:** in game with the tester: rc23 (the dent-only hand and the eased wake) sent 2026-11-18, answer pending. Nothing here reads the drawn skin, only the lattice; the films are the check.

### 25. Mesh-to-mesh squash contact, and the jelly spike that became the live tissue. Joe, 2026-10-25. SHIPPED in 5.0.0; what is left is in-game questions and unstarted ideas
**Check:** checklist S26: a forearm dents at the sleeve, an avatar out of view rests, the wearer's own fist grips, feedback and twitch reach remote copies, the prop's bars move.

Built and shipped: the squash reads each part's real surface, the pair give 0.3 to each other, hands
press a baked soft body; then the jelly spike became the live tissue (item 29), which replaced the
squash's pair contact on humanoid avatars. The whole record, with every measurement and what was
tried and dropped, is in `docs/archive/Closed-2026-11.md` ("Mesh-to-mesh squash contact, then the
jelly spike").

**Never seen in game** (the record marks each [GAME]; `Dev/Release/ingame-checklist-5.0.0.md` S26
has the steps):
1. **Whether VRIK places the arms before or after the tissue's step.** Both run in a LateUpdate at
   the default order. A forearm held under a breast and moved slowly should dent at the sleeve, not
   off it (S26.11).
2. **The out-of-view switch on the stable client.** It reads the client's `_CVRRenderingBuffer`;
   Joe runs the beta. Also: whether the parser runs on remote copies, and that an avatar behind the
   viewer seen only in a mirror keeps its rest shape (S26.8, S26.10).
3. **A viewer with the Cameras content filter off** gets no blitters: rest shape, no squash either.
   Read from the decompile only (S26.10).
4. **How often a worn avatar rests in VR.** Resting, the held shape can sit up to 1 cm off the body
   before it wakes (Joe's accepted trade).
5. **The wearer's own hands gripping.** They are not in the arrays' gesture, so whether a fist of
   the wearer's own grips is open (S26.2).
6. **Feedback and twitch on remote copies.** `#Jelly/<pair>/Squeeze`, `Grab`, `Slap` written by the
   `CVRAnimatorDriver` on the wearer and on remote copies (local, never synced; on another's avatar
   only with the Cameras filter on); the twitch toggle's kick on remote copies; the toggle a
   conversion adds against the passes after it (S26.6).
7. **The prop:** its strain, grip and slap bars through a spawnable's parser, and the twitch on
   other players' copies (S26.14).
8. **AMD readings that do not fit the bench** (6700 XT 0.16 to 0.30 ms, 7840U 0.116 ms a pass,
   2026-10-27): most likely a GPU clocked down in a CPU-bound frame. Check the GPU clock and
   GPU-busy in game before optimising for them (S26.9).

**Known limits, not work:**
- A grab holds the skin off the hand (a remote VR player saw about 5 cm; 11.1 cm on average in the
  batch study). WITHDRAWN 2026-11-15: no fix beat the 1 cm bar, since the client hands a shader no
  hand turn (even the hand's true way reads 6.3 cm).
- Other players' MagicaCloth colliders dent it only for a viewer whose Dynamic Bone Interaction
  settings take them in (all None by default); hands through the player arrays have no such filter.
- The steps run every frame near (`_Rate` 0): the client's parser reads its switch back late, so
  45 a second came in bursts. A step that skips frames by the clock itself, out of the parser's
  reach, would win the rate back. Not started.
- Content cannot know where a camera looks (a blit resets Unity's camera values); the view switch
  uses the client's buffer, a frame late.
- The parser reads 8 bits a channel, so anything riding the tissue through it wants tight bounds
  (±5 cm, ±30° gives 0.4 mm, 0.24°).
- The world probes (solid world geometry pressing the tissue) were removed 2026-11-14 (d63195a5);
  their in-game questions went with them.

**Left on the squash's baked soft body when the live tissue took over** (Kar, 2026-10-27; they
matter only where a pair stays on the squash alone):
- The bra still folds under hard presses: 37 flipped triangles in the squeeze, 38 outside and in
  front, 66 and 103 on the deep front presses. Where those edges are was never read.
- Both pushed up hard lifts less than the solved tissue (1.01 cm rms, worst 5.1).
- Nothing past 1.6 of the deeper depth is read, a cap set while deep presses baked as chance.
- A step at the top of the cleavage on one part's inner edge on the hard presses, first seen when
  skin began riding its own part's tissue by bone weight.
- The swing bake ("B") was a wash on film and never judged without the bra.

**Ideas from this item, none started:**
- Two avatars wearing YAPS pressing each other's tissue, body to body (Joe, 2026-10-28).
- A plug a hand can grab, opt-in "Hands can grab it" (Joe, 2026-10-31): stateless in the plug's
  draw, a fist round the shaft keeps its grip point; cost is a hand loop in its vertex shader,
  compile time to measure.
- The lattice parting for a plug: today the parting is drawn only. The socket's synced
  `YAPS/<socket>/Depth` moving a transform the step reads would part the lattice too.
- Size blend shapes at run time: the mass follows a size slider, likely through a helper skinned
  mesh [R].
- The PhysBones conversion to 100% on the tissue: grab and pose, stretch and squish from the source
  PhysBone, its parameters (`_IsGrabbed`, `_IsPosed`, `_Angle`, `_Stretch`, `_Squish`) worked out in
  the step and carried to the animator by the parser, the source's settings driving the mass.
- The bra holds, bare skin gives: item 27.

### 60. `#Jelly/<part>/Squeeze` read 0 on every avatar part. Found reading the code, 2026-11-25. SHIPPED in 5.0.2, Joe to check in game
**Check:** in the Avatar Tester's Play mode, press a part with the test hand and watch the Squeeze bar; then in game.

**Fixed 2026-11-25.** The step's `load` now takes each press, grip and own hand at a give of 1,
while what moves the whole keeps `min(_Give, 0.95)`, so a carried part still never moves as a whole.
Existing tissue keeps the old step until rebuilt. Measured with the same probe on a fresh build,
bars set before the run: at rest 0 on both parts (bar 0.01); the test hand in the breasts 0.854
(bar 0.3), the butt 0 (bar 0.05); let go, 0 within 7 frames (bar 0.05). At the old give 0.525 the
same hand reads 0.855, so the reading no longer depends on the give.

The probe's old-give phase first read 0.91 with no hand: its step material copies were not in the
data providers' lists, so the anchors froze and the wearer's own hands read as in reach. The probe
now moves the providers onto the copies.

**Corrected 2026-11-28, before it shipped.** The fix above also changed the physics: the step's
`load` feeds texel 86's strain, which the swing's taut (spring, damping, lift) and the slap depth
read, so under a press a cloth-carried part went from strain 0 to 0.855, swung stiffer and rang
about half as deep. Shipped instead (5f48776d): the load is the 5.0.1 give-scaled sum line for line,
and a second sum, the press at a give of 1, goes into 86's z, which only the Squeeze tell reads.
JellyTellProbe on a fresh build of Kar: as built strain 0, press 0.855, Squeeze 0.8545; at the old
give 0.525 strain 0.757, press 0.855, Squeeze 0.8555; 0 after letting go. The gap in 86 at rest
(frames 69-126) shows only on the first run after a shader change, never on a warm one: compile
hitches past the 0.1 s stale limit reset the mass.

### 67. The squash setup, simple. Joe, 2026-11-29: "Just choose bone, put squish on it." A tester on 5.0.3 got lost. BUILT on dev the same day, in game owed

- What went wrong: the name search missed two breast bones, picking others meant a flat bone
  list, the Test button needed the Avatar Tester (not in YAPS alone), build came after testing,
  and a wall of red animator errors followed the build.
- Now: step 1 is a left and right bone per pair (filled from the names, any bone pickable),
  **Paint a patch instead** for skin with no bone, and **Squash these parts** right under them.
  Step 2 tests in the Scene view or Play mode on the component itself, main knobs up front, the
  rest under More settings. The card's **Add squash** squashes at once when the names find parts.
- The red errors: Unity logs each transition naming a missing parameter whenever a changed
  controller is built, and `animationClips` built it. `RunnableClips` reads the states instead
  (SquashQuietControllerTest, FAIL before, PASS after). The other `animationClips` reads run once
  per build or conversion, not on a redraw; left as they are.
- **Parts alone (Joe, 2026-11-29: "do all three"):** a part with no partner, from one bone
  (**Add a part alone**, `partAlone`) or painted on one side, now goes into the dent too (before,
  painted singles were the live tissue's only, so with it off they did nothing). Framed by a rest
  across from it on the same bone, its partner's follow left empty: the shader's `paired` is
  false, so it dents and swings and meets nothing. No soft bake (that solves a pair); the hands'
  own press. SquashPartsTest checks the slots. **Owed:** a render of one pressed (the look probe's
  `-slAlone` and hand shots) and ChilloutVR.
- **Left:** a test object the wearer can walk into is the test hand for now.

### 66. The partner's hips press the butt. Joe, 2026-11-29, from a reference video: "I want squash to be able to do that". QUEUED, not started
The video: a butt hit from behind; the partner's hips and thighs flatten the cheeks, which bulge out
round the contact, the cheeks press each other and part round the shaft, a hand on the hip sinks
in, and each hit sends a ripple through.
- Already there: the pair meeting (Meet), the parting (Plugs), hands denting.
- Missing: the partner's body. ChilloutVR gives shaders other players' hands only, so nothing sees
  a pelvis. Route: with another avatar's YAPS or DPS plug in the socket, its base is at their pelvis;
  a plane there, across the plug's line, presses the pair, reusing the dent's flatten and spill
  (and the plane presser from item 61). No sync: the plug's lights already reach every viewer.
  Default on for butt pairs, with a strength knob. Without a plug there is nothing to read.
- The ripple per hit needs motion over time: the live tissue only, not the squash alone.
- Prove in the editor with a test plug driven in and out; film it for Joe.

### 65. The squash without the jelly. Joe, 2026-11-29: "what if I wanted the squash but not the jelly". BUILT on dev the same day, in game owed
Asked: breasts pressed together by hands and cloth, meeting in the middle, without the live tissue's
wiggle. Joe: default off, "the jelly is like still being experimental".
- `YapsSquashSettings.liveTissue` (Live Tissue, under *Live tissue*), off. `YapsSquash.Live` gates
  `PartsOf` in `Add` (so no copy is patched with the Jelly role) and both `YapsJelly.On` calls. Off,
  the dent bakes in place. `Add` strips first, so turning it off takes a worn jelly off.
- Status: a build still wearing the jelly with the switch off reads "Needs a rebuild" (builds from
  before the switch land there); turning it on is in `RegionsHash`.
- Behaviour change for everyone: a rebuild or reconvert now gives the squash alone until Live
  Tissue is ticked. A converter user ticks it on the converted avatar, or on the source's component.
- Harness: `YapsSquash.LiveForTest` keeps the corpus's fixed profile and `JellySpikeBuilder` on the
  jelly; the advisor profile takes the default.
- `SquashLiveTissueTest` (Ampwave, its output folder backed up and restored round the run): PASS; with
  `Live` forced on (the old behaviour) FAIL 4.
- Owed: the squash alone in game (item 18's old reports were never rechecked).

### Squash anywhere: any bone, no two-pair cap, each other, slaps. Joe, 2026-10-24. PLAN ONLY, for 5.1.0

Joe, 2026-10-24, on reading this plan: "keep those as plans for now. We'll do it in 5.1.0 ... Get
everything functional for 5.0, and then we can move on to the new projects and new ideas."

Joe, 2026-10-24: "fuck the limit": keep the name detection for breasts and butt, but let a user put
the squash on any bone (thighs, face cheeks), weights from that bone's skin weights with the brush
only for touch-ups, and warn past a point that performance degrades. Then avatars squashing each
other, walls and world objects squashing the avatar, and a slap that ripples. Nothing built.

*State on 2026-11-18: 5.0.0 shipped. On humanoid avatars the live tissue (items 25 and 29, BETA in
5.0.0) took over the pair contact and "any part of the skin"; this plan is for the squash shader
itself. Before starting point 1, read item 29's record (archive): it lists the same
four-part limits and what the tissue did about each. Points 5 (soft body over the whole skin) and 6 (a whole bone
physics system on the blitter) are in the archive: 5 became item 29, 6 was answered and not planned.*

**1. No hard cap.** Four parts is a storage layout, not a GPU ceiling: `_YAPS_DentOwn` holds four
shares per vertex in RGBA, every per-part number is one component of a `float4`
(`_YAPS_SquashReach` and its five siblings, `_YAPS_SquashPair`), and the 20 provider slots are laid
out for two pairs. Reworked:
- Per vertex, the two strongest parts as index and share (`r` index, `g` share, `b` index, `a`
  share): up to 255 parts, and the vertex loop drops from four passes to two, cheaper than today
  and a smaller bill under Shader Filtering's loop limit.
- Per-part numbers in a small part table texture, read with `Load`. Not material arrays: Unity does
  not save arrays in the material asset, so they would not survive an upload.
- Two provider slots per part (follow and rest) plus one helper skin vertex each; the arm, back
  and socket slots move after them.
- A part is a pair (its partner presses it, as now) or single: a belly, a tail, one cheek, with no
  partner press, only hands, plugs and later the world. The belly was turned away (queue item 16)
  only because the design was pairs.
- UI: name detection keeps finding the pairs; **Add a part** takes a bone (and an optional partner)
  and fills its weights from that bone's skin weights, which **Fill this side from The bone**
  already does; the brush is for touch-ups. The warning comes from measurement, not a guess: cost
  grows with the skin on the squash path (GPU, per vertex) and the slots (CPU, every frame), not
  with the shader's size, so measure frame time against squashed vertex count on the corpus before
  picking a threshold.

**2. Each other.** Tier 1 is nearly free: the client already gives every shader each player's chest
and root positions (`_CVR_PlayerChestPositions`, `_CVR_PlayerRootPositions`, `w` their viewpoint
height) beside the hands the squash reads today. A torso capsule per player from chest to root,
scaled by height, presses the parts like a big hand: a hug flattens a chest, a lap presses a
butt. No sync, no atlas, every client. Tier 2 is real shapes: each part published into the atlas as
sockets are (centre, axis, reaches), so another avatar's squash sees it and both sides flatten
against each other, each deforming itself against the other. That bumps the atlas protocol (mixed
builds blind to each other) and waits on queue item 20 (the atlas dots on viewers' screens: fixed in 5.0.0, Joe to check in game).

**3. Walls and world objects.** Planned in the next record, "Squash against the world": a lag body
per part on a spring, pushed back by world colliders, its offset read as a press. Its gate 4 (all
20 slots used) is what point 1 removes. Its gates 1 to 3 (avatar collider layers for the wearer and
for remote copies, the player capsule, content filters) need a look at the client first.

**4. A slap that ripples.** The squash shader has no memory, and a ripple needs time. The bounce
spike (`Dev/Probes/BounceSpikeBuilder.cs`, memory note on CVRBlitter self-update) proved the memory
in game on 2026-10-14: a blitter writing a render texture into itself once a frame. Per part, a few
texels hold the hands' last positions, so a hand's speed at contact is known; a fast hit stores the
impact point, time and strength, and the vertex shader adds a damped wave spreading from it over
the part plus a wobble of the whole part. Own hands and other players' hands both work, from
positions the shader already has. Open: the blitter on remote copies, its cost, both VR eyes.

**Order proposed:** 1 first (the biggest ask; every piece is already proven in game), then 2 tier 1
(reuses the hand code), then 4 (half spiked), then 3 (client read first), then 2 tier 2 (after item
20 is confirmed in game).

### Squash against the world: an idea, 2026-10-17. NOT STARTED

Joe's idea: a soft part pressed flat against a world surface, a pane of glass for example, from any
world object with a plain Unity collider. He says Poiyomi already has a shader-only version; this
would reach further. Thinking so far, nothing built:
- PhysX is the only way an avatar can feel a world collider without a script. Rigidbody,
  ConfigurableJoint and colliders are on the avatar whitelist. Contacts and pointers never see a
  world collider, and the hands the squash reads today come from the client's shader globals, which
  carry players only.
- Shape: one lag body per soft part (a sphere collider, no gravity, continuous speculative
  collision) on a spring to a kinematic target at the part's rest place, the layering the PhysBone
  parity record ("Layered on MagicaCloth2") built and measured in batch Play mode. A wall stops the
  body where the part would go through it, so the body's offset from its target is the contact, a
  normal and a depth. That goes to the shader as one more provider slot per part, and the shader
  flattens every vertex past the plane onto it and spreads the volume sideways, as the pair squash
  does.
- Nothing to sync: every client simulates its own copy against the same world colliders.
- Gates, in order: (1) which layer the client puts avatar colliders on, and whether that layer
  collides with world geometry, for the wearer and for remote copies (the client processes avatar
  colliders: content filters, layers, an added kinematic body; read that code first); (2) whether
  the body fights the wearer's own player capsule, which it sits inside; (3) content filters
  removing avatar colliders for some viewers; (4) slots: all 20 `_YAPS_SquashFollow` slots are in
  use; (5) invisible world colliders (boundary walls, ramp hulls) would flatten the part against
  nothing, so it wants a menu toggle; (6) glass usually has a collider, and rarely writes depth,
  which is why this route and not a depth-buffer one (depth is also per viewer's camera).
- Cost: the joint spike measured about 15 us a chain per avatar past the first, at 90 Hz.
- Next step: a read-only look at gates 1 to 3 in the client. Gate 4 goes away with point 1 of
  "Squash anywhere" (no hard cap on parts).

### 23. Squash swaps: repoint at upload. Joe, 2026-10-25. PLAN ONLY, for 5.1
The record is in `archive/Closed-2026-10.md`, "Squash turned swapped-in materials pink".
- **A: leave user clips untouched** and repoint on the upload copy through
  `CCK_BuildUtility.PreAvatarBundleEvent`, the way VRCFury does. Covers the plug and socket bakes as
  well as squash.
- **Two leads, untested:** the shader sweep (item 7) never covered the squash patch, and
  `FollowSwaps` keys copies into the clips before `Flush` writes them while the swap test reads the
  clip in memory only.

### 27. The bra holds, bare skin gives. Joe, 2026-10-28. PLAN ONLY, for 5.1
Joe on film22: "a modular deform, so it detects the mesh over it and sees, oh yeah, that's a bra.
Bra holds more when the breast is in the bra and less than when the breast is not covered". Not
now: "I would plan it for 5.1 ... because I want this out at some point".
- **Bake:** at build, each jelly particle near the skin looks outward for a garment surface within
  a few millimetres (any renderer over the body in the region: the squash already lists them, "7 of
  7 squash materials read it") and keeps how covered it is, 0 to 1. One value a particle, packed
  beside what the step already reads.
- **Step:** covered particles keep more of their home (the cup holds the shape), bare ones (the
  cleavage, above the cup, under it) give more; what a squeeze or the pair's plane pushes out goes
  to the bare side first, so flesh spills over the cup's edge. The squash's per-vertex dent can take
  the same value later (a covered vertex dents less). The edge is soft over one cell, 4.6 cm on Kar.
- **On and off [R]:** Joe: "we have parameters in your animation states that tell you when the bra
  is on and off". The step cannot read an animator parameter; a marker transform the bra toggle's
  states also move is the likely channel (the provider already hands the step transforms). To
  evaluate first: the toggle states found from the bra's `m_IsActive` curves, copies of the clips
  (never the shared ones), and whether a turned-off GameObject's child still reaches the provider.
- **Cost:** build time for the bake; at run time one read and a multiply a particle.

### 61. A floor for avatar tissue: a part resting on the ground flattens and bulges. Plane presser BUILT on dev 2026-11-25, in game owed; own mesh NOT STARTED
Asked for 2026-11-25: a hanging part at a big size (a sack sized by a menu slider) rests on the floor
standing, crouched or seated. Built by Joe's cheap route ("can't we just say react to magica/dynamic
bone colliders"): a MagicaPlaneCollider or DynamicBonePlaneCollider in the part's cloth is taken as a
presser (`PlaneOf`, `YapsJelly.cs`), radius -1, and stays in the cloth's lists so the bones still stop
at it. The step shader makes it a 50 m sphere under the region's anchor (`Own`), counts it as a touch
so the held tissue lets go (`Floored`), and grips what it presses: a pressed particle keeps where it lay
across the plane. The plane is wherever the avatar parents it, never the world's floor.
- Measured (`Dev/Probes/JellyFloorProbe.cs`, Kar's breasts, plane pressed a third in from the front):
  1.2 mm past the plane at most (bar 3), control with no collider 136.5 mm, back within 0.1 mm (bar 5),
  longest edge 1.68 spacings (bar raised to 2.0 by Joe 2026-11-25). Frictionless it was 2.90 and
  still spreading through the hold; with the grip it builds only while the plane moves in.
- Owed: in game. DynamicBone's plane is untested (only MagicaCloth ran); its Inside bound is read as
  the flipped normal. A plane counts toward the eight pressers.
- NOT STARTED: the part on a mesh other than the body. Every part is measured on one body renderer
  picked on the first two (`YapsSquash.cs` 1028-1043), so a part on its own mesh is refused.

### Live tissue ideas from a VRChat skin-touch module (item 30's unbuilt points). Approved as ideas 2026-11-06, NOT STARTED
Read for ideas only (DocMe Skin Touch 1.1.0: its licence bars its code, or a rewrite of it, in ours).
Numbers are item 30's own; its record is in `archive/Closed-2026-11.md`.
- (3) A press pushing the far side of a thin part: the far side never moves (8 cm limb, 2.3 mm at
  3 cm in). Build the facing ease only if a limb's flank is seen to bulge in game.
- (5) A soft shadow as a hand nears: a darkening per vertex from the hand slots, multiplied into the
  host's colour. Needs a colour hook per shader family in `YapsShaderPatcher` (vertex stage only
  today). Large.
- (6) Feet pressing: the client hands feet, hips and chest positions but no foot direction, so only
  an ankle ball would press.
- (7) The Avatar Tester's hand put on the skin by a click in the Scene view, its controls in a Scene
  view panel.
- (8) Presets named by feel, not part (maybe Thin; the enum saves by index, so add after Firm), and a
  part's feel saved to a small file to share.
- (9) Every problem at the top of the component with its fix; a line saying what the build adds; a
  cost measured on the user's own card; a pile-up ring round a deep press; a dent whose rim grows
  with the press.

### Thin colliders between the tissue's probes (item 31 point 7). Measured 2026-11-06, NOT STARTED
A finger or a 15 mm sphere that slips between two cloth probes is felt but placed 9 to 19 mm outside the skin:
a probe on the skin slides round a thin collider, so its depth is not there to read (matrix `colliders3`, all
11 felt). Options: probes that cannot slide (a bone's tip held to its line), a second layer under the skin, or a
thin collider pressing at least its radius. Unmeasured: 128 probes a pair against 48 on a heavy scene. Only
matters for MagicaCloth colliders with Other Colliders on; players' hands dent through the arrays regardless.
