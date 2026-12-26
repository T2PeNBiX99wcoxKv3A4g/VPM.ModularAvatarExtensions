using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEngine;
using Object = UnityEngine.Object;
#if MAEX_VRCSDK3_BASE
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;

#else
using UnityEngine.Animations;
#endif

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    /// <summary>
    ///     Turns every constraint wrapper of this package into a real constraint component: the VRChat one when the
    ///     VRChat SDK is installed, the Unity one otherwise. Runs after Modular Avatar, so a reference to an object it
    ///     moved or merged resolves to the object that ends up in the build.
    /// </summary>
    internal class ConstraintConvertPass : MaexPass<ConstraintConvertPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.Constraint";
        public override string DisplayName => "Modular Avatar Extensions Constraint";

        protected override void Execute(BuildContext ctx)
        {
            var wrappers = ctx.AvatarRootObject.GetComponentsInChildren<ModularAvatarExtensionsConstraintBase>(true);
            if (wrappers.Length == 0) return;

            var animatorServices = AnimatorServicesOrNull(ctx);
            var animatedPaths = new HashSet<string>();

            foreach (var wrapper in wrappers)
                using (ErrorReport.WithContextObject(wrapper))
                    try
                    {
                        if (!wrapper) continue;

                        // A curve animates the object the wrapper sits on, so the paths of that object are the ones a
                        // wrapper can have left curves on. An editor-only wrapper builds nothing, so it moves none.
                        if (animatorServices != null && !wrapper.editorOnly)
                            animatedPaths.UnionWith(PathsOf(animatorServices.ObjectPathRemapper, wrapper.gameObject));

                        Convert(wrapper);
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }

            if (animatorServices != null && animatedPaths.Count > 0)
                ConstraintAnimationRetargeter.Retarget(animatorServices.AnimationIndex, animatedPaths);
        }

        /// <summary>
        ///     The animation services of the build, or null on a platform that does not virtualize animators. The
        ///     constraints are converted either way; only the retargeting of the curves needs the services.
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

        private static void Convert(ModularAvatarExtensionsConstraintBase wrapper)
        {
            // An editor-only constraint builds nothing: the preview already put the object where it belongs, and the
            // component goes with the other editor-only components at the end of the build.
            if (wrapper.editorOnly)
            {
                Object.DestroyImmediate(wrapper);
                return;
            }

            var sources = wrapper.sources
                .Where(source => source != null)
                .Select(source => (Source: source, Transform: source.source?.Get(wrapper)?.transform))
                .Where(source => source.Transform != null)
                .Select(source => new ResolvedSource(source.Transform!, source.Source.weight,
                    source.Source.positionOffset, source.Source.rotationOffset))
                .ToArray();

            if (sources.Length != wrapper.sources.Count)
                LogSimple("A constraint source is missing",
                    $"{wrapper.name}: a source has no target, so it was skipped.");

            AddTarget(wrapper, sources);
            Object.DestroyImmediate(wrapper);
        }

