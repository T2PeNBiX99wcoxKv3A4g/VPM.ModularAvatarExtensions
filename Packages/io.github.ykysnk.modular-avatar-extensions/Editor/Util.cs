using System;
using System.Reflection;
using io.github.ykysnk.utils;
using io.github.ykysnk.utils.Editor;
using io.github.ykysnk.utils.NonUdon;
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

        private static readonly Func<MemberInfo, Type, Attribute?> GetCustomAttributeDelegate =
            ReflectionWrapper.GetDelegate<Func<MemberInfo, Type, Attribute?>>(typeof(Attribute),
                nameof(Attribute.GetCustomAttribute), typeof(MemberInfo), typeof(Type));

        internal static T? GetCustomAttribute<T>(MemberInfo? member) where T : Attribute =>
            member == null ? null : GetCustomAttributeDelegate(member, typeof(T)) as T;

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

            foreach (var ty in TypeCache.GetTypesDerivedFrom<AvatarMaexComponent>())
            {
                if (ty.IsAbstract) continue;
                if (GizmoUtilityWrap.TryGetGizmoIconEnabled(ty, out var enabled) && !enabled) continue;
                GizmoUtilityWrap.TrySetGizmoIconEnabled(ty, false);
            }

            Utils.Log(nameof(DisableMaexGizmoIcons), "Disable MAEX gizmo icons");
            SessionState.SetBool("MAEXIconsDisabled", true);
        }
    }
}