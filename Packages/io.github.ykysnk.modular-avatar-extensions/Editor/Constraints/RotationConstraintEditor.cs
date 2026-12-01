using UnityEditor;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    [CustomEditor(typeof(ModularAvatarExtensionsRotationConstraint))]
    [CanEditMultipleObjects]
    internal class RotationConstraintEditor : ConstraintEditorBase
    {
        protected override string UxmlGuid => "11112222333344445555666677778888";
    }
}
