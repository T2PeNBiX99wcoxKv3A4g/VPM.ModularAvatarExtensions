using System.Linq;
using System.Reflection;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.ExtraData;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsIconGenerator))]
    [CanEditMultipleObjects]
    internal class IconGeneratorEditor : IconGeneratorBaseEditor
    {
        protected override void OnCreateInnerInspectorGUI(TemplateContainer container)
        {
            var generateIconButton = container.Q<Button>("generateIcon");
            var nonFirstInfo = container.Q<HelpBox>("nonFirstInfo");
            nonFirstInfo.style.display = DisplayStyle.None;

            var errorBox = container.Q<HelpBox>("errorObjectToggle");
            errorBox.style.display = DisplayStyle.None;
            errorBox.schedule.Execute(SetDisplay).Every(100);

            var referenceExtraDatasAdd = container.Q<DropdownField>("referenceExtraDatasAdd");
            var type = typeof(IExtraData);
            var types = type.Assembly.GetTypes().Where(t =>
                t is { IsClass: true, IsAbstract: false, IsInterface: false } && type.IsAssignableFrom(t));
            var nameWithTypes = types.ToDictionary(x =>
            {
                var attribute = x.GetCustomAttribute<AddComponentMenu>();
                return attribute == null ? x.FullName : attribute.componentMenu.Split('/').Last();
            });
            referenceExtraDatasAdd.choices = nameWithTypes.Keys.ToList();
            referenceExtraDatasAdd.formatSelectedValueCallback +=
                _ => "label.icon_generator_of_reference.add_reference_extra_data".S();
            referenceExtraDatasAdd.RegisterValueChangedCallback(evt =>
            {
                if (!nameWithTypes.TryGetValue(evt.newValue, out var addType)) return;
                foreach (var component in targets)
                {
                    if (component is not ModularAvatarExtensionsIconGeneratorBase iconGeneratorBase)
                        continue;
                    var obj = iconGeneratorBase.gameObject;
                    Undo.AddComponent(obj, addType);
                    EditorUtility.SetDirty(obj);
                }

                referenceExtraDatasAdd.value = "";
            });
            return;

            void SetDisplay()
            {
                if (target == null || target is not ModularAvatarExtensionsIconGeneratorBase iconGeneratorBase) return;

                var isSubMenu = iconGeneratorBase.TryGetComponent<ModularAvatarMenuItem>(out var menuItem) &&
                                menuItem.PortableControl.Type == PortableControlType.SubMenu;

                errorBox.style.display = iconGeneratorBase.TryGetComponent<ModularAvatarObjectToggle>(out _) || isSubMenu
                    ? DisplayStyle.None
                    : DisplayStyle.Flex;

                generateIconButton.SetEnabled(iconGeneratorBase.IsFirst);
                nonFirstInfo.style.display = iconGeneratorBase.IsFirst ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }
    }
}