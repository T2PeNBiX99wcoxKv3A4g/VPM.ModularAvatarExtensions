#if MAEX_VRCSDK3_BASE
using UnityEngine;
using VRC.SDK3.Dynamics.Contact.Components;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>A contact sender that is built into a <see cref="VRCContactSender" />.</summary>
    [AddComponentMenu("Modular Avatar EX/MAEX Contact Sender")]
    [DisallowMultipleComponent]
    public class ModularAvatarExtensionsContactSender : ModularAvatarExtensionsContactBase
    {
        /// <summary>The colour the shape is drawn in, which is the yellow VRChat draws a sender in.</summary>
        public Color gizmoColor = Color.yellow;

        public override Color GizmoColor => gizmoColor;
    }
}
#endif