#if MAEX_VRCSDK3_BASE
        private static void AddTarget(ModularAvatarExtensionsConstraintBase wrapper, ResolvedSource[] sources)
        {
            switch (wrapper)
            {
                case ModularAvatarExtensionsPositionConstraint position:
                {
                    var target = wrapper.gameObject.AddComponent<VRCPositionConstraint>();
                    CopyCommon(target, wrapper, sources, false);
                    target.PositionAtRest = position.positionAtRest;
                    target.PositionOffset = position.positionOffset;
                    target.AffectsPositionX = position.affectsPosition.x;
                    target.AffectsPositionY = position.affectsPosition.y;
                    target.AffectsPositionZ = position.affectsPosition.z;
                    break;
                }
                case ModularAvatarExtensionsRotationConstraint rotation:
                {
                    var target = wrapper.gameObject.AddComponent<VRCRotationConstraint>();
                    CopyCommon(target, wrapper, sources, false);
                    target.RotationAtRest = rotation.rotationAtRest;
                    target.RotationOffset = rotation.rotationOffset;
                    target.AffectsRotationX = rotation.affectsRotation.x;
                    target.AffectsRotationY = rotation.affectsRotation.y;
                    target.AffectsRotationZ = rotation.affectsRotation.z;
                    break;
                }
                case ModularAvatarExtensionsScaleConstraint scale:
                {
                    var target = wrapper.gameObject.AddComponent<VRCScaleConstraint>();
                    CopyCommon(target, wrapper, sources, false);
                    target.ScaleAtRest = scale.scaleAtRest;
                    target.ScaleOffset = scale.scaleOffset;
                    target.AffectsScaleX = scale.affectsScale.x;
                    target.AffectsScaleY = scale.affectsScale.y;
                    target.AffectsScaleZ = scale.affectsScale.z;
                    break;
                }
                case ModularAvatarExtensionsParentConstraint parent:
                {
                    var target = wrapper.gameObject.AddComponent<VRCParentConstraint>();
                    // A VRChat parent constraint keeps its offsets per source, which is where the wrapper keeps them.
                    CopyCommon(target, wrapper, sources, true);
                    target.PositionAtRest = parent.positionAtRest;
                    target.AffectsPositionX = parent.affectsPosition.x;
                    target.AffectsPositionY = parent.affectsPosition.y;
                    target.AffectsPositionZ = parent.affectsPosition.z;
                    target.RotationAtRest = parent.rotationAtRest;
                    target.AffectsRotationX = parent.affectsRotation.x;
                    target.AffectsRotationY = parent.affectsRotation.y;
                    target.AffectsRotationZ = parent.affectsRotation.z;
                    break;
                }
                case ModularAvatarExtensionsLookAtConstraint lookAt:
                {
                    var target = wrapper.gameObject.AddComponent<VRCLookAtConstraint>();
                    CopyCommon(target, wrapper, sources, false);
                    target.RotationAtRest = lookAt.rotationAtRest;
                    target.RotationOffset = lookAt.rotationOffset;
                    target.Roll = lookAt.roll;
                    target.UseUpTransform = lookAt.useUpTransform;
                    var upTransform = lookAt.upTransform?.Get(lookAt);
                    if (upTransform != null) target.WorldUpTransform = upTransform.transform;
                    break;
                }
                case ModularAvatarExtensionsAimConstraint aim:
                {
                    var target = wrapper.gameObject.AddComponent<VRCAimConstraint>();
                    CopyCommon(target, wrapper, sources, false);
                    target.RotationAtRest = aim.rotationAtRest;
                    target.RotationOffset = aim.rotationOffset;
                    target.AimAxis = aim.aimAxis;
                    target.UpAxis = aim.upAxis;
                    target.WorldUp = (VRCConstraintBase.WorldUpType)(int)aim.worldUp;
                    target.WorldUpVector = aim.worldUpVector;
                    var worldUpTransform = aim.worldUpTransform?.Get(aim);
                    if (worldUpTransform != null) target.WorldUpTransform = worldUpTransform.transform;
                    target.AffectsRotationX = aim.affectsRotation.x;
                    target.AffectsRotationY = aim.affectsRotation.y;
                    target.AffectsRotationZ = aim.affectsRotation.z;
                    break;
                }
            }
        }

        private static void CopyCommon(VRCConstraintBase target, ModularAvatarExtensionsConstraintBase wrapper,
            ResolvedSource[] sources, bool parentOffsets)
        {
            target.IsActive = wrapper.isActive;
            target.GlobalWeight = wrapper.weight;
            target.Locked = wrapper.locked;
            target.SolveInLocalSpace = wrapper.solveInLocalSpace;
            target.FreezeToWorld = wrapper.freezeToWorld;
            target.RebakeOffsetsWhenUnfrozen = wrapper.rebakeOffsetsWhenUnfrozen;
            target.SmoothingFactor = wrapper.smoothingFactor;

            var targetTransform = wrapper.targetTransform?.Get(wrapper);
            if (targetTransform != null) target.TargetTransform = targetTransform.transform;

            target.Sources = new(sources.Select(source => new VRCConstraintSource
            {
                SourceTransform = source.Transform,
                Weight = source.Weight,
                ParentPositionOffset = parentOffsets ? source.PositionOffset : Vector3.zero,
                ParentRotationOffset = parentOffsets ? source.RotationOffset : Vector3.zero
            }).ToList());
        }
