using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [AddComponentMenu("Modular Avatar EX/Constraint/MAEX Rotation Constraint")]
    [ExecuteInEditMode]
    public class ModularAvatarExtensionsRotationConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Rotation used on the axes the constraint does not affect.</summary>
        public Vector3 rotationAtRest;

        /// <summary>Euler offset added to the rotation taken from the sources.</summary>
        public Vector3 rotationOffset;

        /// <summary>Axes the constraint writes to.</summary>
        public BooleanVector3 affectsRotation = BooleanVector3.True;

        /// <summary>Decimal places kept when writing the rotation. Lower values absorb more floating point noise.</summary>
        [SerializeField] [Range(0, 6)] private int rotationDecimals = 4;

        protected override void Solve()
        {
            var sources = ResolveSources();
            var value = TryAverageRotation(sources, SourceRotation, out var average)
                ? average
                : Quaternion.Euler(rotationAtRest);

            value *= Quaternion.Euler(rotationOffset);

            ApplyRotation(value, rotationAtRest, affectsRotation,
                rotationDecimals);
        }

        protected override void RebakeAtRest() => rotationAtRest = Target.localEulerAngles;

        protected override void RebakeOffsets()
        {
            if (!TryAverageRotation(ResolveSources(),
                    source => Quaternion.Inverse(SourceRotation(source)) * TargetRotation,
                    out var delta)) return;
            rotationOffset = delta.eulerAngles.DeltaAngle();
        }

        protected override void ResetOffsets() => rotationOffset = Vector3.zero;
    }
}