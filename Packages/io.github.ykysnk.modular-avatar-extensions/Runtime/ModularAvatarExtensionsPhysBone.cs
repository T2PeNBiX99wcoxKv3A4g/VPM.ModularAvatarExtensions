#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     A phys bone that is built into a <see cref="VRCPhysBone" />.
    ///     <para>
    ///         The values are the ones the VRChat component has, with the same names and the same defaults, so the build
    ///         only has to copy them over. Every transform is an <see cref="AvatarObjectReference" /> instead, so the
    ///         wrapper keeps pointing at the right object when the avatar is moved or changed, and the reference is
    ///         turned into a real transform while the avatar is built.
    ///     </para>
    /// </summary>
    [AddComponentMenu("Modular Avatar EX/MAEX Phys Bone")]
    [DisallowMultipleComponent]
    public class ModularAvatarExtensionsPhysBone : AvatarMaexComponent
    {
        public AvatarObjectReference rootTransform = new();
        public List<AvatarObjectReference> ignoreTransforms = new();
        public bool ignoreOtherPhysBones = true;

        public VRCPhysBoneBase.IntegrationType integrationType = VRCPhysBoneBase.IntegrationType.Simplified;
        public Vector3 endpointPosition;
        public VRCPhysBoneBase.MultiChildType multiChildType = VRCPhysBoneBase.MultiChildType.Ignore;

        public float pull = 0.2f;
        public float spring = 0.2f;
        public float stiffness = 0.2f;
        public float gravity;
        public float gravityFalloff;

        public VRCPhysBoneBase.ImmobileType immobileType = VRCPhysBoneBase.ImmobileType.AllMotion;
        public float immobile;

        public VRCPhysBoneBase.AdvancedBool allowCollision = VRCPhysBoneBase.AdvancedBool.True;
        public VRCPhysBoneBase.PermissionFilter collisionFilter = new()
        {
            allowSelf = true,
            allowOthers = true,
            contentTypes = DynamicsUsageFlags.Everything
        };

        public float radius;
        public List<AvatarObjectReference> colliders = new();

        public VRCPhysBoneBase.LimitType limitType = VRCPhysBoneBase.LimitType.None;
        public float maxAngleX = 45f;
        public float maxAngleZ = 45f;
        public Vector3 limitRotation;
        public Vector3 staticFreezeAxis;

        public float maxStretch;
        public float maxSquish;
        public float stretchMotion;

        public VRCPhysBoneBase.AdvancedBool allowGrabbing = VRCPhysBoneBase.AdvancedBool.True;
        public VRCPhysBoneBase.PermissionFilter grabFilter = new()
        {
            allowSelf = true,
            allowOthers = true,
            contentTypes = DynamicsUsageFlags.Everything
        };

        public float grabMovement = 0.5f;

        public VRCPhysBoneBase.AdvancedBool allowPosing = VRCPhysBoneBase.AdvancedBool.True;
        public VRCPhysBoneBase.PermissionFilter poseFilter = new()
        {
            allowSelf = true,
            allowOthers = true,
            contentTypes = DynamicsUsageFlags.Everything
        };

        public bool snapToHand;

        public bool isAnimated;
        public bool resetWhenDisabled;
        public string parameter = "";
        public bool showGizmos = true;
        public float boneOpacity = 0.5f;
        public float limitOpacity = 0.5f;
    }
}
#endif