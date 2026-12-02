#if MAEX_VRCSDK3_BASE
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
    ///         keeps the chain where it was dragged to, which is what posing does.
    ///     </para>
    /// </summary>
    [InitializeOnLoad]
    internal static class PhysBoneGrabTool
    {
        private const float PickRadius = 20f;

        private static bool _dragging;
        private static Plane _plane;

        static PhysBoneGrabTool() => SceneView.duringSceneGui += OnSceneGui;

        private static void OnSceneGui(SceneView view)
        {
            var preview = PhysBonePreview.Active;
            var current = Event.current;

            if (preview == null || current == null)
            {
                _dragging = false;
                return;
            }

            DrawPoints(preview);

            if (current.alt) return;

            var ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);

            switch (current.type)
            {
                case EventType.MouseDown when current.button == 0:
                    if (!TryPick(preview, current.mousePosition, out var point)) return;

                    preview.BeginGrab(point);
                    _plane = new Plane(-view.camera.transform.forward, point);
                    _dragging = true;
                    current.Use();
                    break;

                case EventType.MouseDrag when _dragging:
                    if (!_plane.Raycast(ray, out var distance)) return;

                    preview.DragGrab(ray.GetPoint(distance));
                    current.Use();
                    break;

                case EventType.MouseUp when _dragging:
                    preview.EndGrab(current.shift);
                    _dragging = false;
                    current.Use();
                    break;
            }
        }

        /// <summary>The joints of the preview, drawn so it is visible where the mouse can take hold.</summary>
        private static void DrawPoints(PhysBonePreview preview)
        {
            var previous = Handles.color;
            Handles.color = new Color(0.2f, 0.9f, 0.9f, 0.8f);

            foreach (var point in preview.GrabPoints)
                Handles.DotHandleCap(0, point, Quaternion.identity, HandleUtility.GetHandleSize(point) * 0.025f,
                    EventType.Repaint);

            Handles.color = previous;
        }

        private static bool TryPick(PhysBonePreview preview, Vector2 mousePosition, out Vector3 point)
        {
            point = default;
            var best = PickRadius;

            foreach (var candidate in preview.GrabPoints)
            {
                var distance = Vector2.Distance(HandleUtility.WorldToGUIPoint(candidate), mousePosition);
                if (distance >= best) continue;

                best = distance;
                point = candidate;
            }

            return best < PickRadius;
        }
    }
}
#endif
