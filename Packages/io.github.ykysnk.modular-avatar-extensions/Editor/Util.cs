using System;
using io.github.ykysnk.utils;
using io.github.ykysnk.utils.Editor;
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

            // Wait until Unity has created annotations for the runtime types; a successful read also proves the
            // annotation API is available.
            if (!GizmoUtilityWrap.TryGetGizmoIconEnabled(typeof(ModularAvatarExtensionsTurnOffInBuild), out _))
                return;

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            foreach (var ty in assembly.GetTypes())
            {
                if (!typeof(AvatarMaexComponent).IsAssignableFrom(ty) || ty.IsAbstract) continue;
                if (GizmoUtilityWrap.TryGetGizmoIconEnabled(ty, out var enabled) && !enabled) continue;
                GizmoUtilityWrap.TrySetGizmoIconEnabled(ty, false);
            }

            Utils.Log(nameof(DisableMaexGizmoIcons), "Disable MAEX gizmo icons");
            SessionState.SetBool("MAEXIconsDisabled", true);
        }
    }
}