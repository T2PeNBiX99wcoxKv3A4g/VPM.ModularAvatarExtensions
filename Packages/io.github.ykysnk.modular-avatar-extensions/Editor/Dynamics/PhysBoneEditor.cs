#if MAEX_VRCSDK3_BASE
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    [CustomEditor(typeof(ModularAvatarExtensionsPhysBone))]
    [CanEditMultipleObjects]
    internal class PhysBoneEditor : MaexEditor
    {
        /// <summary>The VRChat documentation of the component, one anchor per section.</summary>
        private const string Docs = "https://docs.vrchat.com/docs/physbones#";

        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();
            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());
            BindPreview(tree);
            BindEndpointHandle(tree);
            BindNoBonesWarning(tree);
            BindCurves(tree);
            BindHelp(tree);
            BindVersion(tree);
            BindEnums(tree);
            BindPermissions(tree);
            BindAnimated(tree);

            return tree;
        }

        /// <summary>
        ///     The preview only runs on one component, so it is offered while a single one is selected. Stopping and
        ///     applying are only meaningful while it runs, which is what the two buttons follow.
        /// </summary>
        /// <summary>
        ///     Every selected component can be previewed, so a whole set of phys bones of an avatar can be looked at and
        ///     dragged in one go. The buttons follow the selection: stopping stops the ones that run, and applying keeps
        ///     the pose of each of them.
        /// </summary>
        private void BindPreview(VisualElement tree)
        {
            var toggle = tree.Q<Button>("preview");
            var apply = tree.Q<Button>("apply");
            if (toggle == null || apply == null) return;

            var wrappers = targets.OfType<ModularAvatarExtensionsPhysBone>().ToArray();

            toggle.clicked += () =>
            {
                var running = wrappers.Where(PhysBonePreview.IsRunning).ToArray();

                if (running.Length > 0)
                    foreach (var wrapper in running)
                        PhysBonePreview.Stop(wrapper);
                else
                    foreach (var wrapper in wrappers)
                        PhysBonePreview.Start(wrapper);
            };

            apply.clicked += () =>
            {
                foreach (var wrapper in wrappers.Where(PhysBonePreview.IsRunning).ToArray())
                    PhysBonePreview.Apply(wrapper);
            };

            void Refresh()
            {
                var anyRunning = wrappers.Any(PhysBonePreview.IsRunning);

                toggle.SetEnabled(wrappers.Length > 0);
                toggle.text = (anyRunning ? "label.phys_bone.preview_stop" : "label.phys_bone.preview_start").S();
                apply.SetEnabled(anyRunning);
            }

            PhysBonePreview.StateChanged += Refresh;
            tree.RegisterCallback<DetachFromPanelEvent>(_ => PhysBonePreview.StateChanged -= Refresh);
            Refresh();
        }

        /// <summary>
        ///     Toggles the scene view move handles for the endpoint offset. They stay off by default, so an inspector
        ///     without the button pressed shows no handle over the bone chain.
        /// </summary>
        private void BindEndpointHandle(VisualElement tree)
        {
            var field = tree.Q<Vector3Field>("endpointPosition");
            var button = tree.Q<Button>("endpointPositionHandle");
            var property = serializedObject.FindProperty("showEndpointPositionHandle");
            if (field == null || button == null || property == null) return;

            field.style.flexGrow = 1;
            field.style.flexShrink = 1;
            field.style.minWidth = 0;

            void Refresh() => button.EnableInClassList("maex-field-toggle--active", property.boolValue);

            button.clicked += () =>
            {
                property.boolValue = !property.boolValue;
                serializedObject.ApplyModifiedProperties();
                Refresh();
                SceneView.RepaintAll();
            };

            tree.TrackPropertyValue(property, _ =>
            {
                Refresh();
                SceneView.RepaintAll();
            });
            Refresh();
        }

        /// <summary>
        ///     VRChat's phys bone has nothing to simulate when its root has no child transforms and no endpoint position,
        ///     so it neither moves nor draws any gizmos. The warning follows the root reference, the endpoint position and
        ///     hierarchy changes, since any of them can give the chain a bone or take it away.
        /// </summary>
        private void BindNoBonesWarning(VisualElement tree)
        {
            var warning = tree.Q<HelpBox>("noBonesWarning");
            var rootProperty = serializedObject.FindProperty("rootTransform");
            var endpointProperty = serializedObject.FindProperty("endpointPosition");
            if (warning == null || rootProperty == null || endpointProperty == null) return;

            var wrappers = targets.OfType<ModularAvatarExtensionsPhysBone>().ToArray();

            void Refresh() => MaexVisibility.Show(warning, wrappers.Any(HasNoBones));

            var referencePath = rootProperty.FindPropertyRelative("referencePath");
            var targetObject = rootProperty.FindPropertyRelative("targetObject");
            if (referencePath != null) tree.TrackPropertyValue(referencePath, _ => Refresh());
            if (targetObject != null) tree.TrackPropertyValue(targetObject, _ => Refresh());
            tree.TrackPropertyValue(endpointProperty, _ => Refresh());
            foreach (var axis in new[] { "x", "y", "z" })
            {
                var axisProperty = endpointProperty.FindPropertyRelative(axis);
                if (axisProperty != null) tree.TrackPropertyValue(axisProperty, _ => Refresh());
            }

            tree.RegisterCallback<AttachToPanelEvent>(_ => EditorApplication.hierarchyChanged += Refresh);
            tree.RegisterCallback<DetachFromPanelEvent>(_ => EditorApplication.hierarchyChanged -= Refresh);
            Refresh();
        }

        /// <summary>
        ///     Whether the computed bone chain has no length: no child transform below the root it builds from and no
        ///     endpoint offset. The root falls back to this component's transform, as the conversion does at build.
        /// </summary>
        private static bool HasNoBones(ModularAvatarExtensionsPhysBone wrapper)
        {
            if (wrapper.endpointPosition != Vector3.zero) return false;

            var root = DynamicsChain.Root(wrapper.rootTransform, wrapper) ?? wrapper.transform;
            return root != null && root.childCount == 0;
        }

        /// <summary>
        ///     Gives a value a curve the way the VRChat inspector does: the value keeps its row and gets a button that
        ///     adds or removes the curve, and the curve itself is edited in the rows below it. The curve scales the
        ///     value along the chain, which is why a hair is thinner at the root and at the tip.
        /// </summary>
        private void BindCurves(VisualElement tree)
        {
            BindCurve(tree, "pull", "pullCurve");
            BindCurve(tree, "spring", "springCurve");
            BindCurve(tree, "stiffness", "stiffnessCurve");
            BindCurve(tree, "gravity", "gravityCurve");
            BindCurve(tree, "gravityFalloff", "gravityFalloffCurve");
            BindCurve(tree, "immobile", "immobileCurve");
            BindCurve(tree, "radius", "radiusCurve");
            BindCurve(tree, "maxAngleX", "maxAngleXCurve");
            BindCurve(tree, "maxAngleZ", "maxAngleZCurve");
            BindCurve(tree, "limitRotation", "limitRotationXCurve", "limitRotationYCurve", "limitRotationZCurve");
            BindCurve(tree, "maxStretch", "maxStretchCurve");
            BindCurve(tree, "maxSquish", "maxSquishCurve");
            BindCurve(tree, "stretchMotion", "stretchMotionCurve");
        }

        private void BindCurve(VisualElement tree, string control, params string[] curves)
        {
            var field = tree.Q(control);
            if (field?.parent == null) return;

            var parent = field.parent;
            var index = parent.IndexOf(field);

            // The value keeps its place, the button sits next to it and the curves go under both.
            var row = new VisualElement();
            row.AddToClassList("maex-curve-row");
            parent.Insert(index, row);
            parent.Remove(field);

            field.style.flexGrow = 1;
            field.style.flexShrink = 1;
            field.style.minWidth = 0;
            row.Add(field);

            var toggle = new Button { text = "C" };
            toggle.AddToClassList("maex-curve-toggle");
            row.Add(toggle);

            var curvesElement = new VisualElement();
            curvesElement.AddToClassList("maex-curve-fields");
            parent.Insert(index + 1, curvesElement);

            for (var i = 0; i < curves.Length; i++)
            {
                var curve = new CurveField
                {
                    label = curves.Length == 3 ? "XYZ"[i].ToString() : "",
                    bindingPath = curves[i]
                };
                curve.AddToClassList("maex-curve-field");
                curvesElement.Add(curve);
            }

            void Refresh()
            {
                var any = curves.Any(HasCurve);

                toggle.text = any ? "X" : "C";
                curvesElement.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            }

            toggle.clicked += () =>
            {
                var add = !curves.Any(HasCurve);

                foreach (var curve in curves) SetCurve(curve, add);
                foreach (var curve in curvesElement.Children().OfType<CurveField>()) curve.Bind(serializedObject);

                Refresh();
            };

            Refresh();
        }

        private bool HasCurve(string property)
        {
            var curve = serializedObject.FindProperty(property)?.animationCurveValue;
            return curve != null && curve.length > 0;
        }

        /// <summary>
        ///     Names the values of the dropdowns in the language of the editor instead of the names of the type, the way
        ///     the labels of the fields already are. The content types are a set of flags, so they get the states they can
        ///     be in rather than a dropdown per bit.
        /// </summary>
        private void BindEnums(VisualElement tree)
        {
            BindEnum(tree, "integrationType", "IntegrationType");
            BindEnum(tree, "multiChildType", "MultiChildType");
            BindEnum(tree, "immobileType", "ImmobileType");
            BindEnum(tree, "limitType", "LimitType");
            BindEnum(tree, "allowCollision", "AdvancedBool");
            BindEnum(tree, "allowGrabbing", "AdvancedBool");
            BindEnum(tree, "allowPosing", "AdvancedBool");

            BindContentTypes(tree, "collisionFilter.contentTypes");
            BindContentTypes(tree, "grabFilter.contentTypes");
            BindContentTypes(tree, "poseFilter.contentTypes");
        }

        /// <summary>
        ///     The permissions: a filter only says something while its permission is set to Other, and the content types
        ///     of the collision filter decide whether the two flags are offered at all, since only an avatar has a self
        ///     to tell from the others.
        /// </summary>
        private void BindPermissions(VisualElement tree)
        {
            BindPermission(tree, "allowGrabbing", "grabFilter", false);
            BindPermission(tree, "allowPosing", "poseFilter", false);
            BindPermission(tree, "allowCollision", "collisionFilter", true);
        }

        private void BindPermission(VisualElement tree, string permission, string filter, bool contentTypes)
        {
            var permissionProperty = serializedObject.FindProperty(permission);
            var filterElement = tree.Q<VisualElement>(filter);
            if (permissionProperty == null || filterElement == null) return;

            var contentTypesProperty = contentTypes ? serializedObject.FindProperty(filter + ".contentTypes") : null;
            var allowSelf = tree.Q<VisualElement>(filter + ".allowSelf");
            var allowOthers = tree.Q<VisualElement>(filter + ".allowOthers");

            void Refresh()
            {
                var other = permissionProperty.enumValueIndex == (int)VRCPhysBoneBase.AdvancedBool.Other;
                MaexVisibility.Show(filterElement, other);

                var avatar = contentTypesProperty == null ||
                             (contentTypesProperty.intValue & (int)DynamicsUsageFlags.Avatar) != 0;
                MaexVisibility.Show(allowSelf, other && avatar);
                MaexVisibility.Show(allowOthers, other && avatar);
            }

            tree.TrackPropertyValue(permissionProperty, _ => Refresh());
            if (contentTypesProperty != null) tree.TrackPropertyValue(contentTypesProperty, _ => Refresh());
            Refresh();
        }

        /// <summary>
        ///     The note VRChat puts under Is Animated while it is on: a bone whose transforms something animates has to
        ///     be followed every frame, which costs more than leaving it off.
        /// </summary>
        private void BindAnimated(VisualElement tree)
        {
            var animated = serializedObject.FindProperty("isAnimated");
            var hint = tree.Q<HelpBox>("isAnimatedHint");
            if (animated == null || hint == null) return;

            void Refresh() => MaexVisibility.Show(hint, animated.boolValue);

            tree.TrackPropertyValue(animated, _ => Refresh());
            Refresh();
        }

        private void BindEnum(VisualElement tree, string control, string enumName)
        {
            var field = tree.Q<PropertyField>(control);
            var property = serializedObject.FindProperty(control);
            if (field?.parent == null || property == null || property.propertyType != SerializedPropertyType.Enum)
                return;

            var choices = property.enumNames.Select(member => ("enum." + enumName + "." + member).S()).ToList();
            if (choices.Count == 0) return;

            var popup = new PopupField<string>(field.label, choices,
                Mathf.Clamp(property.enumValueIndex, 0, choices.Count - 1))
            {
                name = control
            };

            Replace(field, popup);

            popup.RegisterValueChangedCallback(evt =>
            {
                var picked = choices.IndexOf(evt.newValue);
                if (picked < 0) return;

                property.enumValueIndex = picked;
                serializedObject.ApplyModifiedProperties();
            });

            popup.TrackPropertyValue(property, changed =>
                popup.SetValueWithoutNotify(choices[Mathf.Clamp(changed.enumValueIndex, 0, choices.Count - 1)]));
        }

        /// <summary>
        ///     The content types are a set of flags. Its four values are offered as the states the set can be in, which
        ///     reads better than a checkbox menu and still lets the inspector name them in its own language.
        /// </summary>
        private void BindContentTypes(VisualElement tree, string control)
        {
            var field = tree.Q<PropertyField>(control);
            var property = serializedObject.FindProperty(control);
            if (field?.parent == null || property == null) return;

            var values = new System.Collections.Generic.List<int>
            {
                (int)DynamicsUsageFlags.Nothing,
                (int)DynamicsUsageFlags.Avatar,
                (int)DynamicsUsageFlags.World,
                (int)(DynamicsUsageFlags.Avatar | DynamicsUsageFlags.World),
                (int)DynamicsUsageFlags.Everything
            };

            var choices = new System.Collections.Generic.List<string>
            {
                "enum.DynamicsUsageFlags.Nothing".S(),
                "enum.DynamicsUsageFlags.Avatar".S(),
                "enum.DynamicsUsageFlags.World".S(),
                "enum.DynamicsUsageFlags.AvatarWorld".S(),
                "enum.DynamicsUsageFlags.Everything".S()
            };

            var current = values.IndexOf(property.intValue);

            // A value that is not one of the states is kept as it is, so editing the field never drops a bit silently.
            if (current < 0)
            {
                values.Add(property.intValue);
                choices.Add("enum.DynamicsUsageFlags.Other".S());
                current = values.Count - 1;
            }

            var popup = new PopupField<string>(field.label, choices, current)
            {
                name = control
            };

            Replace(field, popup);

            popup.RegisterValueChangedCallback(evt =>
            {
                var picked = choices.IndexOf(evt.newValue);
                if (picked < 0) return;

                property.intValue = values[picked];
                serializedObject.ApplyModifiedProperties();
            });

            popup.TrackPropertyValue(property, changed =>
            {
                var picked = values.IndexOf(changed.intValue);
                if (picked >= 0) popup.SetValueWithoutNotify(choices[picked]);
            });
        }

        /// <summary>Puts <paramref name="replacement" /> where <paramref name="field" /> was, keeping its place in a section.</summary>
        private static void Replace(VisualElement field, VisualElement replacement)
        {
            var parent = field.parent;
            if (parent == null) return;

            parent.Insert(parent.IndexOf(field), replacement);
            parent.Remove(field);
        }

        /// <summary>
        ///     Adds the question mark the VRChat inspector has in every section title, which opens the documentation of
        ///     that section.
        /// </summary>
        private static void BindHelp(VisualElement tree)
        {
            Help(tree.Q<MaexSection>("transforms"), "transforms");
            Help(tree.Q<MaexSection>("forces"), "forces");
            Help(tree.Q<MaexSection>("limits"), "limits");
            Help(tree.Q<MaexSection>("collision"), "collision");
            Help(tree.Q<MaexSection>("stretch"), "stretch--squish");
            Help(tree.Q<MaexSection>("grabPose"), "grab--pose");
            Help(tree.Q<MaexSection>("options"), "options");
        }

        private static void Help(MaexSection? section, string tag)
        {
            var header = section?.Q("header");
            var title = header?.Q("title");
            if (header == null || title == null) return;

            title.style.flexGrow = 1;
            header.Add(HelpButton(tag));
        }

        private static Button HelpButton(string tag)
        {
            var button = new Button
            {
                text = "?",
                tooltip = "label.phys_bone.help".S()
            };

            button.AddToClassList("maex-help-button");
            button.clicked += () => Application.OpenURL(Docs + tag);

            // The header of a section opens it on a pointer down, and the button must not do that.
            button.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());

            return button;
        }

        /// <summary>
        ///     The version of the component the wrapper turns into. The algorithms behind them differ, so changing it is
        ///     worth a word, and the question mark next to it opens the part of the documentation that explains it.
        /// </summary>
        private void BindVersion(VisualElement tree)
        {
            var row = tree.Q("versionRow");
            var field = row?.Q<PropertyField>("version");
            var property = serializedObject.FindProperty("version");
            if (row == null || field == null || property == null) return;

            field.style.flexGrow = 1;
            row.Add(HelpButton("versions"));

            field.TrackPropertyValue(property, _ => EditorUtils.DisplayDialog(
                "dialog.phys_bone.version.title".S(),
                "dialog.phys_bone.version.message".S(),
                "dialog.phys_bone.version.open".S(),
                "dialog.phys_bone.version.continue".S(),
                () => Application.OpenURL(Docs + "versions")));
        }

        /// <summary>
        ///     Adds a curve that leaves the value as it is, which is what the C button of the VRChat inspector does, or
        ///     takes it away again, where an empty curve means the value is used as it is.
        /// </summary>
        private void SetCurve(string property, bool add)
        {
            var curve = serializedObject.FindProperty(property);
            if (curve == null) return;

            curve.animationCurveValue = add
                ? new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 1f))
                : new AnimationCurve();

            serializedObject.ApplyModifiedProperties();
        }
    }
}
#endif
