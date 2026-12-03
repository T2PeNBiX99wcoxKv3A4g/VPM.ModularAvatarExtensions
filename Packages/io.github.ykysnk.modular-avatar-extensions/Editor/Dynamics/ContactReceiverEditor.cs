#if MAEX_VRCSDK3_BASE
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    [CustomEditor(typeof(ModularAvatarExtensionsContactReceiver))]
    [CanEditMultipleObjects]
    internal class ContactReceiverEditor : MaexEditor
    {
        /// <summary>The VRChat documentation of the component, one anchor per section.</summary>
        private const string Docs = "https://creators.vrchat.com/common-components/contacts/#";

        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();
            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());
            MaexRotationField.Bind(tree, serializedObject);
            ContactTagList.Bind(tree, serializedObject);
            BindReceiver(tree);
            BindHelp(tree);
            return tree;
        }

        /// <summary>
        ///     The fields that only say something in one configuration: the permission toggles need the avatar content
        ///     type, Min Velocity is for the On Enter type, and the face proximity is for a box. The hint under the type
        ///     names what the parameter does for the type that is picked.
        /// </summary>
        private void BindReceiver(VisualElement tree)
        {
            var contentTypes = serializedObject.FindProperty("contentTypes");
            var receiverType = serializedObject.FindProperty("receiverType");
            var shapeType = serializedObject.FindProperty("shapeType");
            var faceProximity = serializedObject.FindProperty("useFaceProximity");
            if (contentTypes == null || receiverType == null || shapeType == null) return;

            var allowSelf = tree.Q<VisualElement>("allowSelf");
            var allowOthers = tree.Q<VisualElement>("allowOthers");
            var minVelocity = tree.Q<VisualElement>("minVelocity");
            var useFaceProximity = tree.Q<VisualElement>("useFaceProximity");
            var hint = tree.Q<HelpBox>("receiverHint");

            void Refresh()
            {
                var avatar = (contentTypes.intValue & (int)DynamicsUsageFlags.Avatar) != 0;
                Show(allowSelf, avatar);
                Show(allowOthers, avatar);

                var type = (ContactReceiver.ReceiverType)receiverType.enumValueIndex;
                Show(minVelocity, type == ContactReceiver.ReceiverType.OnEnter);

                var box = shapeType.enumValueIndex == (int)ContactBase.ShapeType.Box;
                Show(useFaceProximity, box);

                if (hint == null) return;

                var face = box && faceProximity is { boolValue: true };
                hint.text = type switch
                {
                    ContactReceiver.ReceiverType.OnEnter => "label.contact.hint.on_enter".S(),
                    ContactReceiver.ReceiverType.Proximity => (face
                        ? "label.contact.hint.proximity_face"
                        : "label.contact.hint.proximity").S(),
                    _ => "label.contact.hint.constant".S()
                };
            }

            tree.TrackPropertyValue(contentTypes, _ => Refresh());
            tree.TrackPropertyValue(receiverType, _ => Refresh());
            tree.TrackPropertyValue(shapeType, _ => Refresh());
            if (faceProximity != null) tree.TrackPropertyValue(faceProximity, _ => Refresh());
            Refresh();
        }

        private static void Show(VisualElement? element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The question marks of the sections, which open the part of the documentation they cover.</summary>
        private static void BindHelp(VisualElement tree)
        {
            MaexHelpButton.AddTo(tree.Q<MaexSection>("shape"), Docs + "shape");
            MaexHelpButton.AddTo(tree.Q<MaexSection>("filtering"), Docs + "filtering");
            MaexHelpButton.AddTo(tree.Q<MaexSection>("receiver"), Docs + "receiver");

            // The advanced parameters have their own page, which the question mark next to the field opens.
            tree.Q("advancedParametersRow")?.Add(MaexHelpButton.Create(Docs + "advanced-parameters"));
        }
    }
}
#endif
