using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.Dynamics;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [PublicAPI]
    internal abstract class RootTransformPathEditorBase<TComponent, TWrapper> : MaexEditor
        where TComponent : Component
        where TWrapper : AvatarMaexComponent
    {
        [SerializeField] protected VisualTreeAsset? uxml;

        protected abstract string ReplaceButtonKey { get; }

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var container = new VisualElement();

            var notice = new MaexDeprecationNotice(DynamicsPathMigration.DeprecatedMessageKey);
            var replaceButton = notice.AddAction(ReplaceButtonKey, ReplaceSelected);
            container.Add(notice);

            // UILocalize runs after this tree is returned and would put the normal tooltip back, so refresh once the
            // first pass has finished and again whenever the language changes.
            replaceButton.schedule.Execute(() => UpdateReplaceButton(replaceButton));
            ReplaceButtonKey.Register((_, _) => UpdateReplaceButton(replaceButton), replaceButton);
            DynamicsPathMigration.AlreadyHasWrapperKey.Register((_, _) => UpdateReplaceButton(replaceButton),
                replaceButton);
            DynamicsPathMigration.NotUnderAvatarKey.Register((_, _) => UpdateReplaceButton(replaceButton),
                replaceButton);
            DynamicsPathMigration.CannotConvertKey.Register((_, _) => UpdateReplaceButton(replaceButton),
                replaceButton);

            var tree = uxml!.CloneTree();
            var componentField = tree.Q<ValidatedObjectField>("component");
            componentField.schedule.Execute(SetDisplay).Every(100);
            SetDisplay();
            container.Add(tree);
            return container;

            void SetDisplay()
            {
                if (target == null || target is not RootTransformPathBase<TComponent> rootTransformPathBase) return;
                componentField.AutoHideIfSameGameObject(rootTransformPathBase.gameObject);
            }
        }

        private void UpdateReplaceButton(Button button)
        {
            var components = targets.OfType<RootTransformPathBase<TComponent>>().ToArray();
            string? errorKey = null;
            if (components.Length == 0)
                errorKey = DynamicsPathMigration.CannotConvertKey;
            else
                foreach (var component in components)
                {
                    errorKey = DynamicsPathMigration.GetBlockingErrorKey<TComponent, TWrapper>(component);
                    if (errorKey != null) break;
                }

            var canReplace = components.Length > 0 && errorKey == null;
            button.SetEnabled(canReplace);
            button.tooltip = (canReplace ? ReplaceButtonKey + ":tooltip" : errorKey!).S();
        }

        private void ReplaceSelected()
        {
            var components = targets.OfType<RootTransformPathBase<TComponent>>()
                .Where(component => component != null)
                .ToArray();
            if (components.Length == 0) return;

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Replace Root Transform Path");

            foreach (var component in components)
                DynamicsPathMigration.Replace<TComponent, TWrapper>(component);

            Undo.CollapseUndoOperations(group);
        }
    }
}
