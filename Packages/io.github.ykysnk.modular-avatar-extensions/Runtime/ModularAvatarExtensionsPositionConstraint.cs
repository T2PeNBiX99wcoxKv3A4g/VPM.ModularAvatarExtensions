using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Position Constraint")]
    public class ModularAvatarExtensionsPositionConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Position used on the axes the constraint does not affect.</summary>
        public Vector3 positionAtRest;

        /// <summary>Offset added to the position taken from the sources.</summary>
        public Vector3 positionOffset;

        /// <summary>Axes the constraint writes to.</summary>
        public BooleanVector3 affectsPosition = BooleanVector3.True;
    }
}
