#if MAEX_VRCSDK3_BASE
using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf.runtime;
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
    ///         colliders of the phys bone. It follows what the VRChat settings mean: gravity falloff only removes gravity
    ///         while a bone sits at rest, gravity needs pull to move a bone, spring makes the chain wobble and stiffness
    ///         holds a bone at the orientation it already had, every bone carries the weight of the bones below it, and
    ///         a collider treats a bone as a capsule unless it is set to treat it as a sphere.
    ///     </para>
    /// </summary>
    internal sealed class PhysBonePreview
    {
        private const float Step = 1f / 60f;
        private const int MaxStepsPerFrame = 3;
        private const float MaxFrameTime = 0.2f;
        private const float MinLength = 0.001f;
        private const float MaxStepAngle = 25f;

        private static readonly Dictionary<int, PhysBonePreview> Running = new();
        private static bool _hooked;

        /// <summary>Raised when a preview starts or stops, so an inspector can update its buttons.</summary>
        internal static event Action? StateChanged;

        private readonly List<List<Bone>> _chains = new();
        private readonly List<ColliderShape> _colliders = new();
        private readonly ModularAvatarExtensionsPhysBone _wrapper;

        private double _lastTime;
        private float _accumulator;
        private int _colliderRefresh;
        private Quaternion _limitOffset = Quaternion.identity;
        private Vector3 _freezeAxis;



        private Bone? _grabBone;
        private Vector3 _grabTarget;

        /// <summary>The preview the grab tool works on: the only one running, or the first of several.</summary>
        internal static PhysBonePreview? Active =>
            Running.Count == 0 ? null : Running.Values.First();

        internal bool IsGrabbing => _grabBone != null;

        /// <summary>The points the grab tool can pick, which are the bones themselves.</summary>
        internal IEnumerable<Vector3> GrabPoints =>
            Bones().Where(bone => bone.Transform != null && !bone.IsChainRoot)
                .Select(bone => bone.Transform.position);

        /// <summary>Grabs the bone closest to <paramref name="point" />, so the bone itself follows the mouse.</summary>
        internal void BeginGrab(Vector3 point)
        {
            // A phys bone cannot be grabbed when grabbing is turned off, and the bone a chain starts at cannot move
            // away from its parent at all, so it is not a handle either.
            if (_wrapper == null || _wrapper.allowGrabbing == VRCPhysBoneBase.AdvancedBool.False) return;

            Bone? closest = null;
            var best = float.MaxValue;

            foreach (var bone in Bones())
            {
                if (bone.Transform == null || bone.IsChainRoot) continue;

                var distance = Vector3.Distance(bone.Transform.position, point);
                if (distance >= best) continue;

                best = distance;
                closest = bone;
            }

            if (closest == null) return;

            _grabBone = closest;
            _grabTarget = point;
        }

        internal void DragGrab(Vector3 point) => _grabTarget = point;

        /// <summary>
        ///     Lets go of the grabbed bone. With pose the bone keeps where it was put; without it, it drifts back to where
        ///     it rests.
        /// </summary>
        internal void EndGrab(bool pose)
        {
            if (_grabBone is { Transform: not null } bone)
            {
                // Posing is its own setting; when it is off, letting go always springs the bone back.
                bone.Posed = pose && _wrapper != null &&
                             _wrapper.allowPosing != VRCPhysBoneBase.AdvancedBool.False;

                if (bone.Posed)
                {
                    bone.PosedPosition = bone.Transform.position;
                    // The orientation it is posed in also becomes where it wants to be, so the physics does not pull it
                    // back while the pose is held.
                    bone.RestLocalRotation = bone.Transform.localRotation;
                }
            }

            _grabBone = null;
        }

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

            var bones = preview.Bones().Where(bone => bone.Transform != null).ToArray();
            var rotations = bones.Select(bone => bone.Transform.localRotation).ToArray();
            var positions = bones.Select(bone => bone.Transform.localPosition).ToArray();

            // The originals go back on first, so undo captures the pose from before the preview rather than the one
            // the preview produced.
            preview.Restore();

            var transforms = bones.Select(bone => (UnityEngine.Object)bone.Transform).ToArray();
            if (transforms.Length > 0) Undo.RecordObjects(transforms, "Apply Phys Bone Preview");

            for (var i = 0; i < bones.Length; i++)
            {
                bones[i].Transform.localRotation = rotations[i];
                bones[i].Transform.localPosition = positions[i];
            }

            preview.Remove();
        }

        private IEnumerable<Bone> Bones() => _chains.SelectMany(chain => chain);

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

        /// <summary>Reads the chains, their rest pose and the colliders. False when there is nothing to move.</summary>
        private bool Capture()
        {
            if (_wrapper == null) return false;

            var root = DynamicsChain.Root(_wrapper.rootTransform, _wrapper) ?? _wrapper.transform;
            var ignored = DynamicsChain.ResolveAll(_wrapper.ignoreTransforms, _wrapper);
            var chains = DynamicsChain.Chains(root, _wrapper.multiChildType, ignored);

            foreach (var chain in chains)
            {
                if (chain.Count == 0) continue;

                var bones = new List<Bone>(chain.Count);

                for (var i = 0; i < chain.Count; i++)
                {
                    var transform = chain[i];
                    var child = i + 1 < chain.Count ? chain[i + 1] : null;
                    var localEndpoint = EndpointOf(transform, child);
                    var length = Mathf.Max(localEndpoint.magnitude, MinLength);

                    bones.Add(new Bone
                    {
                        Transform = transform,
                        IsChainRoot = i == 0,
                        RestLocalPosition = transform.localPosition,
                        RestLocalRotation = transform.localRotation,
                        RestLocalScale = transform.localScale,
                        LocalEndpoint = localEndpoint,
                        LocalAim = localEndpoint.normalized,
                        RestLength = length,
                        Length = length,
                        Tip = transform.TransformPoint(localEndpoint),
                        PreviousTip = transform.TransformPoint(localEndpoint),
                        // Every bone carries the bones below it, so the ones near the root are pulled down by more
                        // weight than the ones at the tip. The weights average one, so the droop of a chain does not
                        // depend on how many bones it has.
                        Weight = 2f * (chain.Count - i) / (chain.Count + 1)
                    });
                }

                for (var i = 0; i + 1 < bones.Count; i++) bones[i].Child = bones[i + 1];

                _chains.Add(bones);
            }

            if (_chains.Count == 0) return false;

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

            var added = new HashSet<Transform>();

            foreach (var reference in _wrapper.colliders)
            {
                var target = reference?.Get(_wrapper);
                if (target == null) continue;

                var real = target.GetComponent<VRCPhysBoneColliderBase>();
                if (real != null)
                {
                    AddCollider(real, added);
                    continue;
                }

                var wrapper = target.GetComponent<ModularAvatarExtensionsPhysBoneCollider>();
                if (wrapper != null) AddCollider(wrapper, added);
            }

            // A collider set to global counts as well, as long as collisions with the avatar itself are allowed. The
            // colliders of the hands and of the head are made by VRChat at runtime, so they are not part of the preview.
            var avatar = RuntimeUtil.FindAvatarInParents(_wrapper.transform);
            if (avatar == null) return;

            if (_wrapper.collisionFilter.allowSelf)
            {
                foreach (var real in avatar.GetComponentsInChildren<VRCPhysBoneColliderBase>(true))
                    if (IsGlobal(real.globalCollision, real.globalCollisionAllowSelf))
                        AddCollider(real, added);

                foreach (var wrapper in avatar.GetComponentsInChildren<ModularAvatarExtensionsPhysBoneCollider>(true))
                    if (IsGlobal(wrapper.globalCollision, wrapper.globalCollisionAllowSelf))
                        AddCollider(wrapper, added);
            }

            // Other phys bones of the avatar collide with this one unless it was told to ignore them. Their bones are
            // taken as they are now, so a preview of another one is collided against where it is being held.
            if (!_wrapper.ignoreOtherPhysBones) AddOtherPhysBones(avatar, added);
        }

        private void AddOtherPhysBones(Transform avatar, HashSet<Transform> added)
        {
            foreach (var other in avatar.GetComponentsInChildren<ModularAvatarExtensionsPhysBone>(true))
            {
                if (other == _wrapper || other.radius <= 0f) continue;

                var root = DynamicsChain.Root(other.rootTransform, other) ?? other.transform;
                var ignored = DynamicsChain.ResolveAll(other.ignoreTransforms, other);

                foreach (var chain in DynamicsChain.Chains(root, other.multiChildType, ignored))
                {
                    for (var i = 0; i < chain.Count; i++)
                    {
                        var bone = chain[i];
                        if (bone == null || !added.Add(bone)) continue;

                        var radius = other.radius * Mathf.Abs(bone.lossyScale.x);
                        if (radius <= 0f) continue;

                        _colliders.Add(new ColliderShape
                        {
                            A = bone.position,
                            B = i + 1 < chain.Count ? chain[i + 1].position : bone.position,
                            Radius = radius,
                            IsCapsule = true
                        });
                    }
                }
            }
        }

        /// <summary>Whether a collider set to this collision mode takes part in every phys bone of the avatar.</summary>
        private static bool IsGlobal(VRCPhysBoneBase.AdvancedBool collision, bool allowSelf) => collision switch
        {
            VRCPhysBoneBase.AdvancedBool.True => true,
            VRCPhysBoneBase.AdvancedBool.Other => allowSelf,
            _ => false
        };

        private void AddCollider(VRCPhysBoneColliderBase collider, HashSet<Transform> added)
        {
            var root = collider.rootTransform != null ? collider.rootTransform : collider.transform;
            if (!added.Add(root)) return;

            AddShape(root, collider.shapeType, collider.position, collider.radius, collider.height,
                collider.insideBounds, collider.bonesAsSpheres);
        }

        private void AddCollider(ModularAvatarExtensionsPhysBoneCollider collider, HashSet<Transform> added)
        {
            var root = DynamicsChain.Root(collider.rootTransform, collider) ?? collider.transform;
            if (!added.Add(root)) return;

            AddShape(root, collider.shapeType, collider.position, collider.radius, collider.height,
                collider.insideBounds, collider.bonesAsSpheres);
        }

        private void AddShape(Transform root, VRCPhysBoneColliderBase.ShapeType shapeType, Vector3 position,
            float radius, float height, bool insideBounds, bool bonesAsSpheres)
        {
            var scale = Mathf.Abs(root.lossyScale.y);
            var center = root.TransformPoint(position);
            var shape = new ColliderShape
            {
                Radius = Mathf.Max(radius * scale, MinLength),
                InsideBounds = insideBounds,
                BonesAsSpheres = bonesAsSpheres
            };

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

            // A collider that was added, moved or edited while the preview runs is picked up again, without paying for
            // the lookups on every step.
            if (++_colliderRefresh % 30 == 0 && _wrapper != null)
            {
                _colliders.Clear();
                CaptureColliders();
            }

            var steps = 0;
            while (_accumulator >= Step && steps++ < MaxStepsPerFrame)
            {
                _accumulator -= Step;
                Tick();
            }

            if (_accumulator >= Step) _accumulator = 0f;
            if (steps > 0) SceneView.RepaintAll();
        }

        private void Tick()
        {
            var wrapper = _wrapper;
            if (wrapper == null) return;

            var pull = Mathf.Clamp01(wrapper.pull);
            var spring = Mathf.Clamp01(wrapper.spring);
            var stiffness = Mathf.Clamp01(wrapper.stiffness);
            var advanced = wrapper.integrationType == VRCPhysBoneBase.IntegrationType.Advanced;
            var gravity = wrapper.gravity;
            var falloff = Mathf.Clamp01(wrapper.gravityFalloff);
            var immobile = Mathf.Clamp01(wrapper.immobile);

            _limitOffset = Quaternion.Euler(wrapper.limitRotation);
            _freezeAxis = wrapper.staticFreezeAxis;

            var pullAccel = 10f + 150f * pull;

            // Spring is the wobble of the simplified integration type: the more of it, the less of the motion is lost
            // between steps. Stiffness belongs to the advanced one, where it holds a bone at the orientation it had.
            var damping = Mathf.Clamp(1f - 0.02f - spring * 0.12f, 0.5f, 0.99f);
            var hold = advanced ? stiffness * 0.85f : 0f;

            // Move the tip of every bone: what it did last step carries over, the rest pose pulls it back, gravity
            // pushes it down, and the bone keeps the length it has at rest.
            foreach (var chain in _chains)
            foreach (var bone in chain)
            {
                var transform = bone.Transform;
                if (transform == null) continue;

                // The bone turns around its own origin; its tip is the child that it moves.
                var pivot = transform.position;
                var restTip = RestTip(bone);
                bone.StartTip = bone.Tip;

                // A bone that already sits where it rests is not pulled down by gravity when the falloff is on.
                var restness = Alignment(bone.Tip - pivot, restTip - pivot);
                var gravityScale = Mathf.Clamp01(1f - falloff * restness);

                // Immobile bones would rather stay where they are in the world than be dragged along by the parent.
                var target = Vector3.Lerp(restTip, bone.Tip, immobile);
                var velocity = (bone.Tip - bone.PreviousTip) * (1f - immobile) * damping;
                var gravityAccel = gravity * gravityScale * pull * bone.Weight * 9.81f * Step * Step;

                var next = bone.Tip + velocity
                           + (target - bone.Tip) * pullAccel * Step * Step
                           + Vector3.down * gravityAccel;

                // A bone that lags behind where it rests pulls itself longer, as far as the stretch settings allow.
                var lag = (bone.Tip - restTip).magnitude / bone.RestLength;
                var stretch = Mathf.Clamp01(lag * Mathf.Clamp01(wrapper.stretchMotion)) * wrapper.maxStretch;
                var desiredLength = bone.RestLength * (1f + stretch);

                // The bone keeps its length and stays out of the colliders at the same time, so the two constraints
                // are relaxed against each other a few times instead of one after the other.
                for (var iteration = 0; iteration < 3; iteration++)
                {
                    var direction = next - pivot;
                    if (direction.sqrMagnitude > 1e-10f)
                        next = pivot + direction.normalized *
                            Mathf.Clamp(direction.magnitude, bone.RestLength * (1f - wrapper.maxSquish),
                                Mathf.Max(desiredLength, bone.RestLength));

                    var collided = Collide(bone, next);
                    if ((collided - next).sqrMagnitude < 1e-12f) break;
                    next = collided;
                }

                bone.Length = (next - pivot).magnitude;
                bone.Tip = next;
            }

            // A grabbed bone follows the mouse itself: its position is moved, and the chain below is carried along. The
            // bone above keeps its own physics, so the rest of the chain stays where it hangs.
            if (_grabBone is { Transform: not null })
            {
                _grabBone.Posed = false;

                var transform = _grabBone.Transform;
                var parent = transform.parent;
                var delta = _grabTarget - transform.position;
                if (parent != null) delta = parent.InverseTransformVector(delta);

                // A low grab movement lets the bone reach the mouse the way pull and spring would, instead of moving
                // with it one to one.
                delta *= Mathf.Clamp01(0.05f + Mathf.Clamp01(wrapper.grabMovement) * 0.95f);

                var rest = _grabBone.RestLocalPosition * _grabBone.StretchScale;
                var local = rest + _grabBone.PositionOffset + delta;

                // The bone can be pulled away from the one above it only as far as the stretch settings allow, the
                // same way a grabbed bone cannot be stretched past its maximum in VRChat.
                var restDistance = _grabBone.RestLocalPosition.magnitude;
                if (local.sqrMagnitude > 1e-12f && restDistance > 1e-6f)
                {
                    local = local.normalized * Mathf.Clamp(local.magnitude,
                        restDistance * (1f - Mathf.Clamp01(wrapper.maxSquish)),
                        restDistance * (1f + wrapper.maxStretch));
                }

                _grabBone.PositionOffset = local - rest;
            }
            else
            {
                // A bone that was let go drifts back to where it rests; a posed one stays where it was put, even while
                // the bone above keeps moving.
                foreach (var bone in Bones())
                {
                    if (bone.Transform == null) continue;

                    if (!bone.Posed)
                    {
                        bone.PositionOffset = Vector3.Lerp(bone.PositionOffset, Vector3.zero, 0.15f);
                        continue;
                    }

                    var parent = bone.Transform.parent;
                    var delta = bone.PosedPosition - bone.Transform.position;
                    if (parent != null) delta = parent.InverseTransformVector(delta);

                    bone.PositionOffset += delta;
                }
            }

            // Turn every bone so it points at the tip that was just found, and let the limits decide how far it may
            // bend away from where it rests.
            foreach (var chain in _chains)
            foreach (var bone in chain)
            {
                var transform = bone.Transform;
                if (transform == null) continue;

                var parentRotation = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
                var restRotation = parentRotation * bone.RestLocalRotation;
                var restAim = restRotation * bone.LocalAim;

                var aim = bone.Tip - transform.position;
                if (aim.sqrMagnitude < 1e-10f) continue;

                var local = Quaternion.Inverse(parentRotation) *
                            (Quaternion.FromToRotation(restAim, aim.normalized) * restRotation);

                local = Freeze(local, bone);
                var target = Limit(local, bone);
                var current = transform.localRotation;

                // One step may only turn a bone so far, so a collision that suddenly pushes a tip across the bone
                // cannot make the chain jump to the other side.
                var angle = Quaternion.Angle(current, target);
                if (angle > MaxStepAngle) target = Quaternion.Slerp(current, target, MaxStepAngle / angle);

                transform.localRotation = hold > 0f
                    ? Quaternion.Slerp(current, target, 1f - hold)
                    : target;

                // A stretched or squished bone moves the child it carries, so the mesh follows the length as well.
                if (bone.Child == null || bone.RestLength < 1e-10f) continue;

                bone.Child.StretchScale = Mathf.Clamp(bone.Length / bone.RestLength, 1f - wrapper.maxSquish,
                    1f + wrapper.maxStretch);
            }

            // Where a bone sits is its rest position scaled by the stretch of the bone above it, plus whatever a grab
            // moved it by.
            foreach (var chain in _chains)
            foreach (var bone in chain)
            {
                if (bone.Transform == null) continue;

                bone.Transform.localPosition = bone.RestLocalPosition * bone.StretchScale + bone.PositionOffset;
            }

            foreach (var chain in _chains) SyncTips(chain);
        }

        /// <summary>
        ///     The dot product of two directions, as a measure of how far a bone has bent away from where it rests: one
        ///     at rest, zero when it points somewhere else entirely.
        /// </summary>
        private static float Alignment(Vector3 current, Vector3 rest)
        {
            var currentLength = current.magnitude;
            var restLength = rest.magnitude;
            if (currentLength < 1e-10f || restLength < 1e-10f) return 1f;

            return Mathf.Clamp01(Vector3.Dot(current / currentLength, rest / restLength));
        }

        /// <summary>The world position the tip of a bone has when nothing moves it, following its parent as it is now.</summary>
        private static Vector3 RestTip(Bone bone)
        {
            var parentRotation = bone.Transform.parent != null ? bone.Transform.parent.rotation : Quaternion.identity;
            return bone.Transform.position +
                   (parentRotation * bone.RestLocalRotation) * bone.LocalEndpoint;
        }

        /// <summary>Reads the tips back from the bones that were just turned, so the next step starts from that pose.</summary>
        private void SyncTips(List<Bone> chain)
        {
            foreach (var bone in chain)
            {
                if (bone.Transform == null) continue;

                // The carry-over is the motion the bones actually had, not the one the step asked for: the limits and
                // the stiffness only let a bone move part of the way, and the rest of the requested motion is dropped.
                bone.PreviousTip = bone.StartTip;
                bone.Tip = bone.Transform.TransformPoint(bone.LocalEndpoint);
            }
        }

        /// <summary>Keeps a bone out of the colliders, as far as its own collision radius reaches.</summary>
        private Vector3 Collide(Bone bone, Vector3 tip)
        {
            var wrapper = _wrapper;
            if (wrapper == null || wrapper.allowCollision == VRCPhysBoneBase.AdvancedBool.False) return tip;

            var radius = Mathf.Max(0f, wrapper.radius) * Mathf.Abs(bone.Transform.lossyScale.x);
            var origin = bone.Transform.position;

            foreach (var collider in _colliders)
            {
                if (collider.IsPlane)
                {
                    if (collider.InsideBounds) continue;

                    var distance = Vector3.Dot(tip - collider.A, collider.Normal);
                    if (distance < radius) tip += collider.Normal * (radius - distance);
                    continue;
                }

                // A bone is a capsule along its length, or a sphere where it starts when the collider asks for that.
                Vector3 bonePoint;
                Vector3 shapePoint;

                if (collider.BonesAsSpheres)
                {
                    bonePoint = origin;
                    shapePoint = collider.IsCapsule ? ClosestOnSegment(collider.A, collider.B, origin) : collider.A;
                }
                else if (collider.IsCapsule)
                {
                    ClosestPoints(origin, tip, collider.A, collider.B, out bonePoint, out shapePoint);
                }
                else
                {
                    shapePoint = collider.A;
                    bonePoint = ClosestOnSegment(origin, tip, collider.A);
                }

                var separation = bonePoint - shapePoint;
                var distanceToShape = separation.magnitude;

                if (collider.InsideBounds)
                {
                    // The bone has to stay inside the shape, so it is pushed back in once it reaches the wall.
                    var inside = Mathf.Max(collider.Radius - radius, 0f);
                    if (distanceToShape <= inside) continue;

                    var inward = shapePoint - tip;
                    tip += (inward.sqrMagnitude > 1e-10f ? inward.normalized : Vector3.up) *
                           (distanceToShape - inside);
                    continue;
                }

                var minimum = radius + collider.Radius;
                if (distanceToShape >= minimum) continue;

                // The tip is what can move, so it is pushed out along the line from the collider to the tip: the
                // closest point of the bone is where the depth is measured, but it is too close to the collider to
                // give a direction once the two nearly touch.
                var outward = tip - shapePoint;
                tip += (outward.sqrMagnitude > 1e-10f ? outward.normalized : Vector3.up) *
                       (minimum - distanceToShape);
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

        /// <summary>The closest points of two segments, which is how far a bone is from a capsule collider.</summary>
        private static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1,
            out Vector3 c2)
        {
            var d1 = q1 - p1;
            var d2 = q2 - p2;
            var r = p1 - p2;

            var a = Vector3.Dot(d1, d1);
            var e = Vector3.Dot(d2, d2);
            var f = Vector3.Dot(d2, r);

            float s;
            float t;

            if (a < 1e-10f && e < 1e-10f)
            {
                c1 = p1;
                c2 = p2;
                return;
            }

            if (a < 1e-10f)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                var c = Vector3.Dot(d1, r);
                if (e < 1e-10f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    var b = Vector3.Dot(d1, d2);
                    var denominator = a * e - b * b;
                    s = denominator > 1e-10f ? Mathf.Clamp01((b * f - c * e) / denominator) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }

            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        /// <summary>
        ///     A static freeze axis keeps the bone from turning around that axis: only the swing is kept, the twist
        ///     around the axis is removed. The axis is given in the space the bone rotates in.
        /// </summary>
        private Quaternion Freeze(Quaternion localRotation, Bone bone)
        {
            if (_freezeAxis.sqrMagnitude < 1e-10f) return localRotation;

            var axis = _freezeAxis.normalized;
            var delta = localRotation * Quaternion.Inverse(bone.RestLocalRotation);

            delta.ToAngleAxis(out var angle, out var deltaAxis);
            if (angle > 180f)
            {
                angle = 360f - angle;
                deltaAxis = -deltaAxis;
            }

            var twist = Quaternion.AngleAxis(Vector3.Dot(deltaAxis, axis) * angle, axis);
            return delta * Quaternion.Inverse(twist) * bone.RestLocalRotation;
        }

        /// <summary>
        ///     Clamps how far a bone is allowed to bend away from where its limit is centered. The limit types are the
        ///     ones of the wrapper: an angle limit is a cone, a hinge only bends on one axis, and a polar limit is that
        ///     cone swept across the other axis.
        /// </summary>
        private Quaternion Limit(Quaternion localRotation, Bone bone)
        {
            var wrapper = _wrapper;
            if (wrapper == null || wrapper.limitType == VRCPhysBoneBase.LimitType.None) return localRotation;

            var center = bone.RestLocalRotation * _limitOffset;
            var offset = Quaternion.Inverse(center) * localRotation;

            if (wrapper.limitType == VRCPhysBoneBase.LimitType.Angle)
            {
                offset.ToAngleAxis(out var angle, out var axis);
                if (angle > 180f)
                {
                    angle = 360f - angle;
                    axis = -axis;
                }

                var maxAngle = Mathf.Clamp(wrapper.maxAngleX, 0f, 180f);
                return angle <= maxAngle ? localRotation : center * Quaternion.AngleAxis(maxAngle, axis);
            }

            var euler = offset.eulerAngles;
            var x = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.x), -wrapper.maxAngleX, wrapper.maxAngleX);

            return wrapper.limitType == VRCPhysBoneBase.LimitType.Hinge
                ? center * Quaternion.Euler(x, 0f, 0f)
                : center * Quaternion.Euler(x, 0f,
                    Mathf.Clamp(Mathf.DeltaAngle(0f, euler.z), -wrapper.maxAngleZ, wrapper.maxAngleZ));
        }

        private void Restore()
        {
            foreach (var bone in Bones())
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

            /// <summary>The bone this one carries; its position scales with how far this bone is stretched.</summary>
            internal Bone? Child;

            internal Vector3 RestLocalPosition;
            internal Quaternion RestLocalRotation;
            internal Vector3 RestLocalScale;

            /// <summary>Whether this is the bone its chain starts at, which may rotate but not be moved.</summary>
            internal bool IsChainRoot;
            internal Vector3 LocalEndpoint;
            internal Vector3 LocalAim;
            internal float RestLength;
            internal float Length;
            internal Vector3 Tip;
            internal Vector3 PreviousTip;
            internal Vector3 StartTip;

            /// <summary>Share of the chain this bone carries, 1 in the middle of the chain and less towards the tip.</summary>
            internal float Weight;

            /// <summary>How far the bone above has stretched or squished this bone.</summary>
            internal float StretchScale = 1f;

            /// <summary>How far a grab has moved this bone away from its rest position, in the space of its parent.</summary>
            internal Vector3 PositionOffset;

            /// <summary>A posed bone keeps its offset; every other bone drifts back once it is let go.</summary>
            internal bool Posed;

            /// <summary>Where a posed bone was put, so it can be held there while the chain above moves.</summary>
            internal Vector3 PosedPosition;
        }

        private struct ColliderShape
        {
            internal Vector3 A;
            internal Vector3 B;
            internal Vector3 Normal;
            internal float Radius;
            internal bool IsCapsule;
            internal bool IsPlane;
            internal bool InsideBounds;
            internal bool BonesAsSpheres;
        }
    }
}
#endif
