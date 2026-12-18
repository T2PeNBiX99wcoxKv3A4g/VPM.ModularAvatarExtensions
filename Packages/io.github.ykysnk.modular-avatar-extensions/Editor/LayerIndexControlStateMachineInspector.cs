using System;
using System.Linq;
using io.github.ykysnk.utils.NonUdon;
using io.github.ykysnk.utils.NonUdon.Reflection;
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
        private const string InternalEditorUtilityTypeName = "UnityEditorInternal.InternalEditorUtility";

        internal static VisualElement? Create(InspectorEditor inspector)
        {
            var inspectorType = ReflectionUtils.FindType(InspectorTypeName);
            if (inspectorType == null || inspector.GetType() != inspectorType) return null;
            if (inspector.targets.Length != 1 || inspector.target is not AnimatorStateMachine) return null;

            var inspectorAccess = Reflect.For(inspector);
            if (!inspectorAccess.Field("m_BehavioursEditor").TryGet<object>(out var behavioursEditor) ||
                behavioursEditor == null)
                return null;

            var behavioursAccess = Reflect.For(behavioursEditor);
            if (!behavioursAccess.Property("effectiveBehaviours").TryGet<StateMachineBehaviour[]>(out var behaviours) ||
                behaviours == null)
                return null;
            if (!behaviours.OfType<ModularAvatarExtensionsLayerIndexControl>().Any()) return null;

            var behavioursField = behavioursAccess.Field("m_BehavioursEditor");
            var addBehaviourButton = behavioursAccess.Method("AddBehaviourButton");
            var utilityType = ReflectionUtils.FindType(InternalEditorUtilityTypeName);

            var root = new VisualElement
            {
                name = "maex-state-machine-inspector"
            };
            root.AddToClassList("maex-animator-inspector");
            MaexStyles.Apply(root);

            if (inspectorAccess.Method("ShouldShowTransitionEditor").TryInvoke<bool>(out var showTransition) &&
                showTransition &&
                inspectorAccess.Field("m_TransitionEditor").TryGet<object>(out var transitionEditor) &&
                transitionEditor != null)
            {
                var transitionOnGUI = Reflect.For(transitionEditor).Method("OnInspectorGUI");
                if (transitionOnGUI.Exists)
                    root.Add(new IMGUIContainer(() => transitionOnGUI.TryInvoke(out _)));
            }

            var behaviourList = new VisualElement
            {
                name = "maex-behaviours"
            };
            root.Add(behaviourList);

            var addButton = new IMGUIContainer(() =>
            {
                if (addBehaviourButton.Exists) addBehaviourButton.TryInvoke(out _);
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
                if (!behavioursField.TryGet<InspectorEditor[]>(out var editors) || editors == null) return;

                foreach (var editor in editors)
                {
                    if (editor == null) continue;

                    var target = editor.target;
                    var foldout = new Foldout
                    {
                        text = target != null ? ObjectNames.GetInspectorTitle(target) : "(Missing)",
                        value = target == null || IsExpanded(target)
                    };
                    foldout.AddToClassList("maex-animator-behaviour");
                    foldout.contentContainer.AddToClassList("maex-animator-behaviour__content");
                    // The Foldout constructor creates its toggle before the first layout, so the header exists here.
                    foldout.Q<UnityEngine.UIElements.Toggle>()?.AddToClassList("maex-animator-behaviour__header");

                    if (target != null)
                    {
                        var icon = EditorGUIUtility.ObjectContent(target, target.GetType()).image as Texture2D;
                        var input = icon != null
                            ? foldout.Q<VisualElement>(className: "unity-foldout__input")
                            : null;
                        if (icon != null && input != null)
                        {
                            var image = new Image
                            {
                                image = icon,
                                scaleMode = ScaleMode.ScaleToFit
                            };
                            image.style.width = 14f;
                            image.style.height = 14f;
                            image.style.marginLeft = 2f;
                            image.style.marginRight = 5f;
                            image.style.alignSelf = Align.Center;
                            input.Insert(1, image);
                        }

                        var expandedTarget = target;
                        foldout.RegisterValueChangedCallback(evt => SetExpanded(expandedTarget, evt.newValue));
                    }

                    if (target is ModularAvatarExtensionsLayerIndexControl &&
                        editor is LayerIndexControlEditor layerEditor &&
                        layerEditor.CreateEmbeddedInspectorGUI() is { } tree)
                    {
                        foldout.Add(tree);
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
                if (inspector == null) return;
                if (!behavioursAccess.Property("effectiveBehaviours")
                        .TryGet<StateMachineBehaviour[]>(out var current) ||
                    current == null)
                    return;
                if (!behavioursAccess.Method("IsEditorsValid", current).TryInvoke<bool>(out var valid) || valid)
                    return;

                behavioursAccess.Method("BuildEditorList", current).TryInvoke(out _);
                Rebuild();
            }

            bool IsExpanded(Object target)
            {
                if (utilityType == null) return true;
                return Reflect.For(utilityType).Method("GetIsInspectorExpanded", target)
                    .TryInvoke<bool>(out var expanded) && expanded;
            }

            void SetExpanded(Object target, bool expanded)
            {
                if (utilityType == null) return;
                Reflect.For(utilityType).Method("SetIsInspectorExpanded", target, expanded).TryInvoke(out _);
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
    }
}
