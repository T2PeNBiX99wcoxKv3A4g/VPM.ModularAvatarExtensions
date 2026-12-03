#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using VRC.Dynamics;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     The values a contact sender and a contact receiver have in common, with the same names and the same defaults
    ///     as the VRChat components. The root transform is an <see cref="AvatarObjectReference" /> so the contact stays
    ///     on the object it names while the avatar is being edited.
    /// </summary>
    public abstract class ModularAvatarExtensionsContactBase : AvatarMaexComponent
    {
        public AvatarObjectReference rootTransform = new();

        public ContactBase.ShapeType shapeType = ContactBase.ShapeType.Sphere;
        public float radius = 0.5f;
        public float height = 2f;
        public Vector3 size = Vector3.one;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public bool localOnly;
        public DynamicsUsageFlags contentTypes = DynamicsUsageFlags.Everything;
        public List<string> collisionTags = new();

        /// <summary>Whether the shape is drawn in the scene view at all.</summary>
        public bool showGizmos = true;

        /// <summary>The colour the shape is drawn in, whose default the kind of contact decides.</summary>
        public abstract Color GizmoColor { get; }
    }
}
#endif