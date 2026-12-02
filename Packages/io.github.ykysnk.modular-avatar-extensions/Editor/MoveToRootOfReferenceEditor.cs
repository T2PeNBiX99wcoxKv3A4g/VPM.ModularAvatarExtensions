using io.github.ykysnk.Localization.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsMoveToRootOfReference))]
    [CanEditMultipleObjects]
    internal class MoveToRootOfReferenceEditor : MaexEditor
    {
        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();
            var newPath = tree.Q<TextField>("newPath");
            var info = tree.Q<HelpBox>("info");

            // The section already names the reference, so the field itself carries no label.
            var reference = tree.Q<PropertyField>("reference");
            if (reference != null) reference.label = "";

            newPath.schedule.Execute(SetNewPath).Every(100);
            SetNewPath();
            return tree;

            void SetNewPath()
            {
                if (target == null ||
                    target is not ModularAvatarExtensionsMoveToRootOfReference moveToRootOfReference) return;

                var referencePath = moveToRootOfReference.reference?.referencePath;
                var setName = moveToRootOfReference.reference?.Get(moveToRootOfReference)?.name;
                if (string.IsNullOrEmpty(setName))
                    setName = "None";

                newPath.value = $"{moveToRootOfReference.transform.root.name}/{setName}";

                if (info == null) return;
                info.text = string.IsNullOrEmpty(referencePath)
                    ? "label.move_to_root_of_reference.info".S()
                    : string.Format("label.move_to_root_of_reference.info2".S(), referencePath);
            }
        }
    }
}
