using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>Shows and hides the fields that only say something in one configuration.</summary>
    internal static class MaexVisibility
    {
        internal static void Show(VisualElement? element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
