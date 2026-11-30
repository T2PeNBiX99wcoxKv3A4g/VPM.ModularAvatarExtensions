using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal static class IconGeneratorBaseMenu
    {
        [MenuItem("Tools/Modular Avatar EX/Apply Preset To All Icons", false, Util.ToolsMenuItemPriority)]
        private static void MenuApplyPresetToAllIcons(MenuCommand menuCommand) =>
            ModularAvatarExtensionsIconGeneratorBase.ApplyPresetToAllIcons();

        [MenuItem("Tools/Modular Avatar EX/Force Generate All Icons In Scene", false, Util.ToolsMenuItemPriority)]
        private static void MenuForceGenerateAllIcons(MenuCommand menuCommand) =>
            ModularAvatarExtensionsIconGeneratorBase.ForceGenerateAllIcons();

        [MenuItem("Tools/Modular Avatar EX/Clean Unused Icons", false, Util.ToolsMenuItemPriority)]
        private static void MenuCleanUnusedIcons()
        {
            var root = ModularAvatarExtensionsIconGeneratorBase.FolderPath;

            if (!AssetDatabase.IsValidFolder(root))
            {
                EditorUtility.DisplayDialog(Util.SystemName, "There is no generated icon folder yet.", "OK");
                return;
            }

            // The scan below reads the serialized scenes and prefabs, which only works with text serialization.
            if (EditorSettings.serializationMode != SerializationMode.ForceText)
            {
                EditorUtility.DisplayDialog(Util.SystemName,
                    "Cleaning icons needs text serialization.\n" +
                    "Set Project Settings > Editor > Asset Serialization to Force Text first.", "OK");
                return;
            }

            var used = CollectUsedIconNames();
            var candidates = Directory.GetFiles(root, "*.png")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => !string.IsNullOrEmpty(name) && !used.Contains(name!))
                .OrderBy(name => name)
                .ToArray();

            if (candidates.Length == 0)
            {
                EditorUtility.DisplayDialog(Util.SystemName, "Every generated icon is still used.", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog(Util.SystemName,
                    $"Delete {candidates.Length} generated icon(s) that no scene or prefab references?",
                    "Delete", "Cancel"))
                return;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var name in candidates)
                {
                    AssetDatabase.DeleteAsset($"{root}/{name}.png");
                    if (File.Exists($"{root}/{name}.asset"))
                        AssetDatabase.DeleteAsset($"{root}/{name}.asset");
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        /// <summary>
        ///     Names of every icon a generator refers to: the loaded components (open scenes, prefab stages) plus the
        ///     <c>iconName</c> fields serialized in every scene and prefab of the project.
        /// </summary>
        private static HashSet<string> CollectUsedIconNames()
        {
            var used = new HashSet<string>();

            foreach (var generator in Resources.FindObjectsOfTypeAll<ModularAvatarExtensionsIconGeneratorBase>())
                if (!string.IsNullOrEmpty(generator.IconName))
                    used.Add(generator.IconName);

            var pattern = new Regex(@"^\s*iconName: (.*)$", RegexOptions.Multiline);
            var projectRoot = Path.GetDirectoryName(Application.dataPath)!;
            var roots = new[]
            {
                Application.dataPath, Path.Combine(projectRoot, "Packages")
            };

            foreach (var root in roots.Where(Directory.Exists))
            foreach (var file in Directory.GetFiles(root, "*.unity", SearchOption.AllDirectories)
                         .Concat(Directory.GetFiles(root, "*.prefab", SearchOption.AllDirectories)))
            foreach (Match match in pattern.Matches(File.ReadAllText(file)))
            {
                var iconName = match.Groups[1].Value.Trim();
                if (iconName.Length > 0)
                    used.Add(iconName);
            }

            return used;
        }
    }
}
