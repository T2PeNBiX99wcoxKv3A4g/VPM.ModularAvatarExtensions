using System;
using System.Collections.Generic;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Puts every list of an inspector into a frame. The frame is a little larger than the list, so the band
    ///     around the rows is part of the list's box, and lists that hold an <see cref="AvatarObjectReference" />
    ///     accept objects dropped anywhere on that frame.
    /// </summary>
    internal static class MaexListFrames
    {
        internal const string FrameClassName = "maex-list-frame";
        internal const string DragOverClassName = FrameClassName + "--drag-over";
        internal const string SectionClassName = "maex-list-section";

        private const string ReferencePathFieldName = "referencePath";
        private const string TargetObjectFieldName = "targetObject";
        private const string ReferenceTypeName = nameof(AvatarObjectReference);

        /// <summary>Element type that keeps its reference one level down, in <see cref="SourceFieldName" />.</summary>
        private const string SourceElementTypeName = nameof(ConstraintSource);

        private const string SourceFieldName = "source";

        internal static void Apply(VisualElement root, SerializedObject serializedObject)
        {
            foreach (var list in root.Query<ListView>().ToList())
            {
                var host = FrameList(list);
                if (host == null) continue;
                if (!TryGetArray(serializedObject, list, out var array, out var nested)) continue;
                new DropTarget(host, list, serializedObject, array, nested);
            }
        }

        /// <summary>
        ///     The array a list edits, when its entries hold an avatar object reference. A source of a constraint keeps
        ///     its reference in <c>source</c>; every other list of references stores it in the entry itself.
        /// </summary>
        private static bool TryGetArray(SerializedObject serializedObject, ListView list,
            out SerializedProperty array, out bool nested)
        {
            array = null!;
            nested = false;

            var bindingPath = list.bindingPath;
            if (string.IsNullOrEmpty(bindingPath)) return false;

            var property = serializedObject.FindProperty(bindingPath);
            if (property is not { isArray: true }) return false;

            var elementType = property.arrayElementType;
            if (elementType.EndsWith(ReferenceTypeName, StringComparison.Ordinal))
            {
                array = property;
                return true;
            }

            if (!elementType.EndsWith(SourceElementTypeName, StringComparison.Ordinal)) return false;

            array = property;
            nested = true;
            return true;
        }

        /// <summary>
        ///     The dragged objects that can become a new entry: game objects (or components) of the avatar the edited
        ///     components belong to, that the list does not reference yet.
        /// </summary>
        internal static List<GameObject> Collect(SerializedObject serializedObject, SerializedProperty array,
            bool nested, IReadOnlyList<Object> dropped)
        {
            var result = new List<GameObject>();

            var avatarRoot = AvatarRoot(serializedObject);
            if (avatarRoot == null) return result;

            var known = ReferencedPaths(array, nested);
            foreach (var obj in dropped)
            {
                var gameObject = obj as GameObject ?? (obj as Component)?.gameObject;
                if (gameObject == null) continue;
                if (RuntimeUtil.FindAvatarInParents(gameObject.transform) != avatarRoot) continue;

                var referencePath = new AvatarObjectReference(gameObject).referencePath;
                if (string.IsNullOrEmpty(referencePath)) continue;
                if (known.Contains(referencePath)) continue;
                if (result.Contains(gameObject)) continue;
                result.Add(gameObject);
            }

            return result;
        }

        /// <summary>Appends one entry per object and returns how many were added.</summary>
        internal static int Add(SerializedProperty array, bool nested, IReadOnlyList<GameObject> gameObjects)
        {
            var added = 0;
            foreach (var gameObject in gameObjects)
            {
                var reference = new AvatarObjectReference(gameObject);
                var index = array.arraySize;
                array.InsertArrayElementAtIndex(index);
                var element = array.GetArrayElementAtIndex(index);

                var target = nested ? element.FindPropertyRelative(SourceFieldName) : element;
                if (target == null) continue;

                target.FindPropertyRelative(ReferencePathFieldName).stringValue = reference.referencePath;
                target.FindPropertyRelative(TargetObjectFieldName).objectReferenceValue = gameObject;
                added++;

                if (!nested) continue;

                // A new source starts neutral: full weight, no offsets, and its own edit flags off, whatever the
                // entry it was inserted after carried.
                SetFloat(element, "weight", 1f);
                SetBool(element, "freeEdit", false);
                SetVector(element, "positionOffset");
                SetVector(element, "rotationOffset");
            }

            return added;
        }

        /// <summary>
        ///     The avatar every edited component belongs to, or null when they are not all in the same one (a path
        ///     relative to one avatar would not resolve for the others).
        /// </summary>
        private static Transform? AvatarRoot(SerializedObject serializedObject)
        {
            Transform? root = null;
            foreach (var target in serializedObject.targetObjects)
            {
                if (target is not Component component) return null;
                var candidate = RuntimeUtil.FindAvatarInParents(component.transform);
                if (candidate == null) return null;
                if (root == null) root = candidate;
                else if (root != candidate) return null;
            }

            return root;
        }

        private static HashSet<string> ReferencedPaths(SerializedProperty array, bool nested)
        {
            var paths = new HashSet<string>();
            for (var i = 0; i < array.arraySize; i++)
            {
                var path = ReferencePath(array.GetArrayElementAtIndex(i), nested);
                if (path != null) paths.Add(path);
            }

            return paths;
        }

        private static string? ReferencePath(SerializedProperty element, bool nested)
        {
            var target = nested ? element.FindPropertyRelative(SourceFieldName) : element;
            return target?.FindPropertyRelative(ReferencePathFieldName)?.stringValue;
        }

        private static void SetFloat(SerializedProperty element, string name, float value)
        {
            var property = element.FindPropertyRelative(name);
            if (property != null) property.floatValue = value;
        }

        private static void SetBool(SerializedProperty element, string name, bool value)
        {
            var property = element.FindPropertyRelative(name);
            if (property != null) property.boolValue = value;
        }

        private static void SetVector(SerializedProperty element, string name)
        {
            var property = element.FindPropertyRelative(name);
            if (property != null) property.vector3Value = Vector3.zero;
        }

        /// <summary>
        ///     Frames a list, reusing the box a list section already draws. Returns null when the list is not in a
        ///     tree yet.
        /// </summary>
        private static VisualElement? FrameList(ListView list)
        {
            var parent = list.parent;
            if (parent == null) return null;

            if (parent.ClassListContains(SectionClassName) || parent.ClassListContains(FrameClassName))
            {
                parent.AddToClassList(FrameClassName);
                return parent;
            }

            var frame = new VisualElement
            {
                name = "maex-list-frame"
            };
            frame.AddToClassList(FrameClassName);
            parent.Insert(parent.IndexOf(list), frame);
            frame.Add(list);
            return frame;
        }

        /// <summary>Makes a frame take drops anywhere on the box it draws, including the band around the rows.</summary>
        private class DropTarget
        {
            private readonly SerializedProperty _array;
            private readonly VisualElement _host;
            private readonly ListView _list;
            private readonly bool _nested;
            private readonly SerializedObject _serializedObject;

            internal DropTarget(VisualElement host, ListView list, SerializedObject serializedObject,
                SerializedProperty array, bool nested)
            {
                _host = host;
                _list = list;
                _serializedObject = serializedObject;
                _array = array;
                _nested = nested;

                // Trickle down, so the drop is taken before the list's own reorder dragger looks at it. A drop over an
                // object field belongs to that field: it replaces the object shown in the row, not adds another row.
                host.RegisterCallback<DragEnterEvent>(OnDragEnter, TrickleDown.TrickleDown);
                host.RegisterCallback<DragUpdatedEvent>(OnDragUpdated, TrickleDown.TrickleDown);
                host.RegisterCallback<DragPerformEvent>(OnDragPerform, TrickleDown.TrickleDown);
                host.RegisterCallback<DragLeaveEvent>(_ => SetDragOver(false), TrickleDown.TrickleDown);
                host.RegisterCallback<DragExitedEvent>(_ => SetDragOver(false), TrickleDown.TrickleDown);
            }

            private void OnDragEnter(DragEnterEvent evt) => MarkDragOver(evt, evt.mousePosition);

            private void OnDragUpdated(DragUpdatedEvent evt) => MarkDragOver(evt, evt.mousePosition);

            private void MarkDragOver(EventBase evt, Vector2 mousePosition)
            {
                if (_serializedObject == null) return;
                if (IsOverObjectField(mousePosition) ||
                    Collect(_serializedObject, _array, _nested, DragAndDrop.objectReferences).Count == 0)
                {
                    SetDragOver(false);
                    return;
                }

                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                SetDragOver(true);
                evt.StopPropagation();
            }

            private void OnDragPerform(DragPerformEvent evt)
            {
                if (IsOverObjectField(evt.mousePosition))
                {
                    SetDragOver(false);
                    return;
                }

                var gameObjects = Collect(_serializedObject, _array, _nested, DragAndDrop.objectReferences);
                if (gameObjects.Count == 0) return;

                DragAndDrop.AcceptDrag();
                evt.StopPropagation();
                SetDragOver(false);

                _serializedObject.Update();
                var added = Add(_array, _nested, gameObjects);
                if (added > 0) _serializedObject.ApplyModifiedProperties();

                _list.schedule.Execute(() =>
                {
                    _list.Rebuild();
                    _list.ScrollToItem(_array.arraySize - 1);
                });
            }

            /// <summary>
            ///     Whether the pointer is over an enabled object field of this list. The field replaces what it holds, so
            ///     the list frame has to leave the drop to it instead of adding another entry.
            /// </summary>
            private bool IsOverObjectField(Vector2 mousePosition)
            {
                var target = _host.panel?.Pick(mousePosition);
                for (var element = target; element != null && element != _host; element = element.parent)
                {
                    switch (element)
                    {
                        case ObjectField field when field.enabledInHierarchy:
                            return true;
                        case AvatarObjectReferenceField reference:
                            var objectField = reference.Q<ObjectField>();
                            if (objectField != null && objectField.enabledInHierarchy &&
                                objectField.worldBound.Contains(mousePosition))
                                return true;
                            break;
                    }
                }

                return false;
            }

            private void SetDragOver(bool dragging) =>
                _host.EnableInClassList(DragOverClassName, dragging);
        }
    }
}