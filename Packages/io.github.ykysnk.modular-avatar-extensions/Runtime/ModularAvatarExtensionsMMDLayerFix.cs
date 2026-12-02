using System.Collections.Generic;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX MMD Layer Fix")]
    public class ModularAvatarExtensionsMmdLayerFix : AvatarMaexComponent
    {
        /// <summary>
        ///     Parameters that tell whether the avatar is in an MMD world. Each one is written to 1 while Modular
        ///     Avatar's MMD control layer runs and falls back to 0 when an MMD world turns that layer off, so a layer
        ///     or a toggle can use it to stay out of the way in MMD. A parameter the FX controller does not have yet
        ///     is added to it.
        /// </summary>
        public List<MmdLayerFixParameter> parameters = new();
    }
}
