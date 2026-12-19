#if MAEX_VRCSDK3_BASE
using UnityEditor;
using VRC.SDK3.Dynamics.Contact.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsContactSenderRootTransformPath))]
    [CanEditMultipleObjects]
    internal class ContactSenderRootTransformPathEditor :
        RootTransformPathEditorBase<VRCContactSender, ModularAvatarExtensionsContactSender>
    {
        protected override string ReplaceButtonKey => "label.root_transform_path.replace_with_contact_sender";
    }
}
#endif
