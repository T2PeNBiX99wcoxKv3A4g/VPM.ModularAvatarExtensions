#if MAEX_VRCSDK3_BASE
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     The two ways into <see cref="DynamicsConversion" />: one component from the menu in its own header, and every
    ///     component under the selected objects at once. Both stay in the menu and are greyed out when there is nothing
    ///     they could convert.
    /// </summary>
    internal static class DynamicsConversionMenu
    {
        private const string PhysBone = "Convert To MAEX Phys Bone";
        private const string PhysBoneCollider = "Convert To MAEX Phys Bone Collider";
        private const string ContactSender = "Convert To MAEX Contact Sender";
        private const string ContactReceiver = "Convert To MAEX Contact Receiver";
        private const string ConvertSelection = "Convert Dynamics To MAEX";

        [MenuItem("CONTEXT/VRCPhysBone/" + PhysBone, false)]
        [MenuItem("CONTEXT/VRCPhysBoneCollider/" + PhysBoneCollider, false)]
        [MenuItem("CONTEXT/VRCContactSender/" + ContactSender, false)]
        [MenuItem("CONTEXT/VRCContactReceiver/" + ContactReceiver, false)]
        private static void ConvertOne(MenuCommand command)
        {
            if (command.context is not Component component) return;

            var error = DynamicsConversion.Convert(component);
            if (error != null) Show("Convert To MAEX", error);
        }

        [MenuItem("CONTEXT/VRCPhysBone/" + PhysBone, true)]
        [MenuItem("CONTEXT/VRCPhysBoneCollider/" + PhysBoneCollider, true)]
        [MenuItem("CONTEXT/VRCContactSender/" + ContactSender, true)]
        [MenuItem("CONTEXT/VRCContactReceiver/" + ContactReceiver, true)]
        private static bool ValidateConvertOne(MenuCommand command) =>
            command.context is Component component && DynamicsConversion.Validate(component) == null;

        [MenuItem("GameObject/Modular Avatar EX/" + ConvertSelection, false, Util.GameObjectMenuPriority)]
        private static void ConvertUnderSelection(MenuCommand command) => ConvertUnderSelectionAsync(command).Forget();

        [MenuItem("GameObject/Modular Avatar EX/" + ConvertSelection, true)]
        private static bool ValidateConvertUnderSelection(MenuCommand command) => Components(command).Length > 0;

        /// <summary>
        ///     Converts one component per frame, so a large hierarchy does not freeze the editor, and as one undo step so
        ///     the whole batch can be taken back at once.
        /// </summary>
        private static async UniTask ConvertUnderSelectionAsync(MenuCommand command)
        {
            var components = Components(command);
            if (components.Length == 0)
            {
                Show(ConvertSelection, "There are no dynamics components to convert under the selection.");
                return;
            }

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();

            var converted = 0;
            var problems = new List<string>();

            foreach (var component in components)
            {
                // The user can undo or delete while this runs; every frame gives them the chance.
                if (component == null) continue;

                var error = DynamicsConversion.Convert(component);
                if (error == null) converted++;
                else problems.Add(error);

                await UniTask.Yield();
            }

            Undo.CollapseUndoOperations(group);

            if (problems.Count == 0)
            {
                Debug.Log($"[Modular Avatar EX] Converted {converted} dynamics components to MAEX components.");
                return;
            }

            Show(ConvertSelection,
                $"Converted {converted} components, {problems.Count} were skipped:\n\n" +
                string.Join("\n", problems.Take(10)) +
                (problems.Count > 10 ? $"\n… and {problems.Count - 10} more (see the console)." : ""));
            foreach (var problem in problems) Debug.LogWarning("[Modular Avatar EX] " + problem);
        }

        private static Component[] Components(MenuCommand command)
        {
            var roots = Selection.gameObjects;
            if (roots.Length == 0 && command.context is GameObject context)
                roots = new[]
                {
                    context
                };

            return roots
                .SelectMany(root => root == null ? new Component[0] : root.GetComponentsInChildren<Component>(true))
                .Where(DynamicsConversion.CanConvert)
                .Distinct()
                .ToArray();
        }

        private static void Show(string title, string message) =>
            EditorUtility.DisplayDialog(title, message, "OK");
    }
}
#endif
