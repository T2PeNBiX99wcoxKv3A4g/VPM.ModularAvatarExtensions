using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Parent Constraint")]
    public class ModularAvatarExtensionsParentConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Position used on the axes the constraint does not affect.</summary>
        public Vector3 positionAtRest;

        /// <summary>Rotation used on the axes the constraint does not affect.</summary>
        public Vector3 rotationAtRest;

        /// <summary>Axes the constraint writes the position to.</summary>
        public BooleanVector3 affectsPosition = BooleanVector3.True;

        /// <summary>Axes the constraint writes the rotation to.</summary>
        public BooleanVector3 affectsRotation = BooleanVector3.True;

        // A parent constraint takes its offset from each source, not from one value on the component: that is how both
        // the VRChat and the Unity constraint store it, in ConstraintSource.positionOffset / rotationOffset.
    }
}
