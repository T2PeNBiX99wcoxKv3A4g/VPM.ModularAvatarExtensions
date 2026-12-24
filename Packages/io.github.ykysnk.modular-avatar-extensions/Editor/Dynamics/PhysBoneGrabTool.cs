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

        private static readonly Color FixedColor = new(0.62f, 0.62f, 0.66f, 0.55f);
        private static readonly Color OutlineColor = new(0f, 0f, 0f, 0.75f);

        private static bool _dragging;
        private static Plane _plane;
        private static PhysBonePreview? _held;

        private static readonly List<ModularAvatarExtensionsPhysBone> EndpointChanges = new();
        private static readonly HashSet<int> EndpointUndoRecorded = new();

        private static void ResetDragState()
        {
            _dragging = false;
            _held = null;
            EndpointChanges.Clear();
            EndpointUndoRecorded.Clear();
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
            if (endpointHandles.Count > 0) ProcessEndpointHandles(endpointHandles);

            if (GUIUtility.hotControl == 0) FlushEndpointChanges();

            if (current.alt) return;

            var ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);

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

            // Another scene view handle, such as the endpoint move tool, owns the mouse while it is active.
            if (GUIUtility.hotControl != 0 || previews.Length == 0) return;

            switch (current.type)
            {
                case EventType.MouseDown when current.button == 0:
                    if (!TryPick(previews, current.mousePosition, out var preview, out var point)) return;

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
        ///     root point and therefore no simulated bone to grab yet. Components only get them when their inspector
        ///     button has enabled the handle, so the default is no handle at all.
        /// </summary>
        private static List<EndpointHandle> CollectEndpointHandles(IEnumerable<PhysBonePreview> previews)
        {
            var handles = new List<EndpointHandle>();
            var seen = new HashSet<int>();

            foreach (var preview in previews)
            {
                if (preview.HasGrabPoints) continue;

                var wrapper = preview.Wrapper;
                if (wrapper == null || !wrapper.isActiveAndEnabled || !wrapper.showEndpointPositionHandle) continue;
                if (!seen.Add(wrapper.GetInstanceID())) continue;

                AddEndpointHandles(wrapper, handles);
            }

            foreach (var selected in Selection.gameObjects)
            {
                if (selected == null) continue;

                foreach (var wrapper in selected.GetComponents<ModularAvatarExtensionsPhysBone>())
                {
                    if (wrapper == null || !wrapper.isActiveAndEnabled || !wrapper.showEndpointPositionHandle) continue;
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

        /// <summary>
        ///     Draws the standard move tool handles at each endpoint and turns a drag into a local endpoint offset. The
        ///     axes keep the drag on one direction, the way moving a transform does, instead of following the mouse
        ///     over a free plane.
        /// </summary>
        private static void ProcessEndpointHandles(IEnumerable<EndpointHandle> handles)
        {
            foreach (var handle in handles)
            {
                var wrapper = handle.Wrapper;
                var bone = handle.Bone;
                if (wrapper == null || bone == null) continue;

                var rotation = Tools.pivotRotation == PivotRotation.Local ? bone.rotation : Quaternion.identity;

                EditorGUI.BeginChangeCheck();
                var position = Handles.PositionHandle(handle.Position, rotation);
                if (!EditorGUI.EndChangeCheck()) continue;

                var local = bone.InverseTransformPoint(position);
                if (local.sqrMagnitude < 1e-8f) local = Vector3.zero;
                if (wrapper.endpointPosition == local) continue;

                if (EndpointUndoRecorded.Add(wrapper.GetInstanceID()))
                    Undo.RecordObject(wrapper, "Adjust Phys Bone Endpoint Position");

                wrapper.endpointPosition = local;
                if (!EndpointChanges.Contains(wrapper)) EndpointChanges.Add(wrapper);
                if (PrefabUtility.IsPartOfPrefabInstance(wrapper))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(wrapper);
                EditorUtility.SetDirty(wrapper);
                SceneView.RepaintAll();
            }
        }

        /// <summary>
        ///     Once the move handle is released, a preview that was waiting for a second point captures the new endpoint
        ///     and becomes a normal one. The other edits only need the scene view to redraw the bone gizmo.
        /// </summary>
        private static void FlushEndpointChanges()
        {
            if (EndpointChanges.Count == 0) return;

            var changed = EndpointChanges.ToArray();
            EndpointChanges.Clear();
            EndpointUndoRecorded.Clear();

            foreach (var wrapper in changed)
            {
                if (wrapper == null) continue;

                if (PhysBonePreview.IsRunning(wrapper)) PhysBonePreview.Restart(wrapper);
                else SceneView.RepaintAll();
            }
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
