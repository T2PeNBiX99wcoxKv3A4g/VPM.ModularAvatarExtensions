using System;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Shared notice card for deprecated MAEX components. It provides the localized title, message and an action
    ///     row, so every deprecated inspector presents the deprecation the same way. Labels, messages and action text
    ///     are localization keys and are translated by the surrounding <c>UILocalize()</c> call of the inspector tree.
    /// </summary>
    internal sealed class MaexDeprecationNotice : VisualElement
    {
        internal const string TitleKey = "label.deprecated_component.title";

        private readonly VisualElement _actions;

        internal MaexDeprecationNotice(string messageKey, string? titleKey = null)
        {
            AddToClassList("maex-deprecation");

            var title = new Label(titleKey ?? TitleKey)
            {
                name = "maex-deprecation-title"
            };
            title.AddToClassList("maex-deprecation__title");
            Add(title);

            var message = new Label(messageKey)
            {
                name = "maex-deprecation-message"
            };
            message.AddToClassList("maex-deprecation__message");
            Add(message);

            _actions = new VisualElement
            {
                name = "maex-deprecation-actions"
            };
            _actions.AddToClassList("maex-deprecation__actions");
            Add(_actions);
        }

        /// <summary>
        ///     Adds a primary action button under the deprecation message. Its text is a localization key; the matching
        ///     tooltip is read from the <c>:tooltip</c> entry of the same key.
        /// </summary>
        internal Button AddAction(string labelKey, Action clicked)
        {
            var button = new Button(clicked)
            {
                text = labelKey
            };
            button.AddToClassList("maex-button--primary");
            button.AddToClassList("maex-deprecation__action");
            _actions.Add(button);
            return button;
        }
    }
}
