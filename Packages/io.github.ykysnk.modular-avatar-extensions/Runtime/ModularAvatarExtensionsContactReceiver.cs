#if MAEX_VRCSDK3_BASE
using UnityEngine;
using VRC.Dynamics;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>A contact receiver that is built into a <see cref="VRC.SDK3.Dynamics.Contact.Components.VRCContactReceiver" />.</summary>
    [AddComponentMenu("Modular Avatar EX/MAEX Contact Receiver")]
    [DisallowMultipleComponent]
    public class ModularAvatarExtensionsContactReceiver : ModularAvatarExtensionsContactBase
    {
        public bool allowSelf = true;
        public bool allowOthers = true;

        public ContactReceiver.ReceiverType receiverType = ContactReceiver.ReceiverType.Constant;
        public string parameter = "";
        public float minVelocity = 0.05f;
        public bool useFaceProximity;
        public ContactReceiver.AdvancedParameter advancedParameters;
    }
}
#endif