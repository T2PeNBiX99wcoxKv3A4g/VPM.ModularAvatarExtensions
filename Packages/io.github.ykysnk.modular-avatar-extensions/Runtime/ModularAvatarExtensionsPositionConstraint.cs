using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Position Constraint")]
    [ExecuteInEditMode]
    public class ModularAvatarExtensionsPositionConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Position used on the axes the constraint does not affect.</summary>
        public Vector3 positionAtRest;

        /// <summary>Offset added to the position taken from the sources.</summary>
        public Vector3 positionOffset;

        /// <summary>Axes the constraint writes to.</summary>
        public BooleanVector3 affectsPosition = BooleanVector3.True;

        /// <summary>Decimal places kept when writing the position. Lower values absorb more floating point noise.</summary>
        [SerializeField] [Range(0, 6)] private int positionDecimals = 4;

        protected override void Solve()
        {
            if (locked) return;

            var sources = ResolveSources();
            var value = TryAveragePosition(sources, out var average) ? average : positionAtRest;

            ApplyPosition(Vector3.LerpUnclamped(positionAtRest, value + positionOffset, weight), affectsPosition,
                positionDecimals);
        }

        protected override void RebakeOffsets()
        {
            if (!TryAveragePosition(ResolveSources(), out var average)) return;
            positionOffset = transform.position - average;
        }

        public override void ZeroConstraint() => positionOffset = Vector3.zero;
    }
}
