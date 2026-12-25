using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [AddComponentMenu("Modular Avatar EX/Constraint/MAEX Position Constraint")]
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
            var sources = ResolveSources();
            var atRest = LocalPositionToSolveSpace(positionAtRest);
            var value = TryAveragePosition(sources, out var average)
                ? average + LocalVectorToSolveSpace(positionOffset)
                : atRest;

            ApplyPosition(Vector3.LerpUnclamped(atRest, value, weight), affectsPosition,
                positionDecimals);
        }

        protected override void RebakeAtRest() => positionAtRest = Target.localPosition;

        protected override void RebakeOffsets()
        {
            if (!TryAveragePosition(ResolveSources(), out var average)) return;

            // The offset is in the driven object's parent space, the same space VRChat keeps it in.
            var target = Target;
            var averageLocal = solveInLocalSpace || target.parent == null
                ? average
                : target.parent.InverseTransformPoint(average);
            positionOffset = target.localPosition - averageLocal;
        }

        public override void ZeroConstraint() => positionOffset = Vector3.zero;
    }
}