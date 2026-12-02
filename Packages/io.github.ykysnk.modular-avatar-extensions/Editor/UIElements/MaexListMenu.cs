using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using io.github.ykysnk.Localization.Editor;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Right-click menu of the rows of a list: remove one, duplicate it, or move it one place up or down. The footer
    ///     of a list only adds and removes, so the menu is where reordering and copying live.
    ///     <para>
    ///         The menu sits on the list rather than on the rows, because a virtualized list recycles its rows: a row
    ///         gains and loses its manipulators as it scrolls, while the list itself stays. The row under the pointer is
    ///         found by position, and the index comes from the property the row is bound to, which keeps the menu right
    ///         even after the list was rebuilt.
    ///     </para>
    /// </summary>
    internal static class MaexListMenu
    {
        private const string RemoveKey = "label.list.remove";
        private const string DuplicateKey = "label.list.duplicate";
        private const string MoveUpKey = "label.list.move_up";
        private const string MoveDownKey = "label.list.move_down";

        /// <summary>Matches the property path of one entry: everything before the last <c>.Array.data[i]</c>.</summary>
        private static readonly Regex EntryPattern = new(@"^(.*)\.Array\.data\[(\d+)\]$", RegexOptions.Compiled);

        private static readonly ConditionalWeakTable<ListView, ContextualMenuManipulator> Attached = new();

        /// <summary>Gives every list of the tree that edits an array a context menu.</summary>
        internal static void Apply(VisualElement root, SerializedObject serializedObject)
        {
            foreach (var list in root.Query<ListView>().ToList())
            {
                if (string.IsNullOrEmpty(list.bindingPath)) continue;
                if (Attached.TryGetValue(list, out _)) continue;

                var manipulator = new ContextualMenuManipulator(evt =>
                    Populate(list, serializedObject, evt.menu, evt.mousePosition, evt.target as VisualElement));

                Attached.Add(list, manipulator);
                list.AddManipulator(manipulator);
            }
        }

        /// <summary>Appends the actions of the row under <paramref name="mousePosition" />, if there is one.</summary>
        internal static void Populate(ListView list, [CanBeNull] SerializedObject serializedObject,
            [CanBeNull] DropdownMenu menu, Vector2 mousePosition, [CanBeNull] VisualElement? target)
        {
            if (menu == null || serializedObject == null || serializedObject.targetObject == null) return;

            var arrayPath = list.bindingPath;
            if (string.IsNullOrEmpty(arrayPath)) return;

            // A text field inside a row has its own menu for editing the text, which is the one that belongs there.
            if (IsTextInput(target, list)) return;

            var row = RowAt(list, mousePosition);
            if (row == null || !TryFindIndex(row, arrayPath, out var index)) return;

            var array = serializedObject.FindProperty(arrayPath);
            if (array is not { isArray: true }) return;
            if (index < 0 || index >= array.arraySize) return;

            menu.AppendAction(L(RemoveKey), _ => Remove(list, serializedObject, arrayPath, index));
            menu.AppendAction(L(DuplicateKey), _ => Duplicate(list, serializedObject, arrayPath, index));
            menu.AppendSeparator();
            menu.AppendAction(L(MoveUpKey), _ => Move(list, serializedObject, arrayPath, index, -1),
                index > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            menu.AppendAction(L(MoveDownKey), _ => Move(list, serializedObject, arrayPath, index, 1),
                index + 1 < array.arraySize ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        /// <summary>The row whose box holds the position, which is in the list's panel coordinates.</summary>
        [CanBeNull]
        private static VisualElement? RowAt(ListView list, Vector2 panelPosition)
        {
            // The list refuses children of its own (its content container is null on purpose); the rows hang off the
            // scroll view it builds.
            var content = list.Q<ScrollView>()?.contentContainer;
            if (content == null) return null;

            foreach (var row in content.Children())
                if (row.worldBound.Contains(panelPosition)) return row;

            return null;
        }

        /// <summary>
        ///     The index of the entry a row shows, read from the property the row carries. A row is a container of bound
        ///     fields rather than a bound element itself, so its descendants are asked.
        /// </summary>
        private static bool TryFindIndex(VisualElement row, string arrayPath, out int index)
        {
            index = -1;

            foreach (var element in row.Query<VisualElement>().ToList())
            {
                if (!TrySplitEntry(PropertyPath(element), out var path, out var entry)) continue;
                if (!string.Equals(path, arrayPath, StringComparison.Ordinal)) continue;

                index = entry;
                return true;
            }

            return false;
        }

        /// <summary>
        ///     The property an element of a row shows. A row bound by the inspector carries a binding path on its fields;
        ///     a row this package builds itself binds by hand and reports the property it was given.
        /// </summary>
        [CanBeNull]
        private static string? PropertyPath(VisualElement element) => element switch
        {
            // The rows this package draws are fields too, and their binding path is empty, so they come first.
            MmdParameterField field => field.boundPropertyPath,
            MaexStringField field => field.boundPropertyPath,
            AvatarObjectReferenceField field => field.boundPropertyPath,
            IBindable bindable => bindable.bindingPath,
            _ => null
        };

        private static bool TrySplitEntry([CanBeNull] string? propertyPath, out string arrayPath, out int index)
        {
            arrayPath = string.Empty;
            index = -1;

            if (string.IsNullOrEmpty(propertyPath)) return false;

            var match = EntryPattern.Match(propertyPath);
            if (!match.Success) return false;

            arrayPath = match.Groups[1].Value;
            return int.TryParse(match.Groups[2].Value, out index);
        }

        /// <summary>Whether the click landed on text being edited, whose field draws its own menu.</summary>
        private static bool IsTextInput([CanBeNull] VisualElement? target, VisualElement list)
        {
            for (var element = target; element != null && element != list; element = element.parent)
                if (element is TextInputBaseField<string>) return true;

            return false;
        }

        internal static void Remove(ListView list, SerializedObject serializedObject, string arrayPath, int index) =>
            Change(list, serializedObject, arrayPath, L(RemoveKey), array =>
            {
                if (index < 0 || index >= array.arraySize) return;

                var size = array.arraySize;
                array.DeleteArrayElementAtIndex(index);

                // Deleting an entry that holds an object reference only clears the reference and keeps the entry, the
                // same way the footer of a list does; the second delete removes the entry it left behind.
                if (array.arraySize == size) array.DeleteArrayElementAtIndex(index);
            });

        internal static void Duplicate(ListView list, SerializedObject serializedObject, string arrayPath, int index) =>
            Change(list, serializedObject, arrayPath, L(DuplicateKey), array =>
            {
                if (index < 0 || index >= array.arraySize) return;
                array.InsertArrayElementAtIndex(index);
            });

        internal static void Move(ListView list, SerializedObject serializedObject, string arrayPath, int index,
            int delta) =>
            Change(list, serializedObject, arrayPath, delta < 0 ? L(MoveUpKey) : L(MoveDownKey), array =>
            {
                var target = index + delta;
                if (index < 0 || target < 0 || index >= array.arraySize || target >= array.arraySize) return;
                array.MoveArrayElement(index, target);
            });

        /// <summary>Runs one change on the array, as one undo step, and redraws the rows.</summary>
        private static void Change(ListView list, SerializedObject serializedObject, string arrayPath, string undoName,
            Action<SerializedProperty> change)
        {
            if (serializedObject.targetObject == null) return;

            serializedObject.Update();
            var array = serializedObject.FindProperty(arrayPath);
            if (array is not { isArray: true }) return;

            Undo.RecordObjects(serializedObject.targetObjects, undoName);
            change(array);
            serializedObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(serializedObject.targetObject);

            list.Rebuild();
        }

        private static string L(string key) => LocalizationHelper.For(typeof(MaexEditor)).S(key);
    }
}
