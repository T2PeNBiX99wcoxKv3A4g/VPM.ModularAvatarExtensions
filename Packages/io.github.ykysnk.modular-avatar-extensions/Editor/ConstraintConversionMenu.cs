using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.ModularAvatarExtensions.Editor.Constraints;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     The two ways into <see cref="ConstraintConversion" />: one constraint from the menu in its own header, and
    ///     every constraint under the selected objects at once.
    /// </summary>
    internal static class ConstraintConversionMenu
    {
        private const string ConvertToWrapper = "Convert To MAEX Constraint";
        private const string ConvertSelection = "Convert Constraints To MAEX";

        [MenuItem("CONTEXT/PositionConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/RotationConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/ScaleConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/ParentConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/LookAtConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/AimConstraint/" + ConvertToWrapper, false)]
#if MAEX_VRCSDK3_BASE
        [MenuItem("CONTEXT/VRCPositionConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/VRCRotationConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/VRCScaleConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/VRCParentConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/VRCLookAtConstraint/" + ConvertToWrapper, false)]
        [MenuItem("CONTEXT/VRCAimConstraint/" + ConvertToWrapper, false)]
#endif
        private static void ConvertOne(MenuCommand command)
        {
            if (command.context is not Component constraint) return;

            var error = ConstraintConversion.Convert(constraint);
            if (error != null) Show(ConvertToWrapper, error);
        }

        [MenuItem("GameObject/Modular Avatar EX/" + ConvertSelection, false, Util.GameObjectMenuPriority)]
        private static void ConvertUnderSelection(MenuCommand command) => ConvertUnderSelectionAsync(command).Forget();

        [MenuItem("CONTEXT/PositionConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/RotationConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/ScaleConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/ParentConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/LookAtConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/AimConstraint/" + ConvertToWrapper, true)]
#if MAEX_VRCSDK3_BASE
        [MenuItem("CONTEXT/VRCPositionConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/VRCRotationConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/VRCScaleConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/VRCParentConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/VRCLookAtConstraint/" + ConvertToWrapper, true)]
        [MenuItem("CONTEXT/VRCAimConstraint/" + ConvertToWrapper, true)]
#endif
        private static bool ValidateConvertOne(MenuCommand command) =>
            command.context is Component constraint && ConstraintConversion.Validate(constraint) == null;

        [MenuItem("GameObject/Modular Avatar EX/" + ConvertSelection, true)]
        private static bool ValidateConvertUnderSelection(MenuCommand command) => Constraints(command).Length > 0;

        /// <summary>
        ///     Converts one constraint per frame, so a large hierarchy does not freeze the editor, and as one undo step
        ///     so the whole batch can be taken back at once.
        /// </summary>
        private static async UniTask ConvertUnderSelectionAsync(MenuCommand command)
        {
            var constraints = Constraints(command);
            if (constraints.Length == 0)
            {
                Show(ConvertSelection, "There are no constraints to convert under the selection.");
                return;
            }

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();

            var converted = 0;
            var problems = new List<string>();

            foreach (var constraint in constraints)
            {
                // The user can undo or delete while this runs; every frame gives them the chance.
                if (constraint == null) continue;

                var error = ConstraintConversion.Convert(constraint);
                if (error == null) converted++;
                else problems.Add(error);

                await UniTask.Yield();
            }

            Undo.CollapseUndoOperations(group);

            if (problems.Count == 0)
            {
                Debug.Log($"[Modular Avatar EX] Converted {converted} constraints to MAEX constraints.");
                return;
            }

            Show(ConvertSelection,
                $"Converted {converted} constraints, {problems.Count} were skipped:\n\n" +
                string.Join("\n", problems.Take(10)) +
                (problems.Count > 10 ? $"\n… and {problems.Count - 10} more (see the console)." : ""));
            foreach (var problem in problems) Debug.LogWarning("[Modular Avatar EX] " + problem);
        }

        private static Component[] Constraints(MenuCommand command)
        {
            var roots = Selection.gameObjects;
            if (roots.Length == 0 && command.context is GameObject context)
                roots = new[]
                {
                    context
                };

            return roots
                .SelectMany(root => root == null ? new Component[0] : root.GetComponentsInChildren<Component>(true))
                .Where(ConstraintConversion.CanConvert)
                .Distinct()
                .ToArray();
        }

        private static void Show(string title, string message)
        {
            EditorUtility.DisplayDialog(title, message, "OK");
        }
    }
}