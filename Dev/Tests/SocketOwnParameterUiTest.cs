#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System.Diagnostics;
using System.Linq;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace AvatarBridge.Regression
{
    // The socket inspector's "+ Add a depth parameter" froze the editor for a user. Mounted in a
    // real editor panel and pressed, as a click would: the inspector must settle, not rebuild
    // itself every tick. A depth name's range slider writes its range.
    public static class SocketOwnParameterUiTest
    {
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Socket own parameter rows")]
        public static void Run()
        {
            failures = 0;
            var root = new GameObject("SocketOwnParameterUiAvatar");
            UiOffscreenProbe.Mounted mounted = null;
            try
            {
                root.AddComponent<Animator>();
                root.AddComponent<CVRAvatar>();
                var holder = new GameObject("Socket");
                holder.transform.SetParent(root.transform, false);
                var socket = holder.AddComponent<YapsSocket>();

                UiOffscreenProbe.Inspector.Target = socket;
                mounted = UiOffscreenProbe.Mount(typeof(UiOffscreenProbe.Inspector), 420, 2600, false);
                mounted.Pump();

                foreach (var (link, label, list) in new[]
                {
                    ("+ Add a depth parameter", "Depth parameter", "depth"),
                    ("+ Add a width parameter", "Width parameter", "width"),
                })
                {
                    var names = list == "depth" ? socket.depthParameters : socket.widthParameters;
                    var button = mounted.Content.Query<Button>().ToList().FirstOrDefault(b => b.text == link);
                    Check(button != null, $"{link}: the link is there");
                    if (button == null) continue;
                    Press(button);
                    var watch = Stopwatch.StartNew();
                    mounted.Pump(6);
                    Check(names.Count == 1, $"{link}: adds one {list} name (has {names.Count})");
                    var field = Field(mounted, label);
                    Check(field != null, $"{link}: a {label} row shows");
                    if (field == null) continue;
                    Check(Settles(mounted, field), $"{link}: the inspector settles after the press");

                    field.value = "Own" + list;
                    mounted.Pump(6);
                    Check(names.Count == 1 && names[0] == "Own" + list, $"{link}: the typed name is kept (has '{string.Join(",", names)}')");
                    var typed = Field(mounted, label);
                    Check(typed != null && typed.value == "Own" + list, $"{link}: the row shows the typed name");
                    if (typed != null) Check(Settles(mounted, typed), $"{link}: the inspector settles after typing");
                    var slider = mounted.Content.Query<MinMaxSlider>().ToList()
                        .FirstOrDefault(m => m.parent == typed?.parent?.parent);
                    if (list == "depth")
                    {
                        Check(slider != null, "a depth name has a range slider");
                        if (slider != null)
                        {
                            slider.value = new Vector2(0.25f, 0.75f);
                            mounted.Pump(6);
                            var r = socket.depthParameterRanges.Count > 0 ? socket.depthParameterRanges[0] : Vector2.zero;
                            Check(Mathf.Abs(r.x - 0.25f) < 1e-4f && Mathf.Abs(r.y - 0.75f) < 1e-4f, $"the slider writes the range ({r})");
                            Check(Settles(mounted, slider), "the inspector settles after the slider");
                        }
                    }
                    else Check(slider == null, "a width name has no range slider");
                    Check(watch.ElapsedMilliseconds < 5000, $"{link}: done in {watch.ElapsedMilliseconds} ms");
                }
            }
            finally
            {
                mounted?.Dispose();
                Object.DestroyImmediate(root);
            }
            Debug.Log(failures == 0 ? "[SocketOwnParameterUiTest] PASS" : $"[SocketOwnParameterUiTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static TextField Field(UiOffscreenProbe.Mounted mounted, string label) =>
            mounted.Content.Query<TextField>().ToList().FirstOrDefault(f => f.label == label);

        // A rebuild clears the inspector, so the same row still attached after many ticks means
        // nothing rebuilt it.
        static bool Settles(UiOffscreenProbe.Mounted mounted, VisualElement row)
        {
            mounted.Pump(20);
            return row.panel != null;
        }

        static void Press(Button button)
        {
            var clicked = typeof(Clickable).GetField("clicked", UiOffscreenProbe.Any)?.GetValue(button.clickable) as System.Action;
            clicked?.Invoke();
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[SocketOwnParameterUiTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
