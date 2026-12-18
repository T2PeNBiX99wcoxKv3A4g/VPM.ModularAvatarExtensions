using System;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;
using InspectorEditor = UnityEditor.Editor;
using Object = UnityEngine.Object;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     Builds the UI Toolkit view that replaces Unity's IMGUI state machine inspector when one of its behaviours is
    ///     a <see cref="ModularAvatarExtensionsLayerIndexControl" />. Other behaviours stay in their own editors, hosted
    ///     in an <see cref="IMGUIContainer" />, so their inspectors keep working unchanged.
    /// </summary>
    internal static class LayerIndexControlStateMachineInspector
    {
        private const string InspectorTypeName = "UnityEditor.Graphs.AnimationStateMachine.StateMachineInspector";
        private const string BehavioursEditorTypeName =
            "UnityEditor.Graphs.AnimationStateMachine.StateMachineBehaviorsEditor";
        private const string InternalEditorUtilityTypeName = "UnityEditorInternal.InternalEditorUtility";

        private static readonly Lazy<Type?> InspectorType = new(() => FindType(InspectorTypeName));
        private static readonly Lazy<Type?> BehavioursEditorType = new(() => FindType(BehavioursEditorTypeName));
        private static readonly Lazy<Type?> InternalEditorUtilityType = new(() => FindType(InternalEditorUtilityTypeName));

        internal static VisualElement? Create(InspectorEditor inspector)
        {
            var inspectorType = InspectorType.Value;
            if (inspectorType == null || inspector.GetType() != inspectorType) return null;
            if (inspector.targets.Length != 1 || inspector.target is not AnimatorStateMachine) return null;

            var behavioursEditor = Field(inspectorType, "m_BehavioursEditor")?.GetValue(inspector);
            if (behavioursEditor == null) return null;

            var behavioursEditorType = BehavioursEditorType.Value;
            if (behavioursEditorType == null || behavioursEditor.GetType() != behavioursEditorType) return null;

            var effectiveGetter = PropertyGetter(behavioursEditorType, "effectiveBehaviours");
            var behavioursField = Field(behavioursEditorType, "m_BehavioursEditor");
            var isValid = Method(behavioursEditorType, "IsEditorsValid");
            var buildEditorList = Method(behavioursEditorType, "BuildEditorList");
            var addBehaviourButton = Method(behavioursEditorType, "AddBehaviourButton");
            if (effectiveGetter == null || behavioursField == null) return null;

            var behaviours = EffectiveBehaviours(effectiveGetter, behavioursEditor);
            if (behaviours == null || !behaviours.OfType<ModularAvatarExtensionsLayerIndexControl>().Any())
                return null;

            var transitionEditor = GetTransitionEditor(inspectorType, inspector, out var showTransition);
            var getExpanded = StaticMethod(InternalEditorUtilityType.Value, "GetIsInspectorExpanded", typeof(Object));
            var setExpanded = StaticMethod(InternalEditorUtilityType.Value, "SetIsInspectorExpanded",
                typeof(Object), typeof(bool));

            var root = new VisualElement
            {
                name = "maex-state-machine-inspector"
            };
            root.style.paddingLeft = 6f;
            root.style.paddingRight = 6f;
            root.style.paddingTop = 4f;
            root.style.paddingBottom = 6f;

            if (showTransition && transitionEditor != null)
            {
                var transitionGUI = GetOnInspectorGUI(transitionEditor);
                if (transitionGUI != null)
                {
                    root.Add(new IMGUIContainer(() =>
                    {
                        if (transitionEditor != null) transitionGUI.Invoke(transitionEditor, null);
                    }));
                }
            }

            var behaviourList = new VisualElement
            {
                name = "maex-behaviours"
            };
            root.Add(behaviourList);

            var addButton = new IMGUIContainer(() =>
            {
                if (addBehaviourButton == null) return;

                try
                {
                    addBehaviourButton.Invoke(behavioursEditor, null);
                }
                catch (TargetInvocationException e) when (e.InnerException != null)
                {
                    ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                }
            })
            {
                name = "maex-add-behaviour"
            };
            root.Add(addButton);

            Rebuild();
            root.schedule.Execute(Refresh).Every(250);
            return root;

            void Rebuild()
            {
                behaviourList.Clear();
                var editors = behavioursField.GetValue(behavioursEditor) as InspectorEditor[];
                if (editors == null) return;

                foreach (var editor in editors)
                {
                    if (editor == null) continue;

                    var target = editor.target;
                    var foldout = new Foldout
                    {
                        text = target != null ? target.name : "(Missing)",
                        value = target == null || IsExpanded(target)
                    };
                    foldout.style.marginLeft = 0f;
                    foldout.style.marginRight = 0f;

                    if (target != null)
                    {
                        var expandedTarget = target;
                        foldout.RegisterValueChangedCallback(evt => SetExpanded(expandedTarget, evt.newValue));
                    }

                    if (target is ModularAvatarExtensionsLayerIndexControl)
                    {
                        var tree = editor is LayerIndexControlEditor layerEditor
                            ? layerEditor.CreateEmbeddedInspectorGUI()
                            : null;
                        if (tree != null)
                        {
                            foldout.Add(tree);
                        }
                        else
                        {
                            AddLegacyEditor(foldout, editor);
                        }
                    }
                    else
                    {
                        AddLegacyEditor(foldout, editor);
                    }

                    behaviourList.Add(foldout);
                }
            }

            void Refresh()
            {
                if (behavioursEditor == null || inspector == null) return;

                var current = EffectiveBehaviours(effectiveGetter, behavioursEditor);
                if (current == null) return;

                try
                {
                    if (isValid == null || buildEditorList == null) return;
                    if ((bool)isValid.Invoke(behavioursEditor, new object[] { current })) return;

                    buildEditorList.Invoke(behavioursEditor, new object[] { current });
                    Rebuild();
                }
                catch (TargetInvocationException e) when (e.InnerException != null)
                {
                    ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                }
            }

            bool IsExpanded(Object target)
            {
                if (getExpanded == null) return true;

                try
                {
                    return (bool)getExpanded.Invoke(null, new[] { (object)target });
                }
                catch (TargetInvocationException e) when (e.InnerException != null)
                {
                    ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                    return true;
                }
            }

            void SetExpanded(Object target, bool expanded)
            {
                if (setExpanded == null) return;

                try
                {
                    setExpanded.Invoke(null, new object[] { target, expanded });
                }
                catch (TargetInvocationException e) when (e.InnerException != null)
                {
                    ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                }
            }
        }

        private static void AddLegacyEditor(VisualElement parent, InspectorEditor editor)
        {
            var host = new IMGUIContainer(() =>
            {
                if (editor == null) return;
                editor.OnInspectorGUI();
            })
            {
                name = "maex-legacy-behaviour"
            };
            host.style.marginLeft = 0f;
            parent.Add(host);
        }

        private static object? GetTransitionEditor(Type inspectorType, InspectorEditor inspector, out bool show)
        {
            show = false;

            var shouldShow = Method(inspectorType, "ShouldShowTransitionEditor");
            if (shouldShow == null) return null;

            try
            {
                show = (bool)shouldShow.Invoke(inspector, null);
                return show ? Field(inspectorType, "m_TransitionEditor")?.GetValue(inspector) : null;
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                return null;
            }
        }

        private static MethodInfo? GetOnInspectorGUI(object editor)
        {
            return editor.GetType().GetMethod("OnInspectorGUI", BindingFlags.Instance | BindingFlags.Public);
        }

        private static StateMachineBehaviour[]? EffectiveBehaviours(MethodInfo getter, object behavioursEditor)
        {
            try
            {
                return getter.Invoke(behavioursEditor, null) as StateMachineBehaviour[];
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                return null;
            }
        }

        private static Type? FindType(string fullName)
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(fullName, false))
                .FirstOrDefault(type => type != null);
        }

        private static FieldInfo? Field(Type type, string name) =>
            type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static MethodInfo? Method(Type type, string name) =>
            type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static MethodInfo? PropertyGetter(Type type, string name) =>
            type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?.GetGetMethod(true);

        private static MethodInfo? StaticMethod(Type? type, string name, params Type[] parameters) =>
            type?.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
                parameters, null);
    }
}
