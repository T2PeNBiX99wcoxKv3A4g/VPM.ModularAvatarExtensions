using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Parent Constraint")]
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
            if (locked) return;

            var sources = ResolveSources();

            if (TryAveragePosition(sources, source => source.Transform.TransformPoint(source.Source.positionOffset),
                    out var position))
                ApplyPosition(Vector3.LerpUnclamped(positionAtRest, position, weight), affectsPosition,
                    positionDecimals);

            if (TryAverageRotation(
                    sources, source => source.Transform.rotation * Quaternion.Euler(source.Source.rotationOffset),
                    out var rotation))
                ApplyRotation(Quaternion.SlerpUnclamped(Quaternion.Euler(rotationAtRest), rotation, weight),
                    affectsRotation, rotationDecimals);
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
