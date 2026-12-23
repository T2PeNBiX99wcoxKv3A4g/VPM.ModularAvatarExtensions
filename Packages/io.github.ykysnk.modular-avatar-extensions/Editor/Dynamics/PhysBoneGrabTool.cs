#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     Lets a running phys bone preview be pulled around with the mouse in the scene view, the way a phys bone is
    ///     grabbed in the game view during play. The edit mode game view does not pass its mouse events to scripts, so
    ///     the scene view is where a grab can happen outside play mode.
    ///     <para>
    ///         Dragging a joint pulls the chain towards the mouse; letting go springs it back. Releasing with Shift held
    ///         keeps the chain where it was dragged to, which is what posing does. Every preview that runs can be
    ///         grabbed, so several phys bones can be moved one after the other.
    ///     </para>
    /// </summary>
    [InitializeOnLoad]
    internal static class PhysBoneGrabTool
    {
        private const float PickRadius = 20f;

        /// <summary>The points a bone can be picked at, and the ones of a component that cannot be grabbed.</summary>
        private static readonly Color GrabbableColor = new(0.15f, 0.95f, 1f, 0.95f);

        /// <summary>The endpoint offset handles, shown where a chain has no simulated point to grab yet.</summary>
        private static readonly Color EndpointColor = new(1f, 0.72f, 0.16f, 0.95f);

        private static readonly Color FixedColor = new(0.62f, 0.62f, 0.66f, 0.55f);
        private static readonly Color OutlineColor = new(0f, 0f, 0f, 0.75f);

        private static bool _dragging;
        private static Plane _plane;
        private static PhysBonePreview? _held;

        private static bool _editingEndpoint;
        private static ModularAvatarExtensionsPhysBone? _endpointWrapper;
        private static Transform? _endpointBone;
        private static Plane _endpointPlane;
        private static Vector3 _endpointGrabOffset;
        private static bool _endpointChanged;
        private static bool _endpointRecorded;

        private static void ResetDragState()
        {
            _dragging = false;
            _held = null;
            _editingEndpoint = false;
            _endpointWrapper = null;
            _endpointBone = null;
            _endpointChanged = false;
            _endpointRecorded = false;
        }

        static PhysBoneGrabTool() => SceneView.duringSceneGui += OnSceneGui;

        private static void OnSceneGui(SceneView view)
        {
            var previews = PhysBonePreview.All.ToArray();
            var current = Event.current;
            if (current == null)
            {
                ResetDragState();
                return;
            }

            var normal = view.camera.transform.forward;
            var endpointHandles = CollectEndpointHandles(previews);

            if (previews.Length > 0) DrawPoints(normal, previews);
            if (endpointHandles.Count > 0) DrawEndpointHandles(normal, endpointHandles);

            if (current.alt) return;

            var ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);

            if (_editingEndpoint)
            {
                switch (current.type)
                {
                    case EventType.MouseDrag:
                        DragEndpoint(ray);
                        current.Use();
                        break;
                    case EventType.MouseUp:
                        EndEndpointDrag();
                        current.Use();
                        break;
                    default:
                        return;
                }

                return;
            }

            if (_dragging)
            {
                switch (current.type)
                {
                    case EventType.MouseDrag:
                        if (_held == null || !_plane.Raycast(ray, out var distance)) return;

                        _held.DragGrab(ray.GetPoint(distance));
                        current.Use();
                        return;
                    case EventType.MouseUp:
                        _held?.EndGrab(current.shift);
                        _held = null;
                        _dragging = false;
                        current.Use();
                        return;
                    default:
                        return;
                }
            }

            switch (current.type)
            {
                case EventType.MouseDown when current.button == 0:
                    if (TryPickEndpoint(endpointHandles, current.mousePosition, out var endpoint))
                    {
                        BeginEndpointDrag(endpoint, ray, normal);
                        current.Use();
                        return;
                    }

                    if (previews.Length == 0 ||
                        !TryPick(previews, current.mousePosition, out var preview, out var point)) return;

                    preview!.BeginGrab(point);
                    _held = preview;
                    _plane = new Plane(-normal, point);
                    _dragging = true;
                    current.Use();
                    break;
            }
        }

        /// <summary>
        ///     The joints of every preview, drawn as filled circles so it is visible where the mouse can take hold. A
        ///     component that cannot be grabbed keeps its joints visible in a dull colour: the chain is still running,
        ///     it just cannot be pulled.
        /// </summary>
        private static void DrawPoints(Vector3 normal, IEnumerable<PhysBonePreview> previews)
        {
            var previous = Handles.color;

            foreach (var preview in previews)
            {
                var grabbable = preview.CanGrab;
                Handles.color = grabbable ? GrabbableColor : FixedColor;

                foreach (var point in preview.GrabPoints)
                {
                    // The radius follows the size Unity gives a handle, so a point is the same size on screen however
                    // far the camera is from it.
                    var radius = HandleUtility.GetHandleSize(point) * 0.07f;

                    Handles.DrawSolidDisc(point, normal, radius);
                    Handles.color = OutlineColor;
                    Handles.DrawWireDisc(point, normal, radius);
                    Handles.color = grabbable ? GrabbableColor : FixedColor;
                }
            }

            Handles.color = previous;
        }

        private readonly struct EndpointHandle
        {
            internal EndpointHandle(ModularAvatarExtensionsPhysBone wrapper, Transform bone, Vector3 position)
            {
                Wrapper = wrapper;
                Bone = bone;
                Position = position;
            }

            internal readonly ModularAvatarExtensionsPhysBone Wrapper;
            internal readonly Transform Bone;
            internal readonly Vector3 Position;
        }

        /// <summary>
        ///     The endpoint offset handles of the selected components, plus the running previews that only have a single
        ///     root point and therefore no simulated bone to grab yet. Dragging one sets the endpoint position so the
        ///     second point can be pulled out of a chain that has no end bone.
        /// </summary>
        private static List<EndpointHandle> CollectEndpointHandles(IEnumerable<PhysBonePreview> previews)
        {
            var handles = new List<EndpointHandle>();
            var seen = new HashSet<int>();

            foreach (var preview in previews)
            {
                if (preview.HasGrabPoints) continue;

                var wrapper = preview.Wrapper;
                if (wrapper == null || !wrapper.isActiveAndEnabled) continue;
                if (!seen.Add(wrapper.GetInstanceID())) continue;

                AddEndpointHandles(wrapper, handles);
            }

            foreach (var selected in Selection.gameObjects)
            {
                if (selected == null) continue;

                foreach (var wrapper in selected.GetComponents<ModularAvatarExtensionsPhysBone>())
                {
                    if (wrapper == null || !wrapper.isActiveAndEnabled) continue;
                    if (PhysBonePreview.IsRunning(wrapper)) continue;
                    if (!seen.Add(wrapper.GetInstanceID())) continue;

                    AddEndpointHandles(wrapper, handles);
                }
            }

            return handles;
        }

        private static void AddEndpointHandles(ModularAvatarExtensionsPhysBone wrapper, List<EndpointHandle> handles)
        {
            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            var ignored = DynamicsChain.ResolveAll(wrapper.ignoreTransforms, wrapper);
            if (wrapper.ignoreOtherPhysBones) ignored.UnionWith(DynamicsChain.OtherRoots(wrapper));

            var bones = DynamicsChain.Tree(root, ignored);
            if (bones.Count == 0) return;

            var hasChild = new bool[bones.Count];
            for (var i = 1; i < bones.Count; i++)
            {
                var parent = bones[i].Parent;
                if (parent >= 0) hasChild[parent] = true;
            }

            for (var i = 0; i < bones.Count; i++)
            {
                if (hasChild[i]) continue;

                var bone = bones[i].Transform;
                if (bone == null) continue;

                handles.Add(new EndpointHandle(wrapper, bone, bone.TransformPoint(wrapper.endpointPosition)));
            }
        }

        private static void DrawEndpointHandles(Vector3 normal, IEnumerable<EndpointHandle> handles)
        {
            var previous = Handles.color;
            Handles.color = EndpointColor;

            foreach (var handle in handles)
            {
                var radius = HandleUtility.GetHandleSize(handle.Position) * 0.085f;

                Handles.DrawSolidDisc(handle.Position, normal, radius);
                Handles.color = OutlineColor;
                Handles.DrawWireDisc(handle.Position, normal, radius);
                Handles.color = EndpointColor;
            }

            Handles.color = previous;
        }

        private static bool TryPickEndpoint(IEnumerable<EndpointHandle> handles, Vector2 mousePosition,
            out EndpointHandle picked)
        {
            picked = default;
            var best = PickRadius;

            foreach (var handle in handles)
            {
                var distance = Vector2.Distance(HandleUtility.WorldToGUIPoint(handle.Position), mousePosition);
                if (distance >= best) continue;

                best = distance;
                picked = handle;
            }

            return picked.Wrapper != null;
        }

        private static void BeginEndpointDrag(EndpointHandle handle, Ray ray, Vector3 normal)
        {
            _endpointWrapper = handle.Wrapper;
            _endpointBone = handle.Bone;
            _endpointPlane = new Plane(-normal, handle.Position);
            _endpointGrabOffset = _endpointPlane.Raycast(ray, out var distance)
                ? handle.Position - ray.GetPoint(distance)
                : Vector3.zero;
            _endpointChanged = false;
            _endpointRecorded = false;
            _editingEndpoint = true;
        }

        private static void DragEndpoint(Ray ray)
        {
            if (_endpointWrapper == null || _endpointBone == null) return;
            if (!_endpointPlane.Raycast(ray, out var distance)) return;

            var target = ray.GetPoint(distance) + _endpointGrabOffset;
            var local = _endpointBone.InverseTransformPoint(target);
            if (local.sqrMagnitude < 1e-8f) local = Vector3.zero;
            if (_endpointWrapper.endpointPosition == local) return;

            if (!_endpointRecorded)
            {
                Undo.RecordObject(_endpointWrapper, "Adjust Phys Bone Endpoint Position");
                _endpointRecorded = true;
            }

            _endpointWrapper.endpointPosition = local;
            _endpointChanged = true;
            if (PrefabUtility.IsPartOfPrefabInstance(_endpointWrapper))
                PrefabUtility.RecordPrefabInstancePropertyModifications(_endpointWrapper);
            EditorUtility.SetDirty(_endpointWrapper);
            SceneView.RepaintAll();
        }

        private static void EndEndpointDrag()
        {
            var wrapper = _endpointWrapper;
            var changed = _endpointChanged;

            _editingEndpoint = false;
            _endpointWrapper = null;
            _endpointBone = null;
            _endpointChanged = false;
            _endpointRecorded = false;

            if (wrapper == null || !changed) return;

            // A preview that was waiting for a second point captures the new endpoint and turns into a normal one.
            if (PhysBonePreview.IsRunning(wrapper)) PhysBonePreview.Restart(wrapper);
            else SceneView.RepaintAll();
        }

        private static bool TryPick(IEnumerable<PhysBonePreview> previews, Vector2 mousePosition,
            out PhysBonePreview? preview, out Vector3 point)
        {
            preview = null;
            point = default;
            var best = PickRadius;

            foreach (var candidate in previews)
            {
                // A component that cannot be grabbed keeps its points drawn, but the mouse goes through them so a
                // grabbable chain behind it can still be taken hold of.
                if (!candidate.CanGrab) continue;

                foreach (var joint in candidate.GrabPoints)
                {
                    var distance = Vector2.Distance(HandleUtility.WorldToGUIPoint(joint), mousePosition);
                    if (distance >= best) continue;

                    best = distance;
                    point = joint;
                    preview = candidate;
                }
            }

            return preview != null;
        }
    }
}
#endif
