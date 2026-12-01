using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Rotation Constraint")]
    public class ModularAvatarExtensionsRotationConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Rotation used on the axes the constraint does not affect.</summary>
        public Vector3 rotationAtRest;

        /// <summary>Euler offset added to the rotation taken from the sources.</summary>
        public Vector3 rotationOffset;

        /// <summary>Axes the constraint writes to.</summary>
        public BooleanVector3 affectsRotation = BooleanVector3.True;
    }
}
