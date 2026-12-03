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

            BindMaterials(tree);
        }

        /// <summary>
        ///     The material contacts: the renderers the contact writes to, and the declaration the shader needs. The
        ///     fields below the toggle only say something while it is on, which is how the VRChat inspector shows them.
        /// </summary>
        private void BindMaterials(VisualElement tree)
        {
            var writeToMaterials = serializedObject.FindProperty("writeToMaterials");
            var separate = serializedObject.FindProperty("separateShaderParameter");
            var parameter = serializedObject.FindProperty("parameter");
            if (writeToMaterials == null) return;

            var renderers = tree.Q<VisualElement>("shaderTargetRenderers");
            var tags = tree.Q<VisualElement>("writeToMaterialsContactTags");
            var overrideField = tree.Q<VisualElement>("separateShaderParameter");
            var hint = tree.Q<HelpBox>("materialHint");
            var copy = tree.Q<UnityEngine.UIElements.Button>("materialCopy");

            string Declaration()
            {
                var name = string.IsNullOrEmpty(separate?.stringValue)
                    ? parameter?.stringValue
                    : separate.stringValue;
                if (string.IsNullOrEmpty(name)) name = "parameter";

                return "#include \"Packages/com.vrchat.base/ShaderLibrary/VRCContacts.cginc\"\n\n" +
                       $"VRC_CONTACT_DECLARE({name});";
            }

            void Refresh()
            {
                var on = writeToMaterials.boolValue;
                Show(renderers, on);
                Show(tags, on);
                Show(overrideField, on);
                Show(hint, on);
                Show(copy, on);

                if (hint != null) hint.text = "label.contact.hint.materials".S() + "\n\n" + Declaration();
            }

            copy?.RegisterCallback<ClickEvent>(_ => EditorGUIUtility.systemCopyBuffer = Declaration());

            tree.TrackPropertyValue(writeToMaterials, _ => Refresh());
            if (separate != null) tree.TrackPropertyValue(separate, _ => Refresh());
            if (parameter != null) tree.TrackPropertyValue(parameter, _ => Refresh());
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

            // The material contacts have theirs as well.
            tree.Q("writeToMaterialsRow")?.Add(MaexHelpButton.Create(Docs + "material-contacts"));
        }
    }
}
#endif
