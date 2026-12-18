#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.HeadChop
{
    /// <summary>
    ///     Turns a <see cref="VRCHeadChop" /> into the wrapper of this package that stands for it. The transforms the
    ///     component points at become references, so the wrapper keeps following them while the avatar is edited instead
    ///     of naming the objects directly.
    /// </summary>
    internal static class HeadChopConversion
    {
        /// <summary>Why <paramref name="headChop" /> cannot be converted, or null when it can.</summary>
        internal static string? Validate(VRCHeadChop? headChop)
        {
            if (headChop == null) return "There is nothing to convert.";
            if (headChop.gameObject.GetComponent<ModularAvatarExtensionsHeadChop>() != null)
                return $"'{headChop.name}' already has a {nameof(ModularAvatarExtensionsHeadChop)}.";
            if (nadena.dev.ndmf.runtime.RuntimeUtil.FindAvatarInParents(headChop.transform) == null)
                return $"'{headChop.name}' is not under an avatar.";

            return null;
        }

        /// <summary>Converts one component. Returns why it could not be converted, or null when it was.</summary>
        internal static string? Convert(VRCHeadChop? headChop)
        {
            if (headChop == null) return "There is nothing to convert.";

            var error = Validate(headChop);
            if (error != null) return error;

            if (!TryReadReferences(headChop, out var bones, out error))
                return $"'{headChop.name}': {error}";

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();

            var wrapper = Undo.AddComponent<ModularAvatarExtensionsHeadChop>(headChop.gameObject);
            wrapper.targetBones = bones;
            wrapper.globalScaleFactor = headChop.globalScaleFactor;
            wrapper.enabled = headChop.enabled;

            Undo.DestroyObjectImmediate(headChop);
            EditorUtility.SetDirty(wrapper);

            Undo.CollapseUndoOperations(group);
            return null;
        }

        /// <summary>
        ///     The transforms a component points at, as long as they all live inside the avatar. References that name
        ///     nothing stay empty at the same index, so the curves that animate a target bone by index keep pointing at
        ///     the bone they animated.
        /// </summary>
        private static bool TryReadReferences(VRCHeadChop headChop,
            out List<ModularAvatarExtensionsHeadChop.HeadChopBone> bones, out string? error)
        {
            bones = new();
            error = null;

            var avatar = nadena.dev.ndmf.runtime.RuntimeUtil.FindAvatarInParents(headChop.transform);
            if (avatar == null)
            {
                error = "It is not under an avatar.";
                return false;
            }

            foreach (var bone in headChop.targetBones ?? new VRCHeadChop.HeadChopBone[0])
            {
                var transform = bone?.transform;
                if (transform != null && transform != avatar && !transform.IsChildOf(avatar))
                {
                    error = $"The target transform {transform.name} is outside the avatar.";
                    return false;
                }

                bones.Add(new ModularAvatarExtensionsHeadChop.HeadChopBone
                {
                    transform = transform == null
                        ? new AvatarObjectReference()
                        : new AvatarObjectReference(transform.gameObject),
                    scaleFactor = bone?.scaleFactor ?? 0f,
                    applyCondition = bone?.applyCondition ?? VRCHeadChop.HeadChopBone.ApplyCondition.AlwaysApply
                });
            }

            return true;
        }
    }
}
#endif
