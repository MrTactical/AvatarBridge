// The YAPS Squash inspector, in two steps: pick the parts and squash them, then test and tune.
// Built first, so step 2 has something to press; the knobs write straight to the build's
// materials. The preview runs here, and the Avatar Tester's squash section drives the same one.
// Edit mode runs no cloth, so the preview also swings the rests.
#if CVR_CCK_EXISTS
using System.Linq;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace AvatarBridge
{
    [CustomEditor(typeof(YapsSquashSettings))]
    public class YapsSquashEditor : Editor
    {
        VisualElement _root;
        string _said;
        Tone _saidTone;
        // Kept across redraws, so a stroke in progress and the overlay survive them; gone with
        // the inspector.
        YapsSquashPainter _painter;

        void OnDisable()
        {
            if (_painter != null) DestroyImmediate(_painter);
        }

        // One short line in each fold's header. The knobs keep their own tooltips.
        static readonly System.Collections.Generic.Dictionary<string, string> FoldSummaries = new System.Collections.Generic.Dictionary<string, string>
        {
            { "How it gives", "how far it flattens and where the volume goes" },
            { "The pair", "how far the two spill into each other" },
            { "What presses it", "arms, hands, plugs and cloth" },
            { "Live tissue", "jiggle on top of the squash, experimental, off by default" },
        };

        // Inside each fold: what it is and how to see it, which the header alone never said.
        static readonly System.Collections.Generic.Dictionary<string, string> FoldHints = new System.Collections.Generic.Dictionary<string, string>
        {
            { "How it gives", "How a part answers any press: how flat it goes and how wide it spreads to keep its volume. See it with Squeeze or the test hand above." },
            { "The pair", "How far each part spills into its partner as they press. Meet, above, turns the pair pressing each other on or off; off, what overlaps passes through. See it above: Squeeze presses from both sides, and in Play mode Push one in shoves one part into the other." },
            { "What presses it", "What dents the parts besides each other, each with its own strength. See hands with the test hand above." },
            { "Live tissue", "Off, the squash works alone: the parts press against each other, hands and cloth, and swing only with the avatar's own physics. " +
                             "On (experimental), they also jiggle, ripple and hold a grip, and the settings below appear once it is built. " +
                             "Twitch adds a menu toggle whose every flip kicks the jiggle; Grip slides lets a hand that grabs the skin stroke along it, the grip going with the hand. " +
                             "Other Colliders lets other players' MagicaCloth colliders press it too, at about 0.1 s more for every viewer each time the avatar loads. " +
                             "Rebuild to change the twitch or Other Colliders; Grip slides is live. " +
                             "Whatever is set here, the jelly tells the animator three floats from 0 to 1 a pair, under the pair's name, for blend shapes, particles or anything else to follow: " +
                             "#Jelly/<pair>/Squeeze, how hard it is pressed or pulled; #Jelly/<pair>/Grab, 1 while a hand grips it; #Jelly/<pair>/Slap, how hard the last slap landed, fading. " +
                             "Each viewer works them out on their own machine, so they never sync." },
        };

        static readonly string[] HereNotKnobs = { "partBones", "partAlone", "leaveAlone" };
        // In sight in step 2; the rest folds under More settings.
        static readonly string[] Main = { "strength", "meet", "othersHands", "liveTissue" };
        static readonly string[] JellyOnly = { "twitch", "twitchSize", "gripSlides", "otherColliders", "probeMarkers" };
        // Only the squash's dent reads these; once the live tissue is built it takes over, so
        // shown there, "0 leaves them out" left the wearer's arms pressing.
        static readonly string[] DentOnly = { "flattest", "widest", "spill", "clothPush", "lyingBack", "ownArms" };

        static readonly string[] FeelLabels = { "Firmness", "Settle", "Give", "Swing", "Spring back", "Taut", "Press depth", "Slap" };
        static readonly string[] FeelTips =
        {
            "How firm the flesh is: higher fills a dent back sooner and wobbles quicker.",
            "How soon a wobble dies down: higher settles sooner, lower keeps it jiggling.",
            "How much of a hand's press moves the whole part rather than denting it.",
            "How far the whole part may swing off where it rests.",
            "How quickly the whole part comes back after a push.",
            "How much it stiffens while it is pressed or pulled.",
            "How deep a hand sinks in before the skin holds it.",
            "How deep a slap ripples.",
        };

        // On the live tissue the dent's switches move nothing; plugs still part it.
        const string AnimatableJelly =
            "material._YAPS_SquashPlug       plugs";
        const string Animatable =
            "material._YAPS_DentPower        0 off, 1 on\n" +
            "material._YAPS_SquashTune.y     strength\n" +
            "material._YAPS_SquashHands.x    own arms\n" +
            "material._YAPS_SquashHands.z    other players' hands\n" +
            "material._YAPS_SquashPlug       plugs";

        public override VisualElement CreateInspectorGUI()
        {
            _root = BridgeElements.Root(new VisualElement(), inspector: true);
            Rebuild();
            return _root;
        }

        void RebuildLater() => _root?.schedule.Execute(Rebuild);

        // One row a pair, a bone each side, and one a part alone, showing what the bone names found
        // until one is changed: a flat list read as loose bones, and an empty one as a job left.
        VisualElement PairPicker(YapsSquashSettings s, Transform root, params VisualElement[] beside)
        {
            var box = new VisualElement();
            var named = YapsSquash.NamedPairs(root, out _);
            var found = named.SelectMany(p => p.Take(2)).ToList();
            bool own = s.partBones.Count > 0 || s.partAlone.Count > 0;
            var bones = own ? s.partBones : found;
            // Nothing found and nothing picked: one empty pair to fill, not a blank.
            if (!own && bones.Count == 0) bones = new System.Collections.Generic.List<Transform> { null, null };
            if (bones.Count % 2 == 1) bones.Add(null);
            // The pairs shown come with the first change, the empty one only with a pair's own.
            void Change(string what, System.Action edit, bool seedEmpty = true)
            {
                Undo.RecordObject(s, what);
                if (!own) s.partBones.AddRange(seedEmpty ? bones : found);
                edit();
                EditorUtility.SetDirty(s);
                RebuildLater();
            }
            var alone = s.partAlone;
            var groups = YapsSquash.Picked(root, bones, alone, out string wrong);
            string Name(System.Collections.Generic.List<Transform> g) => g.Count == 1 ? g[0].name + " alone" : YapsSquash.PairName(g[0]) + " pair";
            string names = string.Join(", ", groups.Select(Name));
            if (bones.Any(x => x == null) || alone.Any(x => x == null))
                box.Add(BridgeElements.Notice(Tone.Warn, own || named.Count > 0
                    ? "Set the bone of every part."
                    : "No breast or butt bone found by name. Set the bone each side hangs from, or paint a patch."));
            else if (wrong != null)
                box.Add(BridgeElements.Notice(Tone.Warn, char.ToUpper(wrong[0]) + wrong.Substring(1) + "."));
            else
            {
                box.Add(BridgeElements.Notice(Tone.Good, own
                    ? $"Squashing {names}, picked by hand."
                    : $"Found from the bone names: {names}. Change a bone below if one is wrong."));
                if (groups.Count > 2)
                    box.Add(BridgeElements.Hint($"The squash takes the first two, pairs first: {string.Join(", ", groups.Skip(2).Select(Name))} stay as they are " +
                                                "(the live tissue takes up to four)."));
            }
            for (int i = 0; 2 * i < bones.Count; i++)
            {
                int at = 2 * i;
                var pair = new BridgeElements.Card($"Pair {i + 1}", bones[at] != null ? YapsSquash.PairName(bones[at]) : "not set", true).Nested();
                box.Add(pair);
                pair.Body.Add(BridgeElements.ObjectPicker<Transform>("Left", bones[at], t => Change("Pick squash bone", () => s.partBones[at] = t),
                    "The bone the left part hangs from: the top of its chain."));
                pair.Body.Add(BridgeElements.ObjectPicker<Transform>("Right", bones[at + 1], t => Change("Pick squash bone", () => s.partBones[at + 1] = t),
                    "The bone the right part hangs from: the top of its chain."));
                pair.Body.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Remove this pair",
                    () => Change("Remove squash pair", () => s.partBones.RemoveRange(at, 2)))));
            }
            for (int j = 0; j < alone.Count; j++)
            {
                int at = j;
                var part = new BridgeElements.Card($"Part alone {j + 1}", alone[at] != null ? alone[at].name : "not set", true).Nested();
                box.Add(part);
                part.Body.Add(BridgeElements.ObjectPicker<Transform>("Bone", alone[at], t => Change("Pick squash bone", () => s.partAlone[at] = t, false),
                    "The bone the part hangs from: the top of its chain."));
                part.Body.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Remove this part",
                    () => Change("Remove squash part", () => s.partAlone.RemoveAt(at), false))));
            }
            var buttons = new System.Collections.Generic.List<VisualElement>
            {
                BridgeElements.Btn("Add a pair", () => Change("Add squash pair", () => { s.partBones.Add(null); s.partBones.Add(null); }),
                    "Two empty bones: set the left and right part of anything that comes in two, such as thighs."),
                BridgeElements.Btn("Add a part alone", () => Change("Add squash part", () => s.partAlone.Add(null), false),
                    "One part with no partner: a belly, a tail, the back. Set the bone it hangs from."),
            };
            buttons.AddRange(beside);
            if (own && named.Count > 0)
                buttons.Add(BridgeElements.Btn("Back to bone names", () => Change("Clear squash bones", () => { s.partBones.Clear(); s.partAlone.Clear(); }),
                    "Forget the picked bones and squash what the bone names find."));
            box.Add(BridgeElements.ButtonRow(buttons.ToArray()));
            return box;
        }

        static string LeftAlone(int n) => n == 0 ? "none" : BridgeElements.Count(n, "material", "materials");

        void Rebuild()
        {
            if (_root == null) return;
            _root.Clear();
            // A stale inspector, its component gone with the scene Play mode reloaded.
            if (target == null) return;
            serializedObject.Update();
            var settings = (YapsSquashSettings) target;
            var root = YapsSquash.RootOf(settings);
            bool built = YapsSquash.Has(root);
            bool painted = settings.pairs.Count > 0;
            bool playing = Application.isPlaying;
            // The build's state, as every window shows it, naming what a rebuild is for.
            string status = YapsSquash.Status(root, out var statusTone);
            bool needed = !built || statusTone == Tone.Warn;

            _root.Add(BridgeElements.Banner("Squash",
                !built ? "not on yet: pick the parts and squash them in step 1"
                : needed ? "needs a rebuild: step 1 says why" : "on: test and tune it in step 2",
                built ? "on" : "off"));
            var body = new VisualElement();
            body.AddToClassList("ab-scroll");
            _root.Add(body);
            body.Add(BridgeElements.Notice(Tone.Info, YapsInspectorStyle.InertComponentNote));
            body.Add(BridgeElements.Notice(Tone.Bad, YapsSquash.Experimental));

            // The parts, and right under them the button that squashes them: built first, so
            // step 2 has something to press.
            var parts = new BridgeElements.Card("Pick the parts").Step(1, 2);
            body.Add(parts);
            if (_painter == null) _painter = YapsSquashPainter.For(root.gameObject, RebuildLater);
            if (painted)
            {
                parts.Body.Add(BridgeElements.Hint($"Squashing the patches painted on \"{(settings.body != null ? settings.body.name : "?")}\". " +
                                                   "They replace the bones; Start over below goes back to them."));
                _painter.Panel(parts.Body);
            }
            else
            {
                var paint = BridgeElements.Btn("Paint a patch instead", _painter.StartPair,
                    "For skin with no bone of its own to pick: paint it on the body in the Scene view. A painted patch replaces the bones.");
                paint.SetEnabled(!playing);
                parts.Body.Add(PairPicker(settings, root, paint));
            }

            // Needs a rebuild like the parts, so it sits here and not with the knobs.
            var leaveProp = serializedObject.FindProperty("leaveAlone");
            var leave = new BridgeElements.Card("Materials left alone", LeftAlone(leaveProp.arraySize), false)
                .Nested().Remember("Yaps.Squash.LeftAlone");
            parts.Body.Add(leave);
            leave.Body.Add(BridgeElements.Hint("Layers the squash never touches. They stay still while the skin under them squashes, so a press can show the skin through one."));
            var leaveField = new PropertyField(leaveProp, "Materials");
            leaveField.TrackPropertyValue(leaveProp, p => leave.SetSummary(LeftAlone(p.arraySize)));
            leave.Body.Add(leaveField);

            parts.Section(built ? "Squash" : "Squash them");
            if (built) parts.Body.Add(BridgeElements.Notice(statusTone, status));
            parts.Body.Add(BridgeElements.Hint(!built
                ? "Measures the parts above and patches every layer over them. Shaders already carrying YAPS keep theirs."
                : "Rebuild after the parts change, the body or its bones change, an outfit is added, or YAPS is updated. The line above says when."));
            void Run()
            {
                // The build swaps the materials the preview writes to, so it stops and starts again.
                bool was = YapsSquashPreview.On == settings;
                YapsSquashPreview.Stop();
                if (_painter != null && _painter.IsPainting) _painter.SetPainting(false);
                _said = YapsSquash.Build(root, out bool ok);
                if (ok && was) YapsSquashPreview.Start(settings);
                else if (ok) _said += " Press it in step 2.";
                _saidTone = ok ? Tone.Good : Tone.Warn;
                RebuildLater();
            }
            // Standing out only when it is needed: always primary, it read as a step left undone.
            if (needed) parts.Body.Add(new BridgeElements.PrimaryButton(built ? "Rebuild the squash" : "Squash these parts", Run));
            else parts.Body.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Rebuild the squash", Run, "Up to date, so nothing changes unless something above did.")));
            if (_said != null) parts.Body.Add(BridgeElements.Notice(_saidTone, _said));
            // Also a build whose objects were deleted by hand, its copies still worn.
            if (built || YapsSquash.Worn(root) > 0)
                parts.Body.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Remove the squash", () =>
                {
                    YapsSquashPreview.Stop();
                    bool removed = YapsSquash.Strip(root, YapsSwapFollow.RunnableClips(root));
                    _said = removed ? "Squash removed. Every layer and toggle is back on its own material; the parts and knobs stay for the next build."
                        : YapsNativeBuilder.NotInPlayMode;
                    _saidTone = removed ? Tone.Good : Tone.Warn;
                    RebuildLater();
                }, null, ButtonKind.Danger)));

            // Pressing it here, in the Scene view or in Play mode, with the knobs under the
            // controls: a knob shows nothing until something presses.
            var test = new BridgeElements.Card("Test and tune").Step(2, 2);
            body.Add(test);
            if (!built) test.Body.Add(BridgeElements.Hint("Squash the parts in step 1 first. Then press them here, in the Scene view or in Play mode, where the cloth swings."));
            else
            {
                var play = BridgeElements.Btn(playing ? "Leave Play mode" : "Test in Play mode", () =>
                {
                    if (playing) EditorApplication.isPlaying = false;
                    else YapsSquashPreview.PlayTest(settings);
                }, playing ? null : "Enters Play mode with the preview running, so the cloth swings and stretches while it is pressed.");
                YapsSquashPreview.Controls(test.Body, settings, RebuildLater).Add(play);
            }
            if (playing) test.Body.Add(BridgeElements.Notice(Tone.Info, "Knobs moved in Play mode go back when it ends, as every component's do."));
            test.Body.Add(BridgeElements.Hint(built
                ? "Knobs write to the materials as you move them, no rebuild."
                : "Knobs set now are used when it is squashed."));

            // Fields in declaration order: the main ones here, the rest a fold per [Header]
            // under More settings. The regions are hidden.
            var more = new BridgeElements.Card("More settings", "how it gives, the pair, what presses it, live tissue", false)
                .Nested().Remember("Yaps.Squash.More");
            var it = serializedObject.GetIterator();
            it.NextVisible(true);   // m_Script
            BridgeElements.Card fold = null;
            // The jelly hangs under the trunk bone above the part, which can be above this component.
            bool jellied = root != null && root.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Jelly Region"));
            // A header opens its fold at the first field shown under it, so a hidden first field
            // neither drops the fold nor hands its fields to the one before.
            string header = null;
            while (it.NextVisible(false))
            {
                if (HereNotKnobs.Contains(it.name)) continue;
                var field = typeof(YapsSquashSettings).GetField(it.name);
                if (field?.GetCustomAttributes(typeof(HeaderAttribute), false).FirstOrDefault() is HeaderAttribute h) header = h.header;
                if (!jellied && JellyOnly.Contains(it.name) || jellied && DentOnly.Contains(it.name)) continue;
                if (Main.Contains(it.name))
                {
                    test.Body.Add(YapsInspectorStyle.Field(it.Copy(), field));
                    continue;
                }
                if (header != null)
                {
                    FoldSummaries.TryGetValue(header, out string summary);
                    fold = new BridgeElements.Card(header, summary, fold == null).Nested().Remember("Yaps.Squash." + header);
                    more.Body.Add(fold);
                    if (FoldHints.TryGetValue(header, out string hint)) fold.Body.Add(BridgeElements.Hint(hint));
                    header = null;
                }
                (fold != null ? fold.Body : more.Body).Add(YapsInspectorStyle.Field(it.Copy(), field));
            }
            test.Body.Add(more);

            if (jellied) more.Body.Add(EachPart(settings, root));

            var animate = new BridgeElements.Card("Animate it", "turn it off or change it from a toggle", false).Nested();
            more.Body.Add(animate);
            animate.Body.Add(BridgeElements.Hint(
                "Key these under each renderer the squash reaches ▸ Material, on all of them alike: a layer left squashing over skin that is not comes apart from it. A .x, .y or .z is one part of a four-part value: keep all four curves the Animation window adds, the others at the values the build set. Keyed alone, Unity sets the other three to 0, and on the live tissue that tears the skin."));
            animate.Body.Add(BridgeElements.Code(jellied ? AnimatableJelly : Animatable));

            _root.Bind(serializedObject);
            // No undo record on the materials: the component owns the values and its own undo
            // replays here.
            body.TrackSerializedObjectValue(serializedObject, so =>
            {
                YapsSquash.Apply(root);
                SceneView.RepaintAll();
            });
        }

        // Each part on the live tissue: a preset and its five shown knobs, each a share of how the build
        // tunes the part. Live like the rest; a knob moved off the preset makes it Custom.
        BridgeElements.Card EachPart(YapsSquashSettings settings, Transform root)
        {
            var worn = root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(YapsJelly.Worn + " "))
                .Select(t => t.name.Substring(YapsJelly.Worn.Length + 1)).ToList();
            var card = new BridgeElements.Card("Each part", worn.Count == 1 ? "one part, its own preset" : $"{worn.Count} parts, a preset each", false)
                .Nested().Remember("Yaps.Squash.EachPart");
            card.Body.Add(BridgeElements.Hint("Each part on the live tissue has its own feel. Pick a preset for what it is, then move any knob off it: 1 is the feel the breasts were tuned on, 2 twice that. " +
                                              "Live, no rebuild. In Play mode, press it with the controls above to feel the change."));
            var feels = serializedObject.FindProperty("feels");
            foreach (var part in worn)
            {
                int i = settings.feels.FindIndex(f => f.part == part);
                card.Section(part);
                if (i < 0) continue;
                string at = $"feels.Array.data[{i}]";
                var preset = new EnumField("Preset", settings.feels[i].preset) { bindingPath = at + ".preset",
                    tooltip = "Fills the knobs below for a breast, a butt, thighs, a belly, or Firm for skin close over muscle (an arm, a calf, the neck). Custom keeps them as they are." };
                preset.AddToClassList("ab-field");
                preset.RegisterValueChangedCallback(e =>
                {
                    if (!(e.newValue is YapsSquashSettings.Preset chosen) || !YapsJelly.Presets.TryGetValue(chosen, out var k)) return;
                    var f = feels.GetArrayElementAtIndex(i);
                    for (int q = 0; q < k.Length; q++) f.FindPropertyRelative(YapsJelly.FeelKnobs[q]).floatValue = k[q];
                    serializedObject.ApplyModifiedProperties();
                });
                card.Body.Add(preset);
                for (int q = 0; q < YapsJelly.FeelKnobs.Length; q++)
                {
                    // Hidden: Give is inert on a cloth-carried part (it scales a give of 0), and Swing and
                    // Spring back only settle a twitch or the pair pressing together, at the preset's values.
                    if (YapsJelly.FeelKnobs[q] == "give" || YapsJelly.FeelKnobs[q] == "swing" || YapsJelly.FeelKnobs[q] == "springBack") continue;
                    int knob = q;
                    var slider = BridgeElements.SliderField(FeelLabels[q], FeelTips[q], 0.25f, 3f, YapsJelly.KnobsOf(settings.feels[i])[q], v =>
                    {
                        // Off the preset's values, it is the wearer's own. The new value is taken
                        // from the slider, which may move before the binding writes it.
                        var f = settings.feels[i];
                        var now = YapsJelly.KnobsOf(f);
                        now[knob] = v;
                        if (YapsJelly.Presets.TryGetValue(f.preset, out var k) && !now.SequenceEqual(k))
                        {
                            feels.GetArrayElementAtIndex(i).FindPropertyRelative("preset").enumValueIndex = (int) YapsSquashSettings.Preset.Custom;
                            serializedObject.ApplyModifiedProperties();
                        }
                    });
                    slider.bindingPath = $"{at}.{YapsJelly.FeelKnobs[q]}";
                    card.Body.Add(slider);
                }
            }
            return card;
        }
    }

    // Writes the slots and the hand globals itself while on. Nothing it writes is saved: the
    // arrays are not serialised, and Stop puts them back. In Play mode the providers own the
    // slots, so only the hand is written.
    static class YapsSquashPreview
    {
        public static YapsSquashSettings On { get; private set; }
        public static float Squeeze, Push;
        public static bool Bounce, Hand, Fist;
        // The live tissue's slap and twitch, started by their buttons; -1 none.
        static float _slapAt = -1f, _twitchAt = -1f;
        // Each worn part's tells as bars, and when they were last read back.
        static readonly System.Collections.Generic.List<(Transform worn, ProgressBar[] bars)> _tells = new System.Collections.Generic.List<(Transform, ProgressBar[])>();
        static float _toldAt;
        // The hand's player's viewpoint height, which sizes the hand as it does in the shader.
        // Kept between previews, unlike the rest.
        public static float Tall = 1.7f;
        // The avatar the component sits under, and the dragged hand in its space, so the hand
        // walks, jumps and turns with it.
        static Transform _root;
        static Vector3 _wrist;
        static Vector4 _params;
        static readonly Matrix4x4[] Empty = new Matrix4x4[20];
        static readonly Vector4[] NoOne = new Vector4[255];

        internal static bool Jellied(Transform root) =>
            root != null && root.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Jelly Region"));

        // The preview's controls, in the inspector and the Avatar Tester's squash section.
        // Returns the Preview button's row, so a caller can put its own buttons beside it.
        public static VisualElement Controls(VisualElement into, YapsSquashSettings settings, System.Action refresh)
        {
            bool built = YapsSquash.Has(YapsSquash.RootOf(settings));
            into.Add(Application.isPlaying
                ? BridgeElements.Hint("The cloth is real in Play mode: move the avatar and it swings and stretches. Push one in shoves one part of the first pair into the other; Squeeze and the test hand press it as another player's hands would.",
                    "Drag the hand with its handle in the scene view; it moves with the avatar. Pause Play mode to hold the cloth still while it presses. " +
                    "The Move tool cannot push a part in Play mode: the cloth puts its bones back every frame.")
                : Jellied(YapsSquash.RootOf(settings))
                ? BridgeElements.Hint("The live tissue presses in Play mode only. Enter Play mode to squeeze, press and slap it here.")
                : BridgeElements.Hint("Squeezes, bounces and presses it in the scene view.",
                    "Squeeze is another player's two hands pushing each pair together from outside, the test hand one more you drag. " +
                    "Edit mode runs no physics, so Bounce stands in for the swing a jump gives. In game the same knobs answer real hands."));
            bool on = On == settings;
            var preview = BridgeElements.Btn(on ? "Stop testing" : "Test in the Scene view", () =>
            {
                if (On == settings) Stop(); else Start(settings);
                refresh();
            }, built ? null : "Build first");
            preview.SetEnabled(built);
            var row = BridgeElements.ButtonRow(preview);
            into.Add(row);
            if (!on) return row;
            var squeeze = new Slider("Squeeze", 0f, 1f) { value = Squeeze, showInputField = true,
                tooltip = Jellied(YapsSquash.RootOf(settings)) ? "Two open hands pushing each pair together from outside, how far in."
                    : "Two open hands pushing each pair together from outside, how far in. They press as other players' hands do, so \"Others Hands\" scales them." };
            squeeze.AddToClassList("ab-slider");
            squeeze.RegisterValueChangedCallback(e => Squeeze = e.newValue);
            into.Add(squeeze);
            if (Application.isPlaying)
            {
                var push = new Slider("Push one in", 0f, 1f) { value = Push, showInputField = true,
                    tooltip = "Moves one part of the first pair toward its partner by its bone, at 1 halfway across the gap between them, as a swing or a shove would. " +
                              "The partner gives way, rounded; pushed from both sides, with Squeeze, the two press flat." };
                push.AddToClassList("ab-slider");
                push.RegisterValueChangedCallback(e => Push = e.newValue);
                into.Add(push);
            }
            if (!Application.isPlaying)
                into.Add(BridgeElements.Bind("Bounce", "Swings each part up and down under it, as a jump would.",
                    Bounce, b => Bounce = b));
            into.Add(BridgeElements.Bind("Test hand", "Another player's open hand, dragged with the handle in the scene view. It presses the part nearest it.",
                Hand, b => { Hand = b; SceneView.RepaintAll(); }));
            into.Add(BridgeElements.SliderField("Player height", "How tall the hand's player is, in metres. A hand is sized to its player, so lower it for a smaller hand pressing a smaller spot.",
                0.3f, 2.5f, Tall, v => { Tall = v; SceneView.RepaintAll(); }));
            Tissue(into);
            return row;
        }

        // Play mode with the preview on. Entering it reloads this class, so the component is
        // remembered across that and the preview started again once Play mode has begun.
        internal static void PlayTest(YapsSquashSettings s)
        {
            SessionState.SetInt(PlayTestKey, s.GetInstanceID());
            EditorApplication.isPlaying = true;
        }

        const string PlayTestKey = "AvatarBridge.Yaps.Squash.PlayTest";

        // Knobs moved in Play mode stay on the materials, which are assets, while the component
        // goes back to its edit mode values when Play ends: the two then disagreed in silence.
        [InitializeOnLoadMethod]
        static void KeepKnobs() => EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                int id = SessionState.GetInt(PlayTestKey, 0);
                SessionState.EraseInt(PlayTestKey);
                if (id == 0) return;
                var s = EditorUtility.InstanceIDToObject(id) as YapsSquashSettings ?? Object.FindObjectOfType<YapsSquashSettings>();
                if (s == null) return;
                Start(s);
                YapsSquash.Show(s);
                return;
            }
            if (change != PlayModeStateChange.EnteredEditMode) return;
            foreach (var s in Object.FindObjectsOfType<YapsSquashSettings>(true)) YapsSquash.Apply(YapsSquash.RootOf(s));
        };

        public static void Start(YapsSquashSettings s)
        {
            Stop();
            var root = YapsSquash.RootOf(s);
            var slots = YapsSquash.Slots(root);
            if (slots == null) return;
            On = s;
            _root = root;
            // Pressed from the start, so a knob shows as soon as it moves. Not in Play mode, where
            // the cloth moves on its own and a push from one side read as flat under the squeeze.
            Squeeze = Application.isPlaying ? 0f : 0.5f;
            _params = Shader.GetGlobalVector("CVRGlobalParams1");
            // In front of the first part, a hand's length and a palm out.
            var part = slots[0] != null ? slots[0].position : root.position + Vector3.up;
            _wrist = root.InverseTransformPoint(part + root.forward * 0.25f);
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += Leave;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            // Here and not in an inspector, so the handle stays when the tester runs it.
            SceneView.duringSceneGui += Draw;
            Hook(true);
        }

        static void Leave(PlayModeStateChange _) => Stop();

        public static void Stop()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= Leave;
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            SceneView.duringSceneGui -= Draw;
            Hook(false);
            if (On == null) return;
            Push = 0f;
            PushNow();
            if (!Application.isPlaying && _root != null)
                foreach (var m in YapsSquash.Materials(_root)) m.SetMatrixArray("_YAPS_SquashFollow", Empty);
            foreach (var name in new[] { "_CVR_PlayerLeftHandPositions", "_CVR_PlayerRightHandPositions", "_CVR_PlayerChestPositions", "_CVR_PlayerRootPositions" })
                Shader.SetGlobalVectorArray(name, NoOne);
            Shader.SetGlobalVector("CVRGlobalParams1", _params);
            On = null;
            _root = null;
            Squeeze = 0f;
            Bounce = Hand = Fist = false;
            _slapAt = _twitchAt = -1f;
            _tells.Clear();
            SceneView.RepaintAll();
        }

        static void Tick()
        {
            if (On == null || _root == null) { Stop(); return; }
            var root = _root;
            var slots = YapsSquash.Slots(root);
            var mats = YapsSquash.Materials(root);
            if (slots == null || mats.Count == 0) { Stop(); return; }
            var m = slots.Select(t => t != null ? t.localToWorldMatrix : Matrix4x4.zero).ToArray();
            if (!Application.isPlaying) Stand(root, m, mats);
            Press(root, slots, mats[0].GetVector("_YAPS_SquashReach"), Nearest(slots, root.TransformPoint(_wrist)));
            if (Application.isPlaying) Told();
            SceneView.RepaintAll();
        }

        // Stands in for the cloth edit mode never runs. Not for Squeeze: moving the follows
        // together left the skin behind and the shader swung the pair apart.
        static void Stand(Transform root, Matrix4x4[] m, System.Collections.Generic.List<Material> mats)
        {
            var reach = mats[0].GetVector("_YAPS_SquashReach");
            float swing = Mathf.Sin((float) EditorApplication.timeSinceStartup * 2f * Mathf.PI * 1.4f);
            for (int i = 0; i < 4; i++)
            {
                float unit = ((Vector3) m[i].GetColumn(0)).magnitude;
                if (unit <= 0f || reach[i] <= 0f) continue;
                // The rest moved the other way gives the same swing with the part where its skin is.
                if (Bounce) m[4 + i] = Matrix4x4.Translate(-root.up * (0.5f * reach[i] * unit * swing)) * m[4 + i];
            }
            foreach (var mat in mats) mat.SetMatrixArray("_YAPS_SquashFollow", m);
        }

        // The live tissue's own: it steps in Play mode alone, the CCK's render controller being a
        // runtime component. There a fist, a slap, a twitch, and what it tells the animator.
        static void Tissue(VisualElement into)
        {
            _tells.Clear();
            var worn = _root.GetComponentsInChildren<Transform>(true).Where(w => w.name.StartsWith(YapsJelly.Worn + " ")).ToList();
            if (worn.Count == 0) return;
            if (!Application.isPlaying)
            {
                into.Add(BridgeElements.Hint("The live tissue steps in Play mode only. Enter Play mode to press, grip and slap it here; out of it nothing presses it."));
                return;
            }
            into.Add(BridgeElements.Bind("Fist", "Closes the test hand. On the skin it grips it: drag the hand and the skin comes with it, letting go when pulled too far.",
                Fist, b => Fist = b));
            var slap = BridgeElements.Btn("Slap", Slap,
                "The test hand slaps the part nearest it and comes back, as fast as a slap lands.");
            bool twitches = _root.GetComponentsInChildren<Transform>(true).Any(w => w.name == "Jelly Twitch");
            var twitch = BridgeElements.Btn("Twitch", Twitch,
                twitches ? "Kicks each part once, as the Jelly twitch toggle does in game." : "Turn on Twitch under Live tissue on the YAPS Squash component, then rebuild.");
            twitch.SetEnabled(twitches);
            into.Add(BridgeElements.ButtonRow(slap, twitch));
            into.Add(BridgeElements.Hint("What each part tells the animator, from 0 to 1: #Jelly/<part>/Squeeze, Grab and Slap."));
            foreach (var w in worn)
            {
                var line = new VisualElement();
                line.AddToClassList("ab-field");
                line.Add(new Label(w.name.Substring(YapsJelly.Worn.Length + 1)));
                var bars = new[] { "Squeeze", "Grab", "Slap" }.Select(x => new ProgressBar { title = x, lowValue = 0f, highValue = 1f }).ToArray();
                foreach (var b in bars) line.Add(b);
                into.Add(line);
                _tells.Add((w, bars));
            }
        }

        internal static void Slap() => _slapAt = Time.time;
        internal static void Twitch() => _twitchAt = Time.time;
        // The test hand's wrist, as its handle drags it.
        internal static void HandAt(Vector3 world)
        {
            if (_root != null) _wrist = _root.InverseTransformPoint(world);
        }

        // The tells read back off each part's points strip ten times a second, where the client's
        // parser reads them: texels 3 to 5 of its first row.
        static void Told()
        {
            if (_tells.Count == 0 || Time.realtimeSinceStartup - _toldAt < 0.1f) return;
            _toldAt = Time.realtimeSinceStartup;
            foreach (var (worn, bars) in _tells)
            {
                var rt = worn != null ? worn.GetComponentInChildren<CVRTexturePropertyParser>(true)?.texture as RenderTexture : null;
                if (rt == null) continue;
                AsyncGPUReadback.Request(rt, 0, r =>
                {
                    if (r.hasError) return;
                    var d = r.GetData<Vector4>();
                    for (int i = 0; i < 3 && 3 + i < d.Length; i++) bars[i].value = Mathf.Clamp01(d[3 + i].x);
                });
            }
        }

        // The part the hand reaches for, not always the first, or it faced the wrong pair.
        static Vector3 Nearest(Transform[] slots, Vector3 wrist) =>
            slots.Take(4).Where(t => t != null && t.lossyScale.sqrMagnitude > 0f).Select(t => t.position)
                .OrderBy(p => (p - wrist).sqrMagnitude).DefaultIfEmpty(wrist + Vector3.forward).First();

        // Player 1's open left hand, reaching from a chest behind it toward the part, and for
        // Squeeze players 0 and 2, one per pair, a hand each side pushing it together.
        static void Press(Transform root, Transform[] slots, Vector4 reach, Vector3 part)
        {
            var left = new Vector4[255];
            var right = new Vector4[255];
            var chests = new Vector4[255];
            var roots = new Vector4[255];
            bool slapping = _slapAt >= 0f && Application.isPlaying;
            if (Hand || slapping)
            {
                var wrist = root.TransformPoint(_wrist);
                var aim = (part - wrist).normalized;
                var chest = wrist - aim * 0.45f;
                // In most of the way to the part's middle and out again in an eighth of a second:
                // from a hand's length off, about 3 m a second, past the speed a slap fires at.
                if (slapping)
                {
                    float s = (Time.time - _slapAt) / 0.12f;
                    if (s >= 1f) _slapAt = -1f;
                    wrist = Vector3.Lerp(wrist, part, 0.8f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(s)));
                }
                left[1] = new Vector4(wrist.x, wrist.y, wrist.z, Fist && !slapping ? 1f : -1f);
                chests[1] = chest;
                roots[1] = new Vector4(chest.x, 0f, chest.z, Tall);
            }
            if (Squeeze > 0f)
                for (int i = 0; i < 4; i++)
                {
                    if (!Squeezer(slots, reach, i, out var wrist, out var chest)) continue;
                    int player = i & 2;
                    ((i & 1) == 0 ? left : right)[player] = new Vector4(wrist.x, wrist.y, wrist.z, -1f);
                    chests[player] = chest;
                    roots[player] = new Vector4(chest.x, 0f, chest.z, Tall);
                }
            Shader.SetGlobalVectorArray("_CVR_PlayerLeftHandPositions", left);
            Shader.SetGlobalVectorArray("_CVR_PlayerRightHandPositions", right);
            Shader.SetGlobalVectorArray("_CVR_PlayerChestPositions", chests);
            Shader.SetGlobalVectorArray("_CVR_PlayerRootPositions", roots);
            Shader.SetGlobalVector("CVRGlobalParams1", new Vector4(_params.x, Hand || slapping || Squeeze > 0f ? 3f : 0f, _params.z, _params.w));
        }

        // An open hand on the far side of part i from its partner, fingers up so its side presses:
        // touching at Squeeze 0, and at 1 pushed in to the part's centre. Further, a quarter of the
        // way to the partner, pinched the pair's bottoms into a bridge. Its chest sits below the
        // wrist only to point the fingers up.
        static bool Squeezer(Transform[] slots, Vector4 reach, int i, out Vector3 wrist, out Vector3 chest)
        {
            wrist = chest = Vector3.zero;
            var t = slots[i];
            var partner = slots[i ^ 1];
            // A part alone has an empty node, scaled to nothing, for a partner: no pair to squeeze.
            if (t == null || partner == null || reach[i] <= 0f || partner.lossyScale.sqrMagnitude <= 0f) return false;
            var away = t.position - partner.position;
            float gap = away.magnitude;
            if (gap < 1e-5f) return false;
            away /= gap;
            float r = On.handSize * Tall / 1.6f;
            float part = reach[i] * t.lossyScale.x;
            float d = Mathf.Lerp(part + r, r, Squeeze);
            float length = Mathf.Max(0.11f * Tall - r, 0f);
            wrist = t.position + away * d - _root.up * (0.5f * length);
            chest = wrist - _root.up * 0.45f;
            return true;
        }

        // Push one in runs at the start of each frame's Update: after the cloth has put its bones
        // back to their pose, before the animator and the cloth read them. Set between frames, as
        // the Move tool sets them, the cloth undid it before it read them (measured).
        struct PushStep { }
        struct TwitchStep { }

        // Each part's Jelly Twitch up and back as the toggle's clip moves it, after the animator has
        // written its own pose and before the CCK's render controller hands it to the step.
        static void TwitchNow()
        {
            if (_twitchAt < 0f || _root == null || On == null) return;
            float at = Time.time - _twitchAt, size = On.twitchSize;
            float up = at < 0.05f ? at / 0.05f : at < 0.12f ? 1f : at < 0.2f ? 1f - (at - 0.12f) / 0.08f : 0f;
            foreach (var w in _root.GetComponentsInChildren<Transform>(true).Where(w => w.name == "Jelly Twitch"))
                w.localPosition = Vector3.up * (size * up / Mathf.Max(Mathf.Abs(w.lossyScale.y), 1e-6f));
            if (at >= 0.2f) _twitchAt = -1f;
        }
        static Transform _pushed;
        static Vector3 _pushedFrom, _pushBy;

        static void Hook(bool on)
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type == typeof(UnityEngine.PlayerLoop.PreLateUpdate))
                {
                    var late = loop.subSystemList[i].subSystemList.Where(x => x.type != typeof(TwitchStep)).ToList();
                    int after = late.FindIndex(x => x.type == typeof(UnityEngine.PlayerLoop.PreLateUpdate.DirectorUpdateAnimationEnd));
                    if (on) late.Insert(after + 1, new PlayerLoopSystem { type = typeof(TwitchStep), updateDelegate = TwitchNow });
                    loop.subSystemList[i].subSystemList = late.ToArray();
                }
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.Update)) continue;
                var list = loop.subSystemList[i].subSystemList.Where(x => x.type != typeof(PushStep)).ToList();
                if (on) list.Insert(0, new PlayerLoopSystem { type = typeof(PushStep), updateDelegate = PushNow });
                loop.subSystemList[i].subSystemList = list.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        // The first pair's first part, moved by its chain root (the bone the cloth carries the
        // chain with). One pair only: all at once shoved others unasked. Kept in the root's
        // parent's space so it turns with the avatar.
        static void PushNow()
        {
            if (!Application.isPlaying) return;
            var slots = _root != null ? YapsSquash.Slots(_root) : null;
            if (Push <= 0f || slots == null || slots[0] == null || slots[1] == null || slots[4] == null || slots[1].lossyScale.sqrMagnitude <= 0f)
            {
                // Put back, for a bone no cloth restores.
                if (_pushed != null) _pushed.localPosition = _pushedFrom;
                _pushed = null;
                return;
            }
            if (_pushed == null)
            {
                var bone = slots[0];
                while (bone.parent != null && bone.parent != slots[4].parent) bone = bone.parent;
                bone = bone == slots[0] || bone.parent == null ? slots[0].parent : bone;
                if (bone == null || bone.parent == null) return;
                _pushed = bone;
                _pushedFrom = bone.localPosition;
                _pushBy = bone.parent.InverseTransformVector((slots[1].position - slots[0].position) * 0.5f);
            }
            _pushed.localPosition = _pushedFrom + _pushBy * Push;
        }

        // The wrist, and the palm the shader presses with drawn ahead of it.
        static void Draw(SceneView view)
        {
            if (On == null || !Hand || _root == null) return;
            var slots = YapsSquash.Slots(_root);
            if (slots == null || slots[0] == null) return;
            var root = _root;
            var wrist = root.TransformPoint(_wrist);
            var aim = (Nearest(slots, wrist) - wrist).normalized;
            float radius = On.handSize * Tall / 1.6f;
            var palm = wrist + aim * (0.06f * Tall / 1.7f);
            var colour = YapsInspectorStyle.PlugColour;
            Handles.color = new Color(colour.r, colour.g, colour.b, 0.35f);
            Handles.DrawSolidDisc(palm, aim, radius);
            Handles.color = colour;
            Handles.DrawWireDisc(palm, aim, radius);
            Handles.DrawLine(wrist, wrist + aim * (0.11f * Tall));
            _wrist = root.InverseTransformPoint(Handles.PositionHandle(wrist, Quaternion.LookRotation(aim)));
        }
    }
}
#endif
