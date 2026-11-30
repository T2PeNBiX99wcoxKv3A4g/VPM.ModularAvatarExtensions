using io.github.ykysnk.utils.Extensions;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [ExecuteInEditMode]
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Icon Generator Target")]
    public class ModularAvatarExtensionsIconGeneratorTarget : AvatarMaexComponent
    {
        [SerializeField] internal ModularAvatarMenuItem? modularAvatarMenuItem;
        [SerializeField] internal ModularAvatarExtensionsIconGeneratorBase? iconGenerator;

        private void OnEnable() => IconGeneratorEditorBridge.RaiseEnabled(this);

        private void OnDisable() => IconGeneratorEditorBridge.RaiseDisabled(this);

        protected override void OnChange()
        {
            if (!gameObject.activeSelf || !gameObject.IsSceneObject()) return;
            modularAvatarMenuItem = GetComponent<ModularAvatarMenuItem>();
            IconGeneratorEditorBridge.RaiseChanged(this);
        }
    }
}
