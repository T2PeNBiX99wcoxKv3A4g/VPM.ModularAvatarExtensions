using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements
{
    /// <summary>
    ///     Collapsible section of an inspector. Unlike Unity's <see cref="Foldout" /> it draws its own header row, so the
    ///     arrow and the title stay inside the panel instead of hanging over its edge.
    /// </summary>
    public class MaexSection : VisualElement
    {
        private const string ExpandedChevron = "▼";
        private const string CollapsedChevron = "▶";

        private readonly Label _chevron;
        private readonly VisualElement _content;
        private readonly Label _title;
        private bool _expanded;

        /// <summary>Raised when the user opens or closes the section, not when the state is restored.</summary>
        public Action<bool>? expandedChanged;

        public MaexSection()
        {
            AddToClassList("maex-fold");

            var header = new VisualElement
            {
                name = "header"
            };
            header.AddToClassList("maex-fold__header");

            _chevron = new(CollapsedChevron)
            {
                name = "chevron"
            };
            _chevron.AddToClassList("maex-fold__chevron");

            _title = new()
            {
                name = "title"
            };
            _title.AddToClassList("maex-fold__title");

            header.Add(_chevron);
            header.Add(_title);
            header.RegisterCallback<PointerDownEvent>(_ => expanded = !expanded);
            header.RegisterCallback<PointerEnterEvent>(_ => header.AddToClassList("maex-fold__header--hover"));
            header.RegisterCallback<PointerLeaveEvent>(_ => header.RemoveFromClassList("maex-fold__header--hover"));

            _content = new()
            {
                name = "content"
            };
            _content.AddToClassList("maex-fold__content");

            // hierarchy, not Add: Add would put the header and the content into the content container.
            hierarchy.Add(header);
            hierarchy.Add(_content);

            SetExpanded(false);
        }

        public override VisualElement contentContainer => _content;

        /// <summary>Title shown in the header. It holds the localization key until the inspector is localized.</summary>
        public string text
        {
            get => _title.text;
            set => _title.text = value;
        }

        public bool expanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value) return;
                SetExpanded(value);
                expandedChanged?.Invoke(value);
            }
        }

        /// <summary>Sets the state without raising <see cref="expandedChanged" />, for restoring a saved state.</summary>
        public void SetExpandedWithoutNotify(bool value) => SetExpanded(value);

        private void SetExpanded(bool value)
        {
            _expanded = value;
            _content.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            _chevron.text = value ? ExpandedChevron : CollapsedChevron;
        }

        public new class UxmlFactory : UxmlFactory<MaexSection, UxmlTraits>
        {
        }

        public new class UxmlTraits : VisualElement.UxmlTraits
        {
            private readonly UxmlBoolAttributeDescription _expanded = new()
            {
                name = "expanded",
                defaultValue = false
            };

            private readonly UxmlStringAttributeDescription _text = new()
            {
                name = "text"
            };

            public override IEnumerable<UxmlChildElementDescription> uxmlChildElementsDescription
            {
                get { yield return new(typeof(VisualElement)); }
            }

            public override void Init(VisualElement ve, IUxmlAttributes bag, CreationContext cc)
            {
                base.Init(ve, bag, cc);

                var section = (MaexSection)ve;
                section.text = _text.GetValueFromBag(bag, cc);
                section.SetExpandedWithoutNotify(_expanded.GetValueFromBag(bag, cc));
            }
        }
    }
}