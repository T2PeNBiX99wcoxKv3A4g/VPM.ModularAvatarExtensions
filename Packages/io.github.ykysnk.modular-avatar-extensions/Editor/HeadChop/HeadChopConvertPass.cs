#if MAEX_VRCSDK3_BASE
using System;
using System.Collections.Generic;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.HeadChop
{
    /// <summary>
    ///     Turns every head chop wrapper of this package into a <see cref="VRCHeadChop" />. Runs after Modular Avatar so
    ///     a reference to an object it moved or merged resolves to the object that ends up in the build.
    /// </summary>
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class HeadChopConvertPass : MaexPass<HeadChopConvertPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.HeadChop";
        public override string DisplayName => "Modular Avatar Extensions Head Chop";

        protected override void Execute(BuildContext ctx)
        {
            var wrappers = ctx.AvatarRootObject.GetComponentsInChildren<ModularAvatarExtensionsHeadChop>(true);
            if (wrappers.Length == 0) return;

            var animatorServices = AnimatorServicesOrNull(ctx);
            var animatedPaths = new HashSet<string>();

            foreach (var wrapper in wrappers)
                using (ErrorReport.WithContextObject(wrapper))
                    try
                    {
                        if (!wrapper) continue;

                        // A curve animates the object the wrapper sits on, so the paths of that object are the ones a
                        // wrapper can have left curves on.
                        if (animatorServices != null)
                            animatedPaths.UnionWith(PathsOf(animatorServices.ObjectPathRemapper, wrapper.gameObject));

                        Convert(wrapper);
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }

            if (animatorServices != null && animatedPaths.Count > 0)
                HeadChopAnimationRetargeter.Retarget(animatorServices.AnimationIndex, animatedPaths);
        }

        /// <summary>
        ///     The animation services of the build, or null on a platform that does not virtualize animators. The
        ///     head chops are converted either way; only the retargeting of the curves needs the services.
        /// </summary>
        private static AnimatorServicesContext? AnimatorServicesOrNull(BuildContext ctx)
        {
            try
            {
                return ctx.Extension<AnimatorServicesContext>();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Every path the object is known by in animations, current and the ones it was moved from.</summary>
        private static IEnumerable<string> PathsOf(ObjectPathRemapper remapper, GameObject gameObject)
        {
            // Asking for the virtual path first registers the object, so an object the build created has one too.
            remapper.GetVirtualPathForObject(gameObject);
            return remapper.GetAllPathsForObject(gameObject);
        }

        private static void Convert(ModularAvatarExtensionsHeadChop wrapper)
        {
            var target = wrapper.gameObject.AddComponent<VRCHeadChop>();
            var source = wrapper.targetBones ?? new List<ModularAvatarExtensionsHeadChop.HeadChopBone>();

            // An entry whose reference cannot be resolved stays as an empty entry at the same index, so the curves
            // that animate a target bone by index keep pointing at the bone they animated.
            var missing = 0;
            target.targetBones = new VRCHeadChop.HeadChopBone[source.Count];
            for (var i = 0; i < source.Count; i++)
            {
                var bone = source[i];
                var transform = bone?.transform?.Get(wrapper)?.transform;
                if (transform == null) missing++;

                target.targetBones[i] = new VRCHeadChop.HeadChopBone
                {
                    transform = transform,
                    scaleFactor = bone?.scaleFactor ?? 0f,
                    applyCondition = bone?.applyCondition ?? VRCHeadChop.HeadChopBone.ApplyCondition.AlwaysApply
                };
            }

            target.globalScaleFactor = wrapper.globalScaleFactor;
            target.enabled = wrapper.enabled;

            if (missing > 0)
                LogSimple("A head chop target is missing",
                    $"{wrapper.name}: {missing} target(s) have no object, so they were left empty.");

            Object.DestroyImmediate(wrapper);
        }
    }
}
#endif
