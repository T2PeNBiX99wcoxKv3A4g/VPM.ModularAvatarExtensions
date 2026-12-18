#if MAEX_VRCSDK3_BASE
using JetBrains.Annotations;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     A phys bone collider that is built into a <see cref="VRCPhysBoneCollider" />. The values are the ones the
    ///     VRChat component has; the root transform is an <see cref="AvatarObjectReference" /> like the wrapper of the
    ///     phys bone uses.
    /// </summary>
    [AddComponentMenu("Modular Avatar EX/MAEX Phys Bone Collider")]
    [DisallowMultipleComponent]
    [PublicAPI]
    public class ModularAvatarExtensionsPhysBoneCollider : AvatarMaexComponent
    {
        public AvatarObjectReference rootTransform = new();

        public VRCPhysBoneColliderBase.ShapeType shapeType = VRCPhysBoneColliderBase.ShapeType.Sphere;
        public bool insideBounds;
        public float radius = 0.5f;
        public float height = 2f;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public bool bonesAsSpheres;

        /// <summary>The colour the shape is drawn in, which is the green of the VRChat collider until it is changed.</summary>
        public Color gizmoColor = Color.green;

        public VRCPhysBoneBase.AdvancedBool globalCollision = VRCPhysBoneBase.AdvancedBool.False;
        public bool globalCollisionAllowSelf = true;
        public bool globalCollisionAllowOthers = true;
        public DynamicsUsageFlags globalCollisionFlags = DynamicsUsageFlags.Nothing;
    }
}
#endif