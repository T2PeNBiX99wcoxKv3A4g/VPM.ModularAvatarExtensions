#if MAEX_VRCSDK3_BASE
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     The size fields of a contact, of which only the ones its shape has are shown: a sphere has a radius, a
    ///     capsule a radius and a height, and a box a size along each axis.
    /// </summary>
    internal static class ContactShapeFields
    {
        internal static void Bind(VisualElement tree, SerializedObject serializedObject)
        {
            var shapeType = serializedObject.FindProperty("shapeType");
            if (shapeType == null) return;

            var radius = tree.Q<VisualElement>("radius");
            var height = tree.Q<VisualElement>("height");
            var size = tree.Q<VisualElement>("size");

            void Refresh()
            {
                var shape = (ContactBase.ShapeType)shapeType.enumValueIndex;

                MaexVisibility.Show(radius, shape != ContactBase.ShapeType.Box);
                MaexVisibility.Show(height, shape == ContactBase.ShapeType.Capsule);
                MaexVisibility.Show(size, shape == ContactBase.ShapeType.Box);
            }

            tree.TrackPropertyValue(shapeType, _ => Refresh());
            Refresh();
        }
    }
}
#endif
