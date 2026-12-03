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
            MaexRotationField.Bind(tree, serializedObject);
            BindGlobalCollision(tree);
            return tree;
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
