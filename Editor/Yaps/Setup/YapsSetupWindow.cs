// Tools > Avatar Bridge > YAPS > Setup. The toolkit's window for any ChilloutVR avatar
// or prop, on the converter's own elements. Pick, scan and add, build.
#if CVR_CCK_EXISTS
using System.Collections.Generic;
using ABI.CCK.Components;
using System.Linq;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace AvatarBridge
{
    public class YapsSetupWindow : EditorWindow
    {
        [MenuItem("Tools/Avatar Bridge/YAPS/Setup", false, 995)]
        public static void Open()
        {
            var w = GetWindow<YapsSetupWindow>();
            w.titleContent = new GUIContent("YAPS");
            w.minSize = new Vector2(440, 520);
        }

        enum Mode { Setup, Test }

        Mode _mode = Mode.Setup;
        GameObject _target;
        YapsScanner.Result _scan;

        VisualElement _tabs;
        VisualElement _pages;
        VisualElement _foundBody;
        Label _summary;
        Label _selection;
        Label _pickNote;
        Label _buildCounts;
        VisualElement _buildLog;
        VisualElement _legacy;
        // Each action reports under its own button. Results never go through the scan summary,
        // which every rescan rewrites.
        BridgeElements.NoticeBox _next, _addStatus, _propStatus, _tidyStatus, _squashStatus, _squashState;
        VisualElement _squashRemove;
        Button _squashAdd;
        Button _addHole, _addRing, _makePlug;
        BridgeElements.PrimaryButton _build;
        ObjectField _picker;

        void OnDisable()
        {
            Selection.selectionChanged -= RefreshSelection;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
        }

        // Rescan after any hierarchy change, once per edit.
        bool _rescanQueued;
        void OnHierarchyChanged()
        {
            if (_rescanQueued) return;
            _rescanQueued = true;
            EditorApplication.delayCall += () => { _rescanQueued = false; if (this != null) Rescan(); };
        }

        void CreateGUI()
        {
            var root = BridgeElements.Root(rootVisualElement);
            root.Add(BridgeElements.Banner("YAPS", "Yet Another Penetration System · for ChilloutVR",
                "v" + BridgeDefines.Version));

            _tabs = new VisualElement();
            root.Add(_tabs);

            _pages = BridgeElements.Scroll();
            root.Add(_pages);
            ShowPage();
        }

        void ShowPage()
        {
            // Rebuilt with the mode so the active tab's tint follows.
            _tabs.Clear();
            _tabs.Add(BridgeElements.Tabs(
                new[] { "Set up an avatar or prop", "Test it" },
                // Unthemed: GetIcon adds the dark-skin prefix itself. Single-colour glyphs only:
                // the active tab's white tint cannot recolour a colour icon like "Avatar Icon".
                new[] { "Settings", "PlayButton" },
                (int) _mode, i => { _mode = (Mode) i; ShowPage(); }));
            _pages.Clear();
            if (_mode == Mode.Setup) BuildSetupPage(); else BuildTestPage();
            _pages.Add(Footer());
        }

        // What the last Build and squash said, for a bug report: YAPS writes no report file, and the
        // window's notes go when it closes.
        static string _lastBuild, _lastBuildCounts;

        internal static void Record(string headline, List<string> lines)
        {
            int failed = lines.Count(l => l.StartsWith("✗")), warned = lines.Count(l => !l.StartsWith("✗") && l.Contains("⚠"));
            _lastBuildCounts = $"{headline} {failed} failed, {BridgeElements.Count(warned, "warning", "warnings")}.";
            _lastBuild = string.Join("\n", lines.Select(l => "  " + l));
        }

        // Counts alone for the issue link: Build's lines name the avatar's parts, and a pre-filled
        // issue is public once sent. Copy diagnostics carries the lines, to paste by choice.
        internal static string Diagnostics(bool full, Transform target)
        {
            var sb = new System.Text.StringBuilder();
            if (_lastBuildCounts != null || YapsSquash.LastSaid != null) sb.AppendLine();
            if (_lastBuildCounts != null) sb.AppendLine($"Last Build:    {_lastBuildCounts}");
            if (YapsSquash.LastSaid != null) sb.AppendLine($"Last squash:   {(YapsSquash.LastBuilt ? "built" : "refused")}");
            if (!full) return sb.ToString();
            if (!string.IsNullOrEmpty(_lastBuild)) sb.AppendLine().AppendLine("What Build did:").AppendLine(_lastBuild);
            if (YapsSquash.LastSaid != null) sb.AppendLine().AppendLine("What the squash said:").AppendLine("  " + YapsSquash.LastSaid);
            if (target != null) sb.AppendLine().AppendLine("Squash now:").AppendLine("  " + YapsSquash.Status(target, out _));
            return sb.ToString();
        }

        // The issue carries the last Build's counts; Copy diagnostics carries its lines.
        VisualElement Footer()
        {
            return BridgeElements.Footer(BridgeLinks.YapsHelp, () => BridgeLinks.OpenYapsBugReport(Diagnostics(false, null)),
                "Opens a pre-filled GitHub issue with your versions and detected packages, marked as a YAPS tool report, " +
                "with the last Build's counts.",
                BridgeElements.TextLink("Copy diagnostics", () =>
                {
                    EditorGUIUtility.systemCopyBuffer = BridgeLinks.YapsDiagnostics(Diagnostics(true, _target != null ? _target.transform : null));
                    ShowNotification(new GUIContent("Diagnostics copied"));
                }, "Copies your versions and what the last Build and squash said, line by line, to paste into a bug report."));
        }

        // --- the setup page --------------------------------------------------

        void BuildSetupPage()
        {
            // 1. Pick.
            var pick = new BridgeElements.Card("Pick your avatar or prop").Step(1, 3);
            _picker = BridgeElements.ObjectPicker<GameObject>("Avatar or prop", _target, Pick);
            _pickNote = BridgeElements.Hint(PickHint);
            pick.Body.Add(_picker);
            pick.Body.Add(_pickNote);
            _pages.Add(pick);

            // 2. What it has, and what to add.
            var have = new BridgeElements.Card("What it has, and what to add").Step(2, 3);
            _summary = BridgeElements.Hint("");
            have.Body.Add(_summary);
            _foundBody = new VisualElement();
            have.Body.Add(_foundBody);

            // What to do next, from the scan and the selection.
            _next = BridgeElements.Notice(Tone.Info, "");
            have.Body.Add(_next);

            have.Section("Add");
            _addHole = BridgeElements.Btn("Add a hole", () => AddSocket(YapsSocket.SocketKind.Hole));
            _addRing = BridgeElements.Btn("Add a ring", () => AddSocket(YapsSocket.SocketKind.Ring));
            // True enabled or not, so the disabled button still says what turns it on.
            _makePlug = BridgeElements.Btn("Make selected mesh a plug", MakePlug,
                "Select a mesh, or the bone that drives one, to make it a plug.");
            have.Body.Add(BridgeElements.ButtonRow(_addHole, _addRing, _makePlug));
            _selection = BridgeElements.Hint("");
            have.Body.Add(_selection);
            _addStatus = Status();
            have.Body.Add(_addStatus);
            _pages.Add(have);
            Selection.selectionChanged -= RefreshSelection;
            Selection.selectionChanged += RefreshSelection;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;

            // 3. Build. The label is fixed because the README and the inspectors quote it; the
            // counts go in the hint under it.
            var build = new BridgeElements.Card("Build").Step(3, 3);
            _build = new BridgeElements.PrimaryButton("Bake every plug and verify", BuildAll);
            build.Body.Add(_build);
            _buildCounts = BridgeElements.Hint("Nothing to build yet.");
            build.Body.Add(_buildCounts);

            // Line by line, under the button: a summary label was easy to miss.
            _buildLog = new VisualElement();
            build.Body.Add(_buildLog);
            _pages.Add(build);

            BuildSquashCard();
            BuildToolsCard();

            // Present, say where; absent, say where to get it.
            var also = new BridgeElements.Card("Also in this package", "the converter and the Toolkit", false).Remember("Yaps.Also");
            also.Body.Add(LinkRow(BridgeLinks.HasAvatarBridge
                    ? "AvatarBridge turns a VRChat avatar's DPS, TPS or SPS into YAPS."
                    : "AvatarBridge turns a VRChat avatar's DPS, TPS or SPS into YAPS. It is not in this project.",
                BridgeLinks.HasAvatarBridge
                    ? BridgeElements.Btn("Open AvatarBridge", () =>
                        EditorApplication.ExecuteMenuItem("Tools/Avatar Bridge/VRChat to ChilloutVR Converter"))
                    : BridgeElements.ExternalLink("Get AvatarBridge", BridgeLinks.Repo)));
            also.Body.Add(LinkRow(
                "The ChilloutVR Toolkit checks an avatar for what the game will break and fixes shaders, " +
                "visemes, audio and bounds.",
                BridgeElements.Btn("Open the Toolkit", ToolkitWindow.Open)));
            _pages.Add(also);

            Pick(_target != null ? _target : Selection.activeGameObject);
        }

        // A build over the body's own materials, not a row like a plug or socket, so a card.
        void BuildSquashCard()
        {
            var squash = new BridgeElements.Card("Squash", "soft parts that press together and dent", false).Remember("Yaps.Squash");
            squash.Body.Add(BridgeElements.Hint(
                "Breasts and butt flatten against each other and dent under anyone's hand, in the body shader. " +
                "Live tissue, which also jiggles them and lets any hand grip and slap them, is an experimental switch on the YAPS Squash component, off by default. " +
                "No sync cost. Found by bone name, or pick the bones or paint a patch on the component."));
            squash.Body.Add(BridgeElements.Notice(Tone.Bad, YapsSquash.Experimental));
            // Whether it is there at all, before any button: a tester could not tell.
            _squashState = BridgeElements.Notice(Tone.Info, "");
            squash.Body.Add(_squashState);
            // One way in: it goes straight on when the bone names find the parts, and the
            // component then holds the parts, testing and knobs. Strong, not primary: that is
            // Bake every plug.
            _squashAdd = BridgeElements.Btn("Add squash", OpenSquash, null, ButtonKind.Strong);
            squash.Body.Add(BridgeElements.ButtonRow(_squashAdd));
            // Shown only with something to remove: beside "Not built yet" it read as a build.
            _squashRemove = BridgeElements.ButtonRow(
                BridgeElements.Btn("Remove squash", RemoveSquash,
                    "Puts every layer back on its own material, points the toggles back too, and removes the YAPS Squash component with its parts and painted regions.", ButtonKind.Danger));
            squash.Body.Add(_squashRemove);
            _squashStatus = Status();
            squash.Body.Add(_squashStatus);
            _pages.Add(squash);
        }

        // The component in the Inspector, added first on an avatar that has none: its steps start
        // with the parts, before anything is built.
        void OpenSquash()
        {
            if (_target == null)
            {
                _squashStatus.Set("Pick an avatar in step 1 first.", Tone.Warn);
                return;
            }
            var root = _target.transform;
            if (!YapsSquash.Has(root) && !YapsSquash.Accepted()) return;
            bool fresh = YapsSquash.SettingsOf(root) == null;
            var settings = YapsSquash.Ensure(root);
            // Parts the bone names find go straight on; without any, the component asks for them.
            if (fresh && YapsSquash.NamedPairs(root, out _).Count > 0)
            {
                string said = YapsSquash.Build(root, out bool ok);
                _squashStatus.Set(ok ? said + " Test and tune it on the YAPS Squash component, selected in the Inspector." : said, ok ? Tone.Good : Tone.Warn);
            }
            else _squashStatus.Set(YapsSquash.Has(root)
                ? $"Selected on \"{settings.name}\" in the Inspector: test and tune it, or change the parts and rebuild."
                : $"Selected on \"{settings.name}\" in the Inspector: pick the bones or paint a patch, then press Squash these parts.", Tone.Info);
            YapsSquash.Show(settings);
            ShowSquashState();
        }

        void RemoveSquash()
        {
            var settings = _target != null ? YapsSquash.SettingsOf(_target.transform) : null;
            if (_target == null || settings == null && !YapsSquash.Has(_target.transform) && YapsSquash.Worn(_target.transform) == 0)
            {
                _squashStatus.Set("Nothing to remove: the avatar picked in step 1 has no squash.", Tone.Info);
                return;
            }
            if (!YapsSquash.Strip(_target.transform, YapsSwapFollow.RunnableClips(_target.transform)))
            {
                _squashStatus.Set(YapsNativeBuilder.NotInPlayMode, Tone.Warn);
                return;
            }
            // The whole feature goes: a component left behind read as a failed remove. Its own
            // Inspector button is the one that keeps the parts for a rebuild.
            if (settings != null) Undo.DestroyObjectImmediate(settings);
            _squashStatus.Set(settings != null
                ? "Squash removed, with its YAPS Squash component, parts and painted regions. Every layer and toggle is back on its own material. Ctrl+Z brings the component back."
                : "Squash removed. Every layer and toggle is back on its own material.", Tone.Good);
            ShowSquashState();
        }

        void ShowSquashState()
        {
            if (_squashState == null) return;
            if (_target == null)
            {
                _squashState.Set("Pick an avatar in step 1 to see whether it has squash.", Tone.Info);
                if (_squashRemove != null) _squashRemove.style.display = DisplayStyle.None;
                return;
            }
            string state = YapsSquash.Status(_target.transform, out var tone);
            _squashState.Set(state, tone);
            var t = _target.transform;
            if (_squashAdd != null) _squashAdd.text = YapsSquash.SettingsOf(t) != null ? "Open squash" : "Add squash";
            if (_squashRemove != null)
                _squashRemove.style.display = YapsSquash.SettingsOf(t) != null || YapsSquash.Has(t) || YapsSquash.Worn(t) > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // Props, the legacy channel, the scene view and tidying: used now and then, so collapsed.
        void BuildToolsCard()
        {
            var tools = new BridgeElements.Card("Tools", "props, quiet the scene view, clean up", false).Remember("Yaps.Tools");

            // A plug or socket on its own object becomes a spawnable with a
            // pickup and a collider.
            tools.Section("Props");
            tools.Body.Add(BridgeElements.ButtonRow(
                BridgeElements.Btn("Make selected object a prop", () => MakeProp(Selection.activeGameObject, _propStatus)),
                BridgeElements.Btn("Verify prop", () =>
                {
                    var o = YapsPropBuilder.Verify(Selection.activeGameObject);
                    Say(_propStatus, o.Ok ? Tone.Good : Tone.Warn, o.Message, o.Notes);
                }, "Checks the selected prop's synced values and grab collider, and repairs what it can.")));
            tools.Body.Add(BridgeElements.Hint(
                "Select the top object of a plug or socket that stands on its own, not one on an avatar, " +
                "to make it a spawnable with a pickup and collider. " +
                "Verify before uploading."));
            _propStatus = Status();
            tools.Body.Add(_propStatus);

            // Only removes an older build's channel, shown while one exists. Its
            // result lands in the props line, since this section then hides.
            _legacy = new VisualElement();
            _legacy.Add(BridgeElements.SubHeading("Legacy"));
            _legacy.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Drop the contact channel", () =>
            {
                var o = YapsPropBuilder.DropChannel(Selection.activeGameObject);
                Say(_propStatus, o.Ok ? Tone.Good : Tone.Warn, o.Message, o.Notes);
            }, "Takes an old contact channel off a prop. Plugs no longer read it; it only spends synced values.",
                ButtonKind.Danger)));
            _legacy.Add(BridgeElements.Hint(
                "The selected prop carries a contact channel from an earlier build. Plugs no longer read it."));
            tools.Body.Add(_legacy);

            // One switch hides the CCK's icons while sockets are placed. Plum
            // while on, like any pressed button; the label stays put.
            tools.Section("Scene view");
            Button quiet = null;
            quiet = BridgeElements.Btn("Quiet the scene view while I work", () =>
            {
                SceneQuiet.Toggle();
                quiet.EnableInClassList("ab-on", SceneQuiet.IsQuiet);
            }, "Hides CCK icons, pointer spheres, trigger boxes, MagicaCloth wires and light icons so YAPS " +
               "gizmos show. Editor only; puts back what it found. Click again to show them.");
            quiet.EnableInClassList("ab-on", SceneQuiet.IsQuiet);
            tools.Body.Add(BridgeElements.ButtonRow(quiet));

            // What a socket or plug deleted by hand leaves behind.
            tools.Section("Tidy");
            tools.Body.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Clean up leftovers", () =>
            {
                if (_target == null)
                {
                    _tidyStatus.Set("Pick an avatar or prop in step 1 first.", Tone.Warn);
                    return;
                }
                if (RefusedPlaying(_tidyStatus)) return;
                var done = YapsRemover.Sweep(_target.transform);
                _tidyStatus.Set(done.Count == 0
                    ? "Nothing left behind."
                    : $"Cleaned up {BridgeElements.Count(done.Count, "leftover", "leftovers")}: " + string.Join("; ", done) + ". One undo step.",
                    Tone.Good);
                foreach (var line in done) Debug.Log("[YAPS] Cleaned up " + line);
                Rescan();
            }, "Removes what a socket or plug deleted by hand left behind: layers, parameters, " +
               "menu toggles and marker objects. Material swaps naming a YAPS material that was " +
               "deleted go back on what they held before.")));
            tools.Body.Add(BridgeElements.Hint("A row's Remove button takes a plug or socket out in one undo step."));
            _tidyStatus = Status();
            tools.Body.Add(_tidyStatus);
            _pages.Add(tools);
        }

        // A sentence beside the one button or link it is about.
        static VisualElement LinkRow(string text, VisualElement link)
        {
            var hint = BridgeElements.Hint(text);
            hint.AddToClassList("ab-grow");
            return BridgeElements.Row(hint, link);
        }

        // A status line, hidden until an action reports.
        static BridgeElements.NoticeBox Status()
        {
            var box = BridgeElements.Notice(Tone.Info, "");
            box.Hide();
            return box;
        }

        static void Say(BridgeElements.NoticeBox box, Tone tone, string message, List<string> notes)
        {
            box?.Set(message + (notes.Count > 0 ? " " + string.Join(" ", notes) : ""), tone);
        }

        // --- the test page -----------------------------------------------------

        void BuildTestPage()
        {
            var make = new BridgeElements.Card("Drop a test socket or plug").Step(1, 1);
            make.Body.Add(BridgeElements.Hint(
                "Drop a test socket just past a baked plug's tip, or in front of the camera when there is none, and every baked plug in the scene bends toward it. " +
                "Nothing here ships."));
            make.Body.Add(BridgeElements.ButtonRow(
                BridgeElements.Btn("Test hole (previews)", () => YapsPreview.DropTestSocket(YapsSocket.SocketKind.Hole)),
                BridgeElements.Btn("Test ring (previews)", () => YapsPreview.DropTestSocket(YapsSocket.SocketKind.Ring)),
                BridgeElements.Btn("Test plug", () => YapsNativeBuilder.BuildTestPlug())));
            make.Body.Add(BridgeElements.Hint(
                "The socket lands previewing; move it around your plug. Stopping its preview takes it away. No plug? " +
                "Test plug drops a baked capsule."));
            _pages.Add(make);

            var props = new BridgeElements.Card("Props and prefabs", null, false);
            props.Section("Props");
            var status = Status();
            props.Body.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Make the selected test object a prop",
                () => MakeProp(Selection.activeGameObject, status))));
            props.Body.Add(BridgeElements.Hint(
                "Select the test object's top first. It becomes a spawnable to upload and try with someone."));
            props.Body.Add(status);
            props.Section("Prefabs");
            props.Body.Add(BridgeElements.ButtonRow(
                BridgeElements.Btn("Create universal socket prefabs", YapsSocketBuilder.CreatePrefabs),
                BridgeElements.Btn("Create a ring-and-socket prop prefab", YapsSocketBuilder.CreateSocketPropPrefab),
                BridgeElements.Btn("Create a plug prop prefab", YapsSocketBuilder.CreatePlugPropPrefab)));
            props.Body.Add(BridgeElements.Hint(
                "Socket prefabs go to Assets/YAPS/Prefabs; drag one under a bone. The plug prop is a ready spawnable."));
            props.Section("After an update");
            props.Body.Add(BridgeElements.ButtonRow(
                BridgeElements.Btn("Update every YAPS shader in this project", RefreshShaders)));
            // Its own row: it moves files to the trash.
            props.Body.Add(BridgeElements.ButtonRow(
                BridgeElements.Btn("Remove unused patched shaders", PruneShaders, null, ButtonKind.Danger)));
            props.Body.Add(BridgeElements.Hint(
                "A prop keeps the shader it was built with. This updates every YAPS material in the project; " +
                "upload old props again after. Each update leaves the last set of patched shaders behind: " +
                "removing the ones no material uses moves them to the trash, with any locked Poiyomi copy nothing needs."));
            _pages.Add(props);
        }

        // Every patched material in the project, not just what a bake reaches.
        [MenuItem("Tools/Avatar Bridge/YAPS/Update every YAPS shader in this project")]
        static void RefreshShaders()
        {
            string said = YapsShaderPatcher.SweepProject();
            EditorUtility.DisplayDialog("YAPS", said, "OK");
            Debug.Log("[AvatarBridge] " + said);
        }

        // A patch names its source shader only in a hidden property, so Export Package's
        // dependencies leave the source out and a rebuild in the other project patches another.
        [MenuItem("Tools/Avatar Bridge/YAPS/Select the shaders a package must carry")]
        static void SelectSources()
        {
            var picked = Selection.objects;
            var sources = Selection.gameObjects
                .SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
                .SelectMany(r => r.sharedMaterials)
                .Where(m => m != null)
                .Select(YapsShaderPatcher.OriginalShaderOf)
                .Where(sh => sh != null && AssetDatabase.Contains(sh))
                .Distinct().ToList();
            string said = sources.Count == 0
                ? "Nothing YAPS patched is in the selection, so no extra shader is needed."
                : $"Added {BridgeElements.Count(sources.Count, "shader", "shaders")} the YAPS patches were made from to the selection: " +
                  string.Join(", ", sources.Select(sh => sh.name)) + ". Export them with the avatar, so a rebuild in the other project patches the same ones.";
            if (sources.Count > 0) Selection.objects = picked.Concat(sources).ToArray();
            EditorUtility.DisplayDialog("YAPS", said, "OK");
            Debug.Log("[AvatarBridge] " + said);
        }

        // The sets earlier versions left in the shared folder, which nothing uses any more.
        [MenuItem("Tools/Avatar Bridge/YAPS/Remove unused patched shaders")]
        static void PruneShaders()
        {
            string said = YapsShaderPatcher.PruneUnused(n => EditorUtility.DisplayDialog("YAPS",
                $"Move {BridgeElements.Count(n, "patched shader", "patched shaders")} that no material in this project uses " +
                "to the trash, with their includes?", "Move to trash", "Cancel"));
            // Copies YAPS had Poiyomi lock live beside them, and go stale the same way.
            string locked = YapsLock.PruneUnused(n => EditorUtility.DisplayDialog("YAPS",
                $"Move {BridgeElements.Count(n, "locked Poiyomi copy", "locked Poiyomi copies")} that no material in this project uses " +
                "or was patched from to the trash, with their shaders?", "Move to trash", "Cancel"));
            if (locked != null) said += " " + locked;
            EditorUtility.DisplayDialog("YAPS", said, "OK");
            Debug.Log("[AvatarBridge] " + said);
        }

        // --- behaviour -----------------------------------------------------------

        // Whatever lands here, the avatar or prop above it is the target,
        // so the list always covers the whole thing.
        void Pick(GameObject picked)
        {
            var top = picked != null ? YapsNativeBuilder.AvatarRoot(picked.transform).gameObject : null;
            // Hidden, not cleared: Clear() removes the box's own text too.
            if (top != _target)
            {
                _addStatus?.Hide();
                _propStatus?.Hide();
                _tidyStatus?.Hide();
                _squashStatus?.Hide();
            }
            _target = top;
            if (_picker != null && _picker.value != top) _picker.SetValueWithoutNotify(top);
            if (_pickNote != null)
            {
                // Picked its own top: the field already names it, so the hint would only repeat it.
                _pickNote.EnableInClassList("ab-hidden", top != null && top == picked);
                _pickNote.text = top == null || top == picked ? PickHint
                    : $"Listing \"{top.name}\", the {(top.GetComponent<CVRAvatar>() != null ? "avatar" : top.GetComponent<CVRSpawnable>() != null ? "prop" : "top object")} above \"{picked.name}\".";
            }
            Rescan();
        }

        const string PickHint = "Drop an avatar or prop here, or anything under it. Everything on the whole thing is listed.";

        // Non-breaking spaces, so a wrap never splits the label the user is told to look for.
        const string BakeQuoted = "\"Bake\u00A0every\u00A0plug\u00A0and\u00A0verify\"";

        // The next-step line, from the scan and the selection. It names the
        // buttons to press, so it reads as a step rather than a status.
        void SayNext()
        {
            if (_next == null) return;
            if (_target == null)
            {
                _next.Set("Drag your avatar or prop into the box above. Nothing happens until you do.", Tone.Info);
                return;
            }
            int plugs = _scan.Plugs.Count, sockets = _scan.Sockets.Count;
            bool allYaps = _scan.Plugs.All(p => p.IsYapsAlready) && _scan.Sockets.All(s => s.IsYapsAlready);
            bool anyLegacy = _scan.Plugs.Any(p => !p.IsYapsAlready) || _scan.Sockets.Any(s => !s.IsYapsAlready);
            bool anyIssue = _scan.Plugs.Any(p => p.Notes.Count > 0) || _scan.Sockets.Any(s => s.Notes.Count > 0);

            // The summary is hidden when the scan is empty, so this carries the answer first.
            if (plugs + sockets == 0)
            {
                _next.Set("Nothing on it yet. Select a mesh or bone, press a button under Add, then " +
                          BakeQuoted + " in step 3.", Tone.Info);
            }
            else if (anyLegacy)
            {
                _next.Set("Some DPS, TPS or SPS here is not YAPS yet. Press \"Upgrade to YAPS\" on a row, or " +
                          BakeQuoted + " in step 3 for all of it. Check a skinned plug's " +
                          "\"Root Bone\" first.", Tone.Warn);
            }
            else if (anyIssue)
            {
                _next.Set("All YAPS, but the rows marked as warnings are missing something. " + BakeQuoted +
                          " in step 3 fixes markers and bakes; turn a socket with no axis so its arrow points in.",
                          Tone.Warn);
            }
            else if (allYaps)
            {
                int bare = _scan.Plugs.Concat(_scan.Sockets).Count(f => f.Root != null
                    && f.Root.GetComponent<YapsSocket>() == null && f.Root.GetComponent<YapsPlug>() == null);
                _next.Set(bare > 0
                    ? $"All YAPS, but {bare} came from a conversion with nothing to edit. Press \"Make editable\" " +
                      "on a row, or " + BakeQuoted + " in step 3 for all."
                    : "All YAPS and editable. Press \"Customise\" on a row to retune it in the Inspector, then " +
                      BakeQuoted + " in step 3.", Tone.Info);
            }
        }
        // Where a new socket or plug goes: the Hierarchy selection, and
        // only when it sits under the target.
        GameObject Candidate()
        {
            var go = Selection.activeGameObject;
            if (go == null) return null;
            if (_target != null && !go.transform.IsChildOf(_target.transform)) return null;
            return go;
        }

        void RefreshSelection()
        {
            _legacy?.EnableInClassList("ab-hidden", !YapsPropBuilder.HasChannel(Selection.activeGameObject));
            if (_selection == null) return;
            var go = Candidate();
            if (go == null)
            {
                _selection.text = "Select a bone for a socket, or a mesh or its bone for a plug. With nothing selected, a socket goes in a YAPS folder.";
                if (_addHole != null) _addHole.text = "Add a hole";
                if (_addRing != null) _addRing.text = "Add a ring";
                if (_makePlug != null) { _makePlug.text = "Make selected mesh a plug"; _makePlug.SetEnabled(false); }
                return;
            }
            var root = YapsSocketEditor.AvatarRootOf(go.transform);
            bool bone = root != null && go.transform != root && IsBone(go.transform, root);
            bool mesh = go.GetComponent<Renderer>() != null;
            _selection.text = bone
                ? $"Bone \"{go.name}\": a socket goes under it; a plug bakes the mesh it drives."
                : mesh ? $"Mesh \"{go.name}\": Make a plug bakes this one."
                : $"\"{go.name}\" is not a bone or mesh: a socket goes in the YAPS folder.";
            if (_addHole != null) _addHole.text = bone ? $"Add a hole under {go.name}" : "Add a hole";
            if (_addRing != null) _addRing.text = bone ? $"Add a ring under {go.name}" : "Add a ring";
            if (_makePlug != null)
            {
                _makePlug.text = mesh ? $"Make \"{go.name}\" a plug" : bone ? $"Make a plug from bone {go.name}" : "Make selected mesh a plug";
                _makePlug.SetEnabled(mesh || bone);
            }
        }

        // From a row's own button: the list it sits in is about to be cleared.
        void RescanLater() => BridgeElements.Defer(_foundBody, Rescan);

        void Rescan()
        {
            if (_foundBody == null) return;
            _foundBody.Clear();
            RefreshSelection();
            ShowSquashState();
            if (_target == null)
            {
                // The notice below says it, so the faint line would only repeat it.
                _summary.AddToClassList("ab-hidden");
                _build?.SetActive(false);
                if (_buildCounts != null) _buildCounts.text = "Nothing to build yet.";
                SayNext();
                return;
            }
            _scan = YapsScanner.Scan(_target);
            _summary.text = _scan.Summary();
            // Empty, the notice below opens with the answer instead.
            _summary.EnableInClassList("ab-hidden", _scan.Total == 0);
            _build?.SetActive(_scan.Total > 0);
            // Carried meshes are not counted: their carrier bakes them.
            int bakeable = _scan.Plugs.Count(p => p.CarriedBy == null);
            if (_buildCounts != null)
            {
                _buildCounts.text = _scan.Total > 0
                    ? $"{bakeable} plug{(bakeable == 1 ? "" : "s")} to bake and {_scan.Sockets.Count} socket{(_scan.Sockets.Count == 1 ? "" : "s")} to verify. Safe to run again."
                    : "Nothing to build yet: add a hole or ring, or make a plug, in step 2.";
            }
            SayNext();

            var rows = new List<VisualElement>();
            void Row(YapsScanner.Found f)
            {
                // Two sockets within three centimetres is one too many.
                // Said on both rows.
                if (f.Kind == YapsScanner.Kind.Socket && f.Root != null)
                {
                    var twins = _scan.Sockets.Where(o => o != f && o.Root != null
                        && Vector3.Distance(o.Root.position, f.Root.position) < 0.03f)
                        .Select(o => o.Name).ToList();
                    if (twins.Count > 0) f.Notes.Add("on the same spot as " + string.Join(", ", twins) + ", one too many?");
                }
                // A carried mesh gets a quiet nested row saying whose it is, with
                // no controls: hidden, people add a second plug to "fix" it.
                if (f.CarriedBy != null)
                {
                    var carried = BridgeElements.ReportRow(Tone.Muted, "Part of: " + f.Name,
                        $"carried by \"{YapsToggles.LabelFor(f.CarriedBy)}\": bends with it, on its settings.");
                    carried.AddToClassList("ab-report-item-child");
                    carried.AddToClassList("ab-dim");
                    SelectOnClick(carried, f);
                    rows.Add(carried);
                    return;
                }

                // Working as designed stays green, never the problem colour.
                var tone = f.Notes.Count > 0 ? Tone.Warn : f.IsYapsAlready ? Tone.Good : Tone.Info;
                string what = f.Kind == YapsScanner.Kind.Plug ? "Plug" : (f.IsHole ? "Hole" : "Ring");
                var detail = new List<string>();
                if (f.Kind == YapsScanner.Kind.Plug && f.StatedLength > 0) detail.Add($"{f.StatedLength:0.###} m");
                detail.Add((f.Kind == YapsScanner.Kind.Plug ? "seen by " : "readable by ") + f.ReadableList());
                if (f.Kind == YapsScanner.Kind.Socket && f.HasAxis) detail.Add("has an axis");
                if (f.Renderer != null && f.Kind == YapsScanner.Kind.Socket) detail.Add("shapes on " + f.Renderer.name);
                detail.AddRange(f.Notes);
                detail.AddRange(f.Expected);

                // By the bone it hangs from, so two rings are two rows a
                // reader can tell apart.
                var sc = f.Root != null ? f.Root.GetComponent<YapsSocket>() : null;
                var pc = f.Root != null ? f.Root.GetComponent<YapsPlug>() : null;
                string title = sc != null ? YapsToggles.LabelFor(sc)
                             : pc != null ? YapsToggles.LabelFor(pc)
                             : f.Name;
                var captured = f;
                var actions = new List<VisualElement>();

                if (sc != null || pc != null)
                {
                    actions.Add(BridgeElements.Btn("Customise", () =>
                    {
                        if (captured.Root == null) { RescanLater(); return; }
                        Selection.activeTransform = captured.Root;
                        EditorGUIUtility.PingObject(captured.Root);
                        YapsSquash.FrontInspector();
                    }, "Selects it and opens its Inspector."));
                    // Remove: out entire, after a dialog saying what goes.
                    actions.Add(BridgeElements.Btn("Remove", () =>
                    {
                        if (captured.Root == null) { RescanLater(); return; }
                        var s = captured.Root.GetComponent<YapsSocket>();
                        var p = captured.Root.GetComponent<YapsPlug>();
                        bool did = s != null ? YapsRemover.Ask(s) : YapsRemover.Ask(p);
                        if (did) RescanLater();
                    }, "Takes it out entire, after a dialog saying what goes. One undo step.", ButtonKind.Danger));
                }
                // Preview lives in the inspector and the Avatar Tester, where the result is watched.
                if (sc == null && pc == null && f.Root != null)
                {
                    // No component yet. YAPS output adopts; DPS, TPS or SPS
                    // upgrades in place: adopt, then build or bake.
                    bool legacy = !f.IsYapsAlready;
                    actions.Add(BridgeElements.Btn(legacy ? "Upgrade to YAPS" : "Make editable", () =>
                    {
                        if (captured.Root == null) { RescanLater(); return; }
                        Undo.RegisterFullObjectHierarchyUndo(captured.Root.gameObject, "Adopt YAPS " + (captured.Kind == YapsScanner.Kind.Plug ? "plug" : "socket"));
                        YapsNativeBuilder.Adopt(captured);
                        if (legacy) Upgrade(captured);
                        RescanLater();
                    }, legacy ? "Makes it YAPS in place, keeping the author's values." : "Adds the component that makes it editable here."));
                }

                var row = BridgeElements.ReportRow(tone, what + ": " + title, string.Join(" · ", detail), actions.ToArray());
                SelectOnClick(row, f);
                rows.Add(row);
            }
            // Each plug, then the meshes it carries, so "part of" sits under
            // the thing it is part of.
            foreach (var f in _scan.Plugs.Where(p => p.CarriedBy == null))
            {
                Row(f);
                var mine = f.Root != null ? f.Root.GetComponent<YapsPlug>() : null;
                if (mine == null) continue;
                foreach (var c in _scan.Plugs.Where(p => p.CarriedBy == mine)) Row(c);
            }
            // Anything carried by a plug that is not itself listed, so a row
            // can never go missing.
            foreach (var f in _scan.Plugs.Where(p => p.CarriedBy != null
                && !_scan.Plugs.Any(o => o.CarriedBy == null && o.Root != null
                                         && o.Root.GetComponent<YapsPlug>() == p.CarriedBy)))
            {
                Row(f);
            }
            foreach (var f in _scan.Sockets) Row(f);
            if (rows.Count > 0) _foundBody.Add(BridgeElements.ReportList(rows));
        }

        // A row selects what it lists. Its buttons have their own job.
        static void SelectOnClick(VisualElement row, YapsScanner.Found f)
        {
            row.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target is Button || f.Root == null) return;
                Selection.activeTransform = f.Root;
                EditorGUIUtility.PingObject(f.Root);
            });
        }

        // A legacy socket becomes YAPS by building the markers it lacks; a
        // legacy plug by baking, which carries its values and switches the
        // old deform off.
        void Upgrade(YapsScanner.Found f)
        {
            if (f.Root == null) return;
            if (f.Kind == YapsScanner.Kind.Socket)
            {
                var socket = f.Root.GetComponent<YapsSocket>();
                if (socket != null) YapsNativeBuilder.RebuildMarkers(socket);
            }
            else
            {
                var plug = f.Root.GetComponent<YapsPlug>();
                if (plug == null) return;
                // The inspector's door, menu and channel included, so both buttons
                // agree. BuildAll does those once per avatar, so it calls bare Bake.
                var o = YapsNativeBuilder.BakeAndRefreshMenu(plug);
                if (!o.Ok) Debug.LogError("[YAPS] " + o.Message);
                Say(_addStatus, o.Ok ? Tone.Good : Tone.Bad, o.Message, o.Notes);
            }
        }

        // A mesh selected: the plug is that mesh. A bone selected: the plug
        // is the skinned mesh that bone drives, from that bone down, and
        // the component sits on the bone so its markers follow it.
        // The window's own scene edits before a build, refused with the build's reason.
        static bool RefusedPlaying(BridgeElements.NoticeBox status)
        {
            if (!YapsNativeBuilder.Playing) return false;
            status.Set(YapsNativeBuilder.NotInPlayMode, Tone.Warn);
            return true;
        }

        void MakePlug()
        {
            if (RefusedPlaying(_addStatus)) return;
            var go = Candidate();
            var renderer = go != null ? go.GetComponent<Renderer>() : null;
            Transform rootBone = null;
            if (renderer == null && go != null)
            {
                var root = YapsSocketEditor.AvatarRootOf(go.transform);
                if (root != null && go.transform != root && IsBone(go.transform, root))
                {
                    // Most vertices weighted to the chain, not the first
                    // mesh that names the bone: that is always the body.
                    int most = 0;
                    foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        int count = YapsBaker.CountVerticesUnder(skin, go.transform);
                        if (count > most) { most = count; renderer = skin; }
                    }
                    rootBone = go.transform;
                    if (renderer == null)
                    {
                        _addStatus.Set($"No skinned mesh has vertices weighted to \"{go.name}\" or the bones under it. " +
                                       "Select the plug mesh itself instead, or the bone its shaft is actually skinned to.",
                                       Tone.Warn);
                        return;
                    }
                }
            }
            if (renderer == null)
            {
                _addStatus.Set("Select the mesh that should bend, or the bone the shaft grows from, in the Hierarchy, then press this.",
                               Tone.Warn);
                return;
            }
            var plug = go.GetComponent<YapsPlug>();
            if (plug == null)
            {
                plug = Undo.AddComponent<YapsPlug>(go);
                plug.renderer = renderer;
                plug.rootBone = rootBone;
                // Left on auto: an explicit slot means "this one only", and a plug
                // spanning materials would bake one and tear at the seam.
                plug.materialSlot = -1;
            }
            else if (rootBone != null && plug.renderer != renderer
                     && YapsBaker.CountVerticesUnder(plug.renderer, rootBone) == 0)
            {
                // A plug made earlier on the wrong mesh: take the right one.
                Undo.RecordObject(plug, "YAPS plug mesh");
                plug.renderer = renderer;
                plug.rootBone = rootBone;
                plug.materialSlot = -1;   // auto, for the reason above
            }
            var o = YapsNativeBuilder.BakeAndRefreshMenu(plug);
            if (!o.Ok) Debug.LogError("[YAPS] " + o.Message);
            if (_target == null) Pick(YapsSocketEditor.AvatarRootOf(go.transform).gameObject);
            Rescan();
            Say(_addStatus, o.Ok ? Tone.Good : Tone.Bad, o.Message, o.Notes);
        }

        void MakeProp(GameObject root, BridgeElements.NoticeBox status)
        {
            var o = YapsPropBuilder.MakeProp(root);
            // A refusal here is the wrong selection, said as a warning in the window too.
            if (!o.Ok) Debug.LogWarning("[YAPS] " + o.Message);
            if (o.Ok && _target == null) Pick(root);
            Rescan();
            Say(status, o.Ok ? Tone.Good : Tone.Warn, o.Message, o.Notes);
        }

        void BuildAll()
        {
            if (_target == null) return;
            if (YapsNativeBuilder.Playing)
            {
                ShowBuildLog("Nothing built.", new List<string> { "✗ " + YapsNativeBuilder.NotInPlayMode });
                return;
            }
            var lines = YapsNativeBuilder.BuildAvatar(_target, out string headline);
            Rescan();
            ShowBuildLog(headline, lines);
        }

        // The build's own report, under its button, and in the console for
        // a bug report to quote.
        void ShowBuildLog(string headline, List<string> lines)
        {
            Record(headline, lines);
            if (_buildLog == null) return;
            _buildLog.Clear();
            _buildLog.Add(BridgeElements.SubHeading("What Build did"));
            _buildLog.Add(BridgeElements.Notice(lines.Any(l => l.StartsWith("✗")) ? Tone.Warn : Tone.Good,
                headline + (lines.Count == 0
                    ? " Nothing needed doing."
                    : $" {BridgeElements.Count(lines.Count, "note", "notes")} below, and the same lines are in the Console.")));

            var rows = new List<VisualElement>();
            foreach (var line in lines)
            {
                // An unmarked line is a note, never a success.
                var tone = line.StartsWith("✗") ? Tone.Bad
                         : line.Contains("⚠") ? Tone.Warn
                         : line.StartsWith("✓") ? Tone.Good
                         : Tone.Muted;
                string text = line.TrimStart('✓', '✗', '⚠', ' ');
                int cut = text.IndexOf(':');
                string what = cut > 0 && cut < 40 ? text.Substring(0, cut) : "Build";
                string rest = cut > 0 && cut < 40 ? text.Substring(cut + 1).Trim() : text;
                rows.Add(BridgeElements.ReportRow(tone, tone == Tone.Bad ? "Failed: " + what : what, rest));
                // A failed step as an error, so the report pop-up offers itself.
                if (tone == Tone.Bad) Debug.LogError("[YAPS] " + line); else Debug.Log("[YAPS] " + line);
            }
            if (rows.Count > 0) _buildLog.Add(BridgeElements.ReportList(rows));

            // Where the files went, and a way to get there.
            string dir = YapsNativeBuilder.OutputRoot + "/" + (_target != null ? _target.name : "");
            _buildLog.Add(BridgeElements.Hint("Generated materials, bakes and clips are in " + dir + "."));
            _buildLog.Add(BridgeElements.ButtonRow(BridgeElements.Btn("Show me the files", () =>
            {
                var folder = AssetDatabase.LoadAssetAtPath<Object>(dir)
                             ?? AssetDatabase.LoadAssetAtPath<Object>(YapsNativeBuilder.OutputRoot);
                if (folder != null) { Selection.activeObject = folder; EditorGUIUtility.PingObject(folder); }
                else Debug.LogWarning("[YAPS] Nothing has been generated yet, so " + dir + " does not exist.");
            })));
        }

        // Under the selected bone, else in a YAPS folder on the avatar.
        YapsSocket AddSocket(YapsSocket.SocketKind kind)
        {
            if (RefusedPlaying(_addStatus)) return null;
            string name = kind == YapsSocket.SocketKind.Hole ? "YAPS Hole" : "YAPS Ring";
            var go = new GameObject(name);

            // The selected bone; and the avatar's own root for the YAPS
            // folder when nothing is selected.
            var candidate = Candidate();
            var selected = candidate != null ? candidate.transform : null;
            var avatarRoot = _target != null ? YapsSocketEditor.AvatarRootOf(_target.transform)
                : selected != null ? YapsSocketEditor.AvatarRootOf(selected) : null;
            if (avatarRoot == null && _target != null) avatarRoot = _target.transform;
            bool onBone = selected != null && avatarRoot != null && selected != avatarRoot
                          && IsBone(selected, avatarRoot);
            Transform parent;
            if (onBone)
            {
                parent = selected;
            }
            else if (avatarRoot != null)
            {
                parent = avatarRoot.Find("YAPS");
                if (parent == null)
                {
                    var folder = new GameObject("YAPS");
                    folder.transform.SetParent(avatarRoot, false);
                    Undo.RegisterCreatedObjectUndo(folder, "YAPS folder");
                    parent = folder.transform;
                }
            }
            else
            {
                parent = selected;
            }
            if (parent != null) go.transform.SetParent(parent, false);
            if (!onBone && parent != null)
            {
                // Unique names in the folder. The new one is already in it, so it counts itself.
                int n = 0;
                foreach (Transform c in parent) if (c.name.StartsWith(name)) n++;
                if (n > 1) go.name = $"{name} {n}";
            }

            var socket = go.AddComponent<YapsSocket>();
            socket.kind = kind;
            YapsSocketBuilder.Build(socket);
            Undo.RegisterCreatedObjectUndo(go, "Add YAPS socket");
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            Rescan();
            return socket;
        }

        // A bone: bound by a skinned mesh, or under an Armature.
        static bool IsBone(Transform t, Transform avatarRoot)
        {
            foreach (var smr in avatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.bones != null && System.Array.IndexOf(smr.bones, t) >= 0) return true;
            }
            for (var at = t; at != null && at != avatarRoot; at = at.parent)
            {
                if (at.name == "Armature") return true;
            }
            return false;
        }
    }
}
#endif
