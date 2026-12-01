using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Restores the open/closed state of the collapsible sections of an inspector from the components being edited,
    ///     and stores it back when the user toggles one, so a component keeps its own layout.
    /// </summary>
    internal static class MaexSectionState
    {
        internal static void Bind(VisualElement tree, IEnumerable<AvatarMaexComponent> components)
        {
            var targets = components.ToArray();
            if (targets.Length == 0) return;

            foreach (var section in tree.Query<MaexSection>().ToList())
            {
                var name = section.name;
                if (string.IsNullOrEmpty(name)) continue;

                section.SetExpandedWithoutNotify(targets[0].IsSectionExpanded(name));
                section.expandedChanged += expanded =>
                {
                    foreach (var target in targets)
                        if (target != null)
                            target.SetSectionExpanded(name, expanded);
                };
            }
        }
    }
}
