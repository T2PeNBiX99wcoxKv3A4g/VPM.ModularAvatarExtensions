using System;
using System.Collections.Generic;
using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using nadena.dev.modular_avatar.core;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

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

        /// <summary>
        ///     Overall weight of the constraint. It is not clamped to 0..1: Free Edit lets any value be typed in, so the
        ///     editor preview blends with it instead of silently capping it.
        /// </summary>
        public float weight = 1f;

        /// <summary>
        ///     Keeps the offsets as they are, so the constraint goes on driving the object even when it is moved. While
        ///     this is off the offsets follow the object, which is what the Unity and the VRChat constraint do: moving
        ///     the object in the editor keeps it where it was put instead of letting the next solve pull it back.
        /// </summary>
        public bool locked;

        /// <summary>
        ///     Lets the weight be typed as any value instead of being limited to 0..1. The inspector swaps the weight
        ///     slider for a plain number field while it is on; the solver blends with whatever value is there.
        /// </summary>
        public bool freeEdit;

        /// <summary>
        ///     Solve in local space instead of world space. VRChat only: the sources are read at their own local position,
        ///     rotation and scale, and the result is written to the local transform of the driven object. The preview
        ///     solves the same way.
        /// </summary>
        public bool solveInLocalSpace;

        /// <summary>
        ///     Ignore the sources and keep the world pose, so the object does not follow anything until this is turned
        ///     off. VRChat only, and the preview holds the pose the same way.
        /// </summary>
        public bool freezeToWorld;

        /// <summary>
        ///     Bake the offsets while unfreezing, so the object stays where it froze instead of jumping back to where
        ///     the sources put it. VRChat only; the preview does the same when <see cref="freezeToWorld" /> is cleared.
        /// </summary>
        public bool rebakeOffsetsWhenUnfrozen;

        /// <summary>
        ///     How long the constraint takes to move to its target instead of snapping there. VRChat only, and not
        ///     bounded to 1. The preview shows the pose it settles on, not the frames it spends getting there.
        /// </summary>
        public float smoothingFactor;

        /// <summary>
        ///     Object the constraint drives. Empty means the object it sits on. VRChat only, and the preview drives the
        ///     same object.
        /// </summary>
        public AvatarObjectReference? targetTransform;

        /// <summary>
        ///     Keeps the constraint out of the build: nothing is converted from it, and the component itself goes with
        ///     the other editor-only components. The object keeps whatever the preview moved it to, which is what makes
        ///     a constraint that only exists to place something while the avatar is assembled worth having.
        /// </summary>
        public bool editorOnly;

        /// <summary>Objects the constrained value is taken from.</summary>
        public List<ConstraintSource> sources = new();

        private bool _hasSolved;
        private Vector3 _solvedPosition;
        private Quaternion _solvedRotation;
        private Vector3 _solvedScale;
        private bool _wasFrozen;
        private Vector3 _frozenPosition;
        private Quaternion _frozenRotation;
        private Vector3 _frozenScale;

        /// <summary>
        ///     Transform the constraint drives. Empty <see cref="targetTransform" /> means the object this component sits
        ///     on, which is also what VRChat does with an empty target.
        /// </summary>
        protected Transform Target => targetTransform?.Get(this)?.transform ?? transform;

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            var target = targetTransform?.Get(this)?.transform;
            if (target == null || target == transform) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(target.position, 0.025f);
        }
