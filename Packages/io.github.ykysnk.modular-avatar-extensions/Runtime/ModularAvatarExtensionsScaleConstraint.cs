using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [AddComponentMenu("Modular Avatar EX/Constraint/MAEX Scale Constraint")]
    [ExecuteInEditMode]
    public class ModularAvatarExtensionsScaleConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Scale used on the axes the constraint does not affect.</summary>
        public Vector3 scaleAtRest = Vector3.one;

        /// <summary>Scale multiplier applied to the scale taken from the sources.</summary>
        public Vector3 scaleOffset = Vector3.one;

        /// <summary>Axes the constraint writes to.</summary>
        public BooleanVector3 affectsScale = BooleanVector3.True;

        /// <summary>Decimal places kept when writing the scale. Lower values absorb more floating point noise.</summary>
        [SerializeField] [Range(0, 6)] private int scaleDecimals = 4;

        protected override void Solve()
        {
            var sources = ResolveSources();
            if (sources.Count == 0) return;

            var atRest = LocalScaleToSolveSpace(scaleAtRest);
            if (!TryAverageScale(sources, out var average)) return;

            ApplyScale(Vector3.LerpUnclamped(atRest, Vector3.Scale(average, scaleOffset), weight), affectsScale,
                scaleDecimals);
        }

        protected override void RebakeAtRest() => scaleAtRest = Target.localScale;

        protected override void RebakeOffsets()
        {
            if (!TryAverageScale(ResolveSources(), out var average)) return;
            scaleOffset = TargetScale.Divide(average);
        }

        protected override void ResetOffsets() => scaleOffset = Vector3.one;
    }
}