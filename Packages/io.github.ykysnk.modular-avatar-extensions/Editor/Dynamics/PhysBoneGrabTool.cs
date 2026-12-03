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

        static PhysBoneGrabTool() => SceneView.duringSceneGui += OnSceneGui;

        private static void OnSceneGui(SceneView view)
        {
            var previews = PhysBonePreview.All.ToArray();
            var current = Event.current;

            if (previews.Length == 0 || current == null)
            {
                _dragging = false;
                _held = null;
                return;
            }

            DrawPoints(view, previews);

            if (current.alt) return;

            var ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);

            switch (current.type)
            {
                case EventType.MouseDown when current.button == 0:
                    if (!TryPick(previews, current.mousePosition, out var preview, out var point)) return;

                    preview!.BeginGrab(point);
                    _held = preview;
                    _plane = new Plane(-view.camera.transform.forward, point);
                    _dragging = true;
                    current.Use();
                    break;

                case EventType.MouseDrag when _dragging:
                    if (_held == null || !_plane.Raycast(ray, out var distance)) return;

                    _held.DragGrab(ray.GetPoint(distance));
                    current.Use();
                    break;

                case EventType.MouseUp when _dragging:
                    _held?.EndGrab(current.shift);
                    _held = null;
                    _dragging = false;
                    current.Use();
                    break;
            }
        }

        /// <summary>
        ///     The joints of every preview, drawn as filled circles so it is visible where the mouse can take hold. A
        ///     component that cannot be grabbed keeps its joints visible in a dull colour: the chain is still running,
        ///     it just cannot be pulled.
        /// </summary>
        private static void DrawPoints(SceneView view, IEnumerable<PhysBonePreview> previews)
        {
            var normal = view.camera.transform.forward;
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
