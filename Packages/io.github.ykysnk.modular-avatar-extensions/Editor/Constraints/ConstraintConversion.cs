#if MAEX_VRCSDK3_BASE
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Constraint.Components;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;
using UnityConstraintSource = UnityEngine.Animations.ConstraintSource;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    /// <summary>
    ///     Turns a Unity or VRChat constraint into the wrapper of this package, taking every value the wrapper has room
    ///     for. The build turns the wrapper back into the same constraint, so what changes is where the values are
    ///     edited and that the constraint is followed while the avatar is assembled.
    /// </summary>
    internal static class ConstraintConversion
    {
        /// <summary>The wrapper a constraint becomes, or null for a component that is not a constraint.</summary>
        internal static Type? WrapperType(Component? component) => component switch
        {
            PositionConstraint => typeof(ModularAvatarExtensionsPositionConstraint),
            RotationConstraint => typeof(ModularAvatarExtensionsRotationConstraint),
            ScaleConstraint => typeof(ModularAvatarExtensionsScaleConstraint),
            ParentConstraint => typeof(ModularAvatarExtensionsParentConstraint),
            LookAtConstraint => typeof(ModularAvatarExtensionsLookAtConstraint),
            AimConstraint => typeof(ModularAvatarExtensionsAimConstraint),
#if MAEX_VRCSDK3_BASE
            VRCPositionConstraint => typeof(ModularAvatarExtensionsPositionConstraint),
            VRCRotationConstraint => typeof(ModularAvatarExtensionsRotationConstraint),
            VRCScaleConstraint => typeof(ModularAvatarExtensionsScaleConstraint),
            VRCParentConstraint => typeof(ModularAvatarExtensionsParentConstraint),
            VRCLookAtConstraint => typeof(ModularAvatarExtensionsLookAtConstraint),
            VRCAimConstraint => typeof(ModularAvatarExtensionsAimConstraint),
#endif
            _ => null
        };

        internal static bool CanConvert(Component? component) => WrapperType(component) != null;

        /// <summary>Why <paramref name="constraint" /> cannot be converted, or null when it can.</summary>
        internal static string? Validate(Component? constraint)
        {
            if (constraint == null) return "There is nothing to convert.";

            var wrapperType = WrapperType(constraint);
            if (wrapperType == null) return $"{constraint.GetType().Name} is not a constraint this package wraps.";

            if (constraint.gameObject.GetComponent(wrapperType) != null)
                return $"{constraint.FullName()} already has a {wrapperType.Name}.";

            if (RuntimeUtil.FindAvatarInParents(constraint.transform) == null)
                return $"{constraint.FullName()} is not under an avatar.";

            return null;
        }

        /// <summary>Converts one constraint. Returns why it could not be converted, or null when it was.</summary>
        internal static string? Convert(Component? constraint)
        {
            var invalid = Validate(constraint);
            if (invalid != null) return invalid;

            var gameObject = constraint!.gameObject;
            var wrapperType = WrapperType(constraint)!;

            if (!TryReadSources(constraint, out var sources, out var sourceError))
                return $"{constraint.FullName()}: {sourceError}";

            if (!TryValidateTargets(constraint, out var targetError))
                return $"{constraint.FullName()}: {targetError}";

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();

            var wrapper = (ModularAvatarExtensionsConstraintBase)Undo.AddComponent(gameObject, wrapperType);
            wrapper.sources = sources;
            CopyFields(constraint, wrapper);
            if (constraint is Behaviour behaviour) wrapper.enabled = behaviour.enabled;

            // The disabler holds a Unity or VRChat constraint switched off while the avatar is edited, because such a
            // constraint keeps writing the transform, and the build switches it back on. The wrapper takes over from
            // both, so the disabler that belongs to this constraint goes with it; one that was doing its job means the
            // constraint was only off for the editor, and the wrapper starts on.
            var disablers = gameObject.GetComponents<ModularAvatarExtensionsConstraintDisabler>()
                .Where(disabler => disabler && (disabler.constraint == null || disabler.constraint == constraint))
                .ToArray();

            if (disablers.Any(disabler => disabler.isActive && disabler.constraint == constraint))
                wrapper.isActive = true;

            foreach (var disabler in disablers) Undo.DestroyObjectImmediate(disabler);

            Undo.DestroyObjectImmediate(constraint);
            EditorUtility.SetDirty(wrapper);

            Undo.CollapseUndoOperations(group);
            return null;
        }

        /// <summary>Checks the object references a constraint points at, beyond the ones its sources use.</summary>
        private static bool TryValidateTargets(Component constraint, out string? error)
        {
            error = null;

            switch (constraint)
            {
                case LookAtConstraint lookAt when lookAt.worldUpObject != null:
                    return TryReference(lookAt.worldUpObject, out _, out error);
                case AimConstraint aim when aim.worldUpObject != null:
                    return TryReference(aim.worldUpObject, out _, out error);
#if MAEX_VRCSDK3_BASE
                case VRCLookAtConstraint lookAt when lookAt.WorldUpTransform != null:
                    return TryReference(lookAt.WorldUpTransform, out _, out error);
                case VRCAimConstraint aim when aim.WorldUpTransform != null:
                    return TryReference(aim.WorldUpTransform, out _, out error);
                case VRCConstraintBase vrChat when vrChat.TargetTransform != null:
                    return TryReference(vrChat.TargetTransform, out _, out error);
#endif
                default:
                    return true;
            }
        }

        /// <summary>
        ///     Reads the sources of a constraint into the shape the wrapper keeps. A source outside the avatar cannot be
        ///     written down as a path, so the whole conversion is refused rather than dropping it silently.
        /// </summary>
        private static bool TryReadSources(Component constraint, out List<ConstraintSource> sources,
            out string? error)
        {
            sources = new();
            error = null;

            switch (constraint)
            {
                case PositionConstraint position:
                    return FromUnity(position, null, null, sources, out error);
                case RotationConstraint rotation:
                    return FromUnity(rotation, null, null, sources, out error);
                case ScaleConstraint scale:
                    return FromUnity(scale, null, null, sources, out error);
                case ParentConstraint parent:
                    return FromUnity(parent, parent.translationOffsets, parent.rotationOffsets, sources, out error);
                case LookAtConstraint lookAt:
                    return FromUnity(lookAt, null, null, sources, out error);
                case AimConstraint aim:
                    return FromUnity(aim, null, null, sources, out error);
#if MAEX_VRCSDK3_BASE
                case VRCConstraintBase vrChat:
                    return FromVrChat(vrChat, sources, out error);
#endif
                default:
                    error = "Unknown constraint type.";
                    return false;
            }
        }

        private static bool FromUnity(Behaviour constraint, Vector3[]? positionOffsets,
            Vector3[]? rotationOffsets, List<ConstraintSource> sources, out string? error)
        {
            error = null;
            var list = new List<UnityConstraintSource>();
            switch (constraint)
            {
                case PositionConstraint position:
                    position.GetSources(list);
                    break;
                case RotationConstraint rotation:
                    rotation.GetSources(list);
                    break;
                case ScaleConstraint scale:
                    scale.GetSources(list);
                    break;
                case ParentConstraint parent:
                    parent.GetSources(list);
                    break;
                case LookAtConstraint lookAt:
                    lookAt.GetSources(list);
                    break;
                case AimConstraint aim:
                    aim.GetSources(list);
                    break;
            }

            for (var i = 0; i < list.Count; i++)
            {
                var entry = new ConstraintSource
                {
                    weight = list[i].weight,
                    positionOffset = positionOffsets != null && i < positionOffsets.Length
                        ? positionOffsets[i]
                        : Vector3.zero,
                    rotationOffset = rotationOffsets != null && i < rotationOffsets.Length
                        ? rotationOffsets[i]
                        : Vector3.zero
                };

                if (!TryReference(list[i].sourceTransform, out entry.source, out error)) return false;
                sources.Add(entry);
            }

            return true;
        }

#if MAEX_VRCSDK3_BASE
        private static bool FromVrChat(VRCConstraintBase constraint, List<ConstraintSource> sources,
            out string? error)
        {
            error = null;
            foreach (var source in constraint.Sources)
            {
                var entry = new ConstraintSource
                {
                    weight = source.Weight,
                    positionOffset = source.ParentPositionOffset,
                    rotationOffset = source.ParentRotationOffset
                };

                if (!TryReference(source.SourceTransform, out entry.source, out error)) return false;
                sources.Add(entry);
            }

            return true;
        }
#endif

        /// <summary>Writes the object a source or a target field points at, refusing one outside the avatar.</summary>
        private static bool TryReference(Transform? target, out AvatarObjectReference? reference,
            out string? error)
        {
            reference = null;
            error = null;

            if (target == null) return true;

            var candidate = new AvatarObjectReference(target.gameObject);
            if (string.IsNullOrEmpty(candidate.referencePath))
            {
                error = $"'{target.FullName()}' is not under the avatar.";
                return false;
            }

            reference = candidate;
            return true;
        }

        private static void CopyFields(Component constraint, ModularAvatarExtensionsConstraintBase wrapper)
        {
            switch (constraint)
            {
                case PositionConstraint source when wrapper is ModularAvatarExtensionsPositionConstraint target:
                    CopyCommon(wrapper, source.weight, source.constraintActive, source.locked);
                    target.positionAtRest = source.translationAtRest;
                    target.positionOffset = source.translationOffset;
                    target.affectsPosition = FromAxis(source.translationAxis);
                    break;
                case RotationConstraint source when wrapper is ModularAvatarExtensionsRotationConstraint target:
                    CopyCommon(wrapper, source.weight, source.constraintActive, source.locked);
                    target.rotationAtRest = source.rotationAtRest;
                    target.rotationOffset = source.rotationOffset;
                    target.affectsRotation = FromAxis(source.rotationAxis);
                    break;
                case ScaleConstraint source when wrapper is ModularAvatarExtensionsScaleConstraint target:
                    CopyCommon(wrapper, source.weight, source.constraintActive, source.locked);
                    target.scaleAtRest = source.scaleAtRest;
                    target.scaleOffset = source.scaleOffset;
                    target.affectsScale = FromAxis(source.scalingAxis);
                    break;
                case ParentConstraint source when wrapper is ModularAvatarExtensionsParentConstraint target:
                    CopyCommon(wrapper, source.weight, source.constraintActive, source.locked);
                    target.positionAtRest = source.translationAtRest;
                    target.rotationAtRest = source.rotationAtRest;
                    target.affectsPosition = FromAxis(source.translationAxis);
                    target.affectsRotation = FromAxis(source.rotationAxis);
                    break;
                case LookAtConstraint source when wrapper is ModularAvatarExtensionsLookAtConstraint target:
                    CopyCommon(wrapper, source.weight, source.constraintActive, source.locked);
                    target.rotationAtRest = source.rotationAtRest;
                    target.rotationOffset = source.rotationOffset;
                    target.roll = source.roll;
                    target.useUpTransform = source.useUpObject;
                    if (source.worldUpObject != null)
                        TryReference(source.worldUpObject, out target.upTransform, out _);
                    break;
                case AimConstraint source when wrapper is ModularAvatarExtensionsAimConstraint target:
                    CopyCommon(wrapper, source.weight, source.constraintActive, source.locked);
                    target.rotationAtRest = source.rotationAtRest;
                    target.rotationOffset = source.rotationOffset;
                    target.aimAxis = source.aimVector;
                    target.upAxis = source.upVector;
                    target.worldUp = (ModularAvatarExtensionsWorldUpType)(int)source.worldUpType;
                    target.worldUpVector = source.worldUpVector;
                    target.affectsRotation = FromAxis(source.rotationAxis);
                    if (source.worldUpObject != null)
                        TryReference(source.worldUpObject, out target.worldUpTransform, out _);
                    break;
#if MAEX_VRCSDK3_BASE
                case VRCPositionConstraint source when wrapper is ModularAvatarExtensionsPositionConstraint target:
                    CopyCommon(wrapper, source);
                    target.positionAtRest = source.PositionAtRest;
                    target.positionOffset = source.PositionOffset;
                    target.affectsPosition = FromBools(source.AffectsPositionX, source.AffectsPositionY,
                        source.AffectsPositionZ);
                    break;
                case VRCRotationConstraint source when wrapper is ModularAvatarExtensionsRotationConstraint target:
                    CopyCommon(wrapper, source);
                    target.rotationAtRest = source.RotationAtRest;
                    target.rotationOffset = source.RotationOffset;
                    target.affectsRotation = FromBools(source.AffectsRotationX, source.AffectsRotationY,
                        source.AffectsRotationZ);
                    break;
                case VRCScaleConstraint source when wrapper is ModularAvatarExtensionsScaleConstraint target:
                    CopyCommon(wrapper, source);
                    target.scaleAtRest = source.ScaleAtRest;
                    target.scaleOffset = source.ScaleOffset;
                    target.affectsScale = FromBools(source.AffectsScaleX, source.AffectsScaleY, source.AffectsScaleZ);
                    break;
                case VRCParentConstraint source when wrapper is ModularAvatarExtensionsParentConstraint target:
                    CopyCommon(wrapper, source);
                    target.positionAtRest = source.PositionAtRest;
                    target.rotationAtRest = source.RotationAtRest;
                    target.affectsPosition = FromBools(source.AffectsPositionX, source.AffectsPositionY,
                        source.AffectsPositionZ);
                    target.affectsRotation = FromBools(source.AffectsRotationX, source.AffectsRotationY,
                        source.AffectsRotationZ);
                    break;
                case VRCLookAtConstraint source when wrapper is ModularAvatarExtensionsLookAtConstraint target:
                    CopyCommon(wrapper, source);
                    target.rotationAtRest = source.RotationAtRest;
                    target.rotationOffset = source.RotationOffset;
                    target.roll = source.Roll;
                    target.useUpTransform = source.UseUpTransform;
                    if (source.WorldUpTransform != null)
                        TryReference(source.WorldUpTransform, out target.upTransform, out _);
                    break;
                case VRCAimConstraint source when wrapper is ModularAvatarExtensionsAimConstraint target:
                    CopyCommon(wrapper, source);
                    target.rotationAtRest = source.RotationAtRest;
                    target.rotationOffset = source.RotationOffset;
                    target.aimAxis = source.AimAxis;
                    target.upAxis = source.UpAxis;
                    target.worldUp = (ModularAvatarExtensionsWorldUpType)(int)source.WorldUp;
                    target.worldUpVector = source.WorldUpVector;
                    target.affectsRotation = FromBools(source.AffectsRotationX, source.AffectsRotationY,
                        source.AffectsRotationZ);
                    if (source.WorldUpTransform != null)
                        TryReference(source.WorldUpTransform, out target.worldUpTransform, out _);
                    break;
#endif
            }
        }

        private static void CopyCommon(ModularAvatarExtensionsConstraintBase wrapper, float weight, bool isActive,
            bool locked)
        {
            wrapper.weight = weight;
            wrapper.isActive = isActive;
            wrapper.locked = locked;
        }

#if MAEX_VRCSDK3_BASE
        private static void CopyCommon(ModularAvatarExtensionsConstraintBase wrapper, VRCConstraintBase source)
        {
            CopyCommon(wrapper, source.GlobalWeight, source.IsActive, source.Locked);
            wrapper.smoothingFactor = source.SmoothingFactor;
            wrapper.solveInLocalSpace = source.SolveInLocalSpace;
            wrapper.freezeToWorld = source.FreezeToWorld;
            wrapper.rebakeOffsetsWhenUnfrozen = source.RebakeOffsetsWhenUnfrozen;

            if (source.TargetTransform != null)
                TryReference(source.TargetTransform, out wrapper.targetTransform, out _);
        }
#endif

        private static BooleanVector3 FromAxis(Axis axis) => FromBools((axis & Axis.X) != 0, (axis & Axis.Y) != 0,
            (axis & Axis.Z) != 0);

        private static BooleanVector3 FromBools(bool x, bool y, bool z) => new()
        {
            x = x,
            y = y,
            z = z
        };
    }
}