#endif

        /// <summary>Position of the driven object in the space the constraint solves in.</summary>
        protected Vector3 TargetPosition
        {
            get
            {
                var target = Target;
                return solveInLocalSpace ? target.localPosition : target.position;
            }
        }

        /// <summary>Rotation of the driven object in the space the constraint solves in.</summary>
        protected Quaternion TargetRotation
        {
            get
            {
                var target = Target;
                return solveInLocalSpace ? target.localRotation : target.rotation;
            }
        }

        /// <summary>Scale of the driven object in the space the constraint solves in.</summary>
        protected Vector3 TargetScale
        {
            get
            {
                var target = Target;
                return solveInLocalSpace ? target.localScale : target.lossyScale;
            }
        }

        /// <summary>
        ///     Solves the constraint while the avatar is edited. Only the values that actually change are written: a
        ///     write that stores the value already there marks the object, and a prefab instance on top of it, as
        ///     modified again on every update.
        /// </summary>
        protected virtual void Update()
        {
            if (!isActive || !gameObject.IsSceneObject())
            {
                _wasFrozen = false;
                return;
            }

            // Frozen, the constraint ignores its sources and keeps the world pose, which is what the VRChat one does.
            if (freezeToWorld)
            {
                if (!_wasFrozen)
                {
                    var frozen = Target;
                    _frozenPosition = frozen.position;
                    _frozenRotation = frozen.rotation;
                    _frozenScale = frozen.lossyScale;
                }

                _wasFrozen = true;
                _hasSolved = false;
                HoldFrozenPose();
                return;
            }

            // Unfreezing can bake the offsets first, so the object stays where it was instead of jumping back.
            if (_wasFrozen)
            {
                _wasFrozen = false;
                if (rebakeOffsetsWhenUnfrozen) RebakeOffsets();
            }

            // Unlocked, the offsets belong to the object: a move made in the editor is kept by baking it into them,
            // the way the Unity and the VRChat constraint do it. Locked, the offsets stay and the solve wins. Offsets
            // are only ever baked while editing; in play mode they are fixed and the solve keeps the object.
            if (!locked && !Application.isPlaying && _hasSolved && WasMovedSinceLastSolve()) RebakeOffsets();

            Solve();
            RecordSolved();
        }

        /// <summary>Keeps the driven object at the world pose it had when the constraint froze.</summary>
        private void HoldFrozenPose()
        {
            var driven = Target;

            if ((driven.position - _frozenPosition).sqrMagnitude > PositionEpsilonSqr)
                driven.position = _frozenPosition;

            if (!IsSameRotation(driven.rotation, _frozenRotation))
            {
                var desired = _frozenRotation;
                var stored = driven.rotation;
                if (Quaternion.Dot(stored, desired) < 0f)
                    desired = new(-desired.x, -desired.y, -desired.z, -desired.w);
                driven.rotation = desired;
            }

            if ((driven.lossyScale - _frozenScale).sqrMagnitude > PositionEpsilonSqr)
                driven.SetLossyScale(_frozenScale);
        }

        private void RecordSolved()
        {
            var target = Target;
            _solvedPosition = solveInLocalSpace ? target.localPosition : target.position;
            _solvedRotation = solveInLocalSpace ? target.localRotation : target.rotation;
            _solvedScale = solveInLocalSpace ? target.localScale : target.lossyScale;
            _hasSolved = true;
        }

        /// <summary>
        ///     Whether the object was moved by something else since the last solve. The thresholds sit above the noise of
        ///     reading a world transform back after writing it, so a solve that writes the same value never counts.
        /// </summary>
        private bool WasMovedSinceLastSolve() =>
            (TargetPosition - _solvedPosition).sqrMagnitude > 1e-8f ||
            Quaternion.Angle(TargetRotation, _solvedRotation) > 1e-3f ||
            (TargetScale - _solvedScale).sqrMagnitude > 1e-8f;

        protected abstract void Solve();

        /// <summary>Recomputes the rest values so the constraint blends from the transform the object has right now.</summary>
        protected virtual void RebakeAtRest()
        {
        }

        /// <summary>Recomputes the offsets so the constraint keeps the transform it was left at.</summary>
        protected virtual void RebakeOffsets()
        {
        }

        /// <summary>
        ///     Locks and activates the constraint, then bakes the rest values and the offsets so it keeps the transform
        ///     the object has right now. This is what the Activate button does, the same way the VRChat constraint does.
        /// </summary>
        public virtual void ActivateConstraint()
        {
            isActive = true;
            locked = true;
            RebakeAtRest();
            RebakeOffsets();
        }

        /// <summary>
        ///     Position of a point in the driven object's local (parent) space, in the space the constraint solves in.
        ///     The rest values belong to the driven object's parent space, which is where the VRChat constraint keeps
        ///     them; solving in world space has to bring them across the parent transform first.
        /// </summary>
        protected Vector3 LocalPositionToSolveSpace(Vector3 localPosition)
        {
            var driven = Target;
            return solveInLocalSpace || driven.parent == null
                ? localPosition
                : driven.parent.TransformPoint(localPosition);
        }

        /// <summary>Direction or offset in the driven object's parent space, in the space the constraint solves in.</summary>
        protected Vector3 LocalVectorToSolveSpace(Vector3 localVector)
        {
            var driven = Target;
            return solveInLocalSpace || driven.parent == null
                ? localVector
                : driven.parent.TransformVector(localVector);
        }

        /// <summary>Scale in the driven object's local space, in the space the constraint solves in.</summary>
        protected Vector3 LocalScaleToSolveSpace(Vector3 localScale)
        {
            var driven = Target;
            return solveInLocalSpace || driven.parent == null
                ? localScale
                : Vector3.Scale(driven.parent.lossyScale, localScale);
        }

        /// <summary>
        ///     Activates and locks the constraint, clears its offsets and bakes the rest values from the pose the cleared
        ///     constraint settles on. This is what the Zero button does, the same way the VRChat constraint does.
        /// </summary>
        public virtual void ZeroConstraint()
        {
            isActive = true;
            locked = true;
            ResetOffsets();
            Solve();
            RebakeAtRest();
            RecordSolved();
        }

        /// <summary>Clears the offsets, leaving the raw values the sources give.</summary>
        protected virtual void ResetOffsets()
        {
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
                resolved.Add(new(obj.transform, source));
            }

            return resolved;
        }

        /// <summary>
        ///     Position a source contributes, in the space the constraint solves in. Solving in local space reads the
        ///     source's own local position, which is what VRChat does with it.
        /// </summary>
        protected Vector3 SourcePosition(ResolvedSource source) =>
            solveInLocalSpace ? source.Transform.localPosition : source.Transform.position;

        /// <summary>Rotation a source contributes, in the space the constraint solves in.</summary>
        protected Quaternion SourceRotation(ResolvedSource source) =>
            solveInLocalSpace ? source.Transform.localRotation : source.Transform.rotation;

        /// <summary>Scale a source contributes, in the space the constraint solves in.</summary>
        protected Vector3 SourceScale(ResolvedSource source) =>
            solveInLocalSpace ? source.Transform.localScale : source.Transform.lossyScale;

        protected bool TryAveragePosition(IReadOnlyList<ResolvedSource> sources, out Vector3 value) =>
            TryAveragePosition(sources, source => SourcePosition(source), out value);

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

        /// <summary>
        ///     Weighted average of the source rotations, as a normalized lerp. The Unity and the VRChat constraint both
        ///     blend the quaternions that way, so a slerp here would drift away from what the built avatar does.
        /// </summary>
        protected static bool TryAverageRotation(IReadOnlyList<ResolvedSource> sources,
            Func<ResolvedSource, Quaternion> select, out Quaternion value)
        {
            var total = 0f;
            var sum = Vector4.zero;
            var reference = Quaternion.identity;
            var any = false;

            for (var i = 0; i < sources.Count; i++)
            {
                var rotation = select(sources[i]);
                var weight = sources[i].Weight;

                if (!any)
                {
                    reference = rotation;
                    any = true;
                }
                // q and -q are the same rotation. Taking the one on the same side as the first source keeps the blend
                // on the short way around, which is what a normalized lerp needs.
                else if (Quaternion.Dot(reference, rotation) < 0f)
                    rotation = new(-rotation.x, -rotation.y, -rotation.z, -rotation.w);

                sum += new Vector4(rotation.x, rotation.y, rotation.z, rotation.w) * weight;
                total += weight;
            }

            if (!any)
            {
                value = Quaternion.identity;
                return false;
            }

            if (total <= 0f)
            {
                value = reference;
                return true;
            }

            var blended = sum / total;
            var magnitude = blended.magnitude;

            value = magnitude < 1e-6f
                ? reference
                : new(blended.x / magnitude, blended.y / magnitude, blended.z / magnitude,
                    blended.w / magnitude);

            return true;
        }

        /// <summary>
        ///     Weighted average of the source scales, as a geometric mean. The VRChat scale constraint multiplies the
        ///     source scales, and a MAEX constraint becomes one of those on build, so the preview has to blend the same
        ///     way or it would predict a different avatar. A zero or negative scale has no logarithm, so a source like
        ///     that falls back to the plain weighted average.
        /// </summary>
        protected bool TryAverageScale(IReadOnlyList<ResolvedSource> sources, out Vector3 value)
        {
            var total = 0f;
            var logSum = Vector3.zero;
            var sum = Vector3.zero;
            var geometric = true;

            for (var i = 0; i < sources.Count; i++)
            {
                var scale = SourceScale(sources[i]);
                var weight = sources[i].Weight;

                if (scale.x <= 0f || scale.y <= 0f || scale.z <= 0f) geometric = false;

                logSum += new Vector3(
                    Mathf.Log(Mathf.Max(scale.x, 1e-9f)),
                    Mathf.Log(Mathf.Max(scale.y, 1e-9f)),
                    Mathf.Log(Mathf.Max(scale.z, 1e-9f))) * weight;
                sum += scale * weight;
                total += weight;
            }

            if (total <= 0f)
            {
                value = Vector3.one;
                return false;
            }

            value = geometric
                ? new(Mathf.Exp(logSum.x / total), Mathf.Exp(logSum.y / total), Mathf.Exp(logSum.z / total))
                : sum / total;

            return true;
        }

        /// <summary>
        ///     How far a component of the written quaternion may be from the one that is already stored and still count
        ///     as the same rotation, about a thousandth of a degree. It absorbs the error of computing the same rotation
        ///     from different angles, which the serialized value of a prefab instance keeps as a modification otherwise.
        ///     A quaternion and its negation are the same rotation, so the two are compared on the same side.
        /// </summary>
        private const float RotationEpsilon = 1e-5f;

        /// <summary>Same, for a position or a scale, in meters or in scale units.</summary>
        private const float PositionEpsilonSqr = 1e-10f;

        protected void ApplyPosition(Vector3 value, BooleanVector3 affects, int decimals)
        {
            var driven = Target;
            var local = solveInLocalSpace || driven.parent == null
                ? value
                : driven.parent.InverseTransformPoint(value);
            var current = driven.localPosition;
            var target = current;

            if (affects.x) target.x = local.x.Round(decimals);
            if (affects.y) target.y = local.y.Round(decimals);
            if (affects.z) target.z = local.z.Round(decimals);

            if ((target - current).sqrMagnitude <= PositionEpsilonSqr) return;

            driven.localPosition = target;
        }

        /// <summary>
        ///     Writes the rotation of the constrained object. The constrained value is blended with the rest rotation in
        ///     the object's own space, which is where the VRChat constraint does it: the rest rotation is the angles the
        ///     object has when there is nothing to follow, so it is a local rotation, and mixing it with a world one
        ///     would make the result depend on where the parent happens to point.
        /// </summary>
        protected void ApplyRotation(Quaternion value, Vector3 atRest, BooleanVector3 affects, int decimals)
        {
            var driven = Target;

            // The mask belongs to the space the object has in its parent, not to the world: the same rotation is a
            // different set of angles there, and the axes the mask does not name have to stay where they are.
            var parent = driven.parent;
            var local = solveInLocalSpace || parent == null ? value : Quaternion.Inverse(parent.rotation) * value;
            var blended = BlendRotation(Quaternion.Euler(atRest), local, weight);

            var current = driven.localEulerAngles;
            var target = current;
            var euler = blended.eulerAngles;

            if (affects.x) target.x = euler.x.Round(decimals);
            if (affects.y) target.y = euler.y.Round(decimals);
            if (affects.z) target.z = euler.z.Round(decimals);

            var stored = driven.localRotation;
            var desired = Quaternion.Euler(target);

            // q and -q are the same rotation, but a prefab instance compares the four serialized components, so writing
            // the other side of the same rotation would show up as a change even though nothing moved. Stay on the side
            // that is already stored.
            if (Quaternion.Dot(stored, desired) < 0f)
                desired = new(-desired.x, -desired.y, -desired.z, -desired.w);

            if (IsSameRotation(stored, desired))
            {
                // The solve left the rotation alone. An instance that still stores the other sign, or the same angles
                // with a float of noise, keeps looking modified for nothing; dropping that override leaves the pose as
                // it is and stops the prefab from being written.
                RevertRotationOverride(driven, stored);
                return;
            }

            driven.localRotation = desired;
        }

        /// <summary>
        ///     Blends from the rest rotation to the constrained one with the constraint weight. The VRChat constraint uses a
        ///     normalized lerp inside the 0..1 range and a slerp outside it, so the preview blends the same way.
        /// </summary>
        private static Quaternion BlendRotation(Quaternion from, Quaternion to, float weight)
        {
            if (weight < 0f || weight > 1f) return Quaternion.SlerpUnclamped(from, to, weight);

            if (Quaternion.Dot(from, to) < 0f)
                to = new(-to.x, -to.y, -to.z, -to.w);

            var blended = new Vector4(
                from.x + (to.x - from.x) * weight,
                from.y + (to.y - from.y) * weight,
                from.z + (to.z - from.z) * weight,
                from.w + (to.w - from.w) * weight);
            var magnitude = blended.magnitude;
            return magnitude < 1e-6f
                ? from
                : new(blended.x / magnitude, blended.y / magnitude, blended.z / magnitude, blended.w / magnitude);
        }

        /// <summary>Whether the two quaternions hold the same rotation, whichever side of the double cover they are on.</summary>
        private static bool IsSameRotation(Quaternion a, Quaternion b)
        {
            if (Quaternion.Dot(a, b) < 0f) b = new(-b.x, -b.y, -b.z, -b.w);

            return Mathf.Abs(a.x - b.x) <= RotationEpsilon &&
                   Mathf.Abs(a.y - b.y) <= RotationEpsilon &&
                   Mathf.Abs(a.z - b.z) <= RotationEpsilon &&
                   Mathf.Abs(a.w - b.w) <= RotationEpsilon;
        }

        /// <summary>
        ///     Drops the rotation override of a prefab instance when the value it stores is the same rotation as the
        ///     prefab's, so the instance stops being marked as modified without the object moving. A value that really
        ///     differs is left alone: that is the pose the constraint is previewing.
        /// </summary>
        private static void RevertRotationOverride(Transform driven, Quaternion stored)
        {
#if UNITY_EDITOR
            if (Application.isPlaying) return;
            if (!PrefabUtility.IsPartOfPrefabInstance(driven)) return;

            if (PrefabUtility.GetCorrespondingObjectFromSource(driven) is not Transform source) return;

            var original = source.localRotation;
            if (original.x == stored.x && original.y == stored.y && original.z == stored.z && original.w == stored.w)
                return;
            if (!IsSameRotation(original, stored)) return;

            var property = new SerializedObject(driven).FindProperty("m_LocalRotation");
            if (property != null) PrefabUtility.RevertPropertyOverride(property, InteractionMode.AutomatedAction);
#endif
        }

        protected void ApplyScale(Vector3 value, BooleanVector3 affects, int decimals)
        {
            var driven = Target;
            var local = solveInLocalSpace || driven.parent == null
                ? value
                : driven.GetLocalScaleFromLossyScale(value);
            var current = driven.localScale;
            var target = current;

            if (affects.x) target.x = local.x.Round(decimals);
            if (affects.y) target.y = local.y.Round(decimals);
            if (affects.z) target.z = local.z.Round(decimals);

            if ((target - current).sqrMagnitude <= PositionEpsilonSqr) return;

            driven.localScale = target;
        }

        /// <summary>World up direction towards an object, or <paramref name="fallback" /> when there is no usable one.</summary>
        protected Vector3 UpDirection(Vector3 fallback, AvatarObjectReference? reference)
        {
            var up = reference?.Get(this);
            if (up == null) return fallback;

            var upPosition = solveInLocalSpace ? up.transform.localPosition : up.transform.position;
            var direction = upPosition - TargetPosition;
            return direction.sqrMagnitude < 1e-8f ? fallback : direction.normalized;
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
    }
}