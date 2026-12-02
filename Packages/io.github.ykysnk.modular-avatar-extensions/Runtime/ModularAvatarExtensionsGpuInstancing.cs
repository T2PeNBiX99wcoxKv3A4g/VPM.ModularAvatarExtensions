using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     Turns GPU instancing on for every material the avatar uses. One of these anywhere in the avatar is enough: the
    ///     materials are a property of the avatar, not of the object the component sits on.
    ///     <para>
    ///         A material is an asset shared with everything else that uses it, so the build works on copies: the
    ///         material in the project is left as it is. Materials an animation switches to are covered too.
    ///     </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX GPU Instancing")]
    public class ModularAvatarExtensionsGpuInstancing : AvatarMaexComponent
    {
    }
}
