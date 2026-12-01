using io.github.ykysnk.utils.NonUdon;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Look At Constraint")]
    [ExecuteInEditMode]
    public class ModularAvatarExtensionsLookAtConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Rotation used on the axes the constraint does not affect.</summary>
        public Vector3 rotationAtRest;

        /// <summary>Euler offset added to the rotation taken from the sources.</summary>
        public Vector3 rotationOffset;

        /// <summary>Roll around the look direction, in degrees.</summary>
        [Range(-180f, 180f)] public float roll;

        /// <summary>Keep the object's up direction pointing at <see cref="upTransform" />.</summary>
        public bool useUpTransform;

        /// <summary>Up direction to use when <see cref="useUpTransform" /> is on.</summary>
        public AvatarObjectReference? upTransform;

        /// <summary>Decimal places kept when writing the rotation.</summary>
        [SerializeField] [Range(0, 6)] private int rotationDecimals = 4;

        protected override void Solve()
        {
            if (locked) return;
            if (!TryAveragePosition(ResolveSources(), out var point)) return;

            var direction = point - transform.position;
            if (direction.sqrMagnitude < 1e-8f) return;

            var up = useUpTransform ? UpDirection(Vector3.up, upTransform) : Vector3.up;
            var value = Quaternion.LookRotation(direction, up) * Quaternion.Euler(0f, 0f, roll);
            value *= Quaternion.Euler(rotationOffset);

            ApplyRotation(Quaternion.Slerp(Quaternion.Euler(rotationAtRest), value, weight), BooleanVector3.True,
                rotationDecimals);
        }
    }
}
