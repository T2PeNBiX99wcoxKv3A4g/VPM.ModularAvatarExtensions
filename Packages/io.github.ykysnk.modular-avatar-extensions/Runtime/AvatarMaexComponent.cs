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
        // Open/closed state of the inspector sections, as "name:0" or "name:1". A section with no entry keeps the
        // state its uxml asks for, so a section can default to open while the others start closed.
        [SerializeField] private List<string> sectionStates = new();

        public virtual bool DontDestroyOnBuild { get; set; }

        /// <summary>Stored state of the inspector section with this name, or null when it was never toggled.</summary>
        public bool? GetSectionState(string section)
        {
            var prefix = section + ":";
            foreach (var entry in sectionStates ??= new List<string>())
            {
                if (!entry.StartsWith(prefix, System.StringComparison.Ordinal)) continue;
                return entry.Length > prefix.Length && entry[prefix.Length] == '1';
            }

            return null;
        }

        /// <summary>Stores whether the inspector section with this name is open.</summary>
        public void SetSectionState(string section, bool expanded)
        {
            sectionStates ??= new List<string>();

            var prefix = section + ":";
            var value = prefix + (expanded ? "1" : "0");

            for (var i = 0; i < sectionStates.Count; i++)
            {
                if (!sectionStates[i].StartsWith(prefix, System.StringComparison.Ordinal)) continue;
                if (sectionStates[i] == value) return;
                sectionStates[i] = value;
                MarkSectionsDirty();
                return;
            }

            sectionStates.Add(value);
            MarkSectionsDirty();
        }

        private void MarkSectionsDirty()
        {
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