#if MAEX_VRCSDK3_BASE
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics
{
    [CustomEditor(typeof(ModularAvatarExtensionsPhysBone))]
    [CanEditMultipleObjects]
    internal class PhysBoneEditor : MaexEditor
    {
        [SerializeField] private VisualTreeAsset? uxml;

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();
            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());
            BindPreview(tree);
            BindCurves(tree);

            return tree;
        }

        /// <summary>
        ///     The preview only runs on one component, so it is offered while a single one is selected. Stopping and
        ///     applying are only meaningful while it runs, which is what the two buttons follow.
        /// </summary>
        private void BindPreview(VisualElement tree)
        {
            var toggle = tree.Q<Button>("preview");
            var apply = tree.Q<Button>("apply");
            if (toggle == null || apply == null) return;

            var wrapper = targets.Length == 1 ? target as ModularAvatarExtensionsPhysBone : null;

            toggle.clicked += () =>
            {
                if (wrapper != null) PhysBonePreview.Toggle(wrapper);
            };

            apply.clicked += () =>
            {
                if (wrapper != null) PhysBonePreview.Apply(wrapper);
            };

            void Refresh()
            {
                var running = wrapper != null && PhysBonePreview.IsRunning(wrapper);

                toggle.SetEnabled(wrapper != null);
                toggle.text = (running ? "label.phys_bone.preview_stop" : "label.phys_bone.preview_start").S();
                apply.SetEnabled(running);
            }

            PhysBonePreview.StateChanged += Refresh;
            tree.RegisterCallback<DetachFromPanelEvent>(_ => PhysBonePreview.StateChanged -= Refresh);
            Refresh();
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
