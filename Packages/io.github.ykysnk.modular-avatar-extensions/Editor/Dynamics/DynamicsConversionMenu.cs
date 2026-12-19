#if MAEX_VRCSDK3_BASE
using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    /// <summary>
    ///     The ways into <see cref="DynamicsConversion" />: one component from the menu in its own header, and one item
    ///     per component type for everything under the selected objects. The four types are separate items, because a
    ///     single "convert dynamics" item says nothing about what it would convert.
    /// </summary>
    internal static class DynamicsConversionMenu
    {
        private const string PhysBone = "Convert To MAEX Phys Bone";
        private const string PhysBoneCollider = "Convert To MAEX Phys Bone Collider";
        private const string ContactSender = "Convert To MAEX Contact Sender";
        private const string ContactReceiver = "Convert To MAEX Contact Receiver";

        private const string PhysBones = "Convert Phys Bones To MAEX";
        private const string PhysBoneColliders = "Convert Phys Bone Colliders To MAEX";
        private const string ContactSenders = "Convert Contact Senders To MAEX";
        private const string ContactReceivers = "Convert Contact Receivers To MAEX";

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

        [MenuItem("GameObject/Modular Avatar EX/" + PhysBones, false, Util.GameObjectMenuPriority)]
        private static void ConvertPhysBones(MenuCommand command) =>
            ConvertUnderSelectionAsync(command, typeof(VRCPhysBone), PhysBones,
                "There are no phys bones to convert under the selection.").Forget();

        [MenuItem("GameObject/Modular Avatar EX/" + PhysBoneColliders, false, Util.GameObjectMenuPriority + 1)]
        private static void ConvertPhysBoneColliders(MenuCommand command) =>
            ConvertUnderSelectionAsync(command, typeof(VRCPhysBoneCollider), PhysBoneColliders,
                "There are no phys bone colliders to convert under the selection.").Forget();

        [MenuItem("GameObject/Modular Avatar EX/" + ContactSenders, false, Util.GameObjectMenuPriority + 2)]
        private static void ConvertContactSenders(MenuCommand command) =>
            ConvertUnderSelectionAsync(command, typeof(VRCContactSender), ContactSenders,
                "There are no contact senders to convert under the selection.").Forget();

        [MenuItem("GameObject/Modular Avatar EX/" + ContactReceivers, false, Util.GameObjectMenuPriority + 3)]
        private static void ConvertContactReceivers(MenuCommand command) =>
            ConvertUnderSelectionAsync(command, typeof(VRCContactReceiver), ContactReceivers,
                "There are no contact receivers to convert under the selection.").Forget();

        /// <summary>
        ///     Converts one component per frame, so a large hierarchy does not freeze the editor, and as one undo step so
        ///     the whole batch can be taken back at once.
        /// </summary>
        private static async UniTask ConvertUnderSelectionAsync(MenuCommand command, Type componentType, string title,
            string emptyMessage)
        {
            var components = Components(command, componentType);
            if (components.Length == 0)
            {
                Show(title, emptyMessage);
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

                var error = DynamicsConversion.Convert(component, false);
                if (error == null) converted++;
                else problems.Add(error);

                await UniTask.Yield();
            }

            Undo.CollapseUndoOperations(group);

            if (problems.Count == 0)
            {
                Debug.Log($"[Modular Avatar EX] Converted {converted} components to MAEX components.");
                return;
            }

            Show(title,
                $"Converted {converted} components, {problems.Count} were skipped:\n\n" +
                string.Join("\n", problems.Take(10)) +
                (problems.Count > 10 ? $"\n… and {problems.Count - 10} more (see the console)." : ""));
            foreach (var problem in problems) Debug.LogWarning("[Modular Avatar EX] " + problem);
        }

        private static Component[] Components(MenuCommand command, Type componentType)
        {
            var roots = Selection.gameObjects;
            if (roots.Length == 0 && command.context is GameObject context)
                roots = new[]
                {
                    context
                };

            return roots
                .SelectMany(root => root == null ? new Component[0] : root.GetComponentsInChildren(componentType, true))
                .Where(component => component != null && DynamicsConversion.CanConvert(component))
                .Distinct()
                .ToArray();
        }

        private static void Show(string title, string message) => EditorUtils.DisplayDialog(title, message);
    }
}
#endif
