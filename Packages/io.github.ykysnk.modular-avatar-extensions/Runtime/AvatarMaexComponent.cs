using System.Collections.Generic;
using JetBrains.Annotations;
using nadena.dev.ndmf;
using nadena.dev.ndmf.runtime;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [PublicAPI]
    [DefaultExecutionOrder(-9999)]
    public abstract class AvatarMaexComponent : MonoBehaviour, INDMFEditorOnly
    {
        // Inspector sections the user left open, by the name the section has in the uxml. Kept on the component so each
        // one remembers its own layout instead of sharing one setting for the whole window.
        [SerializeField] private List<string> expandedSections = new();

        public virtual bool DontDestroyOnBuild { get; set; }

        /// <summary>Whether the inspector section with this name was left open by the user.</summary>
        public bool IsSectionExpanded(string section) =>
            expandedSections != null && expandedSections.Contains(section);

        /// <summary>Stores whether the inspector section with this name is open.</summary>
        public void SetSectionExpanded(string section, bool expanded)
        {
            expandedSections ??= new List<string>();

            if (expanded == expandedSections.Contains(section)) return;
            if (expanded)
                expandedSections.Add(section);
            else
                expandedSections.Remove(section);

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        protected virtual void OnDestroy()
        {
        }

        protected virtual void OnValidate()
        {
            if (RuntimeUtil.IsPlaying) return;
            OnChange();
        }

        protected virtual void OnChange()
        {
        }
    }
}