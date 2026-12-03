using io.github.ykysnk.Localization.Editor;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     The question mark VRChat puts in the title of a section, which opens the documentation of that section. It
    ///     has to swallow the pointer down the header reacts to, or opening the documentation would also close the
    ///     section.
    /// </summary>
    internal static class MaexHelpButton
    {
        internal static Button Create(string url)
        {
            var button = new Button(() => Application.OpenURL(url))
            {
                text = "?",
                tooltip = "label.phys_bone.help".S()
            };

            button.AddToClassList("maex-help-button");
            button.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());

            return button;
        }

        /// <summary>Puts the question mark at the end of the header of a section.</summary>
        internal static void AddTo(MaexSection? section, string url)
        {
            var header = section?.Q("header");
            var title = header?.Q("title");
            if (header == null || title == null) return;

            title.style.flexGrow = 1;
            header.Add(Create(url));
        }
    }
}
