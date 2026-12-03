using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.utils;
using io.github.ykysnk.utils.Editor;
using io.github.ykysnk.utils.Extensions;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal static class RootTransformPathMenu
    {
        [MenuItem("GameObject/Modular Avatar EX/Add Root Transform Path", false, Util.GameObjectMenuPriority)]
        private static void Menu(MenuCommand menuCommand) => MenuAsync(menuCommand.context as GameObject).Forget();

        /// <summary>The root transform path wrappers of the package, one per component type they point at.</summary>
        private static List<Type> PathTypes()
        {
            var baseType = typeof(RootTransformPathBase<>);
            var assembly = baseType.Assembly;

            return assembly.GetTypes()
                .Where(t => t.IsClass && t is { IsAbstract: false, IsInterface: false })
                .Where(t => t.BaseType is { IsGenericType: true } && t.BaseType.GetGenericTypeDefinition() == baseType)
                .ToList();
        }

        /// <summary>
        ///     Adds one component per matching base type component, a frame apart, so that running this over a large
        ///     hierarchy keeps the editor responsive instead of blocking it for the whole walk.
        /// </summary>
        private static async UniTask MenuAsync(GameObject? obj)
        {
            if (obj == null)
            {
                await EditorUtils.DisplayDialogAsync("Error", "Game Object is null");
                return;
            }

            var types = PathTypes();
            var added = 0;
            var skipped = 0;

            foreach (var type in types)
            {
                // The user can delete or undo the target while this runs, and every frame gives them the chance.
                if (obj == null) return;

                var typeDefinition = type.BaseType?.GetGenericArguments();

                if (typeDefinition == null || typeDefinition.Length < 1) continue;

                var findType = typeDefinition[0];
                var components = obj.GetComponentsInChildren(findType, true) ?? new Component[]
                {
                };

                foreach (var component in components)
                {
                    if (component == null || component.TryGetComponent(type, out _)) continue;

                    var rootTransform = new RootTransformProxy(component).rootTransform;

                    // A component that points at nothing has nothing a path could be written for, and adding the
                    // wrapper anyway would only leave an empty one behind.
                    if (rootTransform == null)
                    {
                        skipped++;
                        continue;
                    }

                    Undo.RecordObject(component, $"{component.FullName()} change");

                    var addComponent = Undo.AddComponent(component.gameObject, type);

                    await UniTask.Yield();
                    if (obj == null) return;

                    if (addComponent is not IRootTransformPathBase rootTransformPathBase) continue;

                    rootTransformPathBase.Reference = new(rootTransform.gameObject);
                    added++;
                }
            }

            if (added > 0) return;

            await EditorUtils.DisplayDialogAsync("Add Root Transform Path",
                skipped > 0
                    ? "The matching components have no root transform to point at."
                    : "There is no component under the selection that a root transform path can be added to.");
        }
    }
}