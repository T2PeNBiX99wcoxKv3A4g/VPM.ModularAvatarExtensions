using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Look At Constraint")]
    public class ModularAvatarExtensionsLookAtConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Rotation used on the axes the constraint does not affect.</summary>
        public Vector3 rotationAtRest;

        /// <summary>Euler offset added to the rotation taken from the sources.</summary>
        public Vector3 rotationOffset;

        /// <summary>Roll around the look direction, in degrees.</summary>
        [Range(-180f, 180f)] public float roll;

        /// <summary>Keep the object's up direction pointing at <see cref="upTransform" />.</summary>
        public bool useUpTransform;

        /// <summary>Up direction to use when <see cref="useUpTransform" /> is on.</summary>
        public AvatarObjectReference? upTransform;
    }
}
