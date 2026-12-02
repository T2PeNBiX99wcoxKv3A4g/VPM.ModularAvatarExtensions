#if MAEX_VRCSDK3_BASE
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     Runs a phys bone wrapper in the editor: every frame the bones are moved the way the VRChat component moves
    ///     them, so the pose can be looked at in the scene view. Stopping puts every bone back where it was; applying
    ///     keeps the pose the bones are in at that moment, as one undoable change.
    ///     <para>
    ///         The solver is an approximation of the one in VRChat, not a port of it: the bones are followed as points
    ///         that keep their rest length, pulled towards where they rest, pushed by gravity, and kept out of the
    ///         colliders of the phys bone. A bone carries the weight of the bones below it, so a chain droops most where
    ///         it is attached, the way a hanging chain does. The pull, spring, stiffness, gravity, immobile, the angle
    ///         limits and the collision radius are the fields of the wrapper, so the preview follows the settings as
    ///         they are edited.
    ///     </para>
    /// </summary>
    internal sealed class PhysBonePreview
    {
        private const float Step = 1f / 60f;
        private const int MaxStepsPerFrame = 3;
        private const float MaxFrameTime = 0.2f;
        private const float MinLength = 0.001f;

        private static readonly Dictionary<int, PhysBonePreview> Running = new();
        private static bool _hooked;

        /// <summary>Raised when a preview starts or stops, so an inspector can update its buttons.</summary>
        internal static event Action? StateChanged;

        private readonly List<Bone> _bones = new();
        private readonly List<ColliderShape> _colliders = new();
        private readonly ModularAvatarExtensionsPhysBone _wrapper;

        private double _lastTime;
        private float _accumulator;

        private PhysBonePreview(ModularAvatarExtensionsPhysBone wrapper) => _wrapper = wrapper;

        internal static bool IsRunning(ModularAvatarExtensionsPhysBone wrapper) =>
            wrapper != null && Running.ContainsKey(wrapper.GetInstanceID());

        /// <summary>Starts the preview of a wrapper, or stops it when it is already running.</summary>
        internal static void Toggle(ModularAvatarExtensionsPhysBone wrapper)
        {
            if (wrapper == null) return;

            if (Running.ContainsKey(wrapper.GetInstanceID())) Stop(wrapper);
            else Start(wrapper);
        }

        internal static void Start(ModularAvatarExtensionsPhysBone wrapper)
        {
            if (wrapper == null || !wrapper.isActiveAndEnabled) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            Stop(wrapper);

            var preview = new PhysBonePreview(wrapper);
            if (!preview.Capture()) return;

            Running[wrapper.GetInstanceID()] = preview;
            preview._lastTime = EditorApplication.timeSinceStartup;
            Hook();
            StateChanged?.Invoke();
        }

        /// <summary>Puts every bone back where it was before the preview started.</summary>
        internal static void Stop(ModularAvatarExtensionsPhysBone? wrapper)
        {
            if (wrapper == null) return;
            if (!Running.TryGetValue(wrapper.GetInstanceID(), out var preview)) return;

            preview.Restore();
            preview.Remove();
        }

        /// <summary>Keeps the pose the bones are in now as one undoable change, then stops the preview.</summary>
        internal static void Apply(ModularAvatarExtensionsPhysBone wrapper)
        {
            if (wrapper == null) return;
            if (!Running.TryGetValue(wrapper.GetInstanceID(), out var preview)) return;

            var bones = preview._bones.Where(bone => bone.Transform != null).ToArray();
            var rotations = bones.Select(bone => bone.Transform.localRotation).ToArray();

            // The originals go back on first, so undo captures the pose from before the preview rather than the one
            // the preview produced.
            preview.Restore();

            var transforms = bones.Select(bone => (UnityEngine.Object)bone.Transform).ToArray();
            if (transforms.Length > 0) Undo.RecordObjects(transforms, "Apply Phys Bone Preview");

            for (var i = 0; i < bones.Length; i++)
                bones[i].Transform.localRotation = rotations[i];

            preview.Remove();
        }

        private static void StopAll()
        {
            foreach (var preview in Running.Values.ToArray()) preview.Remove();
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;

            EditorApplication.update += OnUpdate;
            AssemblyReloadEvents.beforeAssemblyReload += StopAll;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;

            EditorApplication.update -= OnUpdate;
            AssemblyReloadEvents.beforeAssemblyReload -= StopAll;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change is PlayModeStateChange.ExitingEditMode or PlayModeStateChange.EnteredPlayMode) StopAll();
        }

        private static void OnUpdate()
        {
            if (Running.Count == 0)
            {
                Unhook();
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                StopAll();
                return;
            }

            foreach (var preview in Running.Values.ToArray())
            {
                if (preview._wrapper == null || !preview._wrapper.isActiveAndEnabled)
                {
                    preview.Remove();
                    continue;
                }

                preview.StepFrame();
            }
        }

        private void Remove()
        {
            if (_wrapper != null) Running.Remove(_wrapper.GetInstanceID());
            if (Running.Count == 0) Unhook();
            StateChanged?.Invoke();
        }

        /// <summary>Reads the chain, its rest pose and the colliders. False when there is nothing to move.</summary>
        private bool Capture()
        {
            if (_wrapper == null) return false;

            var root = DynamicsChain.Root(_wrapper.rootTransform, _wrapper) ?? _wrapper.transform;
            var ignored = DynamicsChain.ResolveAll(_wrapper.ignoreTransforms, _wrapper);
            var chain = DynamicsChain.Bones(root, _wrapper.multiChildType == VRCPhysBoneBase.MultiChildType.Ignore,
                ignored);

            if (chain.Count == 0) return false;

            for (var i = 0; i < chain.Count; i++)
            {
                var transform = chain[i];
                var localEndpoint = EndpointOf(transform, i + 1 < chain.Count ? chain[i + 1] : null);

                var bone = new Bone
                {
                    Transform = transform,
                    RestLocalPosition = transform.localPosition,
                    RestLocalRotation = transform.localRotation,
                    RestLocalScale = transform.localScale,
                    LocalEndpoint = localEndpoint,
                    LocalAim = localEndpoint.normalized,
                    Length = Mathf.Max(localEndpoint.magnitude, MinLength),
                    Tip = transform.TransformPoint(localEndpoint),
                    PreviousTip = transform.TransformPoint(localEndpoint),
                    Gravity = 1f - _wrapper.gravityFalloff * (chain.Count == 1 ? 0f : (float)i / (chain.Count - 1)),
                    // Every bone carries the bones below it, so the ones near the root are pulled down by more weight
                    // than the ones at the tip. The weights are scaled to average one, so how much the chain droops in
                    // total does not change with the length of the chain.
                    Weight = 2f * (chain.Count - i) / (chain.Count + 1)
                };

                _bones.Add(bone);
            }

            CaptureColliders();
            return true;
        }

        /// <summary>
        ///     Where the tip of a bone is in its own space: the child it moves, the end point the wrapper names, or, for
        ///     the last bone without one, a point that keeps the chain going in the direction the bone already has.
        /// </summary>
        private Vector3 EndpointOf(Transform transform, Transform? child)
        {
            if (child != null) return transform.InverseTransformPoint(child.position);

            if (_wrapper != null && _wrapper.endpointPosition != Vector3.zero) return _wrapper.endpointPosition;

            var parent = transform.parent;
            var direction = parent != null ? transform.position - parent.position : transform.forward;
            var length = Mathf.Max(direction.magnitude, 0.05f);
            var localDirection = transform.InverseTransformDirection(
                direction.sqrMagnitude > 1e-10f ? direction.normalized : transform.forward);

            return localDirection * length;
        }

        private void CaptureColliders()
        {
            if (_wrapper == null || _wrapper.allowCollision == VRCPhysBoneBase.AdvancedBool.False) return;

            foreach (var reference in _wrapper.colliders)
            {
                var target = reference?.Get(_wrapper);
                if (target == null) continue;

                var real = target.GetComponent<VRCPhysBoneColliderBase>();
                if (real != null)
                {
                    var root = real.rootTransform != null ? real.rootTransform : real.transform;
                    AddShape(root, real.shapeType, real.position, real.radius, real.height);
                    continue;
                }

                var wrapper = target.GetComponent<ModularAvatarExtensionsPhysBoneCollider>();
                if (wrapper == null) continue;

                var wrapperRoot = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
                AddShape(wrapperRoot, wrapper.shapeType, wrapper.position, wrapper.radius, wrapper.height);
            }
        }

        private void AddShape(Transform root, VRCPhysBoneColliderBase.ShapeType shapeType, Vector3 position,
            float radius, float height)
        {
            var scale = Mathf.Abs(root.lossyScale.y);
            var center = root.TransformPoint(position);
            var shape = new ColliderShape { Radius = Mathf.Max(radius * scale, MinLength) };

            switch (shapeType)
            {
                case VRCPhysBoneColliderBase.ShapeType.Capsule:
                    var half = Mathf.Max(height * scale * 0.5f - shape.Radius, 0f);
                    shape.IsCapsule = true;
                    shape.A = center + root.up * half;
                    shape.B = center - root.up * half;
                    break;
                case VRCPhysBoneColliderBase.ShapeType.Plane:
                    shape.IsPlane = true;
                    shape.A = center;
                    shape.Normal = root.up.normalized;
                    break;
                default:
                    shape.A = center;
                    break;
            }

            _colliders.Add(shape);
        }

        private void StepFrame()
        {
            var now = EditorApplication.timeSinceStartup;
            var delta = Mathf.Clamp((float)(now - _lastTime), 0f, MaxFrameTime);
            _lastTime = now;
            _accumulator += delta;

            var steps = 0;
            while (_accumulator >= Step && steps++ < MaxStepsPerFrame)
            {
                _accumulator -= Step;
                Tick();
            }

            if (_accumulator >= Step) _accumulator = 0f;

            SceneView.RepaintAll();
        }

        private void Tick()
        {
            var wrapper = _wrapper;
            if (wrapper == null) return;

            var pull = 10f + 150f * Mathf.Clamp01(wrapper.pull);
            var stiffness = Mathf.Clamp01(wrapper.stiffness);
            var restBlend = Mathf.Clamp01(stiffness * 0.35f + Mathf.Clamp01(wrapper.spring) * 0.15f);
            var gravity = wrapper.gravity;
            var immobile = Mathf.Clamp01(wrapper.immobile);
            var damping = Mathf.Clamp01(1f - 0.06f - stiffness * 0.3f);

            // Move the tip of every bone: what it did last step carries over, the rest pose pulls it back, gravity
            // pushes it down, and the bone keeps the length it has at rest.
            foreach (var bone in _bones)
            {
                if (bone.Transform == null) continue;

                // The bone turns around its own origin; its tip is the child that it moves.
                var pivot = bone.Transform.position;
                var restTip = RestTip(bone);

                bone.StartTip = bone.Tip;

                // Immobile bones would rather stay where they are in the world than be dragged along by the parent.
                var target = Vector3.Lerp(restTip, bone.Tip, immobile);
                var velocity = (bone.Tip - bone.PreviousTip) * (1f - immobile) * damping;

                var next = bone.Tip + velocity
                           + (target - bone.Tip) * pull * Step * Step
                           + Vector3.down * (gravity * bone.Gravity * bone.Weight * 9.81f * Step * Step);

                var direction = next - pivot;
                if (direction.sqrMagnitude > 1e-10f)
                    next = pivot + direction.normalized * bone.Length;

                bone.Tip = Collide(next, bone);
            }

            // Turn every bone so it points at the tip that was just found, then let the limits decide how far it may
            // bend away from where it rests.
            foreach (var bone in _bones)
            {
                if (bone.Transform == null) continue;

                var transform = bone.Transform;
                var parentRotation = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
                var restRotation = parentRotation * bone.RestLocalRotation;
                var restAim = restRotation * bone.LocalAim;

                var aim = bone.Tip - transform.position;
                if (aim.sqrMagnitude < 1e-10f) continue;

                var direction = Vector3.Slerp(aim.normalized, restAim, restBlend);
                var local = Quaternion.Inverse(parentRotation) *
                            (Quaternion.FromToRotation(restAim, direction) * restRotation);

                transform.localRotation = Limit(local, bone);
            }

            SyncTips();
        }

        /// <summary>The world position the tip of a bone has when nothing moves it, following its parent as it is now.</summary>
        private static Vector3 RestTip(Bone bone)
        {
            var parentRotation = bone.Transform.parent != null ? bone.Transform.parent.rotation : Quaternion.identity;
            return bone.Transform.position +
                   (parentRotation * bone.RestLocalRotation) * bone.LocalEndpoint;
        }

        /// <summary>Reads the tips back from the bones that were just turned, so the next step starts from that pose.</summary>
        private void SyncTips()
        {
            foreach (var bone in _bones)
            {
                if (bone.Transform == null) continue;

                // The carry-over is the motion the bones actually had, not the one the step asked for: stiffness only
                // lets a bone move part of the way, and the rest of the requested motion is dropped.
                bone.PreviousTip = bone.StartTip;
                bone.Tip = bone.Transform.TransformPoint(bone.LocalEndpoint);
            }
        }

        /// <summary>Keeps a bone out of the colliders, as far as its own collision radius reaches.</summary>
        private Vector3 Collide(Vector3 tip, Bone bone)
        {
            var wrapper = _wrapper;
            if (wrapper == null || wrapper.allowCollision == VRCPhysBoneBase.AdvancedBool.False) return tip;

            var radius = Mathf.Max(0f, wrapper.radius) * Mathf.Abs(bone.Transform.lossyScale.x);

            foreach (var collider in _colliders)
            {
                if (collider.IsPlane)
                {
                    var distance = Vector3.Dot(tip - collider.A, collider.Normal);
                    if (distance < radius) tip += collider.Normal * (radius - distance);
                    continue;
                }

                var closest = collider.IsCapsule ? ClosestOnSegment(collider.A, collider.B, tip) : collider.A;
                var offset = tip - closest;
                var distanceToShape = offset.magnitude;
                var minimum = radius + collider.Radius;

                if (distanceToShape >= minimum) continue;

                tip = closest + (distanceToShape < 1e-5f ? Vector3.up : offset / distanceToShape) * minimum;
            }

            return tip;
        }

        private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 point)
        {
            var segment = b - a;
            var length = segment.sqrMagnitude;
            if (length < 1e-10f) return a;

            var t = Mathf.Clamp01(Vector3.Dot(point - a, segment) / length);
            return a + segment * t;
        }

        /// <summary>
        ///     Clamps how far a bone is allowed to bend away from its rest rotation. The limits are the ones of the
        ///     wrapper; a hinge only bends around X, a polar limit also uses Z.
        /// </summary>
        private Quaternion Limit(Quaternion localRotation, Bone bone)
        {
            var wrapper = _wrapper;
            if (wrapper == null || wrapper.limitType == VRCPhysBoneBase.LimitType.None) return localRotation;

            var offset = Quaternion.Inverse(bone.RestLocalRotation) * localRotation;
            var euler = offset.eulerAngles;

            var x = Mathf.DeltaAngle(0f, euler.x);
            var y = Mathf.DeltaAngle(0f, euler.y);
            var z = Mathf.DeltaAngle(0f, euler.z);

            x = Mathf.Clamp(x, -wrapper.maxAngleX, wrapper.maxAngleX);

            switch (wrapper.limitType)
            {
                case VRCPhysBoneBase.LimitType.Hinge:
                    y = 0f;
                    z = 0f;
                    break;
                case VRCPhysBoneBase.LimitType.Polar:
                    y = 0f;
                    z = Mathf.Clamp(z, -wrapper.maxAngleZ, wrapper.maxAngleZ);
                    break;
                default:
                    z = Mathf.Clamp(z, -wrapper.maxAngleZ, wrapper.maxAngleZ);
                    break;
            }

            return bone.RestLocalRotation * Quaternion.Euler(x, y, z);
        }

        private void Restore()
        {
            foreach (var bone in _bones)
            {
                if (bone.Transform == null) continue;

                bone.Transform.localPosition = bone.RestLocalPosition;
                bone.Transform.localRotation = bone.RestLocalRotation;
                bone.Transform.localScale = bone.RestLocalScale;
            }
        }

        private sealed class Bone
        {
            internal Transform Transform = null!;
            internal Vector3 RestLocalPosition;
            internal Quaternion RestLocalRotation;
            internal Vector3 RestLocalScale;
            internal Vector3 LocalEndpoint;
            internal Vector3 LocalAim;
            internal float Length;
            internal Vector3 Tip;
            internal Vector3 PreviousTip;
            internal Vector3 StartTip;
            internal float Gravity;

            /// <summary>Share of the chain this bone carries, 1 at the middle of the chain and less towards the tip.</summary>
            internal float Weight;
        }

        private struct ColliderShape
        {
            internal Vector3 A;
            internal Vector3 B;
            internal Vector3 Normal;
            internal float Radius;
            internal bool IsCapsule;
            internal bool IsPlane;
        }
    }
}
#endif
