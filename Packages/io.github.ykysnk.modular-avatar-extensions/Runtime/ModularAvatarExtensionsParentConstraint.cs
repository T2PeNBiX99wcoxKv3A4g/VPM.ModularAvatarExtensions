using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/Constraint/MAEX Parent Constraint")]
    [ExecuteInEditMode]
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

        /// <summary>Decimal places kept when writing the position.</summary>
        [SerializeField] [Range(0, 6)] private int positionDecimals = 4;

        /// <summary>Decimal places kept when writing the rotation.</summary>
        [SerializeField] [Range(0, 6)] private int rotationDecimals = 4;

        // The offset of a parent constraint belongs to each source, which is where both the VRChat and the Unity
        // constraint keep it: ConstraintSource.positionOffset / rotationOffset.

        protected override void Solve()
        {
            var sources = ResolveSources();

            if (TryAveragePosition(sources, SourcePoint, out var position))
                ApplyPosition(Vector3.LerpUnclamped(positionAtRest, position, weight), affectsPosition,
                    positionDecimals);

            if (TryAverageRotation(
                    sources, source => SourceRotation(source) * Quaternion.Euler(source.Source.rotationOffset),
                    out var rotation))
                ApplyRotation(Quaternion.SlerpUnclamped(Quaternion.Euler(rotationAtRest), rotation, weight),
                    affectsRotation, rotationDecimals);
        }

        /// <summary>
        ///     Where a source puts the object: its position plus the offset turned by its rotation, both read in the
        ///     space the constraint solves in. The offset is not scaled by the source, which is how both the Unity and
        ///     the VRChat constraint read it.
        /// </summary>
        private Vector3 SourcePoint(ResolvedSource source)
        {
            var rotation = SourceRotation(source);
            return SourcePosition(source) + rotation * source.Source.positionOffset;
        }

        /// <summary>
        ///     Bakes the offsets so the constraint keeps the position and rotation the object has right now. Every
        ///     source takes the same delta in its own space, so the average lands back on the object.
        /// </summary>
        protected override void RebakeOffsets()
        {
            var sources = ResolveSources();
            if (sources.Count == 0) return;

            if (TryAveragePosition(sources, SourcePoint, out var position))
            {
                var delta = TargetPosition - position;
                foreach (var source in sources)
                    source.Source.positionOffset += Quaternion.Inverse(SourceRotation(source)) * delta;
            }

            if (TryAverageRotation(
                    sources, source => SourceRotation(source) * Quaternion.Euler(source.Source.rotationOffset),
                    out var rotation))
            {
                var delta = TargetRotation * Quaternion.Inverse(rotation);
                foreach (var source in sources)
                {
                    var sourceRotation = SourceRotation(source);
                    var local = Quaternion.Inverse(sourceRotation) * delta * sourceRotation;
                    source.Source.rotationOffset += local.eulerAngles.DeltaAngle();
                }
            }
        }

        public override void ZeroConstraint()
        {
            foreach (var source in sources)
            {
                if (source == null) continue;
                source.positionOffset = Vector3.zero;
                source.rotationOffset = Vector3.zero;
            }
        }
    }
}
