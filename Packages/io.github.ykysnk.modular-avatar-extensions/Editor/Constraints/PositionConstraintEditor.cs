using UnityEditor;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    [CustomEditor(typeof(ModularAvatarExtensionsPositionConstraint))]
    [CanEditMultipleObjects]
    internal class PositionConstraintEditor : ConstraintEditorBase
    {
        protected override string UxmlGuid => "1a2b3c4d5e6f708192a3b4c5d6e7f801";
    }
}
