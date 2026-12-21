#if VRC_SDK_VRCSDK3 && CVR_CCK_EXISTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace AvatarBridge
{
    // MA and the other NDMF tools apply their features only at build time, so this runs NDMF's
    // manual bake (AvatarProcessor.ManualProcessAvatar) and converts the copy. Fury avatars: the
    // Fury bake already runs NDMF. Reflection: NDMF may be absent and its API is internal.
    public static class ModularAvatarBaker
    {
        const string Category = "Modular Avatar";
        public const string ManualInstruction =
            "Bake it manually instead: Tools → Modular Avatar (or NDM Framework) → 'Manual bake avatar' " +
            "with the avatar selected, then run AvatarBridge on the baked copy.";

        public static bool HasNdmfComponents(GameObject avatar)
        {
            if (avatar == null)
            {
                return false;
            }
            return avatar.GetComponentsInChildren<Component>(true).Any(IsNdmfComponent);
        }

        // A VRChat upload runs every NDMF plugin, so any NDMF tool's component calls for the bake.
        // Floor Adjuster alone waits for its own option (FloorAdjusterSupport.WantsBake).
        static bool IsNdmfComponent(Component c)
        {
            if (c == null)
            {
                return false;
            }
            var type = c.GetType();
            string ns = type.Namespace ?? "";
            if (ns.StartsWith("nadena.dev.modular_avatar", StringComparison.Ordinal)
                || ns.StartsWith("nadena.dev.ndmf", StringComparison.Ordinal))
            {
                return true;
            }
            return !FloorAdjusterSupport.IsFloorAdjuster(type)
                   && NdmfToolAssemblyNames().Contains(type.Assembly.GetName().Name);
        }

        static HashSet<string> toolAssemblies;

        // Cached: the loaded assemblies only change with a domain reload, which clears it.
        internal static HashSet<string> NdmfToolAssemblyNames()
        {
            if (toolAssemblies != null)
            {
                return toolAssemblies;
            }
            var layout = new List<(string, string[], bool)>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    layout.Add((assembly.GetName().Name,
                        assembly.GetReferencedAssemblies().Select(r => r.Name).ToArray(),
                        assembly.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "nadena.dev.ndmf.ExportsPlugin")));
                }
                catch (Exception)
                {
                    // A dynamic or half-loaded assembly holds no avatar components.
                }
            }
            return toolAssemblies = NdmfToolAssemblies(layout);
        }

        // A tool's components either use NDMF or MA themselves (Avatar Optimizer, lilycalInventory)
        // or sit in an assembly only its plugin points at (Prefabulous Universal). Every avatar has
        // Unity and VRChat SDK components, so a plugin referencing those says nothing.
        internal static HashSet<string> NdmfToolAssemblies(IEnumerable<(string name, string[] refs, bool plugin)> layout)
        {
            var tools = new HashSet<string>();
            foreach (var (name, refs, plugin) in layout)
            {
                if (!IsPlatform(name) && refs.Any(r => r.StartsWith("nadena.dev.", StringComparison.Ordinal)))
                {
                    tools.Add(name);
                }
                if (plugin)
                {
                    tools.UnionWith(refs.Where(r => !IsPlatform(r)));
                }
            }
            return tools;
        }

        // UnityEngine.*, UnityEditor.*, Unity.*; VRCSDK3A, VRCSDKBase, VRCCore-Editor, VRC.*
        static bool IsPlatform(string assembly)
            => assembly.StartsWith("Unity", StringComparison.Ordinal)
               || assembly.StartsWith("VRC", StringComparison.Ordinal)
               || assembly.StartsWith("System", StringComparison.Ordinal)
               || assembly == "mscorlib" || assembly == "netstandard";

        public static GameObject TryBake(VRCAvatarDescriptor source, BridgeReport report, bool applyFloorAdjuster = false)
        {
            // Floor Adjuster acts only in an NDMF build, so with its option on it is a reason to bake.
            bool ma = HasNdmfComponents(source.gameObject);
            if (!ma && !FloorAdjusterSupport.WantsBake(source.gameObject, applyFloorAdjuster))
            {
                return null;
            }

            Type processor = FindType("nadena.dev.ndmf.AvatarProcessor");
            if (processor == null)
            {
                // Floor Adjuster alone says so itself, in NotBaked.
                if (ma)
                    report.Warning(Category, "Modular Avatar components detected but NDMF wasn't found",
                        "MA features would be lost if converted as-is. " + ManualInstruction);
                return null;
            }

            // Gate: let NDMF confirm it actually has something to process on this avatar.
            var canProcess = processor.GetMethod("CanProcessObject",
                BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(GameObject) }, null);
            if (canProcess != null && canProcess.Invoke(null, new object[] { source.gameObject }) is bool ok && !ok)
            {
                return null;
            }

            var bake = FindBakeMethod(processor, out string description);
            if (bake == null)
            {
                report.Warning(Category, "MA/NDMF present but no compatible manual-bake method was found",
                    "Your NDMF version may be newer/older than expected. " + ManualInstruction);
                return null;
            }

            GameObject baked;
            try
            {
                // A null platform means NDMF's default, Generic, which leaves PortableDynamicBone in place of
                // PhysBones; CVR deletes those on load (lost Marshmallow PB physics). So VRChat by name.
                var vrchat = FindType("nadena.dev.ndmf.vrchat.VRChatPlatform")
                    ?.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    ?.GetValue(null);
                object[] args = bake.GetParameters().Length == 1
                    ? new object[] { source.gameObject }
                    : new object[] { source.gameObject, vrchat };
                baked = bake.Invoke(null, args) as GameObject;
            }
            catch (Exception e)
            {
                var inner = e.InnerException ?? e;
                report.Error(Category, "Modular Avatar bake failed", inner.Message + ". " + ManualInstruction);
                return null;
            }

            if (baked == null)
            {
                report.Warning(Category, "NDMF bake produced no avatar copy", ManualInstruction);
                return null;
            }

            report.Converted(Category, ma
                    ? "Avatar baked with Modular Avatar / NDMF before conversion"
                    : "Avatar baked with NDMF for its Floor Adjuster",
                $"via {description}");
            return baked;
        }

        // Prefer the current API; fall back to the obsolete single-arg one on older NDMF.
        static MethodInfo FindBakeMethod(Type processor, out string description)
        {
            var methods = processor.GetMethods(BindingFlags.Public | BindingFlags.Static);
            foreach (var name in new[] { "ManualProcessAvatar", "ProcessAvatarUI" })
            {
                var m = methods.FirstOrDefault(x => x.Name == name
                    && x.ReturnType == typeof(GameObject)
                    && x.GetParameters().Length >= 1
                    && x.GetParameters()[0].ParameterType == typeof(GameObject));
                if (m != null)
                {
                    description = $"{processor.FullName}.{m.Name}";
                    return m;
                }
            }
            description = null;
            return null;
        }

        internal static Type FindType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t;
                try
                {
                    t = assembly.GetType(fullName);
                }
                catch
                {
                    continue;
                }
                if (t != null)
                {
                    return t;
                }
            }
            return null;
        }
    }

    // Narazaka's Floor Adjuster moves the avatar up or down at build time, through NDMF.
    // "By skeleton" adds to the humanoid rig's scale; "by scale" scales the armature and
    // un-scales the hips. Both lean on how VRChat poses the rig at runtime. ChilloutVR's IK
    // plants the feet from the rig's rest pose, so the trick alone leaves the avatar where it
    // was. Here the body itself is moved by the same amount and the rig rebuilt to match
    // (RigSkeletonSync), which every animator and IK reads the same way.
    public static class FloorAdjusterSupport
    {
        const string Category = "Floor Adjuster";
        const string ScaleType = "Narazaka.VRChat.FloorAdjuster.FloorAdjuster";
        const string SkeletonType = "Narazaka.VRChat.FloorAdjuster.SkeletalFloorAdjuster";

        // Per conversion. Not on BridgeContext: that compiles without the SDKs, this does not.
        sealed class State
        {
            // How far Floor Adjuster (by skeleton) moves the avatar.
            public float FloorViewShift;
            public bool FloorByScale;
            public string FloorTool;
            // The body was moved on purpose: rebuild the rig to it however small the move.
            public bool ForceRigSync;
            // The option, read once per conversion.
            public bool Apply;
            // By scale: what the bake scales, as the source has it, to put back when off.
            public string ArmaturePath, HipsPath;
            public Vector3 ArmatureScale, HipsScale;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BridgeContext, State> States =
            new System.Runtime.CompilerServices.ConditionalWeakTable<BridgeContext, State>();

        static State Of(BridgeContext ctx) => States.GetValue(ctx, _ => new State());

        internal static bool IsFloorAdjuster(Type type) => type.FullName == ScaleType || type.FullName == SkeletonType;

        // For the window: which Floor Adjuster the avatar carries, or null.
        public static string Found(GameObject avatar)
        {
            if (avatar == null) return null;
            var components = avatar.GetComponentsInChildren<Component>(true);
            if (components.Any(c => c != null && c.GetType().FullName == ScaleType)) return "Floor Adjuster (by scale)";
            if (components.Any(c => c != null && c.GetType().FullName == SkeletonType)) return "Floor Adjuster (by skeleton)";
            return null;
        }

        public static bool ForceRigSync(BridgeContext ctx) => ctx != null && Of(ctx).ForceRigSync;

        // An avatar whose only build-time tool is a Floor Adjuster still needs the NDMF bake.
        public static bool WantsBake(GameObject avatar, bool apply) => apply && Found(avatar) != null;

        // Before the bake: the components are gone after it.
        public static void Capture(BridgeContext ctx, GameObject source)
        {
            Of(ctx).FloorByScale = false;
            Of(ctx).FloorViewShift = 0f;
            Of(ctx).FloorTool = null;
            Of(ctx).ForceRigSync = false;
            Of(ctx).Apply = ctx.Settings.applyFloorAdjuster;
            Of(ctx).ArmaturePath = Of(ctx).HipsPath = null;
            if (source == null)
            {
                return;
            }
            var components = source.GetComponentsInChildren<Component>(true).Where(c => c != null).ToList();
            var descriptor = source.GetComponentInChildren<VRCAvatarDescriptor>(true);
            var root = descriptor != null ? descriptor.transform : source.transform;
            // The plugin takes the by-scale one first and ignores the other.
            var byScale = components.FirstOrDefault(c => c.GetType().FullName == ScaleType);
            if (byScale != null)
            {
                Of(ctx).FloorByScale = true;
                Of(ctx).FloorTool = "Floor Adjuster (by scale)";
                var hips = byScale.GetType().GetField("Hips")?.GetValue(byScale) as Transform;
                if (byScale.transform.IsChildOf(root))
                {
                    Of(ctx).ArmaturePath = AnimationUtility.CalculateTransformPath(byScale.transform, root);
                    Of(ctx).ArmatureScale = byScale.transform.localScale;
                }
                if (hips != null && hips.IsChildOf(root))
                {
                    Of(ctx).HipsPath = AnimationUtility.CalculateTransformPath(hips, root);
                    Of(ctx).HipsScale = hips.localScale;
                }
                return;
            }
            var bySkeleton = components.FirstOrDefault(c => c.GetType().FullName == SkeletonType);
            if (bySkeleton != null)
            {
                Of(ctx).FloorViewShift = -(bySkeleton.transform.position.y - root.position.y);
                Of(ctx).FloorTool = "Floor Adjuster (by skeleton)";
            }
        }

        // After the bake.
        public static void AfterBake(BridgeContext ctx, GameObject source, GameObject baked)
        {
            if (Of(ctx).FloorTool == null)
            {
                return;   // no Floor Adjuster: nothing here touches the avatar
            }
            var sourceAnimator = AnimatorOf(source);
            var bakedAnimator = AnimatorOf(baked);
            if (!Of(ctx).Apply)
            {
                LeaveOff(ctx, source, baked, sourceAnimator, bakedAnimator);
                return;
            }

            if (Of(ctx).FloorByScale)
            {
                // The bake already lifted the body in the scene (armature scaled, hips
                // un-scaled); the rig still records the old pose. Rebuilt to match below.
                // The Animator was bound before the bake scaled anything, and would put the
                // old scale back at its next rebind: bound again to the scene as it stands.
                if (bakedAnimator != null) Rebind(bakedAnimator, bakedAnimator.avatar, null);
                Of(ctx).ForceRigSync = bakedAnimator != null;
                ctx.Report.Converted(Category, "Floor Adjuster (by scale) applied",
                    "The NDMF bake scaled the armature and the hips as it does on a VRChat upload, which moves " +
                    "the body in the scene. " + (bakedAnimator != null
                        ? "The humanoid rig is rebuilt to the moved body, so ChilloutVR's animator and IK both stand it at the new height."
                        : "The avatar has no humanoid rig, so there is no rig to rebuild."));
                return;
            }

            float shift = Of(ctx).FloorViewShift;
            if (Mathf.Abs(shift) < 1e-5f)
            {
                ctx.Report.Warning(Category, "Floor Adjuster found but it moves nothing",
                    "The FloorAdjuster object sits at the avatar's origin, so there was nothing to move.");
                return;
            }
            if (bakedAnimator == null || sourceAnimator == null || sourceAnimator.avatar == null)
            {
                ctx.Report.Warning(Category, "Floor Adjuster (by skeleton) not applied",
                    "The avatar has no humanoid rig to move, so it stands where the model puts it.");
                return;
            }

            // The rig the bake made only moves the body while VRChat's animator poses it, and it
            // sits in NDMF's generated folder, which the next Play mode can wipe. Back to the
            // model's own rig; the body moves instead, and the rig is rebuilt to it.
            // Moved with the rig detached: an Animator writes back the pose it was bound in
            // whenever it rebinds, so a body moved under a bound rig springs back at the next
            // rig or controller change. Reattached after, it takes the moved pose as its own.
            var root = baked.transform;
            int moved = 0;
            Rebind(bakedAnimator, sourceAnimator.avatar, () =>
            {
                foreach (Transform child in root)
                {
                    Undo.RecordObject(child, "AvatarBridge floor adjust");
                    child.position += Vector3.up * shift;
                    moved++;
                }
            });

            // The plugin moves the VRChat viewpoint with the body. If it did not run in this
            // bake, move it here, or the viewpoint stays at the old eye height.
            var sourceDescriptor = source.GetComponentInChildren<VRCAvatarDescriptor>(true);
            var bakedDescriptor = baked.GetComponentInChildren<VRCAvatarDescriptor>(true);
            if (sourceDescriptor != null && bakedDescriptor != null
                && bakedDescriptor.ViewPosition == sourceDescriptor.ViewPosition)
            {
                bakedDescriptor.ViewPosition += Vector3.up * shift;
                EditorUtility.SetDirty(bakedDescriptor);
            }
            Of(ctx).ForceRigSync = true;
            ctx.Report.Converted(Category, "Floor Adjuster (by skeleton) applied",
                $"The avatar is moved {Mathf.Abs(shift) * 100f:0.#} cm {(shift >= 0 ? "up" : "down")}, as Floor Adjuster " +
                $"does in VRChat. VRChat's version only changes how its animator poses the rig, and ChilloutVR's IK " +
                $"plants the feet from the rig's rest pose, so here the body itself ({BridgeElements.Count(moved, "object", "objects")} " +
                "under the root) is moved and the humanoid rig rebuilt to it. The viewpoint moves with it, as on VRChat.");
        }

        // Off: the bake ran the plugin anyway (it runs for Modular Avatar or another NDMF
        // tool), so its changes are put back and the avatar stands where the model puts it.
        static void LeaveOff(BridgeContext ctx, GameObject source, GameObject baked, Animator sourceAnimator, Animator bakedAnimator)
        {
            var st = Of(ctx);
            bool lost = false;
            var bakedDescriptorRoot = baked.GetComponentInChildren<VRCAvatarDescriptor>(true);
            var bakedRoot = bakedDescriptorRoot != null ? bakedDescriptorRoot.transform : baked.transform;
            void Restore()
            {
                if (!st.FloorByScale) return;
                var armature = st.ArmaturePath == null ? null : st.ArmaturePath.Length == 0 ? bakedRoot : bakedRoot.Find(st.ArmaturePath);
                var hips = st.HipsPath != null ? bakedRoot.Find(st.HipsPath) : null;
                if (armature != null) armature.localScale = st.ArmatureScale;
                if (hips != null) hips.localScale = st.HipsScale;
                // Find reads a slash in a name as a path step, so such a name is not found.
                lost = (st.ArmaturePath != null && armature == null) || (st.HipsPath != null && hips == null);
            }
            // The scale needs no rig; a humanoid one is bound again around it so it keeps the source pose.
            if (bakedAnimator != null && sourceAnimator != null && sourceAnimator.avatar != null)
                Rebind(bakedAnimator, sourceAnimator.avatar, Restore);
            else
                Restore();
            if (lost)
                ctx.Report.Warning(Category, "Floor Adjuster's scale could not be put back",
                    "The bake scaled the armature and the hips, and one of them was not found again by name in the " +
                    "converted copy, so the avatar may stand raised or lowered. Rename it so the name has no slash, " +
                    "or tick \"Apply Floor Adjuster\" to keep the move.");
            var sourceDescriptor = source.GetComponentInChildren<VRCAvatarDescriptor>(true);
            var bakedDescriptor = baked.GetComponentInChildren<VRCAvatarDescriptor>(true);
            if (sourceDescriptor != null && bakedDescriptor != null && bakedDescriptor.ViewPosition != sourceDescriptor.ViewPosition)
            {
                bakedDescriptor.ViewPosition = sourceDescriptor.ViewPosition;
                EditorUtility.SetDirty(bakedDescriptor);
            }
            st.ForceRigSync = false;
            ctx.Report.Skipped(Category, $"{st.FloorTool} found and left off",
                "\"Apply Floor Adjuster\" is off in the AvatarBridge window, so the avatar stands where the model " +
                "puts it, and what the bake's Floor Adjuster changed was put back. Tick it and convert again to move " +
                "the avatar as it is in VRChat.");
            st.FloorTool = null;
        }

        // Without a bake the component is stripped and does nothing.
        public static void NotBaked(BridgeContext ctx)
        {
            if (Of(ctx).FloorTool == null)
            {
                return;
            }
            if (!Of(ctx).Apply)
            {
                ctx.Report.Skipped(Category, $"{Of(ctx).FloorTool} found and left off",
                    "\"Apply Floor Adjuster\" is off in the AvatarBridge window, so the avatar stands where the model " +
                    "puts it. Tick it and convert again to move the avatar as it is in VRChat.");
                Of(ctx).FloorTool = null;
                return;
            }
            ctx.Report.Warning(Category, $"{Of(ctx).FloorTool} was not applied",
                "It only acts in an NDMF build, and the avatar was converted without one, so the avatar stands " +
                "where the model puts it. " +
                (ModularAvatarBaker.FindType("nadena.dev.ndmf.AvatarProcessor") == null
                    ? "Install NDMF (Modular Avatar includes it) and convert again. "
                    : "NDMF is installed but did not bake this avatar. ") +
                ModularAvatarBaker.ManualInstruction);
            Of(ctx).FloorTool = null;
            Of(ctx).FloorByScale = false;
            Of(ctx).FloorViewShift = 0f;
        }

        // Every transform under the animator, as it stands.
        internal static (Transform t, Vector3 p, Quaternion r, Vector3 s)[] Snapshot(Transform root) =>
            root.GetComponentsInChildren<Transform>(true).Select(t => (t, t.localPosition, t.localRotation, t.localScale)).ToArray();

        internal static void Restore((Transform t, Vector3 p, Quaternion r, Vector3 s)[] pose)
        {
            foreach (var (t, p, r, s) in pose)
            {
                if (t == null) continue;
                t.localPosition = p;
                t.localRotation = r;
                t.localScale = s;
            }
        }

        // Detach the rig, keep the scene pose, run the change, attach the rig again: the
        // Animator then takes the scene as its own pose instead of the one it was bound in.
        // Through JawUnmapper, which keeps the descriptor's layers across the detach.
        static void Rebind(Animator animator, Avatar rig, System.Action whileDetached)
        {
            var layers = JawUnmapper.Detach(animator, keepPose: true);
            whileDetached?.Invoke();
            JawUnmapper.Reattach(animator, rig, layers);
            EditorUtility.SetDirty(animator);
        }

        static Animator AnimatorOf(GameObject root)
        {
            if (root == null)
            {
                return null;
            }
            var descriptor = root.GetComponentInChildren<VRCAvatarDescriptor>(true);
            var animator = descriptor != null ? descriptor.GetComponent<Animator>() : root.GetComponentInChildren<Animator>(true);
            return animator != null && animator.avatar != null && animator.avatar.isHuman ? animator : null;
        }

    }
}
#endif
