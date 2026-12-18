#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.HeadChop
{
    /// <summary>
    ///     The ways into <see cref="HeadChopConversion" />: one component from the menu in its own header, and
    ///     everything under the selected objects at once.
    /// </summary>
    internal static class HeadChopConversionMenu
    {
        private const string ConvertToWrapper = "Convert To MAEX Head Chop";
        private const string ConvertSelection = "Convert Head Chops To MAEX";

        [MenuItem("CONTEXT/VRCHeadChop/" + ConvertToWrapper, false)]
        private static void ConvertOne(MenuCommand command)
        {
            if (command.context is not Component component) return;

            var error = HeadChopConversion.Convert(component as VRCHeadChop);
            if (error != null) Show(ConvertToWrapper, error);
        }

        [MenuItem("CONTEXT/VRCHeadChop/" + ConvertToWrapper, true)]
        private static bool ValidateConvertOne(MenuCommand command) =>
            command.context is VRCHeadChop headChop && HeadChopConversion.Validate(headChop) == null;

        [MenuItem("GameObject/Modular Avatar EX/" + ConvertSelection, false, Util.GameObjectMenuPriority + 4)]
        private static void ConvertUnderSelection(MenuCommand command) => ConvertUnderSelectionAsync(command).Forget();

        /// <summary>
        ///     Converts every head chop under the selection at once, in one undo group, so a large hierarchy can be
        ///     taken back in one step and the editor keeps responding while it works.
        /// </summary>
        private static async UniTask ConvertUnderSelectionAsync(MenuCommand command)
        {
            var components = Components(command);
            if (components.Length == 0)
            {
                Show(ConvertSelection, "There are no VRC Head Chop components to convert under the selection.");
                return;
            }

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();

            var converted = 0;
            var problems = new List<string>();

            foreach (var component in components)
            {
                if (component == null) continue;

                var error = HeadChopConversion.Convert(component);
                if (error == null) converted++;
                else problems.Add(error);

                await UniTask.Yield();
            }

            Undo.CollapseUndoOperations(group);

            if (problems.Count == 0)
            {
                Debug.Log($"[Modular Avatar EX] Converted {converted} head chops to MAEX head chops.");
                return;
            }

            Show(ConvertSelection,
                $"Converted {converted} head chops, {problems.Count} were skipped:\n\n" +
                string.Join("\n", problems.Take(10)) +
                (problems.Count > 10 ? $"\n... and {problems.Count - 10} more (see the console)." : ""));
            foreach (var problem in problems) Debug.LogWarning("[Modular Avatar EX] " + problem);
        }

        private static VRCHeadChop[] Components(MenuCommand command)
        {
            var roots = Selection.gameObjects;
            if (roots.Length == 0 && command.context is GameObject context)
                roots = new[]
                {
                    context
                };

            return roots
                .SelectMany(root => root == null ? new VRCHeadChop[0] : root.GetComponentsInChildren<VRCHeadChop>(true))
                .Where(component => component != null && HeadChopConversion.Validate(component) == null)
                .Distinct()
                .ToArray();
        }

        private static void Show(string title, string message) => EditorUtils.DisplayDialog(title, message);
    }
}
#endif
