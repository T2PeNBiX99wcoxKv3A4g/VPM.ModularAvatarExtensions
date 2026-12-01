using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Puts every list of an inspector into a frame. The frame is a little larger than the list, so the band
    ///     around the rows is part of the list's box, and lists of <see cref="AvatarObjectReference" /> accept objects
    ///     dropped anywhere on that frame.
    /// </summary>
    internal static class MaexListFrames
    {
        internal const string FrameClassName = "maex-list-frame";
        internal const string DragOverClassName = FrameClassName + "--drag-over";
        internal const string SectionClassName = "maex-list-section";

        internal static void Apply(VisualElement root, SerializedObject serializedObject)
        {
            foreach (var list in root.Query<ListView>().ToList())
            {
                var host = FrameList(list);
                if (host != null) ObjectDropTarget.Attach(host, list, serializedObject);
            }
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

            var frame = new VisualElement { name = "maex-list-frame" };
            frame.AddToClassList(FrameClassName);
            parent.Insert(parent.IndexOf(list), frame);
            frame.Add(list);
            return frame;
        }

        /// <summary>
        ///     Turns a frame into a drop target for the lists whose entries are avatar object references, and does
        ///     nothing for the lists that hold data an object cannot be converted into (parameter values, shape key
        ///     values, material slots).
        /// </summary>
        private class ObjectDropTarget
        {
            private const string ReferencePathFieldName = "referencePath";
            private const string TargetObjectFieldName = "targetObject";
            private const string ElementTypeName = nameof(AvatarObjectReference);

            private readonly VisualElement _host;
            private readonly ListView _list;
            private readonly SerializedObject _serializedObject;
            private readonly SerializedProperty _references;

            private ObjectDropTarget(VisualElement host, ListView list, SerializedObject serializedObject,
                SerializedProperty references)
            {
                _host = host;
                _list = list;
                _serializedObject = serializedObject;
                _references = references;

                // Trickle down, so the drop is taken before the list's own reorder dragger looks at it.
                host.RegisterCallback<DragEnterEvent>(OnDragEnter, TrickleDown.TrickleDown);
                host.RegisterCallback<DragUpdatedEvent>(OnDragUpdated, TrickleDown.TrickleDown);
                host.RegisterCallback<DragPerformEvent>(OnDragPerform, TrickleDown.TrickleDown);
                host.RegisterCallback<DragLeaveEvent>(_ => SetDragOver(false), TrickleDown.TrickleDown);
                host.RegisterCallback<DragExitedEvent>(_ => SetDragOver(false), TrickleDown.TrickleDown);
            }

            internal static void Attach(VisualElement host, ListView list, SerializedObject serializedObject)
            {
                if (list.bindingPath == null) return;
                var property = serializedObject.FindProperty(list.bindingPath);
                if (property is not { isArray: true }) return;
                if (!property.arrayElementType.EndsWith(ElementTypeName, System.StringComparison.Ordinal)) return;
                new ObjectDropTarget(host, list, serializedObject, property);
            }

            private void OnDragEnter(DragEnterEvent evt) => MarkDragOver(evt);

            private void OnDragUpdated(DragUpdatedEvent evt) => MarkDragOver(evt);

            private void MarkDragOver(EventBase evt)
            {
                if (CollectObjects().Count == 0) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                SetDragOver(true);
                evt.StopPropagation();
            }

            private void OnDragPerform(DragPerformEvent evt)
            {
                var gameObjects = CollectObjects();
                if (gameObjects.Count == 0) return;

                DragAndDrop.AcceptDrag();
                evt.StopPropagation();
                SetDragOver(false);
                AddReferences(gameObjects);
            }

            private void SetDragOver(bool dragging) =>
                _host.EnableInClassList(DragOverClassName, dragging);

            /// <summary>
            ///     The dragged objects that can become a new entry: game objects (or components) of the avatar this
            ///     inspector edits, that the list does not reference yet.
            /// </summary>
            private List<GameObject> CollectObjects()
            {
                var result = new List<GameObject>();
                var avatarRoot = AvatarRoot();
                if (avatarRoot == null) return result;

                var known = ReferencedPaths();
                foreach (var obj in DragAndDrop.objectReferences)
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

            /// <summary>
            ///     The avatar every edited component belongs to, or null when they are not all in the same avatar
            ///     (a path relative to one avatar would not resolve for the others).
            /// </summary>
            private Transform? AvatarRoot()
            {
                Transform? root = null;
                foreach (var target in _serializedObject.targetObjects)
                {
                    if (target is not Component component) return null;
                    var candidate = RuntimeUtil.FindAvatarInParents(component.transform);
                    if (candidate == null) return null;
                    if (root == null) root = candidate;
                    else if (root != candidate) return null;
                }

                return root;
            }

            private HashSet<string> ReferencedPaths()
            {
                var paths = new HashSet<string>();
                for (var i = 0; i < _references.arraySize; i++)
                    paths.Add(_references.GetArrayElementAtIndex(i).FindPropertyRelative(ReferencePathFieldName)
                                  .stringValue ?? "");
                return paths;
            }

            private void AddReferences(List<GameObject> gameObjects)
            {
                _serializedObject.Update();
                foreach (var gameObject in gameObjects)
                {
                    var reference = new AvatarObjectReference(gameObject);
                    var index = _references.arraySize;
                    _references.InsertArrayElementAtIndex(index);
                    var element = _references.GetArrayElementAtIndex(index);
                    element.FindPropertyRelative(ReferencePathFieldName).stringValue = reference.referencePath;
                    element.FindPropertyRelative(TargetObjectFieldName).objectReferenceValue = gameObject;
                }

                _serializedObject.ApplyModifiedProperties();

                var lastIndex = _references.arraySize - 1;
                _list.schedule.Execute(() =>
                {
                    _list.Rebuild();
                    if (lastIndex >= 0) _list.ScrollToItem(lastIndex);
                });
            }
        }
    }
}
