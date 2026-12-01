using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Scale Constraint")]
    public class ModularAvatarExtensionsScaleConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Scale used on the axes the constraint does not affect.</summary>
        public Vector3 scaleAtRest = Vector3.one;

        /// <summary>Scale multiplier applied to the scale taken from the sources.</summary>
        public Vector3 scaleOffset = Vector3.one;

        /// <summary>Axes the constraint writes to.</summary>
        public BooleanVector3 affectsScale = BooleanVector3.True;
    }
}