#else
        private static void AddTarget(ModularAvatarExtensionsConstraintBase wrapper, ResolvedSource[] sources)
        {
            switch (wrapper)
            {
                case ModularAvatarExtensionsPositionConstraint position:
                {
                    var target = TryAddUnityConstraint<PositionConstraint>(wrapper);
                    if (target == null) break;
                    CopyCommon(target, wrapper, sources);
                    target.translationAtRest = position.positionAtRest;
                    target.translationOffset = position.positionOffset;
                    target.translationAxis = ToAxis(position.affectsPosition);
                    break;
                }
                case ModularAvatarExtensionsRotationConstraint rotation:
                {
                    var target = TryAddUnityConstraint<RotationConstraint>(wrapper);
                    if (target == null) break;
                    CopyCommon(target, wrapper, sources);
                    target.rotationAtRest = rotation.rotationAtRest;
                    target.rotationOffset = rotation.rotationOffset;
                    target.rotationAxis = ToAxis(rotation.affectsRotation);
                    break;
                }
                case ModularAvatarExtensionsScaleConstraint scale:
                {
                    var target = TryAddUnityConstraint<ScaleConstraint>(wrapper);
                    if (target == null) break;
                    CopyCommon(target, wrapper, sources);
                    target.scaleAtRest = scale.scaleAtRest;
                    target.scaleOffset = scale.scaleOffset;
                    target.scalingAxis = ToAxis(scale.affectsScale);
                    break;
                }
                case ModularAvatarExtensionsParentConstraint parent:
                {
                    var target = TryAddUnityConstraint<ParentConstraint>(wrapper);
                    if (target == null) break;
                    CopyCommon(target, wrapper, sources);
                    target.translationAtRest = parent.positionAtRest;
                    target.rotationAtRest = parent.rotationAtRest;
                    target.translationAxis = ToAxis(parent.affectsPosition);
                    target.rotationAxis = ToAxis(parent.affectsRotation);
                    target.translationOffsets = sources.Select(source => source.PositionOffset).ToArray();
                    target.rotationOffsets = sources.Select(source => source.RotationOffset).ToArray();
                    break;
                }
                case ModularAvatarExtensionsLookAtConstraint lookAt:
                {
                    var target = TryAddUnityConstraint<LookAtConstraint>(wrapper);
                    if (target == null) break;
                    CopyCommon(target, wrapper, sources);
                    target.rotationAtRest = lookAt.rotationAtRest;
                    target.rotationOffset = lookAt.rotationOffset;
                    target.roll = lookAt.roll;
                    target.useUpObject = lookAt.useUpTransform;
                    var upTransform = lookAt.upTransform?.Get(lookAt);
                    if (upTransform != null) target.worldUpObject = upTransform.transform;
                    break;
                }
                case ModularAvatarExtensionsAimConstraint aim:
                {
                    var target = TryAddUnityConstraint<AimConstraint>(wrapper);
                    if (target == null) break;
                    CopyCommon(target, wrapper, sources);
                    target.rotationAtRest = aim.rotationAtRest;
                    target.rotationOffset = aim.rotationOffset;
                    target.aimVector = aim.aimAxis;
                    target.upVector = aim.upAxis;
                    target.worldUpType = (AimConstraint.WorldUpType)(int)aim.worldUp;
                    target.worldUpVector = aim.worldUpVector;
                    var worldUpTransform = aim.worldUpTransform?.Get(aim);
                    if (worldUpTransform != null) target.worldUpObject = worldUpTransform.transform;
                    target.rotationAxis = ToAxis(aim.affectsRotation);
                    break;
                }
            }
        }

        /// <summary>
        ///     Adds the Unity constraint a wrapper becomes. Unity keeps one constraint of each type per object, unlike
        ///     VRChat, so a second wrapper of the same type cannot be represented and is reported instead of failing.
        /// </summary>
        private static T? TryAddUnityConstraint<T>(ModularAvatarExtensionsConstraintBase wrapper) where T : Behaviour
        {
            if (wrapper.gameObject.GetComponent<T>() != null)
            {
                LogSimple("A constraint could not be converted",
                    $"{wrapper.name}: Unity allows only one {typeof(T).Name} on an object, so this wrapper was skipped.",
                    severity: ErrorSeverity.NonFatal);
                return null;
            }

            return wrapper.gameObject.AddComponent<T>();
        }

        private static void CopyCommon(Behaviour target, ModularAvatarExtensionsConstraintBase wrapper,
            ResolvedSource[] sources)
        {
            switch (target)
            {
                case PositionConstraint position:
                    position.weight = wrapper.weight;
                    position.constraintActive = wrapper.isActive;
                    position.locked = wrapper.locked;
                    break;
                case RotationConstraint rotation:
                    rotation.weight = wrapper.weight;
                    rotation.constraintActive = wrapper.isActive;
                    rotation.locked = wrapper.locked;
                    break;
                case ScaleConstraint scale:
                    scale.weight = wrapper.weight;
                    scale.constraintActive = wrapper.isActive;
                    scale.locked = wrapper.locked;
                    break;
                case ParentConstraint parent:
                    parent.weight = wrapper.weight;
                    parent.constraintActive = wrapper.isActive;
                    parent.locked = wrapper.locked;
                    break;
                case LookAtConstraint lookAt:
                    lookAt.weight = wrapper.weight;
                    lookAt.constraintActive = wrapper.isActive;
                    lookAt.locked = wrapper.locked;
                    break;
                case AimConstraint aim:
                    aim.weight = wrapper.weight;
                    aim.constraintActive = wrapper.isActive;
                    aim.locked = wrapper.locked;
                    break;
            }

            SetSources(target, sources);
        }

        private static void SetSources(Behaviour target, IEnumerable<ResolvedSource> sources)
        {
            var constraintSources = sources.Select(source => new ConstraintSource
            {
                sourceTransform = source.Transform,
                weight = source.Weight
            }).ToList();

            switch (target)
            {
                case PositionConstraint position:
                    position.SetSources(constraintSources);
                    break;
                case RotationConstraint rotation:
                    rotation.SetSources(constraintSources);
                    break;
                case ScaleConstraint scale:
                    scale.SetSources(constraintSources);
                    break;
                case ParentConstraint parent:
                    parent.SetSources(constraintSources);
                    break;
                case LookAtConstraint lookAt:
                    lookAt.SetSources(constraintSources);
                    break;
                case AimConstraint aim:
                    aim.SetSources(constraintSources);
                    break;
            }
        }

        private static Axis ToAxis(BooleanVector3 affects) =>
            (Axis)((affects.x ? (int)Axis.X : 0) | (affects.y ? (int)Axis.Y : 0) | (affects.z ? (int)Axis.Z : 0));
#endif

        private readonly struct ResolvedSource
        {
            internal readonly Transform Transform;
            internal readonly float Weight;
            internal readonly Vector3 PositionOffset;
            internal readonly Vector3 RotationOffset;

            internal ResolvedSource(Transform transform, float weight, Vector3 positionOffset, Vector3 rotationOffset)
            {
                Transform = transform;
                Weight = weight;
                PositionOffset = positionOffset;
                RotationOffset = rotationOffset;
            }
        }
    }
}