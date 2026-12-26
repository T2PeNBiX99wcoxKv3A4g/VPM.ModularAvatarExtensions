using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [AddComponentMenu("Modular Avatar EX/Constraint/MAEX Aim Constraint")]
    [ExecuteInEditMode]
    public class ModularAvatarExtensionsAimConstraint : ModularAvatarExtensionsConstraintBase
    {
        /// <summary>Rotation used on the axes the constraint does not affect.</summary>
        public Vector3 rotationAtRest;

        /// <summary>Euler offset added to the rotation taken from the sources.</summary>
        public Vector3 rotationOffset;

        /// <summary>Local axis that is pointed at the sources.</summary>
        public Vector3 aimAxis = Vector3.forward;

        /// <summary>Local axis that is kept pointing up.</summary>
        public Vector3 upAxis = Vector3.up;

        /// <summary>Where the up direction comes from.</summary>
        public ModularAvatarExtensionsWorldUpType worldUp = ModularAvatarExtensionsWorldUpType.SceneUp;

        /// <summary>Up direction used by <see cref="ModularAvatarExtensionsWorldUpType.Vector" />.</summary>
        public Vector3 worldUpVector = Vector3.up;

        /// <summary>Object the up direction is taken from, for the object up modes.</summary>
        public AvatarObjectReference? worldUpTransform;

        /// <summary>Axes the constraint writes.</summary>
        public BooleanVector3 affectsRotation = BooleanVector3.True;

        /// <summary>Decimal places kept when writing the rotation.</summary>
        [SerializeField] [Range(0, 6)] private int rotationDecimals = 4;

        protected override void Solve()
        {
            if (!TryLookRotation(out var value)) return;

            ApplyRotation(value * Quaternion.Euler(rotationOffset), rotationAtRest, affectsRotation,
                rotationDecimals);
        }

        /// <summary>The rotation that points <see cref="aimAxis" /> at the sources, before the offset and the weight.</summary>
        private bool TryLookRotation(out Quaternion value)
        {
            value = Quaternion.identity;
            if (!TryAveragePosition(ResolveSources(), out var point)) return false;

            var direction = point - TargetPosition;
            if (direction.sqrMagnitude < 1e-8f) return false;

            var up = worldUp switch
            {
                ModularAvatarExtensionsWorldUpType.SceneUp => Vector3.up,
                ModularAvatarExtensionsWorldUpType.ObjectUp => UpDirection(upAxis, worldUpTransform),
                ModularAvatarExtensionsWorldUpType.ObjectRotationUp => ObjectRotationUp(),
                ModularAvatarExtensionsWorldUpType.Vector => worldUpVector.sqrMagnitude < 1e-8f
                    ? Vector3.up
                    : worldUpVector.normalized,
                _ => upAxis.sqrMagnitude < 1e-8f ? Vector3.up : upAxis.normalized
            };

            value = Quaternion.LookRotation(direction, up);

            // LookRotation points the object's forward axis at the sources; rotate the aim axis onto forward so the
            // configured axis is the one that ends up pointing there.
            if (aimAxis.sqrMagnitude > 1e-8f)
                value *= Quaternion.FromToRotation(aimAxis.normalized, Vector3.forward);

            return true;
        }

        protected override void RebakeAtRest() => rotationAtRest = Target.localEulerAngles;

        protected override void RebakeOffsets()
        {
            if (!TryLookRotation(out var value)) return;
            rotationOffset = (Quaternion.Inverse(value) * TargetRotation).eulerAngles.DeltaAngle();
        }

        protected override void ResetOffsets() => rotationOffset = Vector3.zero;

        /// <summary>Up axis taken from the up object's own rotation rather than from its position.</summary>
        private Vector3 ObjectRotationUp()
        {
            var up = worldUpTransform?.Get(this);
            var axis = upAxis.sqrMagnitude < 1e-8f ? Vector3.up : upAxis.normalized;
            if (up == null) return axis;

            var upRotation = solveInLocalSpace ? up.transform.localRotation : up.transform.rotation;
            var direction = upRotation * axis;
            return direction.sqrMagnitude < 1e-8f ? axis : direction.normalized;
        }
    }
}