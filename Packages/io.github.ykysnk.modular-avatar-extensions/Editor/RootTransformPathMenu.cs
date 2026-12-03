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

        [MenuItem("GameObject/Modular Avatar EX/Add Root Transform Path", true)]
        private static bool Validate(MenuCommand menuCommand)
        {
            var obj = menuCommand.context as GameObject ?? Selection.activeGameObject;
            if (obj == null) return false;

            foreach (var type in PathTypes())
            {
                var target = type.BaseType?.GetGenericArguments().FirstOrDefault();
                if (target == null) continue;

                foreach (var component in obj.GetComponentsInChildren(target, true))
                    if (!component.TryGetComponent(type, out _))
                        return true;
            }

            return false;
        }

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
                    var componentProxy = new RootTransformProxy(component);

                    if (component.TryGetComponent(type, out _)) continue;

                    Undo.RecordObject(component, $"{component.FullName()} change");

                    var addComponent = Undo.AddComponent(component.gameObject, type);

                    await UniTask.Yield();
                    if (obj == null) return;

                    if (addComponent is not IRootTransformPathBase rootTransformPathBase) continue;

                    var rootTransform = componentProxy.rootTransform;

                    if (rootTransform == null)
                    {
                        Utils.LogWarning(nameof(RootTransformPathMenu),
                            "Root Transform is null, skip this component.");
                        continue;
                    }

                    rootTransformPathBase.Reference = new(rootTransform.gameObject);
                }
            }
        }
    }
}