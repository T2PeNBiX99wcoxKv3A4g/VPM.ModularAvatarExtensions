using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Rotation Constraint")]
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
            if (locked) return;

            var sources = ResolveSources();
            var value = TryAverageRotation(sources, source => source.Transform.rotation, out var average)
                ? average
                : Quaternion.Euler(rotationAtRest);

            value *= Quaternion.Euler(rotationOffset);

            ApplyRotation(Quaternion.SlerpUnclamped(Quaternion.Euler(rotationAtRest), value, weight), affectsRotation,
                rotationDecimals);
        }

        protected override void RebakeOffsets()
        {
            if (!TryAverageRotation(ResolveSources(), source => source.Transform.rotation, out var average)) return;
            rotationOffset = (Quaternion.Inverse(average) * transform.rotation).eulerAngles.DeltaAngle();
        }

        public override void ZeroConstraint() => rotationOffset = Vector3.zero;
    }
}
