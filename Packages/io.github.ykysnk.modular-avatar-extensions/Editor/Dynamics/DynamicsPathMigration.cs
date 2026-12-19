#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     Replaces a deprecated Root Transform Path component with the dynamics wrapper of this package. When the
    ///     VRChat component the path component pointed at is still on the object, the wrapper conversion moves its
    ///     values into the wrapper first; otherwise a fresh wrapper is created. Root transform overrides stored on the
    ///     path component are carried over in both cases.
    /// </summary>
    internal static class DynamicsPathMigration
    {
        internal const string DeprecatedMessageKey = "label.root_transform_path.deprecated";
        internal const string AlreadyHasWrapperKey = "error.root_transform_path.replace.already_has_wrapper";
        internal const string NotUnderAvatarKey = "error.root_transform_path.replace.not_under_avatar";
        internal const string CannotConvertKey = "error.root_transform_path.replace.cannot_convert";

        /// <summary>Why <paramref name="path" /> cannot be replaced right now, or null when it can.</summary>
        internal static string? GetBlockingErrorKey<TComponent, TWrapper>(
            RootTransformPathBase<TComponent>? path)
            where TComponent : Component
            where TWrapper : AvatarMaexComponent
        {
            if (path == null) return CannotConvertKey;

            var target = FindTarget(path);
            var targetObject = target != null ? target.gameObject : path.gameObject;
            if (targetObject.GetComponent<TWrapper>() != null) return AlreadyHasWrapperKey;

            if (target == null) return null;
            if (RuntimeUtil.FindAvatarInParents(target.transform) == null) return NotUnderAvatarKey;
            if (DynamicsConversion.Validate(target) != null ||
                DynamicsConversion.ValidateReferences(target) != null)
                return CannotConvertKey;

            return null;
        }

        /// <summary>Replaces one deprecated path component with its dynamics wrapper.</summary>
        internal static TWrapper? Replace<TComponent, TWrapper>(RootTransformPathBase<TComponent>? path)
            where TComponent : Component
            where TWrapper : AvatarMaexComponent
        {
            if (path == null || GetBlockingErrorKey<TComponent, TWrapper>(path) != null) return null;

            // Read everything from the deprecated component before converting destroys it.
            var rootReference = path.Reference?.Clone() ?? new AvatarObjectReference();
            var hasRootReference = !string.IsNullOrEmpty(rootReference.referencePath);

            var setIgnoreTransforms = false;
            List<AvatarObjectReference>? ignoredReferences = null;
            var setColliders = false;
            List<AvatarObjectReference>? colliderReferences = null;
            if (path is ModularAvatarExtensionsPhysBoneRootTransformPath physBonePath)
            {
                setIgnoreTransforms = physBonePath.setIgnoreTransforms;
                ignoredReferences = CloneReferences(physBonePath.ignoreTransformsReferences);
                setColliders = physBonePath.setColliders;
                colliderReferences = CloneReferences(physBonePath.colliderReferences);
            }

            var target = FindTarget(path);
            TWrapper wrapper;
            if (target != null)
            {
                var error = DynamicsConversion.Convert(target, false, out var converted);
                if (error != null || converted is not TWrapper convertedWrapper) return null;
                wrapper = convertedWrapper;
            }
            else
            {
                var created = Undo.AddComponent(path.gameObject, typeof(TWrapper));
                if (created is not TWrapper createdWrapper) return null;
                wrapper = createdWrapper;
            }

            Undo.RecordObject(wrapper, "Configure MAEX wrapper");

            if (hasRootReference)
                switch (wrapper)
                {
                    case ModularAvatarExtensionsContactBase contact:
                        contact.rootTransform = rootReference.Clone();
                        break;
                    case ModularAvatarExtensionsPhysBone physBone:
                        physBone.rootTransform = rootReference.Clone();
                        break;
                    case ModularAvatarExtensionsPhysBoneCollider collider:
                        collider.rootTransform = rootReference.Clone();
                        break;
                }

            if (wrapper is ModularAvatarExtensionsPhysBone convertedPhysBone)
            {
                if (setIgnoreTransforms && ignoredReferences != null)
                    convertedPhysBone.ignoreTransforms = ignoredReferences;
                if (setColliders && colliderReferences != null)
                    convertedPhysBone.colliders = colliderReferences;
            }

            EditorUtility.SetDirty(wrapper);
            if (path != null) Undo.DestroyObjectImmediate(path);
            return wrapper;
        }

        /// <summary>
        ///     The VRChat component a path component targets: the assigned component, the one on the same object, or
        ///     the component on the `APS_PB` child created by Avatar Pose System.
        /// </summary>
        private static TComponent? FindTarget<TComponent>(RootTransformPathBase<TComponent> path)
            where TComponent : Component
        {
            if (path.component != null) return path.component;

            var sameObject = path.GetComponent<TComponent>();
            if (sameObject != null) return sameObject;

            var aps = path.transform.Find("APS_PB");
            return aps != null ? aps.GetComponent<TComponent>() : null;
        }

        private static List<AvatarObjectReference> CloneReferences(List<AvatarObjectReference>? references) =>
            references?.Select(reference => reference?.Clone() ?? new AvatarObjectReference()).ToList() ?? new();
    }
}
#endif
