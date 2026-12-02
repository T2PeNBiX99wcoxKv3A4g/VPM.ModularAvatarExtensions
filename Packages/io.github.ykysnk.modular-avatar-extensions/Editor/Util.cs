using System;
using System.Linq;
using io.github.ykysnk.utils;
using io.github.ykysnk.utils.NonUdon.Reflection;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [InitializeOnLoad]
    internal static class Util
    {
        internal const string SystemName = "Modular Avatar EX";
        internal const int ToolsMenuItemPriority = 101;
        internal const int GameObjectMenuPriority = -999;

        static Util() => EditorApplication.update += TryRun;

        private static void TryRun()
        {
            try
            {
                DisableMaexGizmoIcons();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                EditorApplication.update -= TryRun;
            }
        }

        // Refs: nadena.dev.modular_avatar.core.editor.Util:DisableMAGizmoIcons
        private static void DisableMaexGizmoIcons()
        {
            if (SessionState.GetBool("MAEXIconsDisabled", false))
                return;

            var annotationUtility = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AnnotationUtility");
            if (annotationUtility == null) return;

            if (!Reflect.For(annotationUtility).Method("GetAnnotations").TryInvoke<Array>(out var annotations) ||
                annotations == null) return;

            var hasTurnOffInBuild = annotations.Cast<object>().Any(annotation =>
            {
                var access = Reflect.For(annotation);
                return access.Field("classID").Get<int>() == 114 &&
                       access.Field("scriptClass").Get<string>() == nameof(ModularAvatarExtensionsTurnOffInBuild);
            });

            if (!hasTurnOffInBuild)
                return;

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            foreach (var ty in assembly.GetTypes())
                if (typeof(AvatarMaexComponent).IsAssignableFrom(ty) && !ty.IsAbstract)
                    GizmoUtility.SetIconEnabled(ty, false);

            Utils.Log(nameof(DisableMaexGizmoIcons), "Disable MAEX gizmo icons");
            SessionState.SetBool("MAEXIconsDisabled", true);
        }
    }
}