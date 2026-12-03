#if MAEX_VRCSDK3_BASE
using System.Linq;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    [CustomEditor(typeof(ModularAvatarExtensionsPhysBoneCollider))]
    [CanEditMultipleObjects]
    internal class PhysBoneColliderEditor : MaexEditor
    {
        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();
            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());
            BindRotation(tree);
            BindGlobalCollision(tree);
            return tree;
        }

        /// <summary>
        ///     The component stores the rotation as a quaternion, but it is edited as the three angles the VRChat
        ///     inspector shows. It also keeps the value on one line: four rows of a quaternion run out of the panel.
        /// </summary>
        private void BindRotation(VisualElement tree)
        {
            var field = tree.Q<PropertyField>("rotation");
            var property = serializedObject.FindProperty("rotation");
            if (field?.parent == null || property == null) return;

            var parent = field.parent;
            var euler = new Vector3Field(field.label)
            {
                name = field.name
            };

            parent.Insert(parent.IndexOf(field), euler);
            parent.Remove(field);

            euler.SetValueWithoutNotify(property.quaternionValue.eulerAngles);

            euler.RegisterValueChangedCallback(evt =>
            {
                property.quaternionValue = Quaternion.Euler(evt.newValue);
                serializedObject.ApplyModifiedProperties();
            });

            // The same rotation reads back as different angles (90 and 270 are one rotation), so the field is only
            // refilled when it is not the one being edited.
            var editing = false;
            euler.RegisterCallback<FocusInEvent>(_ => editing = true);
            euler.RegisterCallback<FocusOutEvent>(_ => editing = false);

            euler.TrackPropertyValue(property, changed =>
            {
                if (editing) return;
                euler.SetValueWithoutNotify(changed.quaternionValue.eulerAngles);
            });
        }

        /// <summary>
        ///     The permission fields only say something for a global collision set to Other, which is the setting where
        ///     the collider decides for itself who may collide with it. The VRChat inspector hides them otherwise, and
        ///     the two toggles are only shown while the content types still allow the avatar itself.
        /// </summary>
        private void BindGlobalCollision(VisualElement tree)
        {
            var field = tree.Q<PropertyField>("globalCollision");
            var types = tree.Q<PropertyField>("globalCollisionFlags");
            var self = tree.Q<VisualElement>("globalCollisionAllowSelf");
            var others = tree.Q<VisualElement>("globalCollisionAllowOthers");

            var property = serializedObject.FindProperty("globalCollision");
            var flags = serializedObject.FindProperty("globalCollisionFlags");
            if (property == null || flags == null || types == null) return;

            void Refresh()
            {
                var other = property.enumValueIndex == (int)VRCPhysBoneBase.AdvancedBool.Other;
                var avatar = other && (flags.intValue & (int)DynamicsUsageFlags.Avatar) != 0;

                types.style.display = other ? DisplayStyle.Flex : DisplayStyle.None;
                if (self != null) self.style.display = avatar ? DisplayStyle.Flex : DisplayStyle.None;
                if (others != null) others.style.display = avatar ? DisplayStyle.Flex : DisplayStyle.None;
            }

            // A collision setting other than False allows everything until the user narrows it down, which is what the
            // VRChat inspector writes when the setting is switched.
            field?.RegisterValueChangeCallback(_ =>
            {
                flags.intValue = property.enumValueIndex == (int)VRCPhysBoneBase.AdvancedBool.False
                    ? (int)DynamicsUsageFlags.Nothing
                    : (int)DynamicsUsageFlags.Everything;

                serializedObject.ApplyModifiedProperties();
                Refresh();
            });

            field?.TrackPropertyValue(property, _ => Refresh());
            types.TrackPropertyValue(flags, _ => Refresh());
            Refresh();
        }
    }
}
#endif
