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
    ///         The solver follows the one in VRChat rather than approximating it. A bone is a point that keeps a length,
    ///         the point is kept in the world while the body moves (so a move of the avatar drags the chain instead of
    ///         gluing it to the body), and the forces are the ones the component has: gravity turns the rest direction
    ///         rather than pushing down, pull returns the bone, spring carries the step before, stiffness holds the
    ///         direction it had, immobile decides how much of the body's motion the chain follows, and the stretch
    ///         motion limits how fast a step may change the length. The limit types, the curves over the depth of a
    ///         bone, the collider shapes and the way a branch of several children is handed are the ones of the
    ///         component too.
    ///     </para>
    /// </summary>
    internal sealed class PhysBonePreview
    {
        private const float Step = 1f / 60f;
        private const int MaxStepsPerFrame = 3;
        private const float MaxFrameTime = 0.2f;
        private const float MinLength = 8e-6f;
        private const int MaxBones = 256;

        /// <summary>
        ///     How much of the trail left by a move is pulled back into the rest pose per step. A component with pull of
        ///     its own brings the trail in anyway; this is what brings it in for the ones that have none, and it is
        ///     slow enough that the chain still reads as being left behind while the body moves.
        /// </summary>
        private const float Recovery = 0.06f;

        private static readonly Dictionary<int, PhysBonePreview> Running = new();

        /// <summary>The previews the current update has to drop, which cannot be dropped while the dictionary is read.</summary>
        private static readonly List<PhysBonePreview> Removing = new();

        private static bool _hooked;

        /// <summary>Raised when a preview starts or stops, so an inspector can update its buttons.</summary>
        internal static event Action? StateChanged;

        private readonly List<Bone> _bones = new();
        private readonly List<ColliderShape> _colliders = new();
        private readonly List<ModularAvatarExtensionsConstraintBase> _suspendedConstraints = new();
        private readonly ModularAvatarExtensionsPhysBone _wrapper;

        private double _lastTime;
        private float _accumulator;
        private int _colliderRefresh;
        private int _maxDepth;

        /// <summary>Whether a step moved a bone, which is what the scene view has to be redrawn for.</summary>
        private bool _posed;

        private int _grabBone = -1;
        private int[]? _grabPath;
        private Vector3 _grabTarget;

        /// <summary>The preview the grab tool works on: the only one running, or the first of several.</summary>
        internal static PhysBonePreview? Active =>
            Running.Count == 0 ? null : Running.Values.First();

        /// <summary>Every preview that is running, so several phys bones can be moved at the same time.</summary>
        internal static IEnumerable<PhysBonePreview> All => Running.Values;

        /// <summary>The component the preview moves.</summary>
        internal ModularAvatarExtensionsPhysBone? Wrapper => _wrapper;

        /// <summary>Whether the chain currently has a point the mouse can take hold of.</summary>
        internal bool HasGrabPoints => GrabPoints.Any();

        internal bool IsGrabbing => _grabBone >= 0;

        /// <summary>Whether the mouse can take hold of this chain, which is the component's own grabbing setting.</summary>
        internal bool CanGrab =>
            _wrapper != null && _wrapper.allowGrabbing != VRCPhysBoneBase.AdvancedBool.False;

        /// <summary>
        ///     The points the grab tool can pick: the ends of simulated bones and the joints below them, so the tip of a
        ///     hair can be taken hold of where it actually ends. The root's own position is not a handle: it is where the
        ///     chain hangs from and cannot move, but its end still is when the chain ends right at the root.
        /// </summary>
        internal IEnumerable<Vector3> GrabPoints
        {
            get
            {
                foreach (var (index, tip) in GrabHandles())
                {
                    var bone = _bones[index];
                    yield return tip ? bone.EndPoint : bone.Position;
                }
            }
        }

        /// <summary>
        ///     Every point a grab can turn a simulated bone towards: the end of a simulated leaf, which includes the
        ///     root of a chain that has no child, and the joint of any bone under one the solver moves.
        /// </summary>
        private IEnumerable<(int Index, bool Tip)> GrabHandles()
        {
            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i];

                // A simulated bone turns around its begin point; when it has a child, that child's joint below is
                // the same point and is offered as that bone's position instead.
                if (bone.Simulated != Simulated.None && bone.Child < 0) yield return (i, true);

                var parent = bone.Parent;
                if (parent >= 0 && _bones[parent].Simulated != Simulated.None) yield return (i, false);
            }
        }

        /// <summary>Grabs the closest handled point, so the bone that carries it follows the mouse.</summary>
        internal void BeginGrab(Vector3 point)
        {
            // A phys bone cannot be grabbed when grabbing is turned off, and the root of the chain cannot move.
            if (_wrapper == null || _wrapper.allowGrabbing == VRCPhysBoneBase.AdvancedBool.False) return;

            var best = float.MaxValue;
            var closest = -1;
            var tip = false;

            foreach (var (index, isTip) in GrabHandles())
            {
                var bone = _bones[index];
                var distance = Vector3.Distance(isTip ? bone.EndPoint : bone.Position, point);
                if (distance >= best) continue;

                best = distance;
                closest = index;
                tip = isTip;
            }

            if (closest < 0) return;

            _grabBone = closest;
            _grabTarget = point;
            _grabPath = PathTo(closest, tip);
        }

        internal void DragGrab(Vector3 point) => _grabTarget = point;

        /// <summary>
        ///     Lets go of the grabbed bone. With pose the bones keep the orientation they were put in; without it, they
        ///     drift back to where they rest.
        /// </summary>
        internal void EndGrab(bool pose)
        {
            if (pose && _wrapper != null && _wrapper.allowPosing != VRCPhysBoneBase.AdvancedBool.False)
                foreach (var index in _grabPath ?? Array.Empty<int>())
                {
                    var bone = _bones[index];

                    // A pose is the rest the bone is pulled towards, so the orientation and the length it was left at
                    // become what the physics returns to.
                    bone.LocalPoseRotation = bone.LocalRotation;
                    var ratio = Vector3.Distance(bone.EndPoint, bone.BeginPoint) /
                                Mathf.Max(bone.GlobalRestLength, MinLength);
                    bone.LocalPoseBoneVector = SafeNormalize(bone.OriginalLocalVector, Vector3.up) *
                                               (bone.OriginalLocalBoneLength * ratio);
                }

            _grabBone = -1;
            _grabPath = null;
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

        /// <summary>Captures the chain again from its current settings and rest pose, keeping a running preview running.</summary>
        internal static void Restart(ModularAvatarExtensionsPhysBone wrapper)
        {
            if (wrapper == null || !Running.ContainsKey(wrapper.GetInstanceID())) return;

            Stop(wrapper);
            Start(wrapper);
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

            // Grab points are drawn from the captured bones, so the scene view has to repaint as soon as the preview
            // starts instead of waiting for the first step that happens to move a bone.
            SceneView.RepaintAll();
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

        private static void StopAll()
        {
            // The pose goes back before the previews are dropped, so a script reload or a play mode transition does not
            // leave the avatar standing in a simulated pose with nothing left that would bring it back.
            foreach (var preview in Running.Values.ToArray())
            {
                preview.Restore();
                preview.Remove();
            }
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

            // The editor runs this callback many times a second, so the previews that have to go are collected in a
            // list of their own rather than a copy of the dictionary made on every call.
            foreach (var preview in Running.Values)
            {
                if (preview._wrapper == null || !preview._wrapper.isActiveAndEnabled)
                {
                    preview.Restore();
                    Removing.Add(preview);
                    continue;
                }

                preview.StepFrame();
            }

            foreach (var preview in Removing) preview.Remove();
            Removing.Clear();
        }

        private void Remove()
        {
            RestoreSuspendedConstraints();
            if (_wrapper != null) Running.Remove(_wrapper.GetInstanceID());
            if (Running.Count == 0) Unhook();
            StateChanged?.Invoke();

            // The bones were put back or left posed by this preview, and no step runs any more to redraw them.
            SceneView.RepaintAll();
        }

        /// <summary>
        ///     Reads the bones of the component, their rest pose, their settings and the colliders. False when there is
        ///     nothing to move.
        /// </summary>
        private bool Capture()
        {
            if (_wrapper == null) return false;

            var root = DynamicsChain.Root(_wrapper.rootTransform, _wrapper) ?? _wrapper.transform;
            var ignored = DynamicsChain.ResolveAll(_wrapper.ignoreTransforms, _wrapper);
            if (_wrapper.ignoreOtherPhysBones) ignored.UnionWith(DynamicsChain.OtherRoots(_wrapper));

            _bones.Clear();
            _maxDepth = 0;
            AddBones(root, -1, 0, ignored);

            if (_bones.Count == 0) return false;

            foreach (var bone in _bones) ReadSettings(bone);
            foreach (var bone in _bones) ComputeRestTransform(bone);

            var rootParent = _bones[0].Transform.parent;
            var rootParentMatrix = rootParent != null ? rootParent.localToWorldMatrix : Matrix4x4.identity;
            var sceneRoot = _bones[0].Transform.root;
            var immobileMatrix = _wrapper.immobileType == VRCPhysBoneBase.ImmobileType.AllMotion
                ? rootParentMatrix
                : Matrix4x4.TRS(sceneRoot.position, Quaternion.identity, Vector3.one);
            var inverseImmobile = inverse(immobileMatrix);

            foreach (var bone in _bones)
            {
                var parentMatrix = bone.Parent < 0 ? rootParentMatrix : _bones[bone.Parent].LocalToWorld;
                bone.LocalToWorld = parentMatrix * Matrix4x4.TRS(bone.LocalPosition, bone.LocalRotation,
                    bone.LocalScale);
                bone.Position = bone.LocalToWorld.MultiplyPoint3x4(Vector3.zero);

                bone.BeginPoint = bone.Position;
                bone.EndPoint = bone.LocalToWorld.MultiplyPoint3x4(bone.LocalBoneVector);
                bone.PrevEndPoint = bone.EndPoint;
                bone.PrevVector = bone.EndPoint - bone.BeginPoint;
                bone.ImmobileEndpoint = inverseImmobile.MultiplyPoint3x4(bone.EndPoint);
                bone.PrevLocalRotation = bone.LocalRotation;
                bone.PrevLocalPosition = bone.LocalPosition;
                bone.PrevVelocity = Vector3.zero;
            }

            CaptureColliders();
            SuspendConstraints();
            return true;
        }

        /// <summary>
        ///     A constraint of this package on a bone keeps solving in edit mode, so it would overwrite the preview
        ///     each update and bake the preview pose into its offsets. Suspend the ones that drive a bone of the chain
        ///     until the preview stops, then put them back exactly as they were.
        /// </summary>
        private void SuspendConstraints()
        {
            _suspendedConstraints.Clear();
            if (_bones.Count == 0 || _bones[0].Transform == null) return;

            var root = _bones[0].Transform.root;
            var bones = new HashSet<Transform>();
            foreach (var bone in _bones)
                if (bone.Transform != null)
                    bones.Add(bone.Transform);

            foreach (var constraint in root.GetComponentsInChildren<ModularAvatarExtensionsConstraintBase>(true))
            {
                if (constraint == null || !constraint.isActiveAndEnabled) continue;

                var target = constraint.targetTransform?.Get(constraint)?.transform ?? constraint.transform;
                if (!bones.Contains(target)) continue;

                constraint.enabled = false;
                _suspendedConstraints.Add(constraint);
            }
        }

        private void RestoreSuspendedConstraints()
        {
            foreach (var constraint in _suspendedConstraints)
                if (constraint != null) constraint.enabled = true;

            _suspendedConstraints.Clear();
        }

        /// <summary>
        ///     Adds a bone and everything below it. The bones are the whole subtree of the root transform, with the root
        ///     itself first, which is how the component collects them: a branch is a bone with several children, not the
        ///     end of anything.
        /// </summary>
        private void AddBones(Transform transform, int parent, int depth, HashSet<Transform> ignored)
        {
            if (_bones.Count >= MaxBones) return;

            var index = _bones.Count;
            if (depth > _maxDepth) _maxDepth = depth;

            var bone = new Bone
            {
                Transform = transform,
                Parent = parent,
                Depth = depth,
                OriginalLocalPosition = transform.localPosition,
                OriginalLocalRotation = transform.localRotation,
                OriginalLocalScale = transform.localScale,
                OriginalLocalGravityNormal = transform.InverseTransformDirection(Vector3.down)
            };

            _bones.Add(bone);

            if (parent >= 0 && _bones[parent].FirstChild < 0) _bones[parent].FirstChild = index;

            var average = Vector3.zero;
            var children = 0;

            for (var i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (ignored.Contains(child)) continue;

                average += child.localPosition;
                children++;
                AddBones(child, index, depth + 1, ignored);
            }

            bone.ChildCount = children;
            bone.IsEndBone = children == 0;
            bone.AverageChildPosition = children > 1 ? average / children : average;
        }

        /// <summary>
        ///     Reads what the component says about a bone. The curves scale a value over how deep the bone sits in its
        ///     chain, so every bone reads its own share of pull, spring, stiffness and the rest; the limits are read in
        ///     the space of the rest direction of the bone, which is where the solver applies them.
        /// </summary>
        private void ReadSettings(Bone bone)
        {
            var wrapper = _wrapper;
            var hasEndpoint = wrapper.endpointPosition != Vector3.zero;
            var depth = bone.Depth;

            var boneRatio = Ratio(depth, _maxDepth + (hasEndpoint ? 1 : 0) - 1);
            var transformRatio = Ratio(depth, _maxDepth + (hasEndpoint ? 1 : 0));

            bone.Pull = Mathf.Clamp01(Evaluate(wrapper.pullCurve, boneRatio) * wrapper.pull);
            bone.Spring = Mathf.Clamp01(Evaluate(wrapper.springCurve, boneRatio) * wrapper.spring);
            bone.Stiffness = Mathf.Clamp01(Evaluate(wrapper.stiffnessCurve, boneRatio) * wrapper.stiffness);
            bone.Gravity = Evaluate(wrapper.gravityCurve, boneRatio) * wrapper.gravity;
            bone.GravityFalloff = Mathf.Clamp01(Evaluate(wrapper.gravityFalloffCurve, boneRatio) * wrapper.gravityFalloff);
            bone.Immobile = Mathf.Clamp01(Evaluate(wrapper.immobileCurve, boneRatio) * wrapper.immobile);
            bone.Squish = 1f - Mathf.Clamp01(Evaluate(wrapper.maxSquishCurve, boneRatio) * wrapper.maxSquish);
            bone.Stretch = 1f + Mathf.Max(Evaluate(wrapper.maxStretchCurve, boneRatio) * wrapper.maxStretch, 0f);
            bone.StretchMotion = Mathf.Clamp01(Evaluate(wrapper.stretchMotionCurve, boneRatio) * wrapper.stretchMotion);
            bone.MaxAngle = new Vector2(
                Mathf.Max(0f, Evaluate(wrapper.maxAngleXCurve, boneRatio) * wrapper.maxAngleX),
                Mathf.Max(0f, Evaluate(wrapper.maxAngleZCurve, boneRatio) * wrapper.maxAngleZ));
            bone.LimitRotation = new Vector3(
                Evaluate(wrapper.limitRotationXCurve, boneRatio) * wrapper.limitRotation.x,
                Evaluate(wrapper.limitRotationYCurve, boneRatio) * wrapper.limitRotation.y,
                Evaluate(wrapper.limitRotationZCurve, boneRatio) * wrapper.limitRotation.z);

            bone.RadiusBegin = Evaluate(wrapper.radiusCurve, transformRatio) * wrapper.radius;
            bone.RadiusEnd = Evaluate(wrapper.radiusCurve,
                Ratio(depth + 1, _maxDepth + (hasEndpoint ? 1 : 0))) * wrapper.radius;
        }

        /// <summary>Works out which bone of the chain moves and what the bone it carries is.</summary>
        private void ComputeRestTransform(Bone bone)
        {
            if (bone.ChildCount == 1 ||
                (bone.ChildCount > 1 && _wrapper.multiChildType == VRCPhysBoneBase.MultiChildType.First))
            {
                bone.Simulated = Simulated.Child;
                bone.Child = bone.FirstChild;
                bone.LocalBoneVector = _bones[bone.FirstChild].OriginalLocalPosition;
            }
            else if (bone.IsEndBone)
            {
                bone.Simulated = Simulated.Endpoint;
                bone.LocalBoneVector = _wrapper.endpointPosition;
            }
            else if (_wrapper.multiChildType != VRCPhysBoneBase.MultiChildType.Ignore)
            {
                bone.Simulated = Simulated.Endpoint;
                bone.LocalBoneVector = bone.AverageChildPosition;
            }

            if (bone.Simulated == Simulated.Endpoint && bone.LocalBoneVector == Vector3.zero)
                bone.Simulated = Simulated.None;

            bone.OriginalLocalVector = bone.LocalBoneVector;
            bone.OriginalLocalBoneLength = bone.LocalBoneVector.magnitude;
            bone.LocalPoseBoneVector = bone.LocalBoneVector;
            bone.LocalPoseRotation = bone.OriginalLocalRotation;
            bone.LocalPosition = bone.OriginalLocalPosition;
            bone.LocalRotation = bone.OriginalLocalRotation;
            bone.LocalScale = bone.OriginalLocalScale;

            CalcLimitAxis(bone.OriginalLocalVector, bone.LimitRotation, out var axisX, out var axisY);
            bone.LimitAxisX = _wrapper.staticFreezeAxis != Vector3.zero ? _wrapper.staticFreezeAxis : axisX;
            bone.LimitAxisY = axisY;
        }

        private void CaptureColliders()
        {
            if (_wrapper == null) return;

            var added = new HashSet<Transform>();

            // The colliders the component names always collide, whatever its own collision setting says: that setting
            // only decides which other colliders of the avatar are taken as well.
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
            if (_wrapper.allowCollision == VRCPhysBoneBase.AdvancedBool.False || !_wrapper.collisionFilter.allowSelf)
                return;

            var avatar = RuntimeUtil.FindAvatarInParents(_wrapper.transform);
            if (avatar == null) return;

            foreach (var real in avatar.GetComponentsInChildren<VRCPhysBoneColliderBase>(true))
                if (IsGlobal(real.globalCollision, real.globalCollisionAllowSelf))
                    AddCollider(real, added);

            foreach (var wrapper in avatar.GetComponentsInChildren<ModularAvatarExtensionsPhysBoneCollider>(true))
                if (IsGlobal(wrapper.globalCollision, wrapper.globalCollisionAllowSelf))
                    AddCollider(wrapper, added);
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

            AddShape(root, collider.shapeType, collider.position, collider.rotation, collider.radius, collider.height,
                collider.insideBounds, collider.bonesAsSpheres);
        }

        private void AddCollider(ModularAvatarExtensionsPhysBoneCollider collider, HashSet<Transform> added)
        {
            var root = DynamicsChain.Root(collider.rootTransform, collider) ?? collider.transform;
            if (!added.Add(root)) return;

            AddShape(root, collider.shapeType, collider.position, collider.rotation, collider.radius, collider.height,
                collider.insideBounds, collider.bonesAsSpheres);
        }

        /// <summary>
        ///     Turns the settings of a collider into the shape the bones collide with: a capsule along the up axis of
        ///     the collider, a plane whose normal is that axis, or a sphere. The scale is the largest of the axes,
        ///     which is how VRChat sizes a shape under a transform that is scaled unevenly.
        /// </summary>
        private void AddShape(Transform root, VRCPhysBoneColliderBase.ShapeType shapeType, Vector3 position,
            Quaternion rotation, float radius, float height, bool insideBounds, bool bonesAsSpheres)
        {
            _colliders.Add(new ColliderShape
            {
                Root = root,
                ShapeType = shapeType,
                Position = position,
                Rotation = rotation,
                BaseRadius = radius,
                Height = height,
                InsideBounds = insideBounds,
                BonesAsSpheres = bonesAsSpheres
            });
        }

        /// <summary>
        ///     Places the shape in the world for the step. A collider belongs to a transform of the avatar, so it moves
        ///     with it while the preview runs, which is what keeps a moving hand from passing through settled hair.
        /// </summary>
        private static void Place(ref ColliderShape shape)
        {
            var scale = shape.Root.lossyScale;
            var size = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            var center = shape.Root.TransformPoint(shape.Position);
            var axis = shape.Root.rotation * shape.Rotation * Vector3.up;

            shape.Radius = Mathf.Max(shape.BaseRadius * size, MinLength);
            shape.A = center;
            shape.B = center;
            shape.Normal = axis.normalized;
            shape.IsCapsule = false;
            shape.IsPlane = false;

            switch (shape.ShapeType)
            {
                case VRCPhysBoneColliderBase.ShapeType.Capsule:
                    var half = Mathf.Max(shape.Height * size * 0.5f - shape.Radius, 0f);
                    shape.IsCapsule = true;
                    shape.A = center + axis * half;
                    shape.B = center - axis * half;
                    break;
                case VRCPhysBoneColliderBase.ShapeType.Plane:
                    shape.IsPlane = true;
                    break;
            }
        }

        private void StepFrame()
        {
            var now = EditorApplication.timeSinceStartup;
            var delta = Mathf.Clamp((float)(now - _lastTime), 0f, MaxFrameTime);
            _lastTime = now;
            _accumulator += delta;

            // A collider that was added, removed or edited while the preview runs is picked up again, without paying
            // for the lookups on every step.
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

            // A chain that has settled keeps its pose, so the scene view is only redrawn when a step moved something.
            // Redrawing it every frame is what makes a preview of a whole avatar cost more than the solver does.
            if (steps > 0 && _posed)
            {
                _posed = false;
                SceneView.RepaintAll();
            }
        }

        private void Tick()
        {
            var wrapper = _wrapper;
            if (wrapper == null || _bones.Count == 0) return;

            var root = _bones[0].Transform;
            var rootParent = root.parent;
            var rootParentMatrix = rootParent != null ? rootParent.localToWorldMatrix : Matrix4x4.identity;
            var sceneRoot = root.root;
            var immobileMatrix = wrapper.immobileType == VRCPhysBoneBase.ImmobileType.AllMotion
                ? rootParentMatrix
                : Matrix4x4.TRS(sceneRoot.position, Quaternion.identity, Vector3.one);
            var inverseImmobile = inverse(immobileMatrix);

            ReadTransforms(wrapper.isAnimated);

            for (var i = 0; i < _colliders.Count; i++)
            {
                var shape = _colliders[i];
                Place(ref shape);
                _colliders[i] = shape;
            }

            // The joints a grab pulls towards the mouse. The chain is solved as a whole, so the bones above the one
            // that was taken hold of turn along instead of the grabbed bone swinging on its own.
            var grabPoints = _grabPath != null ? SolveGrabPath(_grabPath) : null;

            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i];
                var parent = bone.Parent;

                Matrix4x4 parentMatrix;

                if (parent < 0)
                {
                    parentMatrix = rootParentMatrix;
                    bone.LocalPosition = bone.OriginalLocalPosition;
                }
                else
                {
                    var above = _bones[parent];

                    // A bone below one the solver moves is carried by it: its position is the vector of the parent,
                    // or that vector plus the offset it had from it when only some of the children follow.
                    if (above.Simulated != Simulated.None)
                        bone.LocalPosition = above.Child == i
                            ? above.LocalBoneVector
                            : above.LocalBoneVector + (bone.OriginalLocalPosition - above.OriginalLocalVector);
                    else
                        bone.LocalPosition = bone.OriginalLocalPosition;

                    parentMatrix = above.LocalToWorld;
                }

                if (bone.Simulated != Simulated.None) bone.LocalRotation = bone.PrevLocalRotation;

                bone.LocalToWorld = parentMatrix * Matrix4x4.TRS(bone.LocalPosition, bone.LocalRotation,
                    bone.LocalScale);
                bone.Position = bone.LocalToWorld.MultiplyPoint3x4(Vector3.zero);

                var scale = LossyScale(bone.LocalToWorld);
                var size = MaxComponent(scale);
                bone.GlobalRadiusBegin = bone.RadiusBegin * size;
                bone.BeginPoint = bone.Position;
                bone.EndPoint = bone.PrevEndPoint;
                var previousEnd = bone.PrevEndPoint;
                var previousVector = bone.PrevVector;
                var immobileReference = bone.ImmobileEndpoint;
                var restTarget = immobileReference;

                if (bone.Simulated != Simulated.None)
                {
                    // Immobile keeps a share of the point in the world while the body moves, which is what makes a
                    // chain drag behind a moving avatar instead of being glued to it. The reference the point is
                    // pulled towards is only carried by the body, never by this pull: that way the part of the body's
                    // motion the chain did not take keeps being pulled in over the following steps, which is what
                    // makes a chain settle back instead of keeping a permanent offset.
                    if (bone.Immobile > 0f)
                    {
                        bone.EndPoint += (immobileMatrix.MultiplyPoint3x4(immobileReference) - bone.EndPoint) *
                                         bone.Immobile;
                        previousEnd = bone.EndPoint;
                    }

                    bone.GlobalRadiusEnd = bone.Child < 0
                        ? bone.RadiusEnd * size
                        : bone.RadiusEnd * MaxComponent(Vector3.Scale(scale, _bones[bone.Child].LocalScale));

                    var vector = bone.LocalToWorld.MultiplyPoint3x4(bone.LocalBoneVector) - bone.Position;
                    var length = vector.magnitude;

                    if (length >= MinLength)
                    {
                        var restMatrix = parentMatrix * Matrix4x4.TRS(bone.LocalPosition, bone.LocalPoseRotation,
                            bone.LocalScale);
                        var restTip = restMatrix.MultiplyPoint3x4(bone.LocalPoseBoneVector);
                        var restLength = Mathf.Max((restTip - bone.BeginPoint).magnitude, MinLength);

                        bone.GlobalRestLength =
                            (bone.Position - restMatrix.MultiplyPoint3x4(bone.OriginalLocalVector)).magnitude;

                        var vertices = new SolverInput(this, bone, restTip, restLength, length, previousVector, i,
                            grabPoints);

                        var force = SolveForce(wrapper, vertices);

                        bone.EndPoint += force;

                        // Where the chain is pulled back to when the body is done moving: the rest of the bone, with
                        // gravity already folded in, in the space the immobile reference is kept in.
                        if (vertices.Grabbed) restTarget = immobileReference;
                        else
                            restTarget = inverseImmobile.MultiplyPoint3x4(
                                GravityTarget(bone, restTip, restLength));

                        var minLength = bone.GlobalRestLength * bone.Squish;
                        var maxLength = Mathf.Max(bone.GlobalRestLength * bone.Stretch, minLength);

                        bone.EndPoint = bone.BeginPoint + ClampVector(bone.EndPoint - bone.BeginPoint, minLength,
                            maxLength, vector);

                        // A bone that is being dragged is pulled towards the hand instead of where the physics put it,
                        // by as much as the component's grab movement says. The chain is what makes the mouse feel
                        // like it is holding hair rather than a single point.
                        var held = grabPoints != null ? GrabIndex(grabPoints, i) : -1;
                        if (held >= 0)
                            bone.EndPoint = Vector3.Lerp(bone.EndPoint, grabPoints![held + 1],
                                Mathf.Clamp01(wrapper.grabMovement));

                        length = Vector3.Distance(bone.BeginPoint, bone.EndPoint);
                        SolveCollisions(bone, minLength, length);
                        length = Vector3.Distance(bone.BeginPoint, bone.EndPoint);

                        // The bone keeps its own length and is turned towards the point the solver found, which is
                        // what makes the mesh follow.
                        var posedLength = bone.LocalPoseBoneVector.magnitude * (length / restLength);
                        bone.LocalBoneVector = SafeNormalize(bone.OriginalLocalVector, Vector3.up) * posedLength;

                        var direction = SafeNormalize(Scale(bone.LocalBoneVector, bone.LocalScale), Vector3.up);
                        var restSpace = parentMatrix *
                                        Matrix4x4.TRS(bone.LocalPosition, bone.OriginalLocalRotation, Vector3.one);
                        var axis = SafeNormalize(inverse(restSpace).MultiplyPoint3x4(bone.EndPoint), direction);

                        axis = ApplyAngleLimits(wrapper.limitType, bone.LimitAxisX, bone.LimitAxisY, axis,
                            bone.MaxAngle);

                        bone.LocalRotation = bone.OriginalLocalRotation * Quaternion.FromToRotation(direction, axis);
                    }
                }

                // The point was turned into the rotation, so it is read back out of the bone and kept for the next
                // step. That is what carries the motion of a bone into the one below it.
                bone.LocalToWorld = parentMatrix * Matrix4x4.TRS(bone.LocalPosition, bone.LocalRotation,
                    bone.LocalScale);
                bone.Position = bone.LocalToWorld.MultiplyPoint3x4(Vector3.zero);
                bone.EndPoint = bone.LocalToWorld.MultiplyPoint3x4(bone.LocalBoneVector);

                // The reference follows the point, so the share of the body's motion the chain did not take stays as
                // the trail it should be. It is also pulled a little towards where the chain rests, which is what
                // brings the trail back in once the body has stopped: without that, a component with no pull of its
                // own would keep the offset forever.
                bone.ImmobileEndpoint = Vector3.Lerp(inverseImmobile.MultiplyPoint3x4(bone.EndPoint), restTarget,
                    Recovery);
                bone.PrevEndPoint = bone.EndPoint;
                bone.PrevVector = bone.EndPoint - bone.BeginPoint;
                bone.PrevLocalRotation = bone.LocalRotation;
                bone.PrevLocalPosition = bone.LocalPosition;

                if (wrapper.integrationType == VRCPhysBoneBase.IntegrationType.Advanced)
                    bone.PrevVelocity = bone.EndPoint - previousEnd;

                WriteTransform(bone);
            }
        }

        /// <summary>
        ///     Reads the transforms before the step. A transform that something else moved, which is what animation does,
        ///     becomes the new rest of the bone, the way the component follows an animated chain.
        /// </summary>
        private void ReadTransforms(bool animated)
        {
            foreach (var bone in _bones)
            {
                var transform = bone.Transform;

                // One call for the pair rather than one each, which is what this loop spends its time on.
                transform.GetLocalPositionAndRotation(out var position, out var rotation);
                bone.LocalPosition = position;
                bone.LocalRotation = rotation;
                bone.LocalScale = transform.localScale;

                if (!animated || bone.Simulated == Simulated.None) continue;

                // What the preview itself wrote on the last step is the pose of the bone, so a value that differs from
                // it was put there by something else, and that becomes the new rest.
                if (Changed(bone.PrevLocalPosition, bone.LocalPosition)) bone.OriginalLocalPosition = bone.LocalPosition;

                if (Quaternion.Angle(bone.PrevLocalRotation, bone.LocalRotation) > 0.001f)
                {
                    bone.LocalPoseRotation = bone.LocalRotation;
                    bone.OriginalLocalRotation = bone.LocalRotation;
                }

                if (bone.Child < 0) continue;

                var child = _bones[bone.Child];
                if (!Changed(child.PrevLocalPosition, child.LocalPosition)) continue;

                bone.LocalPoseBoneVector = child.LocalPosition;
                bone.OriginalLocalVector = child.LocalPosition;
                bone.OriginalLocalBoneLength = child.LocalPosition.magnitude;
                CalcLimitAxis(bone.OriginalLocalVector, bone.LimitRotation, out var axisX, out var axisY);
                bone.LimitAxisX = _wrapper.staticFreezeAxis != Vector3.zero ? _wrapper.staticFreezeAxis : axisX;
                bone.LimitAxisY = axisY;
            }
        }

        /// <summary>Whether a value was moved by more than the noise of reading it back out of a transform.</summary>
        private static bool Changed(Vector3 previous, Vector3 next) =>
            Vector3.Distance(previous, next) > Mathf.Clamp(previous.magnitude * 0.001f, float.Epsilon, 0.01f);

        /// <summary>
        ///     The force of one step, with the two integrations and the two versions of the component. Returns the
        ///     displacement of the point rather than a world direction, which is what the solvers both end up with.
        /// </summary>
        private static Vector3 SolveForce(ModularAvatarExtensionsPhysBone wrapper, in SolverInput input)
        {
            var bone = input.Bone;
            var begin = bone.BeginPoint;
            var end = bone.EndPoint;
            var restTip = input.RestTip;
            var restLength = input.RestLength;
            var length = input.Length;
            var previousVector = input.PreviousVector;
            var direction = SafeNormalize(end - begin, Vector3.down);

            var simplified = wrapper.integrationType == VRCPhysBoneBase.IntegrationType.Simplified;

            if (wrapper.version == VRCPhysBoneBase.Version.Version_1_0)
            {
                // The older version eases the length towards the rest length before it applies anything else, so a
                // chain settles on its length first and only then follows its rest direction.
                var adjust = (restLength - length) * bone.Pull * 0.5f;
                length += adjust;

                var force = direction * adjust;

                if (simplified)
                {
                    force += (restTip - end) * bone.Pull;
                    if (bone.Gravity != 0f && !input.Grabbed)
                        force += GravityForce1(bone, previousVector, length);
                    force = Vector3.Lerp(force, bone.PrevVelocity,
                        Mathf.Min(1f, Mathf.Lerp(0f, 0.99f, bone.Spring)));
                    bone.PrevVelocity = force;
                }
                else
                {
                    force += bone.PrevVelocity * bone.Spring;
                    force += (restTip - (end + force)) * bone.Pull;
                    if (bone.Gravity != 0f && !input.Grabbed)
                        force += Vector3.down * (bone.Gravity * length * GravityFalloff(bone));
                    force += previousVector * bone.Stiffness;
                }

                return begin + SafeNormalize(end + force - begin, Vector3.down) * length - end;
            }

            // Version 1.1 turns the rest direction towards the ground rather than pushing the point down: 0 keeps the
            // rest pose, 1 rests straight down, and anything between is a direction between the two.
            if (bone.Gravity != 0f && !input.Grabbed)
                restTip = GravityTarget(bone, restTip, input.RestLength);

            Vector3 result;

            if (simplified)
            {
                result = (restTip - end) * bone.Pull;
                result = Vector3.Lerp(result, bone.PrevVelocity,
                    Mathf.Min(1f, Mathf.Lerp(0f, 0.99f, bone.Spring)));
                bone.PrevVelocity = result;
            }
            else
            {
                result = bone.PrevVelocity * bone.Spring;
                result += (restTip - (end + result)) * bone.Pull;
                if (bone.Stiffness > 0f)
                    result += (previousVector - (end + result - begin)) * bone.Stiffness;
            }

            // The stretch motion keeps a step from changing the length by more than the step before did, so a chain
            // does not jump to its full stretch at once.
            if (bone.StretchMotion < 1f)
            {
                var vector = end + result - begin;
                var stretched = vector.magnitude;
                var previous = previousVector.magnitude;

                if (stretched > MinLength && previous > MinLength)
                {
                    var limited = previous < input.RestLength
                        ? Mathf.Clamp(stretched, previous, input.RestLength)
                        : Mathf.Clamp(stretched, input.RestLength, previous);

                    result = begin + SafeNormalize(vector, direction) *
                             Mathf.Lerp(limited, stretched, bone.StretchMotion) - end;
                }
            }

            return result;
        }

        /// <summary>The perpendicular push the older version applies instead of turning the rest direction.</summary>
        private static Vector3 GravityForce1(Bone bone, Vector3 previousVector, float length)
        {
            var motion = SafeNormalize(previousVector, Vector3.down);
            var axis = SafeNormalize(Vector3.Cross(motion, Vector3.down), Vector3.right);
            var sideways = Quaternion.AngleAxis(90f, axis) * motion;

            return sideways * (bone.Gravity * length * GravityFalloff(bone) * Vector3.Dot(sideways, Vector3.down));
        }

        /// <summary>
        ///     Where the rest direction points once gravity has turned it, which is the pose the chain settles in when
        ///     nothing else moves it.
        /// </summary>
        private static Vector3 GravityTarget(Bone bone, Vector3 restTip, float restLength)
        {
            if (bone.Gravity == 0f) return restTip;

            var amount = Mathf.Abs(bone.Gravity) * GravityFalloff(bone);
            var restDirection = restTip - bone.BeginPoint;
            var down = Vector3.down * Mathf.Sign(bone.Gravity) * restLength;

            return bone.BeginPoint + SafeNormalize(Vector3.Lerp(restDirection, down, Mathf.Clamp01(amount)),
                restDirection) * restLength;
        }

        /// <summary>How much of the gravity reaches a bone that points away from the ground.</summary>
        private static float GravityFalloff(Bone bone)
        {
            if (bone.GravityFalloff <= 0f) return 1f;

            var down = bone.LocalToWorld.MultiplyVector(bone.OriginalLocalGravityNormal).normalized;
            var amount = Mathf.Min(1f, 1f - Vector3.Dot(down, Vector3.down));

            return Mathf.Lerp(1f - bone.GravityFalloff, 1f, amount);
        }

        /// <summary>Keeps a bone out of the colliders, as far as its own collision radius reaches.</summary>
        private void SolveCollisions(Bone bone, float minLength, float maxLength)
        {
            if (_colliders.Count == 0) return;

            var vector = bone.EndPoint - bone.BeginPoint;
            var length = vector.magnitude;
            if (length < MinLength) return;

            // A bone that starts inside a shape only reaches the wall a while after its own start, so the part of the
            // bone that is near its start is not pushed away from it.
            var beginRatio = 1f - Mathf.Max(0f, (length - bone.GlobalRadiusBegin) / length);
            var collided = false;

            foreach (var collider in _colliders)
            {
                if (collider.IsPlane)
                {
                    var depth = Vector3.Dot(collider.Normal, collider.A - bone.EndPoint) + bone.GlobalRadiusEnd;
                    if (depth <= 0f) continue;

                    bone.EndPoint += collider.Normal * depth;
                    bone.EndPoint =
                        bone.BeginPoint + ClampVector(bone.EndPoint - bone.BeginPoint, minLength, maxLength, vector);
                    collided = true;
                    continue;
                }

                var shapePoint = collider.IsCapsule
                    ? ClosestOnSegment(collider.A, collider.B, bone.EndPoint)
                    : collider.A;

                if (collider.InsideBounds)
                {
                    var depth = Vector3.Distance(bone.EndPoint, shapePoint) + bone.GlobalRadiusEnd - collider.Radius;
                    if (depth <= 0f) continue;

                    bone.EndPoint += SafeNormalize(shapePoint - bone.EndPoint, Vector3.up) * depth;
                    bone.EndPoint =
                        bone.BeginPoint + ClampVector(bone.EndPoint - bone.BeginPoint, minLength, maxLength, vector);
                    collided = true;
                    continue;
                }

                if (bone.GlobalRadiusEnd <= 0f) continue;

                // A bone is a capsule of its own: the radius at the point the collider is closest to decides how much
                // room it needs, which keeps a hair that is thicker in the middle out of a shape the tip can pass.
                var test = bone.EndPoint;
                var radius = bone.GlobalRadiusEnd;

                if (bone.GlobalRadiusBegin > 0f && !collider.BonesAsSpheres)
                {
                    var ratio = Mathf.Max(ClosestRatio(bone.BeginPoint, bone.EndPoint, shapePoint), beginRatio);
                    test = Vector3.Lerp(bone.BeginPoint, bone.EndPoint, ratio);
                    radius = Mathf.Lerp(bone.GlobalRadiusBegin, bone.GlobalRadiusEnd, ratio);
                }

                var distance = Vector3.Distance(test, shapePoint) - (radius + collider.Radius);
                if (distance >= 0f) continue;

                bone.EndPoint += SafeNormalize(shapePoint - test, Vector3.up) * distance;
                bone.EndPoint =
                    bone.BeginPoint + ClampVector(bone.EndPoint - bone.BeginPoint, minLength, maxLength, vector);
                collided = true;
            }

            // The simplified integration carries the force of the step before, and a collision has to take that away
            // or the bone would keep pushing into the shape it was just taken out of.
            if (collided && _wrapper != null &&
                _wrapper.integrationType == VRCPhysBoneBase.IntegrationType.Simplified)
                bone.PrevVelocity = Vector3.Lerp(bone.PrevVelocity, Vector3.zero, 0.25f);
        }

        /// <summary>
        ///     Clamps a direction to the cone, the hinge or the polar box of the component. The axes are the ones of
        ///     the rest direction of the bone, so the limit turns with the bone rather than with the world.
        /// </summary>
        private static Vector3 ApplyAngleLimits(VRCPhysBoneBase.LimitType type, Vector3 axisX, Vector3 axisY,
            Vector3 axis, Vector2 maxAngle)
        {
            switch (type)
            {
                case VRCPhysBoneBase.LimitType.Angle:
                    return LimitToCone(axisY, axis, maxAngle.x);

                case VRCPhysBoneBase.LimitType.Hinge:
                    // The hinge only bends around one axis: the part of the direction along the other one is removed
                    // first, so the bone cannot swing sideways at all.
                    axis += axisX * -Vector3.Dot(axisX, axis);
                    axis = SafeNormalize(axis, axisY);
                    return LimitToCone(axisY, axis, maxAngle.x);

                case VRCPhysBoneBase.LimitType.Polar:
                    var normal = SafeNormalize(Vector3.Cross(axisX, axisY), axisY);
                    var basis = new Matrix4x4(normal, axisX, axisY, new Vector4(0f, 0f, 0f, 1f));
                    var local = SafeNormalize(inverse(basis).MultiplyVector(axis), Vector3.forward);
                    var polar = CartesianToPolar(local);
                    polar.x = Mathf.Clamp(polar.x, -maxAngle.x, maxAngle.x);
                    polar.y = Mathf.Clamp(polar.y, -maxAngle.y, maxAngle.y);
                    return SafeNormalize(basis.MultiplyVector(PolarToCartesian(polar)), axis);

                default:
                    return axis;
            }
        }

        private static Vector3 LimitToCone(Vector3 center, Vector3 axis, float maxAngle)
        {
            var angle = AngleBetween(center, axis);
            if (angle <= maxAngle) return axis;

            var rotationAxis = SafeNormalize(Vector3.Cross(center, axis), center);
            return Quaternion.AngleAxis(maxAngle, rotationAxis) * center;
        }

        /// <summary>The axes the limits are measured from, which are the ones of the rest direction of the bone.</summary>
        private static void CalcLimitAxis(Vector3 boneVector, Vector3 limitRotation, out Vector3 axisX,
            out Vector3 axisY)
        {
            var rotation = Quaternion.FromToRotation(Vector3.up, SafeNormalize(boneVector, Vector3.up)) *
                           Quaternion.Euler(limitRotation);

            axisX = rotation * Vector3.right;
            axisY = rotation * Vector3.up;
        }

        /// <summary>
        ///     Where every joint of the chain sits while it is held by the mouse: from the root of the chain down to the
        ///     bone that has to reach the hand. The bones keep their length, so the chain turns towards the hand as a
        ///     whole instead of one bone swinging away from the rest.
        /// </summary>
        private Vector3[]? SolveGrabPath(int[] path)
        {
            if (path.Length == 0) return null;

            var count = path.Length + 1;
            var points = new Vector3[count];
            var lengths = new float[count - 1];

            for (var i = 0; i < path.Length; i++) points[i] = _bones[path[i]].Position;

            // The end of the last bone is the joint the hand takes, which is where a hair is actually held.
            points[count - 1] = _bones[path[path.Length - 1]].EndPoint;

            for (var i = 0; i < count - 1; i++)
                lengths[i] = Mathf.Max(Vector3.Distance(points[i + 1], points[i]), MinLength);

            var root = points[0];
            var reach = Vector3.Distance(_grabTarget, root);
            var total = lengths.Sum();

            points[count - 1] = reach > total ? root + (_grabTarget - root) / reach * total : _grabTarget;

            // Pull the joints towards the hand and then back to the root a few times, which straightens the chain out
            // towards where it is held while keeping every bone its own length.
            for (var iteration = 0; iteration < 8; iteration++)
            {
                for (var i = count - 2; i >= 0; i--)
                {
                    var direction = points[i] - points[i + 1];
                    points[i] = points[i + 1] + SafeNormalize(direction, Vector3.down) * lengths[i];
                }

                points[0] = root;

                for (var i = 1; i < count; i++)
                {
                    var direction = points[i] - points[i - 1];
                    points[i] = points[i - 1] + SafeNormalize(direction, Vector3.down) * lengths[i - 1];
                }
            }

            return points;
        }

        /// <summary>
        ///     The bones a grab turns, from the top of the chain down to the one whose end has to reach the hand. Taking
        ///     hold of a joint moves that joint, so the bone above it is the one that turns.
        /// </summary>
        private int[] PathTo(int index, bool tip)
        {
            var target = tip ? index : _bones[index].Parent;
            var path = new List<int>();

            while (target >= 0)
            {
                path.Add(target);

                var parent = _bones[target].Parent;
                if (parent < 0 || _bones[parent].Simulated == Simulated.None) break;

                target = parent;
            }

            path.Reverse();
            return path.ToArray();
        }

        private void WriteTransform(Bone bone)
        {
            var transform = bone.Transform;

            // Reading the pair at once costs one call, and a bone that did not move needs none of it written back.
            transform.GetLocalPositionAndRotation(out var position, out var rotation);
            if (position == bone.LocalPosition && rotation == bone.LocalRotation) return;

            transform.SetLocalPositionAndRotation(bone.LocalPosition, bone.LocalRotation);
            _posed = true;
        }

        private void Restore()
        {
            foreach (var bone in _bones)
            {
                if (bone.Transform == null) continue;

                bone.Transform.SetLocalPositionAndRotation(bone.OriginalLocalPosition, bone.OriginalLocalRotation);
                bone.Transform.localScale = bone.OriginalLocalScale;
            }

            RestoreSuspendedConstraints();
        }

        private static float Ratio(int index, int span) => span > 0 ? Mathf.Clamp01(index / (float)span) : 0f;

        /// <summary>A curve of the component, or 1 where it is empty, which is what VRChat does as well.</summary>
        private static float Evaluate(AnimationCurve? curve, float t) =>
            curve != null && curve.length > 0 ? curve.Evaluate(t) : 1f;

        private static Vector3 LossyScale(Matrix4x4 matrix) => new(
            matrix.GetColumn(0).magnitude,
            matrix.GetColumn(1).magnitude,
            matrix.GetColumn(2).magnitude);

        private static float MaxComponent(Vector3 value) => Mathf.Max(value.x, Mathf.Max(value.y, value.z));

        private static Vector3 Scale(Vector3 value, Vector3 scale) =>
            new(value.x * scale.x, value.y * scale.y, value.z * scale.z);

        private static Vector3 SafeNormalize(Vector3 value, Vector3 fallback) =>
            value.sqrMagnitude > 1e-20f ? value.normalized : fallback;

        private static Vector3 ClampVector(Vector3 vector, float minLength, float maxLength, Vector3 fallback)
        {
            minLength = Mathf.Max(minLength, 1e-5f);

            var length = vector.magnitude;
            if (length <= float.Epsilon) return SafeNormalize(fallback, Vector3.down) * minLength;
            if (length >= minLength && length <= maxLength) return vector;

            return vector * (Mathf.Clamp(length, minLength, maxLength) / length);
        }

        private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 point)
        {
            var segment = b - a;
            var length = segment.sqrMagnitude;
            if (length < 1e-10f) return a;

            return Vector3.Lerp(a, b, ClosestRatio(a, b, point));
        }

        private static float ClosestRatio(Vector3 a, Vector3 b, Vector3 point)
        {
            var segment = b - a;
            var length = segment.sqrMagnitude;
            if (length < 1e-10f) return 0f;

            return Mathf.Clamp01(Vector3.Dot(point - a, segment) / length);
        }

        private static float AngleBetween(Vector3 a, Vector3 b) =>
            Mathf.Acos(Mathf.Clamp(Vector3.Dot(a.normalized, b.normalized), -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>A direction as the pair of angles the polar limit uses, in degrees.</summary>
        private static Vector2 CartesianToPolar(Vector3 normal)
        {
            var flat = SafeNormalize(new Vector3(normal.x, 0f, normal.z), Vector3.forward);

            var x = Mathf.Acos(Mathf.Clamp(Vector3.Dot(Vector3.forward, flat), -1f, 1f)) * Mathf.Rad2Deg;
            if (Vector3.Dot(Vector3.right, flat) < 0f) x = -x;

            var y = Mathf.Acos(Mathf.Clamp(Vector3.Dot(Vector3.up, normal), -1f, 1f)) * Mathf.Rad2Deg -
                    Mathf.PI * 0.5f * Mathf.Rad2Deg;

            return new Vector2(x, y);
        }

        private static Vector3 PolarToCartesian(Vector2 polar) =>
            Quaternion.Euler(polar.y, polar.x, 0f) * Vector3.forward;

        private static Matrix4x4 inverse(Matrix4x4 matrix) =>
            Mathf.Abs(matrix.determinant) < 1.1754944E-38f ? Matrix4x4.zero : matrix.inverse;

        private enum Simulated
        {
            None,
            Child,
            Endpoint
        }

        /// <summary>
        ///     What a bone is, what it rests as, and where the solver left it at the end of the previous step. The
        ///     points are kept in the world, which is what lets a move of the body pull the chain instead of moving it
        ///     rigidly.
        /// </summary>
        private sealed class Bone
        {
            internal Transform Transform = null!;

            internal int Parent = -1;
            internal int Child = -1;
            internal int FirstChild = -1;
            internal int ChildCount;
            internal int Depth;

            internal bool IsEndBone;
            internal Simulated Simulated;

            internal Vector3 OriginalLocalPosition;
            internal Quaternion OriginalLocalRotation;
            internal Vector3 OriginalLocalScale;
            internal Vector3 OriginalLocalVector;
            internal float OriginalLocalBoneLength;
            internal Vector3 OriginalLocalGravityNormal;
            internal Vector3 AverageChildPosition;

            internal Vector3 LocalBoneVector;
            internal Vector3 LocalPoseBoneVector;
            internal Quaternion LocalPoseRotation;

            internal Vector3 LocalPosition;
            internal Quaternion LocalRotation;
            internal Vector3 LocalScale;
            internal Vector3 Position;
            internal Matrix4x4 LocalToWorld;
            internal Vector3 PrevLocalPosition;

            internal float Pull;
            internal float Spring;
            internal float Stiffness;
            internal float Gravity;
            internal float GravityFalloff;
            internal float Immobile;
            internal float Squish;
            internal float Stretch;
            internal float StretchMotion;
            internal Vector2 MaxAngle;
            internal Vector3 LimitAxisX;
            internal Vector3 LimitAxisY;
            internal Vector3 LimitRotation;
            internal float RadiusBegin;
            internal float RadiusEnd;

            internal float GlobalRestLength;
            internal float GlobalRadiusBegin;
            internal float GlobalRadiusEnd;
            internal Vector3 BeginPoint;
            internal Vector3 EndPoint;
            internal Vector3 PrevEndPoint;
            internal Vector3 PrevVector;
            internal Vector3 PrevVelocity;
            internal Vector3 ImmobileEndpoint;
            internal Quaternion PrevLocalRotation;
        }

        /// <summary>What a step needs to know about the bone it moves, gathered before the forces are applied.</summary>
        private readonly struct SolverInput
        {
            internal readonly Bone Bone;
            internal readonly Vector3 RestTip;
            internal readonly float RestLength;
            internal readonly float Length;
            internal readonly Vector3 PreviousVector;
            internal readonly bool Grabbed;

            internal SolverInput(PhysBonePreview preview, Bone bone, Vector3 restTip, float restLength, float length,
                Vector3 previousVector, int index, Vector3[]? grabPoints)
            {
                Bone = bone;
                RestTip = restTip;
                RestLength = restLength;
                Length = length;
                PreviousVector = previousVector;
                Grabbed = grabPoints != null && preview.GrabIndex(grabPoints, index) >= 0;
            }
        }

        /// <summary>Where the bone sits in the points of a grab, or -1 when it is not being held.</summary>
        private int GrabIndex(Vector3[] points, int boneIndex)
        {
            if (_grabPath == null || points.Length != _grabPath.Length + 1) return -1;

            for (var i = 0; i < _grabPath.Length; i++)
                if (_grabPath[i] == boneIndex)
                    return i;

            return -1;
        }

        private struct ColliderShape
        {
            internal Transform Root;
            internal VRCPhysBoneColliderBase.ShapeType ShapeType;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal float BaseRadius;
            internal float Height;
            internal bool InsideBounds;
            internal bool BonesAsSpheres;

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
