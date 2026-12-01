using System;
using System.Collections.Generic;
using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     Base of the constraint wrappers of this package.
    ///     <para>
    ///         A wrapper holds everything a Unity constraint and a VRChat constraint can hold, solves itself while the
    ///         avatar is edited (so the result is visible without entering play mode), and is replaced by the matching
    ///         real constraint when the avatar is built.
    ///     </para>
    /// </summary>
    public abstract class ModularAvatarExtensionsConstraintBase : AvatarMaexComponent
    {
        /// <summary>Whether the constraint is solved at all.</summary>
        public bool isActive = true;

        /// <summary>Overall weight of the constraint, 0 to 1.</summary>
        [Range(0f, 1f)] public float weight = 1f;

        /// <summary>Stops the constraint from changing the value, keeping what it currently holds.</summary>
        public bool locked;

        /// <summary>
        ///     Leaves the transform alone so it can be dragged by hand. Turning it off again keeps the object where it was
        ///     put when <see cref="rebakeOffsetsWhenUnfrozen" /> is on.
        /// </summary>
        public bool freeEdit;

        /// <summary>Solve in the local space of the object instead of world space. VRChat only.</summary>
        public bool solveInLocalSpace;

        /// <summary>Ignore the parent's movement while the constraint runs. VRChat only.</summary>
        public bool freezeToWorld;

        /// <summary>Recompute the offsets once the constraint is unfrozen again. VRChat only.</summary>
        public bool rebakeOffsetsWhenUnfrozen;

        /// <summary>How much the constraint smooths between frames. VRChat only, and not bounded to 1.</summary>
        public float smoothingFactor;

        /// <summary>Object the constraint is solved for. Empty means the object it sits on. VRChat only.</summary>
        public AvatarObjectReference? targetTransform;

        /// <summary>Objects the constrained value is taken from.</summary>
        public List<ConstraintSource> sources = new();

        private bool _wasFreeEdit;

        /// <summary>
        ///     Solves the constraint while the avatar is edited. Only the values that actually change are written: a
        ///     write that stores the value already there marks the object, and a prefab instance on top of it, as
        ///     modified again on every update.
        /// </summary>
        protected virtual void Update()
        {
            if (!isActive || !gameObject.IsSceneObject()) return;

            if (freeEdit)
            {
                _wasFreeEdit = true;
                return;
            }

            if (_wasFreeEdit)
            {
                _wasFreeEdit = false;
                if (rebakeOffsetsWhenUnfrozen) RebakeOffsets();
            }

            Solve();
        }

        protected abstract void Solve();

        /// <summary>Recomputes the offsets so the constraint keeps the transform it was left at.</summary>
        protected virtual void RebakeOffsets()
        {
        }

        /// <summary>Bakes the offsets so the constraint keeps the transform the object has right now.</summary>
        public virtual void ActivateConstraint() => RebakeOffsets();

        /// <summary>Resets the offsets to the values that leave what the sources give unchanged.</summary>
        public virtual void ZeroConstraint()
        {
        }

        protected readonly struct ResolvedSource
        {
            internal readonly Transform Transform;
            internal readonly float Weight;
            internal readonly ConstraintSource Source;

            internal ResolvedSource(Transform transform, ConstraintSource source)
            {
                Transform = transform;
                Weight = source.weight;
                Source = source;
            }
        }

        /// <summary>The sources that resolve to an object and carry a weight.</summary>
        protected List<ResolvedSource> ResolveSources()
        {
            var resolved = new List<ResolvedSource>();

            foreach (var source in sources)
            {
                if (source == null || source.weight <= 0f) continue;
                var obj = source.source?.Get(this);
                if (obj == null) continue;
                resolved.Add(new ResolvedSource(obj.transform, source));
            }

            return resolved;
        }

        protected static bool TryAveragePosition(IReadOnlyList<ResolvedSource> sources, out Vector3 value) =>
            TryAveragePosition(sources, source => source.Transform.position, out value);

        protected static bool TryAveragePosition(IReadOnlyList<ResolvedSource> sources,
            Func<ResolvedSource, Vector3> select, out Vector3 value)
        {
            var total = 0f;
            var sum = Vector3.zero;

            for (var i = 0; i < sources.Count; i++)
            {
                sum += select(sources[i]) * sources[i].Weight;
                total += sources[i].Weight;
            }

            value = total > 0f ? sum / total : Vector3.zero;
            return total > 0f;
        }

        protected static bool TryAverageRotation(IReadOnlyList<ResolvedSource> sources,
            Func<ResolvedSource, Quaternion> select, out Quaternion value)
        {
            var total = 0f;
            var average = Quaternion.identity;
            var any = false;

            for (var i = 0; i < sources.Count; i++)
            {
                var rotation = select(sources[i]);
                var weight = sources[i].Weight;
                if (!any)
                {
                    average = rotation;
                    total = weight;
                    any = true;
                    continue;
                }

                total += weight;
                average = Quaternion.Slerp(average, rotation, weight / total);
            }

            value = average;
            return any;
        }

        protected static bool TryAverageScale(IReadOnlyList<ResolvedSource> sources, out Vector3 value)
        {
            var total = 0f;
            var sum = Vector3.zero;

            for (var i = 0; i < sources.Count; i++)
            {
                sum += sources[i].Transform.lossyScale * sources[i].Weight;
                total += sources[i].Weight;
            }

            value = total > 0f ? sum / total : Vector3.one;
            return total > 0f;
        }

        protected void ApplyPosition(Vector3 value, BooleanVector3 affects, int decimals)
        {
            var current = transform.position.Round(decimals);
            var target = current;

            if (affects.x) target.x = value.x;
            if (affects.y) target.y = value.y;
            if (affects.z) target.z = value.z;

            target = target.Round(decimals);
            if (target.Equals(current)) return;

            transform.position = target;
        }

        protected void ApplyRotation(Quaternion value, BooleanVector3 affects, int decimals)
        {
            var current = transform.eulerAngles;
            var target = current;
            var euler = value.eulerAngles;

            if (affects.x) target.x = euler.x;
            if (affects.y) target.y = euler.y;
            if (affects.z) target.z = euler.z;

            target = target.Round(decimals);

            // Euler angles wrap at 360, so 359.9999 and 0.0001 are the same rotation; comparing the numbers directly
            // would rewrite the transform forever and keep the object (and its prefab instance) dirty.
            var tolerance = Mathf.Pow(10f, -decimals) * 0.5f;
            if (Mathf.Abs(Mathf.DeltaAngle(current.x, target.x)) <= tolerance &&
                Mathf.Abs(Mathf.DeltaAngle(current.y, target.y)) <= tolerance &&
                Mathf.Abs(Mathf.DeltaAngle(current.z, target.z)) <= tolerance) return;

            transform.eulerAngles = target;
        }

        protected void ApplyScale(Vector3 value, BooleanVector3 affects, int decimals)
        {
            var current = transform.lossyScale.Round(decimals);
            var target = current;

            if (affects.x) target.x = value.x;
            if (affects.y) target.y = value.y;
            if (affects.z) target.z = value.z;

            target = target.Round(decimals);
            if (target.Equals(current)) return;

            transform.SetLossyScale(target);
        }

        /// <summary>World up direction towards an object, or <paramref name="fallback" /> when there is no usable one.</summary>
        protected Vector3 UpDirection(Vector3 fallback, AvatarObjectReference? reference)
        {
            var up = reference?.Get(this);
            if (up == null) return fallback;

            var direction = up.transform.position - transform.position;
            return direction.sqrMagnitude < 1e-8f ? fallback : direction.normalized;
        }
    }
}
