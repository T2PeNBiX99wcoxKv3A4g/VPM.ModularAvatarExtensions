#if MAEX_VRCSDK3_BASE
using System.Linq;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    [CustomEditor(typeof(ModularAvatarExtensionsContactSender))]
    [CanEditMultipleObjects]
    internal class ContactSenderEditor : MaexEditor
    {
        /// <summary>The VRChat documentation of the component, one anchor per section.</summary>
        private const string Docs = "https://creators.vrchat.com/common-components/contacts/#";

        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();
            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());
            MaexRotationField.Bind(tree, serializedObject);
            ContactShapeFields.Bind(tree, serializedObject);
            ContactTagList.Bind(tree, serializedObject);
            BindHelp(tree);
            return tree;
        }

        /// <summary>The question marks of the sections, which open the part of the documentation they cover.</summary>
        private static void BindHelp(VisualElement tree)
        {
            MaexHelpButton.AddTo(tree.Q<MaexSection>("shape"), Docs + "shape");
            MaexHelpButton.AddTo(tree.Q<MaexSection>("filtering"), Docs + "filtering");
        }
    }
}
#endif
