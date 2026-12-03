using System.Linq;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.utils.Editor;
using io.github.ykysnk.utils.Extensions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
#if MAEX_VRCSDK3_BASE
using VRC.Dynamics;
#endif

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal static class ConstraintDisablerMenu
    {
        [MenuItem("GameObject/Modular Avatar EX/Add Constraint Disabler", false, Util.GameObjectMenuPriority)]
        private static void Menu(MenuCommand menuCommand)
        {
            var obj = menuCommand.context as GameObject;
            MenuAsync(obj).Forget();
        }

        private static Component[] Constraints(GameObject obj) => obj.GetComponentsInChildren<Component>(true)
            .Where(IsConstraint)
            .ToArray();

        private static bool IsConstraint(Component component) => component is
#if MAEX_VRCSDK3_BASE
            VRCConstraintBase or
#endif
            IConstraint;

        private static async UniTask MenuAsync(GameObject? obj)
        {
            if (obj == null)
            {
                await EditorUtils.DisplayDialogAsync("Error", "Game Object is null");
                return;
            }

            var components = Constraints(obj);
            var added = 0;

            foreach (var component in components)
            {
                if (component == null || component.TryGetComponent<ModularAvatarExtensionsConstraintDisabler>(out _))
                    continue;

                Undo.RecordObject(component, $"{component.FullName()} change");
                Undo.AddComponent<ModularAvatarExtensionsConstraintDisabler>(component.gameObject);
                added++;
                await UniTask.DelayFrame(10);
            }

            if (added > 0) return;

            await EditorUtils.DisplayDialogAsync("Add Constraint Disabler",
                components.Length == 0
                    ? "There are no constraints under the selection."
                    : "Every constraint under the selection already has a constraint disabler.");
        }
    }
}