#if MAEX_VRCSDK3_BASE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using io.github.ykysnk.utils.NonUdon;
using io.github.ykysnk.utils.NonUdon.Reflection;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
using Object = UnityEngine.Object;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     Turns the dynamics wrappers of this package into the VRChat components they stand for. Runs while the avatar
    ///     is generated, before Modular Avatar, so Modular Avatar sees a normal phys bone and handles it like one it was
    ///     given by the user, and before the passes of this package that look for the components a wrapper creates.
    /// </summary>
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class DynamicsConvertPass : MaexPass<DynamicsConvertPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.Dynamics";
        public override string DisplayName => "Modular Avatar Extensions Dynamics";

        protected override void Execute(BuildContext ctx)
        {
            var root = ctx.AvatarRootObject;

            // A phys bone refers to colliders, and a collider is easier to resolve before anything looks for it, so the
            // colliders are converted first.
            ConvertAll(root.GetComponentsInChildren<ModularAvatarExtensionsPhysBoneCollider>(true), ConvertCollider);
            ConvertAll(root.GetComponentsInChildren<ModularAvatarExtensionsContactSender>(true), ConvertContact);
            ConvertAll(root.GetComponentsInChildren<ModularAvatarExtensionsContactReceiver>(true), ConvertContact);
            ConvertAll(root.GetComponentsInChildren<ModularAvatarExtensionsPhysBone>(true), ConvertPhysBone);
        }

        private static void ConvertAll<T>(T[] wrappers, Action<T> convert) where T : Component
        {
            foreach (var wrapper in wrappers)
                using (ErrorReport.WithContextObject(wrapper))
                    try
                    {
                        if (!wrapper) continue;
                        convert(wrapper);
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }
        }

        private static void ConvertPhysBone(ModularAvatarExtensionsPhysBone wrapper)
        {
            if (wrapper.GetComponent<VRCPhysBone>() != null)
            {
                LogNonFatal("A phys bone is already on this object",
                    $"{wrapper.name}: the wrapper was skipped because the object already has a phys bone.");
                Object.DestroyImmediate(wrapper);
                return;
            }

            var target = wrapper.gameObject.AddComponent<VRCPhysBone>();
            CopyFields(wrapper, target);

            target.rootTransform = Resolve(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            target.ignoreTransforms = ResolveAll(wrapper.ignoreTransforms, wrapper).ToList();
            target.colliders = wrapper.colliders
                .Select(reference => Resolve(reference, wrapper)?.GetComponent<VRCPhysBoneColliderBase>())
                .Where(collider => collider != null)
                .ToList();

            if (wrapper.colliders.Count != target.colliders.Count)
                LogSimple("A collider is missing",
                    $"{wrapper.name}: a collider has no target or holds no phys bone collider, so it was skipped.");

            Object.DestroyImmediate(wrapper);
        }

        private static void ConvertCollider(ModularAvatarExtensionsPhysBoneCollider wrapper)
        {
            if (wrapper.GetComponent<VRCPhysBoneCollider>() != null)
            {
                LogNonFatal("A phys bone collider is already on this object",
                    $"{wrapper.name}: the wrapper was skipped because the object already has a phys bone collider.");
                Object.DestroyImmediate(wrapper);
                return;
            }

            var target = wrapper.gameObject.AddComponent<VRCPhysBoneCollider>();
            CopyFields(wrapper, target);
            target.rootTransform = Resolve(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            Object.DestroyImmediate(wrapper);
        }

        private static void ConvertContact(ModularAvatarExtensionsContactBase wrapper)
        {
            if (wrapper.GetComponent<ContactBase>() != null)
            {
                LogNonFatal("A contact is already on this object",
                    $"{wrapper.name}: the wrapper was skipped because the object already has a contact.");
                Object.DestroyImmediate(wrapper);
                return;
            }

            switch (wrapper)
            {
                case ModularAvatarExtensionsContactSender:
                    ConvertContact(wrapper, wrapper.gameObject.AddComponent<VRCContactSender>());
                    break;
                case ModularAvatarExtensionsContactReceiver:
                    ConvertContact(wrapper, wrapper.gameObject.AddComponent<VRCContactReceiver>());
                    break;
                default:
                    ErrorReport.ReportError(Localization.L, ErrorSeverity.NonFatal,
                        "error.dynamics_pass.unknown_contact", wrapper.GetType().Name);
                    Object.DestroyImmediate(wrapper);
                    break;
            }
        }

        private static void ConvertContact(ModularAvatarExtensionsContactBase wrapper, ContactBase target)
        {
            CopyFields(wrapper, target);
            target.rootTransform = Resolve(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            Object.DestroyImmediate(wrapper);
        }

        /// <summary>The transform of a reference, or null when it names nothing or nothing inside the avatar.</summary>
        private static Transform? Resolve(AvatarObjectReference? reference, Component wrapper) =>
            reference?.Get(wrapper)?.transform;

        private static IEnumerable<Transform> ResolveAll(IEnumerable<AvatarObjectReference>? references,
            Component wrapper) =>
            references == null
                ? Enumerable.Empty<Transform>()
                : references.Select(reference => Resolve(reference, wrapper)).OfType<Transform>();

        /// <summary>
        ///     Copies every field the wrapper and the VRChat component have in common, by name: both sides use the names
        ///     of the VRChat component, so a value that is called the same in both is the value meant.
        /// </summary>
        private static void CopyFields(object source, object target)
        {
            var sourceType = source.GetType();

            for (var type = target.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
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

        /// <summary>A list is copied as a list of its own, so the built component does not share one with the wrapper.</summary>
        private static object? Clone(object? value)
        {
            if (value is AnimationCurve curve)
                return new AnimationCurve(curve.keys)
                {
                    preWrapMode = curve.preWrapMode,
                    postWrapMode = curve.postWrapMode
                };

            if (value is Array array)
            {
                var element = array.GetType().GetElementType();
                if (element == null) return value;

                var arrayCopy = Array.CreateInstance(element, array.Length);
                Array.Copy(array, arrayCopy, array.Length);
                return arrayCopy;
            }

            if (value is not IList list || value is string) return value;
            if (!ReflectionUtils.TryInstantiate<IList>(value.GetType(), null, out var copy) || copy == null)
                return value;
            foreach (var item in list) copy.Add(item);
            return copy;
        }
    }
}
#endif