#if MAEX_VRCSDK3_AVATARS
using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf;
using VRC.SDK3.Avatars.Components;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     Writes the parameter name an object toggle's menu item should use.
    ///     <para>
    ///         Modular Avatar gives a menu item that has a reactive component an automatic parameter, named after the
    ///         object and hashed. Writing the name onto the menu item before Modular Avatar assigns parameters makes the
    ///         menu, the expression parameters and the layers the toggle generates all use it, without the menu item
    ///         having to carry a hand-written parameter in the scene.
    ///     </para>
    /// </summary>
    [RunsOnPlatforms(WellKnownPlatforms.VRChatAvatar30)]
    internal class ObjectToggleParameterPass : MaexPass<ObjectToggleParameterPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.ObjectToggleParameter";
        public override string DisplayName => "Modular Avatar Extensions Object Toggle Parameter";

        protected override void Execute(BuildContext ctx)
        {
            var components = ctx.AvatarRootObject
                .GetComponentsInChildren<ModularAvatarExtensionsObjectToggleParameter>(true)
                .Where(component => component && !string.IsNullOrWhiteSpace(component.parameter))
                .ToArray();

            if (components.Length == 0) return;

            var used = CollectUsedNames(ctx, components);

            foreach (var component in components)
            {
                var menu = component.GetComponent<ModularAvatarMenuItem>();
                if (menu == null) continue;

                var name = component.parameter.Trim();
                var final = name;

                if (component.renameOnDuplicate)
                {
                    var suffix = 2;
                    while (used.Contains(final)) final = $"{name}_{suffix++}";
                }

                if (final != name)
                    using (ErrorReport.WithContextObject(component))
                        LogSimple("Parameter name is taken", $"'{name}' is already used, so this toggle uses '{final}'.");

                menu.PortableControl.Parameter = final;
                used.Add(final);
            }
        }

        /// <summary>
        ///     The parameter names the avatar already has, leaving out the menu items this pass renames: a toggle does
        ///     not collide with the automatic name it currently carries.
        /// </summary>
        private static HashSet<string> CollectUsedNames(BuildContext ctx,
            ModularAvatarExtensionsObjectToggleParameter[] components)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);

            var descriptor = ctx.AvatarRootObject.GetComponent<VRCAvatarDescriptor>();
            var declared = descriptor == null ? null : descriptor.expressionParameters;
            if (declared?.parameters != null)
                foreach (var parameter in declared.parameters)
                    used.Add(parameter.name);

            foreach (var parameters in ctx.AvatarRootObject.GetComponentsInChildren<ModularAvatarParameters>(true))
                foreach (var config in parameters.parameters)
                    if (!string.IsNullOrEmpty(config.nameOrPrefix))
                        used.Add(config.nameOrPrefix);

            var renamed = components
                .Select(component => component.GetComponent<ModularAvatarMenuItem>())
                .Where(menu => menu != null)
                .ToHashSet();

            foreach (var menu in ctx.AvatarRootObject.GetComponentsInChildren<ModularAvatarMenuItem>(true))
            {
                if (renamed.Contains(menu)) continue;

                var name = menu.PortableControl?.Parameter;
                if (!string.IsNullOrWhiteSpace(name)) used.Add(name);
            }

            return used;
        }
    }
}
#endif
