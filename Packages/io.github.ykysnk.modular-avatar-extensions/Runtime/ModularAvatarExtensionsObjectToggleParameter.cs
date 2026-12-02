using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     Gives the parameter of an object toggle's menu item a name of its own, instead of the automatic name Modular
    ///     Avatar derives from the object.
    ///     <para>
    ///         The name is written while the avatar is built, so the menu item keeps its automatic parameter in the
    ///         scene and the toggle previews as usual; the build gets the name written here.
    ///     </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Object Toggle Parameter")]
    [RequireComponent(typeof(ModularAvatarObjectToggle), typeof(ModularAvatarMenuItem))]
    public class ModularAvatarExtensionsObjectToggleParameter : AvatarMaexComponent
    {
        /// <summary>Name the parameter gets. Empty keeps the automatic name.</summary>
        public string parameter = "";

        /// <summary>
        ///     Appends a number to the name when another parameter already has it, so two toggles named the same stay
        ///     separate. Turned off, they share one parameter instead.
        /// </summary>
        public bool renameOnDuplicate = true;
    }
}
