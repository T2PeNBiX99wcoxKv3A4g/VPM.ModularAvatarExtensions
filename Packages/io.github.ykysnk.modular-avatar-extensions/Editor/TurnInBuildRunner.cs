using System;
using System.Linq;
using nadena.dev.ndmf;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     The work both turn-in-build passes do. They differ only in which components they take: the ones marked as
    ///     early, or the rest.
    /// </summary>
    internal static class TurnInBuildRunner
    {
        internal static void Apply(BuildContext context, bool early, Action<string> log)
        {
            // Turning the off components first keeps what an object carrying both of them did back when they were
            // separate passes: the object ends up active.
            var components = context.AvatarRootObject.GetComponentsInChildren<TurnInBuild>(true)
                .Where(component => component && component.IsEarly == early)
                .OrderBy(component => component is ModularAvatarExtensionsTurnOnInBuild ? 1 : 0)
                .ToArray();

            log($"Find {components.Length} turn in build ({(early ? "early" : "delay")})");

            foreach (var component in components)
                using (ErrorReport.WithContextObject(component))
                    try
                    {
                        var gameObject = component.gameObject;
                        var turnOn = component is ModularAvatarExtensionsTurnOnInBuild;

                        if (gameObject.activeSelf == turnOn)
                        {
                            log(turnOn ? "Game Object already is active" : "Game Object already is inactive");
                            continue;
                        }

                        gameObject.SetActive(turnOn);
                        log(turnOn ? "Game Object is now active" : "Game Object is now inactive");
                    }
                    catch (Exception e)
                    {
                        ErrorReport.ReportException(e);
                        throw;
                    }
        }
    }
}
