using System;
using System.Linq;
using HarmonyLib;
using io.github.ykysnk.utils;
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

            var annotations = (Array)Traverse.CreateWithType("UnityEditor.AnnotationUtility").Method("GetAnnotations")
                .GetValue();
            var hasTurnOffInBuild = (from object? annotation in annotations
                let classID = Traverse.Create(annotation).Field<int>("classID").Value
                let scriptClass = Traverse.Create(annotation).Field<string>("scriptClass").Value
                where classID == 114 && scriptClass == "ModularAvatarExtensionsTurnOffInBuild"
                select classID).Any();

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