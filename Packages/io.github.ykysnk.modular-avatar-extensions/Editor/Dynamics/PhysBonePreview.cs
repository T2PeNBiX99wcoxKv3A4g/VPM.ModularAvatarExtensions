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
        private List<Bone>? _grabChain;
        private int _grabIndex = -1;
        private bool _grabTip;
        private Vector3 _grabTarget;

        /// <summary>The preview the grab tool works on: the only one running, or the first of several.</summary>
        internal static PhysBonePreview? Active =>
            Running.Count == 0 ? null : Running.Values.First();

        /// <summary>Every preview that is running, so several phys bones can be moved at the same time.</summary>
        internal static IEnumerable<PhysBonePreview> All => Running.Values;

        internal bool IsGrabbing => _grabBone != null;

        /// <summary>
        ///     The points the grab tool can pick: the bones themselves and the tip of every chain, so the end of a hair can
        ///     be taken hold of where it actually ends. Only the root of the phys bone cannot be grabbed.
        /// </summary>
        internal IEnumerable<Vector3> GrabPoints
        {
            get
            {
                var root = _wrapper != null
                    ? DynamicsChain.Root(_wrapper.rootTransform, _wrapper) ?? _wrapper.transform
                    : null;

                foreach (var chain in _chains)
                {
                    if (chain.Count == 0) continue;

                    foreach (var bone in chain)
                        if (bone.Transform != null && bone.Transform != root)
                            yield return bone.Transform.position;

                    var last = chain[chain.Count - 1];

                    if (last.Transform != null)
                        yield return last.Transform.TransformPoint(last.TipLocal);
                }
            }
        }

        /// <summary>Grabs the bone closest to <paramref name="point" />, so the bone itself follows the mouse.</summary>
        internal void BeginGrab(Vector3 point)
        {
            // A phys bone cannot be grabbed when grabbing is turned off, and the bone a chain starts at cannot move
            // away from its parent at all, so it is not a handle either.
            if (_wrapper == null || _wrapper.allowGrabbing == VRCPhysBoneBase.AdvancedBool.False) return;

            Bone? closest = null;
            var best = float.MaxValue;
            List<Bone>? chainOfClosest = null;
            var indexOfClosest = -1;
            var tipOfClosest = false;

            var physRoot = DynamicsChain.Root(_wrapper.rootTransform, _wrapper) ?? _wrapper.transform;

            void Consider(Vector3 candidate, Bone bone, List<Bone> chain, int index, bool tip)
            {
                var distance = Vector3.Distance(candidate, point);
                if (distance >= best) return;

                best = distance;
                closest = bone;
                chainOfClosest = chain;
                indexOfClosest = index;
                tipOfClosest = tip;
            }

            foreach (var chain in _chains)
            {
                for (var i = 0; i < chain.Count; i++)
                {
                    var bone = chain[i];
                    if (bone.Transform == null) continue;

                    // The root of the phys bone is where the chain hangs from and cannot be moved; every other bone,
                    // including the start of a chain that begins at a child, can be taken hold of.
                    if (bone.Transform != physRoot) Consider(bone.Transform.position, bone, chain, i, false);
                }

                // The end of the chain is a handle as well, which is where a hair is actually taken hold of.
                var last = chain[chain.Count - 1];

                if (last.Transform != null)
                    Consider(last.Transform.TransformPoint(last.TipLocal), last, chain, chain.Count - 1, true);
            }

            if (closest == null) return;

            closest.Posed = false;
            _grabBone = closest;
            _grabChain = chainOfClosest;
            _grabIndex = indexOfClosest;
            _grabTip = tipOfClosest;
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
            _grabChain = null;
            _grabIndex = -1;
            _grabTip = false;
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
            if (_wrapper.ignoreOtherPhysBones) ignored.UnionWith(DynamicsChain.OtherRoots(_wrapper));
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
                        LocalGravity = transform.InverseTransformDirection(Vector3.down),
                        RestLength = length,
                        TipLocal = localEndpoint,
                        PreviousVectorLocal = transform.InverseTransformVector(transform.TransformPoint(localEndpoint) - transform.position)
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

            _limitOffset = Quaternion.Euler(wrapper.limitRotation);
            _freezeAxis = wrapper.staticFreezeAxis;

            var advanced = wrapper.integrationType == VRCPhysBoneBase.IntegrationType.Advanced;

            // The curves of the component scale a value over how deep a bone sits in its chain, so every bone reads its
            // own share of pull, spring, stiffness, gravity and the rest.
            var maxDepth = 0;
            foreach (var chain in _chains) maxDepth = Mathf.Max(maxDepth, chain.Count - 1);

            var span = maxDepth + (wrapper.endpointPosition != Vector3.zero ? 1 : 0);

            // A grabbed chain is pulled towards the mouse as a whole, from its root down to the grabbed bone, so the
            // bones above it turn along instead of the grabbed one swinging on its own.
            var grabPoints = _grabChain != null ? GrabPointsFor(_grabChain, _grabIndex) : null;

            foreach (var chain in _chains)
            {
                for (var i = 0; i < chain.Count; i++)
                {
                    var bone = chain[i];
                    var transform = bone.Transform;
                    if (transform == null) continue;

                    // The start of a chain that begins at a child hangs from a parent we do not move, so it cannot be
                    // turned towards the hand: it is put where the mouse is instead.
                    if (_grabBone == bone && _grabIndex == 0 && !_grabTip)
                    {
                        var parentOfRoot = transform.parent;
                        var drag = _grabTarget - transform.position;
                        if (parentOfRoot != null) drag = parentOfRoot.InverseTransformVector(drag);

                        drag *= Mathf.Clamp01(0.05f + Mathf.Clamp01(wrapper.grabMovement) * 0.95f);

                        bone.PositionOffset += drag;
                        transform.localPosition = bone.RestLocalPosition + bone.PositionOffset;
                    }

                    if (grabPoints != null && chain == _grabChain)
                    {
                        if (i < _grabIndex || (i == _grabIndex && _grabTip))
                        {
                            ApplyAim(bone, grabPoints[i + 1]);
                            continue;
                        }
                    }

                    var ratio = Ratio(i, span);

                    var pull = Mathf.Clamp01(Evaluate(wrapper.pullCurve, ratio) * wrapper.pull);
                    var spring = Mathf.Clamp01(Evaluate(wrapper.springCurve, ratio) * wrapper.spring);
                    var stiffness = Mathf.Clamp01(Evaluate(wrapper.stiffnessCurve, ratio) * wrapper.stiffness);
                    var gravity = Evaluate(wrapper.gravityCurve, ratio) * wrapper.gravity;
                    var falloff = Mathf.Clamp01(Evaluate(wrapper.gravityFalloffCurve, ratio) * wrapper.gravityFalloff);
                    var stretchMotion = Mathf.Clamp01(Evaluate(wrapper.stretchMotionCurve, ratio) * wrapper.stretchMotion);

                    // The collision radius is a curve too: the ends of a hair are thinner than its middle, so they are
                    // not pushed out of a collider the rest of the chain keeps its distance from.
                    bone.CollisionRadius = wrapper.radius * Evaluate(wrapper.radiusCurve, ratio) *
                                           Mathf.Abs(transform.lossyScale.x);

                    var begin = transform.position;
                    var parentRotation = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
                    var restRotation = parentRotation * bone.RestLocalRotation;

                    // Where the tip sits when the bone follows its rest pose, in world units.
                    var restTip = begin + restRotation * Vector3.Scale(transform.lossyScale, bone.LocalEndpoint);
                    var restLength = Mathf.Max((restTip - begin).magnitude, MinLength);
                    bone.RestLength = restLength;

                    // The tip follows the bone: it is kept in the space of the bone, so moving the bone carries it along.
                    var tip = transform.TransformPoint(bone.TipLocal);
                    var tipBefore = tip;
                    var previousVector = transform.TransformVector(bone.PreviousVectorLocal);
                    var previousVelocity = transform.TransformVector(bone.PreviousVelocityLocal);

                    // Gravity turns the place the bone wants to rest towards the ground rather than pushing the bone
                    // down: 0 keeps the rest pose and 1 rests straight down, which is what the VRChat component does.
                    var target = restTip;

                    if (gravity != 0f && !bone.Posed && _grabBone != bone)
                    {
                        var amount = Mathf.Abs(gravity);

                        if (falloff > 0f)
                        {
                            var downInBone = restRotation * bone.LocalGravity;
                            var alignment = Mathf.Clamp(Vector3.Dot(downInBone, Vector3.down), -1f, 1f);
                            amount *= Mathf.Lerp(1f - falloff, 1f, Mathf.Min(1f, 1f - alignment));
                        }

                        var restDirection = restTip - begin;
                        var down = Vector3.down * Mathf.Sign(gravity) * restLength;
                        var blended = Vector3.Lerp(restDirection, down, Mathf.Clamp01(amount));

                        if (blended.sqrMagnitude > 1e-10f) target = begin + blended.normalized * restLength;
                    }

                    Vector3 force;

                    if (bone.Posed)
                    {
                        force = Vector3.zero;
                    }
                    else if (advanced)
                    {
                        // Momentum carries the bone, pull brings it back, stiffness holds the turn it had.
                        force = previousVelocity * spring;
                        force += (target - (tip + force)) * pull;
                        if (stiffness > 0f) force += (previousVector - (tip + force - begin)) * stiffness;
                    }
                    else
                    {
                        // The simplified integration is a pull with the wobble of the spring mixed into it.
                        force = (target - tip) * pull;
                        force = Vector3.Lerp(force, previousVelocity, Mathf.Min(1f, Mathf.Lerp(0f, 0.99f, spring)));
                    }

                    // The stretch motion keeps a step from changing the length by more than the previous step did, so a
                    // chain does not jump to its full stretch at once.
                    if (!bone.Posed && stretchMotion < 1f)
                    {
                        var vector = tip + force - begin;
                        var length = vector.magnitude;
                        var previousLength = previousVector.magnitude;

                        if (length > 1e-10f && previousLength > 1e-10f)
                        {
                            var limited = length < restLength
                                ? Mathf.Clamp(length, previousLength, restLength)
                                : Mathf.Clamp(length, restLength, previousLength);

                            force = begin + vector.normalized * Mathf.Lerp(limited, length, stretchMotion) - tip;
                        }
                    }

                    tip += force;

                    var minLength = restLength * (1f - Mathf.Clamp01(wrapper.maxSquish));
                    var maxLength = restLength * (1f + wrapper.maxStretch);

                    tip = ClampLength(begin, tip, minLength, maxLength);

                    if (!bone.Posed)
                    {
                        var collided = Collide(bone, tip);
                        if ((collided - tip).sqrMagnitude > 1e-12f) tip = ClampLength(begin, collided, minLength, maxLength);
                    }

                    if (!bone.Posed)
                    {
                        // The simplified integration carries the force it applied, the advanced one the motion it made.
                        bone.PreviousVelocityLocal =
                            transform.InverseTransformVector(advanced ? tip - tipBefore : force);
                    }

                    bone.PreviousVectorLocal = transform.InverseTransformVector(tip - begin);

                    // Turn the bone so its rest direction points at the tip, as far as its limits allow.
                    var aim = tip - begin;

                    if (aim.sqrMagnitude > 1e-10f)
                    {
                        var local = Quaternion.Inverse(parentRotation) *
                                    (Quaternion.FromToRotation(restRotation * bone.LocalAim, aim.normalized) *
                                     restRotation);

                        local = Freeze(local, bone);

                        var limited = Limit(local, bone);
                        var angle = Quaternion.Angle(transform.localRotation, limited);

                        if (angle > MaxStepAngle)
                            limited = Quaternion.Slerp(transform.localRotation, limited, MaxStepAngle / angle);

                        transform.localRotation = limited;
                    }

                    // The bone carries the one below it along, scaled by how far it was stretched or squished.
                    if (bone.Child?.Transform != null)
                    {
                        var lengthRatio = (tip - begin).magnitude / restLength;
                        bone.Child.Transform.localPosition = bone.LocalEndpoint * lengthRatio + bone.Child.PositionOffset;
                    }

                    if (bone.IsChainRoot) transform.localPosition = bone.RestLocalPosition + bone.PositionOffset;

                    bone.TipLocal = transform.InverseTransformPoint(tip);
                }
            }

            // A bone that was let go drifts back to where it rests; a posed one stays where it was put, even while the
            // bones above it keep moving.
            foreach (var bone in Bones())
            {
                if (bone.Transform == null) continue;

                // The bone the mouse holds is moved by the grab itself, so its offset is not left to drift.
                if (_grabBone == bone) continue;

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

        /// <summary>How deep a bone sits in its chain, from 0 at the root to 1 at the tip, which is where the curves are read.</summary>
        private static float Ratio(int index, int span) => span > 0 ? Mathf.Clamp01(index / (float)span) : 0f;

        /// <summary>
        ///     Where every joint of a chain sits while it is held by the mouse: from the root, which does not move, down to
        ///     the grabbed bone, with the hand at its tip. The bones keep their length, so the chain turns towards the
        ///     hand as a whole instead of one bone swinging away from the rest.
        /// </summary>
        private Vector3[]? GrabPointsFor(List<Bone> chain, int index)
        {
            if (index < 0 || index >= chain.Count || chain[0].Transform == null) return null;

            // A chain start that is dragged as a whole is moved by the mouse, not solved as a chain.
            if (index == 0 && !_grabTip) return null;

            // The joints are the bones' own origins, down to the grabbed one, and the hand is where that one has to go;
            // when the tip was grabbed, the end of the last bone is the last joint.
            var count = index + 1 + (_grabTip ? 1 : 0);
            var points = new Vector3[count];
            var lengths = new float[count - 1];

            for (var i = 0; i <= index; i++)
            {
                points[i] = chain[i].Transform.position;

                if (i > 0) lengths[i - 1] = Mathf.Max((points[i] - points[i - 1]).magnitude, MinLength);
            }

            if (_grabTip)
            {
                var last = chain[index];
                points[index + 1] = last.Transform.TransformPoint(last.TipLocal);
                lengths[index] = Mathf.Max((points[index + 1] - points[index]).magnitude, MinLength);
            }

            var root = points[0];
            var total = 0f;
            foreach (var length in lengths) total += length;

            var toHand = _grabTarget - root;
            var reach = toHand.magnitude;
            if (reach < 1e-6f) return null;

            // The chain can only reach as far as it is long.
            points[count - 1] = reach > total ? root + toHand / reach * total : _grabTarget;

            // Pull the joints towards the hand and then back to the root a few times, which straightens the chain out
            // towards where it is held while keeping every bone its own length.
            for (var iteration = 0; iteration < 8; iteration++)
            {
                for (var i = count - 2; i >= 0; i--)
                {
                    var direction = points[i] - points[i + 1];
                    points[i] = points[i + 1] +
                                (direction.sqrMagnitude > 1e-12f ? direction.normalized : Vector3.down) * lengths[i];
                }

                points[0] = root;

                for (var i = 1; i < count; i++)
                {
                    var direction = points[i] - points[i - 1];
                    points[i] = points[i - 1] +
                                (direction.sqrMagnitude > 1e-12f ? direction.normalized : Vector3.down) * lengths[i - 1];
                }
            }

            return points;
        }

        /// <summary>Turns a bone so it points at <paramref name="tip" />, and puts the bone below it there.</summary>
        private void ApplyAim(Bone bone, Vector3 tip)
        {
            var transform = bone.Transform;
            var begin = transform.position;
            var parentRotation = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
            var restRotation = parentRotation * bone.RestLocalRotation;
            var aim = tip - begin;

            if (aim.sqrMagnitude > 1e-10f)
            {
                var local = Quaternion.Inverse(parentRotation) *
                            (Quaternion.FromToRotation(restRotation * bone.LocalAim, aim.normalized) * restRotation);

                local = Freeze(local, bone);

                var limited = Limit(local, bone);
                var angle = Quaternion.Angle(transform.localRotation, limited);

                if (angle > MaxStepAngle)
                    limited = Quaternion.Slerp(transform.localRotation, limited, MaxStepAngle / angle);

                transform.localRotation = limited;
            }

            if (bone.Child?.Transform != null)
                bone.Child.Transform.localPosition = transform.InverseTransformVector(tip - begin);

            bone.TipLocal = transform.InverseTransformPoint(tip);
            bone.PreviousVectorLocal = transform.InverseTransformVector(tip - begin);
        }

        /// <summary>A curve of the component, or 1 where it is empty, which is what VRChat does as well.</summary>
        private static float Evaluate(AnimationCurve? curve, float t) =>
            curve != null && curve.length > 0 ? curve.Evaluate(t) : 1f;

        /// <summary>The point at the given length from <paramref name="origin" /> towards <paramref name="tip" />.</summary>
        private static Vector3 ClampLength(Vector3 origin, Vector3 tip, float minLength, float maxLength)
        {
            var vector = tip - origin;
            var length = vector.magnitude;

            if (length < 1e-10f) return tip;

            return origin + vector * (Mathf.Clamp(length, minLength, maxLength) / length);
        }

        /// <summary>Keeps a bone out of the colliders, as far as its own collision radius reaches.</summary>
        private Vector3 Collide(Bone bone, Vector3 tip)
        {
            var wrapper = _wrapper;
            if (wrapper == null || wrapper.allowCollision == VRCPhysBoneBase.AdvancedBool.False) return tip;

            var radius = Mathf.Max(0f, bone.CollisionRadius);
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

            /// <summary>The direction of the world's down in the space of this bone, which is where gravity pulls it.</summary>
            internal Vector3 LocalGravity;

            /// <summary>The length of the bone in world units, read again every step.</summary>
            internal float RestLength;

            /// <summary>How far this bone reaches into a collider, read from the radius curve every step.</summary>
            internal float CollisionRadius;

            /// <summary>The tip of the bone in its own space, so it follows whenever the bone is moved or turned.</summary>
            internal Vector3 TipLocal;

            /// <summary>The tip of the last step in the space of the bone, so moving the avatar carries it along.</summary>
            internal Vector3 PreviousVectorLocal;

            /// <summary>The force the last step applied, or with the advanced integration the motion it made.</summary>
            internal Vector3 PreviousVelocityLocal;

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
