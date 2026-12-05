#if CVR_CCK_EXISTS
using System.IO;
using System.Linq;
using System.Reflection;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // A DPS socket sees a plug only while the plug's tip light reaches the socket's mesh. The light
    // sits at the base with a fixed 0.4906 range, so a plug longer than that was invisible to a
    // socket at its tip. Lights are rendered for real and read back the way DPS reads them.
    public static class TipLightReachTest
    {
        const string Dir = "Assets/__TipLightReachTest";
        const string Include = "Assets/AvatarBridge/Editor/Yaps/yaps_resolve.cginc";
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Tip light reach")]
        public static void Run()
        {
            failures = 0;
            var generated = GeneratedFiles.Snapshot();
            AssetDatabase.DeleteAsset(Dir);
            AssetDatabase.CreateFolder("Assets", "__TipLightReachTest");
            RenderTexture rt = null;
            try
            {
                // Per slot, DPS's own rule for a plug: x seen, y length, z the range as rebuilt,
                // w YAPS's digit for that slot.
                var reader = MakeShader("Reader",
                    @"float4 o = float4(0, 0, 0, -1);
                      for (uint i = 0; i < 4; i++)
                      {
                          float range = (0.005 * sqrt(1000000 - unity_4LightAtten0[i])) / sqrt(unity_4LightAtten0[i]);
                          if (length(unity_LightColor[i].rgb) < 0.01 && abs(fmod(range, 0.1) - 0.09) < 0.005 && unity_LightColor[i].a > 0)
                              o = float4(1, unity_LightColor[i].a, range, YapsLightIsMarker(i) ? YapsLightDigit(i) : -2);
                      }
                      return o;");
                // How many of a socket's own pair are in the slots.
                var pair = MakeShader("Pair",
                    @"float n = 0;
                      for (uint i = 0; i < 4; i++)
                      {
                          int kind = YapsClassifyLight(i);
                          if (kind == YAPS_LIGHT_HOLE || kind == YAPS_LIGHT_FRONT) n += 1;
                      }
                      return float4(n, 0, 0, 1);");
                // The digit of whatever is in slot 0.
                var digit = MakeShader("Digit", "return float4(YapsLightDigit(0), unity_LightColor[0].a, 0, 1);");
                Check(reader != null && pair != null && digit != null, "the readers compile");
                if (reader == null || pair == null || digit == null) return;

                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                rt = new RenderTexture(4, 4, 16, RenderTextureFormat.ARGBFloat);

                foreach (float length in new[] { 0.05f, 0.15f, 0.354f, 0.49f, 0.509f, 0.5906f, 0.715f, 1.115f, 2f, 3.5f, 4.9f })
                {
                    Scene(rt, length * 0.97f, out var cam, out var prop);
                    var plug = new GameObject("Plug").transform;
                    YapsNativeBuilder.AnnouncePlug(plug, null, null, length, 0.03f);
                    var light = plug.GetComponentInChildren<Light>(true);
                    Check(light != null, $"{length} m: has a tip light");
                    if (light == null) continue;
                    float range = light.range;

                    var got = Render(cam, prop, rt, reader);
                    Debug.Log($"[TipLightReachTest] {length} m: range {range:0.####}, at the tip seen {got.x}, length {got.y:0.####}, rebuilt {got.z:0.#####}, YAPS digit {got.w}");
                    Check(got.x > 0.5f, $"{length} m: a DPS socket at the tip sees the plug");
                    Check(got.x < 0.5f || Mathf.Abs(got.y - length) < 0.02f * length + 0.001f, $"{length} m: and reads its length ({got.y:0.####})");
                    Check(got.x < 0.5f || Mathf.Approximately(got.w, 9f), $"{length} m: a YAPS socket reads digit 9 ({got.w})");
                    if (length <= 0.4906f) Check(Mathf.Approximately(range, 0.4906f), $"{length} m: stock range kept ({range:0.####})");

                    // What C# readers ask: toy mods, then the sound mod.
                    Check(Mathf.Abs(range % 0.1f - 0.09f) < 0.001f, $"{length} m: toy mods read a tip ({range % 0.1f:0.#####})");
                    Check(Mathf.RoundToInt(Mathf.Repeat(range * 500f + 500f, 50f) + 200f) == 245, $"{length} m: the sound mod reads a tip");

                    // The toolkit's own bookkeeping.
                    Check(YapsScanner.IsProtocolLight(light) && YapsScanner.LightDigit(light) == 9, $"{length} m: the scanner knows it");
                    var adopted = YapsNativeBuilder.AdoptPlug(plug, null, 0, null, null);
                    Check(adopted != null && adopted.emitTipLight, $"{length} m: an adopted plug keeps its tip light");
                    var weight = typeof(AvatarWeight).GetMethod("IsProtocolLight", BindingFlags.NonPublic | BindingFlags.Static);
                    Check(weight != null && (bool) weight.Invoke(null, new object[] { light }), $"{length} m: the weight report counts it as a marker");
                    YapsNativeBuilder.AnnouncePlug(plug, null, null, length, 0.03f);
                    Check(plug.GetComponentsInChildren<Light>(true).Length == 1, $"{length} m: a re-bake leaves one tip light");

                    // A socket's own pair must still fit beside it.
                    Marker(prop.transform.position, YapsSocketBuilder.HoleRange);
                    Marker(prop.transform.position + Vector3.forward * YapsSocketBuilder.FrontOffset, YapsSocketBuilder.FrontRange);
                    var both = Render(cam, prop, rt, pair);
                    Check(Mathf.Approximately(both.x, 2f), $"{length} m: the socket's own two lights keep their slots ({both.x})");
                    Check(Render(cam, prop, rt, reader).x > 0.5f, $"{length} m: and the plug is still seen beside them");

                    YapsSocketRebuilder.StripPlugRig(plug);
                    Check(plug.GetComponentsInChildren<Light>(true).Length == 0, $"{length} m: a conversion strips it");
                }

                // A longer light says tip or nothing: no other digit counts past 0.5.
                foreach (var (range, colour, want, what) in new[]
                {
                    (0.4106f, Color.black, 1, "a hole root"),
                    (0.4506f, Color.black, 5, "a front"),
                    (0.7106f, Color.black, -1, "a long light with a hole's digit"),
                    (0.7506f, Color.black, -1, "a long light with a front's digit"),
                    (1.2306f, Color.black, -1, "a long light with digit 3"),
                    (7.0906f, Color.black, -1, "a light past the longest tip"),
                    (10.0906f, Color.black, -1, "a room light switched to black"),
                })
                {
                    Scene(rt, 0.1f, out var cam, out var prop);
                    var l = Marker(Vector3.zero, range);
                    l.color = colour;
                    var got = Render(cam, prop, rt, digit);
                    Check(Mathf.Approximately(got.x, want), $"{what} ({range}) reads {got.x}, want {want}");
                    Check(YapsScanner.IsProtocolLight(l) == (want > 0), $"{what} ({range}) is {(want > 0 ? "" : "not ")}a marker to the scanner");
                }
                Scene(rt, 0.1f, out var emptyCam, out var emptyProp);
                Check(Render(emptyCam, emptyProp, rt, reader).x < 0.5f, "no light, no tip seen");
                Check(Render(emptyCam, emptyProp, rt, digit).x < 8f || Render(emptyCam, emptyProp, rt, digit).y <= 0f, "an empty slot is not a plug");
                var lamp = Marker(Vector3.zero, 0.7906f);
                lamp.color = Color.white;
                Check(!YapsScanner.IsProtocolLight(lamp), "a white light at a tip's range is not a marker");

                // A hand socket resting on the wearer's own long plug is still known as theirs.
                Empty();
                var avatar = new GameObject("TipReachAvatar");
                avatar.AddComponent<ABI.CCK.Components.CVRAvatar>();
                var own = new GameObject("Plug").transform;
                own.SetParent(avatar.transform, false);
                YapsNativeBuilder.AnnouncePlug(own, null, null, 0.715f, 0.03f);
                var socketAt = new GameObject("Socket");
                socketAt.transform.SetParent(avatar.transform, false);
                socketAt.transform.localPosition = new Vector3(0f, 0f, 0.6f);
                var socket = socketAt.AddComponent<YapsSocket>();
                var rests = typeof(YapsNativeBuilder).GetMethod("OwnPlugRestsOn", BindingFlags.NonPublic | BindingFlags.Static);
                Check(rests != null && (bool) rests.Invoke(null, new object[] { socket }), "the wearer's own long plug counts as resting on their socket");
                socketAt.transform.localPosition = new Vector3(0f, 0f, 1.5f);
                Check(rests != null && !(bool) rests.Invoke(null, new object[] { socket }), "and not when it is out of reach");
            }
            finally
            {
                if (rt != null) Object.DestroyImmediate(rt);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Dir);
                GeneratedFiles.DeleteNew(generated);
                Debug.Log(failures == 0 ? "[TipLightReachTest] PASS" : $"[TipLightReachTest] FAIL: {failures}");
                if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
            }
        }

        // A 4 cm prop facing the camera, `at` metres up the plug's axis from its base.
        static void Scene(RenderTexture rt, float at, out Camera cam, out Renderer prop)
        {
            Empty();
            cam = new GameObject("cam").AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 0f, at - 0.5f);
            cam.orthographic = true;
            cam.orthographicSize = 0.01f;
            cam.nearClipPlane = 0.01f;
            cam.renderingPath = RenderingPath.Forward;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(-9f, -9f, -9f, -9f);
            cam.targetTexture = rt;
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.transform.position = new Vector3(0f, 0f, at);
            quad.transform.localScale = Vector3.one * 0.04f;
            prop = quad.GetComponent<Renderer>();
        }

        // Not a new scene: opening one unloads the render texture.
        static void Empty()
        {
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                Object.DestroyImmediate(go);
        }

        static Light Marker(Vector3 at, float range)
        {
            var holder = new GameObject("holder").transform;
            holder.position = at;
            return YapsSocketBuilder.MarkerLight(holder, "marker", range, Vector3.zero);
        }

        static Vector4 Render(Camera cam, Renderer prop, RenderTexture rt, Shader shader)
        {
            prop.sharedMaterial = new Material(shader);
            cam.Render();
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(4, 4, TextureFormat.RGBAFloat, false);
            tex.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
            RenderTexture.active = was;
            var px = tex.GetPixel(2, 2);
            Object.DestroyImmediate(tex);
            return px;
        }

        static Shader MakeShader(string name, string body)
        {
            string path = $"{Dir}/{name}.shader";
            File.WriteAllText(path,
$@"Shader ""Hidden/AvatarBridge/TipLightReachTest/{name}""
{{
    SubShader
    {{
        Tags {{ ""RenderType""=""Opaque"" }}
        Pass
        {{
            Tags {{ ""LightMode""=""ForwardBase"" }}
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include ""UnityCG.cginc""
            #include ""{Include}""
            float4 vert(float4 vertex : POSITION) : SV_POSITION {{ return UnityObjectToClipPos(vertex); }}
            float4 frag() : SV_Target {{ {body} }}
            ENDCG
        }}
    }}
}}
");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader != null && ShaderUtil.ShaderHasError(shader))
            {
                foreach (var m in ShaderUtil.GetShaderMessages(shader))
                    Debug.Log($"[TipLightReachTest] {name} shader: {m.message} (line {m.line})");
                return null;
            }
            return shader;
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[TipLightReachTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
