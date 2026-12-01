using UnityEditor;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints
{
    [CustomEditor(typeof(ModularAvatarExtensionsLookAtConstraint))]
    [CanEditMultipleObjects]
    internal class LookAtConstraintEditor : ConstraintEditorBase
    {
        protected override string UxmlGuid => "444455556666777788889999aaaabbbb";
    }
}
