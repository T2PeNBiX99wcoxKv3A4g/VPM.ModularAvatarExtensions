#if MAEX_VRCSDK3_BASE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using io.github.ykysnk.utils.NonUdon.Reflection;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     Turns a VRChat dynamics component into the wrapper of this package that stands for it. The transforms the
    ///     component points at become references, so the wrapper keeps following them when the avatar is changed, and
    ///     the root transform path wrapper that was there to do that for the VRChat component is no longer needed.
    /// </summary>
    internal static class DynamicsConversion
    {
        /// <summary>The wrapper a component becomes, or null for a component that is not one this package wraps.</summary>
        internal static Type? WrapperType(Component? component) => component switch
        {
            VRCPhysBone => typeof(ModularAvatarExtensionsPhysBone),
            VRCPhysBoneCollider => typeof(ModularAvatarExtensionsPhysBoneCollider),
            VRCContactSender => typeof(ModularAvatarExtensionsContactSender),
            VRCContactReceiver => typeof(ModularAvatarExtensionsContactReceiver),
            _ => null
        };

        internal static bool CanConvert(Component? component) => WrapperType(component) != null;

        /// <summary>Why <paramref name="component" /> cannot be converted, or null when it can.</summary>
        internal static string? Validate(Component? component)
        {
            if (component == null) return "There is nothing to convert.";

            var wrapperType = WrapperType(component);
            if (wrapperType == null) return $"{component.GetType().Name} is not a component this package wraps.";

            if (component.gameObject.GetComponent(wrapperType) != null)
                return $"{component.FullName()} already has a {wrapperType.Name}.";

            if (RuntimeUtil.FindAvatarInParents(component.transform) == null)
                return $"{component.FullName()} is not under an avatar.";

            return null;
        }

        /// <summary>Converts one component. Returns why it could not be converted, or null when it was.</summary>
        internal static string? Convert(Component? component, bool manageUndoGroup = true) =>
            Convert(component, manageUndoGroup, out _);

        /// <summary>
        ///     Converts one component and returns the wrapper that replaced it. When <paramref name="manageUndoGroup" />
        ///     is false the caller is responsible for the undo group the conversion belongs to.
        /// </summary>
        internal static string? Convert(Component? component, bool manageUndoGroup,
            out AvatarMaexComponent? wrapper)
        {
            wrapper = null;
            var error = Validate(component);
            if (error != null) return error;

            var wrapperType = WrapperType(component)!;

            if (!TryReadReferences(component!, out var root, out var ignored, out var colliders, out error))
                return $"{component!.FullName()}: {error}";

            var group = 0;
            if (manageUndoGroup)
            {
                Undo.IncrementCurrentGroup();
                group = Undo.GetCurrentGroup();
            }

            var created = (AvatarMaexComponent)Undo.AddComponent(component!.gameObject, wrapperType);
            CopyReferences(created, root, ignored, colliders);
            CopyFields(component, created);

            if (component is Behaviour behaviour) created.enabled = behaviour.enabled;

            // The root transform path wrapper only exists because a VRChat component keeps raw transforms, and the
            // wrapper of this package holds those as references itself.
            foreach (var path in PathWrappers(component))
                Undo.DestroyObjectImmediate(path);

            Undo.DestroyObjectImmediate(component);
            EditorUtility.SetDirty(created);

            if (manageUndoGroup) Undo.CollapseUndoOperations(group);
            wrapper = created;
            return null;
        }

        /// <summary>Why the references of a component cannot be turned into object references, or null when they can.</summary>
        internal static string? ValidateReferences(Component? component)
        {
            if (component == null) return "There is nothing to convert.";
            return TryReadReferences(component, out _, out _, out _, out var error) ? null : error;
        }

        /// <summary>
        ///     The transforms a component points at, as long as they all live inside the avatar: a reference outside it
        ///     cannot be written down as a path, so the conversion is refused rather than losing it.
        /// </summary>
        private static bool TryReadReferences(Component component, out Transform? root,
            out List<Transform> ignored, out List<VRCPhysBoneColliderBase> colliders, out string? error)
        {
            root = null;
            ignored = new();
            colliders = new();
            error = null;

            var avatar = RuntimeUtil.FindAvatarInParents(component.transform);
            if (avatar == null)
            {
                error = "It is not under an avatar.";
                return false;
            }

            bool Inside(Transform? transform) => transform == null || transform.IsChildOf(avatar) || transform == avatar;

            switch (component)
            {
                case VRCPhysBone physBone:
                    root = physBone.rootTransform;
                    ignored = physBone.ignoreTransforms?.Where(t => t != null).ToList() ?? new();
                    colliders = physBone.colliders?.Where(c => c != null).ToList() ?? new();
                    break;
                case VRCPhysBoneCollider collider:
                    root = collider.rootTransform;
                    break;
                case ContactBase contact:
                    root = contact.rootTransform;
                    break;
            }

            if (!Inside(root))
            {
                error = "Its root transform is outside the avatar.";
                return false;
            }

            var outside = ignored.FirstOrDefault(t => !Inside(t));
            if (outside != null)
            {
                error = $"The ignored transform {outside.name} is outside the avatar.";
                return false;
            }

            var outsideCollider = colliders.FirstOrDefault(c => !Inside(c.transform));
            if (outsideCollider != null)
            {
                error = $"The collider {outsideCollider.name} is outside the avatar.";
                return false;
            }

            return true;
        }

        private static void CopyReferences(AvatarMaexComponent wrapper, Transform? root, List<Transform> ignored,
            List<VRCPhysBoneColliderBase> colliders)
        {
            switch (wrapper)
            {
                case ModularAvatarExtensionsPhysBone physBone:
                    physBone.rootTransform = Reference(root);
                    physBone.ignoreTransforms = ignored.Select(Reference).ToList();
                    physBone.colliders = colliders.Select(collider => Reference(collider.transform)).ToList();
                    break;
                case ModularAvatarExtensionsPhysBoneCollider wrapperCollider:
                    wrapperCollider.rootTransform = Reference(root);
                    break;
                case ModularAvatarExtensionsContactBase contact:
                    contact.rootTransform = Reference(root);
                    break;
            }
        }

        private static AvatarObjectReference Reference(Transform? transform) =>
            transform == null ? new AvatarObjectReference() : new AvatarObjectReference(transform.gameObject);

        /// <summary>
        ///     Copies every field the two components have in common by name. Both sides use the names of the VRChat
        ///     component, so a value that is called the same in both is the value meant; the transforms are the ones
        ///     that are written differently and are handled before this.
        /// </summary>
        private static void CopyFields(Component source, AvatarMaexComponent target)
        {
            var sourceType = source.GetType();

            for (var type = target.GetType(); type != null && type != typeof(Behaviour); type = type.BaseType)
                foreach (var field in ReflectionUtils.GetDeclaredFields(type))
                {
                    if (!field.IsPublic || field.IsStatic) continue;

                    var from = ReflectionUtils.FindField(sourceType, field.Name);
                    if (from == null || !from.IsPublic || from.IsStatic || from.FieldType != field.FieldType) continue;
                    if (!Reflect.For(source).Field(field.Name).TryGet<object>(out var value)) continue;

                    var targetField = Reflect.For(target).Field(field.Name);
                    if (targetField.Exists) targetField.Set(Clone(value));
                }
        }

        /// <summary>A list is copied as a list of its own, so the wrapper and the built component do not share one.</summary>
        private static object? Clone(object? value)
        {
            if (value is AnimationCurve curve)
                return new AnimationCurve(curve.keys)
                {
                    preWrapMode = curve.preWrapMode,
                    postWrapMode = curve.postWrapMode
                };

            if (value is not IList list || value is string) return value;

            if (value is Array array)
            {
                var element = array.GetType().GetElementType();
                if (element == null) return value;

                var arrayCopy = Array.CreateInstance(element, array.Length);
                Array.Copy(array, arrayCopy, array.Length);
                return arrayCopy;
            }

            if (!ReflectionUtils.TryInstantiate<IList>(value.GetType(), null, out var copy) || copy == null)
                return value;
            foreach (var item in list) copy.Add(item);
            return copy;
        }

        /// <summary>The root transform path wrapper of this package that belongs to a component, if there is one.</summary>
        private static IEnumerable<Component> PathWrappers(Component component)
        {
            var gameObject = component.gameObject;
            var wrappers = gameObject.GetComponents<Component>().OfType<IRootTransformPathBase>();

            return from wrapper in wrappers
                where wrapper is Component path && Belongs(path, component)
                select (Component)wrapper;
        }

        private static bool Belongs(Component path, Component component)
        {
            var target = path.GetType().BaseType?.GetGenericArguments().FirstOrDefault();
            if (target == null || !target.IsInstanceOfType(component)) return false;

            var reference = (IRootTransformPathBase)path;
            return reference.Component == null || reference.Component == component;
        }
    }
}
#endif
