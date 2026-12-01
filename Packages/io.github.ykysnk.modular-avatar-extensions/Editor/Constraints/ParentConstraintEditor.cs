using UnityEditor;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    [CustomEditor(typeof(ModularAvatarExtensionsParentConstraint))]
    [CanEditMultipleObjects]
    internal class ParentConstraintEditor : ConstraintEditorBase
    {
        protected override string UxmlGuid => "3333444455556666777788889999aaaa";
    }
}
