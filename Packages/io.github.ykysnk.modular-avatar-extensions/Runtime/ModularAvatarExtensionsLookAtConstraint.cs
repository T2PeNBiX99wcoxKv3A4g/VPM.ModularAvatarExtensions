using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [AddComponentMenu("Modular Avatar EX/Constraint/MAEX Look At Constraint")]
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
            if (!TryBaseRotation(out var value)) return;

            ApplyRotation(value * Quaternion.Euler(rotationOffset), rotationAtRest, BooleanVector3.True,
                rotationDecimals);
        }

        /// <summary>The rotation that looks at the sources, before the offset and the weight are applied.</summary>
        private bool TryBaseRotation(out Quaternion value)
        {
            value = Quaternion.identity;
            if (!TryAveragePosition(ResolveSources(), out var point)) return false;

            var direction = point - TargetPosition;
            if (direction.sqrMagnitude < 1e-8f) return false;

            var up = useUpTransform ? UpDirection(Vector3.up, upTransform) : Vector3.up;
            // Roll is measured the way the Unity and the VRChat constraint measure it, which is the other way round
            // from a positive rotation around the object's forward axis.
            value = Quaternion.LookRotation(direction, up) * Quaternion.Euler(0f, 0f, -roll);
            return true;
        }

        protected override void RebakeAtRest() => rotationAtRest = Target.localEulerAngles;

        protected override void RebakeOffsets()
        {
            if (!TryBaseRotation(out var value)) return;
            rotationOffset = (Quaternion.Inverse(value) * TargetRotation).eulerAngles.DeltaAngle();
        }

        protected override void ResetOffsets()
        {
            rotationOffset = Vector3.zero;
            roll = 0f;
        }
    }
}