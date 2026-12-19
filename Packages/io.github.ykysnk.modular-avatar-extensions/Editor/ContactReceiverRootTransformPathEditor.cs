#if MAEX_VRCSDK3_BASE
using UnityEditor;
using VRC.SDK3.Dynamics.Contact.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsContactReceiverRootTransformPath))]
    [CanEditMultipleObjects]
    internal class ContactReceiverRootTransformPathEditor :
        RootTransformPathEditorBase<VRCContactReceiver, ModularAvatarExtensionsContactReceiver>
    {
        protected override string ReplaceButtonKey => "label.root_transform_path.replace_with_contact_receiver";
    }
}
#endif
