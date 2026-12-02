using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using nadena.dev.ndmf.animator;
using UnityEngine.Animations;
#if MAEX_VRCSDK3_BASE
using VRC.Dynamics;
using VRC.SDK3.Avatars;
using VRC.SDK3.Dynamics.Constraint.Components;
#endif

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    /// <summary>
    ///     Points the animation curves that animate a constraint wrapper at the constraint the build turns the wrapper
    ///     into.
    ///     <para>
    ///         The wrapper is destroyed while the avatar is built, so a curve that animates, say, its weight would be
    ///         left driving a component that no longer exists. Every property the built constraint has a counterpart
    ///         for is renamed to it; the editor-only flags and the preview helpers have none and are left where they
    ///         are, where they do nothing.
    ///     </para>
    ///     <para>
    ///         The names are the ones Unity's own inspectors animate, so the VRChat mapping can come from the VRChat
    ///         SDK's own converter instead of being repeated here.
    ///     </para>
    /// </summary>
    internal static class ConstraintAnimationRetargeter
    {
        /// <summary>An entry of the sources list: <c>sources.Array.data[0].weight</c>.</summary>
        private static readonly Regex SourceEntry =
            new(@"^sources\.Array\.data\[(\d+)\]\.(.+)$", RegexOptions.Compiled);

        /// <summary>A component of an offset of an entry of the sources list.</summary>
        private static readonly Regex SourceOffset =
            new(@"^(positionOffset|rotationOffset)\.([xyz])$", RegexOptions.Compiled);

        /// <summary>The properties a wrapper has and the constraint it becomes has too, by wrapper type.</summary>
        private static readonly Dictionary<Type, (Type UnityType, Dictionary<string, string> Properties)> Bindings =
            new()
            {
                [typeof(ModularAvatarExtensionsPositionConstraint)] = (typeof(PositionConstraint), Position()),
                [typeof(ModularAvatarExtensionsRotationConstraint)] = (typeof(RotationConstraint), Rotation()),
                [typeof(ModularAvatarExtensionsScaleConstraint)] = (typeof(ScaleConstraint), Scale()),
                [typeof(ModularAvatarExtensionsParentConstraint)] = (typeof(ParentConstraint), Parent()),
                [typeof(ModularAvatarExtensionsLookAtConstraint)] = (typeof(LookAtConstraint), LookAt()),
                [typeof(ModularAvatarExtensionsAimConstraint)] = (typeof(AimConstraint), Aim())
            };

        /// <summary>Points one clip's wrapper curves at the constraint their wrapper becomes.</summary>
        internal static void Retarget(VirtualClip clip)
        {
            if (clip == null) return;

            foreach (var binding in clip.GetFloatCurveBindings().ToList())
            {
                if (!TryGetTarget(binding.type, binding.propertyName, out var type, out var property)) continue;
                if (type == binding.type && property == binding.propertyName) continue;

                var curve = clip.GetFloatCurve(binding);
                clip.SetFloatCurve(new()
                {
                    path = binding.path,
                    type = type,
                    propertyName = property
                }, curve);
                clip.SetFloatCurve(binding, null);
            }
        }

        /// <summary>Points the clips of every object path at the constraints the wrappers on those objects become.</summary>
        internal static void Retarget(AnimationIndex index, IEnumerable<string> objectPaths)
        {
            var clips = objectPaths
                .SelectMany(path => index.GetClipsForObjectPath(path))
                .Distinct()
                .ToList();

            foreach (var clip in clips) Retarget(clip);
        }

        /// <summary>
        ///     The type and property name an animated property of a wrapper becomes, when the built constraint has a
        ///     counterpart for it.
        /// </summary>
        internal static bool TryGetTarget(Type wrapperType, string property, out Type targetType,
            out string targetProperty)
        {
            targetType = typeof(object);
            targetProperty = "";

            if (!Bindings.TryGetValue(wrapperType, out var binding)) return false;

            if (TryGetSourceUnityProperty(property, out var sourceProperty, out var sourceIndex))
            {
#if MAEX_VRCSDK3_BASE
                // A VRChat constraint can only animate the first few of its sources; asking the SDK past that would
                // only log an error for a curve that cannot be redirected.
                if (sourceIndex >= VRCConstraintSourceKeyableList.MaxFlatLength) return false;
#endif
                return TryTranslate(binding.UnityType, sourceProperty, out targetType, out targetProperty);
            }

            if (binding.Properties.TryGetValue(property, out var unityProperty))
                return TryTranslate(binding.UnityType, unityProperty, out targetType, out targetProperty);

#if MAEX_VRCSDK3_BASE
            // The three or four knobs only a VRChat constraint has.
            if (VrChatTypes.TryGetValue(wrapperType, out var vrChatType) &&
                VrChatOnlyProperties.TryGetValue(property, out var vrChatProperty))
            {
                targetType = vrChatType;
                targetProperty = vrChatProperty;
                return true;
            }
#endif

            return false;
        }

        /// <summary>The name the property has on the Unity constraint, which is what both targets are derived from.</summary>
        private static bool TryGetSourceUnityProperty(string property, out string unityProperty, out int index)
        {
            unityProperty = "";
            index = -1;

            var entry = SourceEntry.Match(property);
            if (!entry.Success) return false;
            if (!int.TryParse(entry.Groups[1].Value, out index)) return false;

            var field = entry.Groups[2].Value;
            if (field == "weight")
            {
                unityProperty = $"m_Sources.Array.data[{index}].weight";
                return true;
            }

            var offset = SourceOffset.Match(field);
            if (!offset.Success) return false;

            var array = offset.Groups[1].Value == "positionOffset" ? "m_TranslationOffsets" : "m_RotationOffsets";
            unityProperty = $"{array}.Array.data[{index}].{offset.Groups[2].Value}";
            return true;
        }

        /// <summary>Turns a Unity constraint property into the same property of the constraint that gets built.</summary>
        private static bool TryTranslate(Type unityType, string unityProperty, out Type targetType,
            out string targetProperty)
        {
#if MAEX_VRCSDK3_BASE
            if (AvatarDynamicsSetup.TryGetSubstituteAnimationBinding(unityType, unityProperty, out var vrChatType,
                    out var vrChatProperty, out _))
            {
                targetType = vrChatType;
                targetProperty = vrChatProperty;
                return true;
            }

            targetType = typeof(object);
            targetProperty = "";
            return false;
#else
            targetType = unityType;
            targetProperty = unityProperty;
            return true;
#endif
        }

        private static Dictionary<string, string> Common() => new()
        {
            // A component's own enabled state is animated under its serialized name on both sides.
            ["m_Enabled"] = "m_Enabled",
            [nameof(ModularAvatarExtensionsConstraintBase.isActive)] = "m_Active",
            [nameof(ModularAvatarExtensionsConstraintBase.weight)] = "m_Weight",
            [nameof(ModularAvatarExtensionsConstraintBase.locked)] = "m_IsLocked"
        };

        private static Dictionary<string, string> Position()
        {
            var map = Common();
            Vectors(map, nameof(ModularAvatarExtensionsPositionConstraint.positionAtRest), "m_TranslationAtRest");
            Vectors(map, nameof(ModularAvatarExtensionsPositionConstraint.positionOffset), "m_TranslationOffset");
            Axes(map, nameof(ModularAvatarExtensionsPositionConstraint.affectsPosition), "m_AffectTranslation");
            return map;
        }

        private static Dictionary<string, string> Rotation()
        {
            var map = Common();
            Vectors(map, nameof(ModularAvatarExtensionsRotationConstraint.rotationAtRest), "m_RotationAtRest");
            Vectors(map, nameof(ModularAvatarExtensionsRotationConstraint.rotationOffset), "m_RotationOffset");
            Axes(map, nameof(ModularAvatarExtensionsRotationConstraint.affectsRotation), "m_AffectRotation");
            return map;
        }

        private static Dictionary<string, string> Scale()
        {
            var map = Common();
            Vectors(map, nameof(ModularAvatarExtensionsScaleConstraint.scaleAtRest), "m_ScaleAtRest");
            Vectors(map, nameof(ModularAvatarExtensionsScaleConstraint.scaleOffset), "m_ScaleOffset");
            Axes(map, nameof(ModularAvatarExtensionsScaleConstraint.affectsScale), "m_AffectScaling");
            return map;
        }

        private static Dictionary<string, string> Parent()
        {
            var map = Common();
            Vectors(map, nameof(ModularAvatarExtensionsParentConstraint.positionAtRest), "m_TranslationAtRest");
            Vectors(map, nameof(ModularAvatarExtensionsParentConstraint.rotationAtRest), "m_RotationAtRest");
            Axes(map, nameof(ModularAvatarExtensionsParentConstraint.affectsPosition), "m_AffectTranslation");
            Axes(map, nameof(ModularAvatarExtensionsParentConstraint.affectsRotation), "m_AffectRotation");
            return map;
        }

        private static Dictionary<string, string> LookAt()
        {
            var map = Common();
            Vectors(map, nameof(ModularAvatarExtensionsLookAtConstraint.rotationAtRest), "m_RotationAtRest");
            Vectors(map, nameof(ModularAvatarExtensionsLookAtConstraint.rotationOffset), "m_RotationOffset");
            map[nameof(ModularAvatarExtensionsLookAtConstraint.roll)] = "m_Roll";
            map[nameof(ModularAvatarExtensionsLookAtConstraint.useUpTransform)] = "m_UseUpObject";
            return map;
        }

        private static Dictionary<string, string> Aim()
        {
            var map = Common();
            Vectors(map, nameof(ModularAvatarExtensionsAimConstraint.rotationAtRest), "m_RotationAtRest");
            Vectors(map, nameof(ModularAvatarExtensionsAimConstraint.rotationOffset), "m_RotationOffset");
            Vectors(map, nameof(ModularAvatarExtensionsAimConstraint.aimAxis), "m_AimVector");
            Vectors(map, nameof(ModularAvatarExtensionsAimConstraint.upAxis), "m_UpVector");
            Vectors(map, nameof(ModularAvatarExtensionsAimConstraint.worldUpVector), "m_WorldUpVector");
            map[nameof(ModularAvatarExtensionsAimConstraint.worldUp)] = "m_UpType";
            Axes(map, nameof(ModularAvatarExtensionsAimConstraint.affectsRotation), "m_AffectRotation");
            return map;
        }

        /// <summary>Adds the three components of a vector property, which a curve animates one at a time.</summary>
        private static void Vectors(Dictionary<string, string> map, string property, string unityProperty)
        {
            foreach (var axis in new[]
                     {
                         "x", "y", "z"
                     })
                map[$"{property}.{axis}"] = $"{unityProperty}.{axis}";
        }

        private static void Axes(Dictionary<string, string> map, string property, string unityProperty)
        {
            map[$"{property}.x"] = unityProperty + "X";
            map[$"{property}.y"] = unityProperty + "Y";
            map[$"{property}.z"] = unityProperty + "Z";
        }

#if MAEX_VRCSDK3_BASE
        private static readonly Dictionary<Type, Type> VrChatTypes = new()
        {
            [typeof(ModularAvatarExtensionsPositionConstraint)] = typeof(VRCPositionConstraint),
            [typeof(ModularAvatarExtensionsRotationConstraint)] = typeof(VRCRotationConstraint),
            [typeof(ModularAvatarExtensionsScaleConstraint)] = typeof(VRCScaleConstraint),
            [typeof(ModularAvatarExtensionsParentConstraint)] = typeof(VRCParentConstraint),
            [typeof(ModularAvatarExtensionsLookAtConstraint)] = typeof(VRCLookAtConstraint),
            [typeof(ModularAvatarExtensionsAimConstraint)] = typeof(VRCAimConstraint)
        };

        private static readonly Dictionary<string, string> VrChatOnlyProperties = new()
        {
            [nameof(ModularAvatarExtensionsConstraintBase.smoothingFactor)] =
                nameof(VRCConstraintBase.SmoothingFactor),
            [nameof(ModularAvatarExtensionsConstraintBase.solveInLocalSpace)] =
                nameof(VRCConstraintBase.SolveInLocalSpace),
            [nameof(ModularAvatarExtensionsConstraintBase.freezeToWorld)] = nameof(VRCConstraintBase.FreezeToWorld),
            [nameof(ModularAvatarExtensionsConstraintBase.rebakeOffsetsWhenUnfrozen)] =
                nameof(VRCConstraintBase.RebakeOffsetsWhenUnfrozen)
        };
#endif
    }
}