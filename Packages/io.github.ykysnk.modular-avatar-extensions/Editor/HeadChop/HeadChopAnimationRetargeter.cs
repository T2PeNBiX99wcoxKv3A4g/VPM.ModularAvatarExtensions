#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.HeadChop
{
    /// <summary>
    ///     Points the animation curves that animate a head chop wrapper at the VRCHeadChop the build turns the wrapper
    ///     into.
    ///     <para>
    ///         The wrapper is destroyed while the avatar is built, so a curve that animates, for example, its global
    ///         scale factor or a target bone's scale factor would be left driving a component that no longer exists.
    ///         Every float property the built component has a counterpart for is renamed to it, and a target bone
    ///         reference curve is redirected to the transform the reference names.
    ///     </para>
    /// </summary>
    internal static class HeadChopAnimationRetargeter
    {
        /// <summary>One entry of the target bones list: <c>targetBones.Array.data[0].scaleFactor</c>.</summary>
        private static readonly Regex TargetEntry =
            new(@"^targetBones\.Array\.data\[(\d+)\]\.(.+)$", RegexOptions.Compiled);

        /// <summary>The object reference of one entry of the target bones list.</summary>
        private static readonly Regex TargetReference =
            new(@"^targetBones\.Array\.data\[(\d+)\]\.transform(?:\.targetObject)?$", RegexOptions.Compiled);

        /// <summary>Points one clip's wrapper curves at the component their wrapper becomes.</summary>
        internal static void Retarget(VirtualClip clip)
        {
            if (clip == null) return;

            foreach (var binding in clip.GetFloatCurveBindings().ToList())
            {
                if (binding.type != typeof(ModularAvatarExtensionsHeadChop)) continue;
                if (!TryGetFloatProperty(binding.propertyName, out var property)) continue;

                var curve = clip.GetFloatCurve(binding);
                if (curve == null) continue;

                clip.SetFloatCurve(EditorCurveBinding.FloatCurve(binding.path, typeof(VRCHeadChop), property), curve);
                clip.SetFloatCurve(binding, null);
            }

            foreach (var binding in clip.GetObjectCurveBindings().ToList())
            {
                if (binding.type != typeof(ModularAvatarExtensionsHeadChop)) continue;
                if (!TryGetObjectProperty(binding.propertyName, out var property)) continue;

                var curve = clip.GetObjectCurve(binding);
                if (curve == null) continue;

                var converted = curve.Select(keyframe => new ObjectReferenceKeyframe
                {
                    time = keyframe.time,
                    value = ToTransform(keyframe.value)
                }).ToArray();

                clip.SetObjectCurve(EditorCurveBinding.PPtrCurve(binding.path, typeof(VRCHeadChop), property), converted);
                clip.SetObjectCurve(binding, null);
            }
        }

        /// <summary>Points the clips of every object path at the VRCHeadChop the wrappers on those objects become.</summary>
        internal static void Retarget(AnimationIndex index, IEnumerable<string> objectPaths)
        {
            var clips = objectPaths
                .SelectMany(path => index.GetClipsForObjectPath(path))
                .Distinct()
                .ToList();

            foreach (var clip in clips) Retarget(clip);
        }

        /// <summary>The VRCHeadChop property a float property of the wrapper becomes, if it has one.</summary>
        private static bool TryGetFloatProperty(string property, out string target)
        {
            target = property;

            if (property is "m_Enabled" or "globalScaleFactor" or "targetBones.Array.size") return true;

            var entry = TargetEntry.Match(property);
            return entry.Success && entry.Groups[2].Value is "scaleFactor" or "applyCondition";
        }

        /// <summary>The VRCHeadChop property a target bone reference curve of the wrapper becomes, if it has one.</summary>
        private static bool TryGetObjectProperty(string property, out string target)
        {
            target = "";

            var reference = TargetReference.Match(property);
            if (!reference.Success) return false;

            target = $"targetBones.Array.data[{reference.Groups[1].Value}].transform";
            return true;
        }

        /// <summary>
        ///     A wrapper target is an <see cref="nadena.dev.modular_avatar.core.AvatarObjectReference" />, whose animated
        ///     object is a GameObject, while the built target is a Transform. Null stays null so an empty keyframe still
        ///     clears the field.
        /// </summary>
        private static Object? ToTransform(Object? value) => value switch
        {
            GameObject gameObject => gameObject.transform,
            Transform transform => transform,
            Component component => component.transform,
            _ => value
        };
    }
}
#endif
