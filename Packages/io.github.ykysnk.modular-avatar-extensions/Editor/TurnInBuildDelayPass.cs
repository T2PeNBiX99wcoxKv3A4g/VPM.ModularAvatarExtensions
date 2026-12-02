using nadena.dev.ndmf;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     Turns the objects of <see cref="ModularAvatarExtensionsTurnOnInBuild" /> and
    ///     <see cref="ModularAvatarExtensionsTurnOffInBuild" /> on or off after Modular Avatar has run, for the
    ///     components that are not marked as early.
    /// </summary>
    internal class TurnInBuildDelayPass : MaexPass<TurnInBuildDelayPass>
    {
        public override string QualifiedName => "io.github.ykysnk.ModularAvatarExtensions.TurnInBuildDelay";
        public override string DisplayName => "Modular Avatar Extensions Turn In Build Delay";

        protected override void Execute(BuildContext ctx) => TurnInBuildRunner.Apply(ctx, false, LogC);
    }
}
