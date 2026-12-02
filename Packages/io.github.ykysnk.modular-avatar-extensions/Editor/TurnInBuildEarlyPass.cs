using nadena.dev.ndmf;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     Turns the objects of <see cref="ModularAvatarExtensionsTurnOnInBuild" /> and
    ///     <see cref="ModularAvatarExtensionsTurnOffInBuild" /> on or off early in the build, before Modular Avatar
    ///     reads the active states of the avatar. The rest wait for <see cref="TurnInBuildDelayPass" />.
    /// </summary>
    internal class TurnInBuildEarlyPass : MaexPass<TurnInBuildEarlyPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.TurnInBuildEarly";
        public override string DisplayName => "Modular Avatar Extensions Turn In Build Early";

        protected override void Execute(BuildContext ctx) => TurnInBuildRunner.Apply(ctx, true, LogC);
    }
}
