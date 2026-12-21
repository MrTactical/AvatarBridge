#if VRC_SDK_VRCSDK3 && CVR_CCK_EXISTS
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace AvatarBridge.Regression
{
    // A VRChat upload runs every NDMF plugin, not only Modular Avatar. A tool whose components sit
    // outside the nadena namespaces was never baked, so what it builds at upload went missing.
    // The layouts below are the tools' own asmdefs, read 2026-12-21.
    public static class NdmfToolDetectionTest
    {
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/NDMF tools other than Modular Avatar are baked")]
        public static void Run()
        {
            failures = 0;
            var tools = ModularAvatarBaker.NdmfToolAssemblies(new[]
            {
                // Avatar Optimizer: the components use NDMF themselves.
                ("com.anatawa12.avatar-optimizer.runtime", new[] { "nadena.dev.ndmf.runtime", "Unity.Burst" }, false),
                // lilycalInventory: the components use Modular Avatar, the plugin reads them.
                ("jp.lilxyzw.lilycalinventory.runtime", new[] { "nadena.dev.modular-avatar.core" }, false),
                ("jp.lilxyzw.lilycalinventory", new[] { "jp.lilxyzw.lilycalinventory.runtime", "nadena.dev.ndmf", "VRCSDK3A", "lilToon.Editor" }, true),
                // Prefabulous Universal: only the plugin points at the components.
                ("Prefabulous.Universal.Common.Runtime", new[] { "Prefabulous.Universal.Shared.Runtime" }, false),
                ("Prefabulous.Universal.Shared.Editor", new[] { "Prefabulous.Universal.Common.Runtime", "nadena.dev.ndmf", "VRC.SDK3A", "UnityEngine.CoreModule" }, true),
                ("VRCSDK3A", new string[0], false),
                ("UnityEngine.AnimationModule", new string[0], false),
                ("MagicaCloth2", new[] { "Unity.Burst" }, false),
            });
            Check(tools.Contains("com.anatawa12.avatar-optimizer.runtime"), "components that use NDMF count");
            Check(tools.Contains("jp.lilxyzw.lilycalinventory.runtime"), "components that use Modular Avatar count");
            Check(tools.Contains("Prefabulous.Universal.Common.Runtime"), "components only a plugin points at count");
            Check(!tools.Contains("VRCSDK3A") && !tools.Contains("VRC.SDK3A"), "not the VRChat SDK a plugin references");
            Check(!tools.Contains("UnityEngine.CoreModule") && !tools.Contains("Unity.Burst"), "not Unity a plugin references");
            Check(!tools.Contains("MagicaCloth2"), "not a package no plugin points at");

            var avatar = new GameObject("NdmfDetectionAvatar");
            try
            {
                avatar.AddComponent<Animator>();
                avatar.AddComponent<VRCAvatarDescriptor>();
                var body = new GameObject("Body");
                body.transform.SetParent(avatar.transform);
                body.AddComponent<SkinnedMeshRenderer>();
                var physBone = ModularAvatarBaker.FindType("VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone");
                if (physBone != null) body.AddComponent(physBone);
                Check(!ModularAvatarBaker.HasNdmfComponents(avatar), "a plain avatar is not baked");

                var live = ModularAvatarBaker.NdmfToolAssemblyNames();
                Check(!live.Any(n => n.StartsWith("VRC") || n.StartsWith("Unity")),
                    $"no SDK or Unity assembly counts in this editor ({live.Count} counted)");

                // FloorAdjusterTest keeps stand-ins under the plugin's own names: the real one lives elsewhere.
                var floor = System.AppDomain.CurrentDomain.GetAssemblies()
                    .Where(a => a != typeof(NdmfToolDetectionTest).Assembly)
                    .Select(a => a.GetType("Narazaka.VRChat.FloorAdjuster.FloorAdjuster", false))
                    .FirstOrDefault(t => t != null);
                if (floor != null)
                {
                    Check(live.Contains(floor.Assembly.GetName().Name), "the installed Floor Adjuster's components count as a tool's");
                    var f = new GameObject("FloorAdjuster");
                    f.transform.SetParent(avatar.transform);
                    f.AddComponent(floor);
                    Check(!ModularAvatarBaker.HasNdmfComponents(avatar), "but Floor Adjuster alone waits for its own option");
                }
                else
                {
                    Debug.Log("[NdmfToolDetectionTest] skip  Floor Adjuster is not installed here");
                }

                var ma = ModularAvatarBaker.FindType("nadena.dev.modular_avatar.core.ModularAvatarParameters");
                if (ma != null)
                {
                    var m = new GameObject("Parameters");
                    m.transform.SetParent(avatar.transform);
                    m.AddComponent(ma);
                    Check(ModularAvatarBaker.HasNdmfComponents(avatar), "Modular Avatar is still baked");
                }
                else
                {
                    Debug.Log("[NdmfToolDetectionTest] skip  Modular Avatar is not installed here");
                }
            }
            finally
            {
                Object.DestroyImmediate(avatar);
            }
            Debug.Log(failures == 0 ? "[NdmfToolDetectionTest] PASS" : $"[NdmfToolDetectionTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[NdmfToolDetectionTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
