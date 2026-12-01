using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal static class IconGeneratorBaseMenu
    {
        private static readonly Regex IconNamePattern = new("^[0-9a-f]{40}$", RegexOptions.Compiled);

        // Every menu item here only starts its work and returns: a whole-scene icon pass or a scan over every scene and
        // prefab takes long enough that doing it inside the menu callback freezes the editor for the whole run.

        [MenuItem("Tools/Modular Avatar EX/Apply Preset To All Icons", false, Util.ToolsMenuItemPriority)]
        private static void MenuApplyPresetToAllIcons() =>
            IconGeneratorEditorLogic.ApplyPresetToAllAsync().Forget();

        [MenuItem("Tools/Modular Avatar EX/Force Generate All Icons In Scene", false, Util.ToolsMenuItemPriority)]
        private static void MenuForceGenerateAllIcons() =>
            IconGeneratorEditorLogic.ForceGenerateAllInSceneAsync().Forget();

        [MenuItem("Tools/Modular Avatar EX/Clean Unused Icons", false, Util.ToolsMenuItemPriority)]
        private static void MenuCleanUnusedIcons() => MenuCleanUnusedIconsAsync().Forget();

        [MenuItem("Tools/Modular Avatar EX/Clean Empty Icons", false, Util.ToolsMenuItemPriority)]
        private static void MenuCleanEmptyIcons() => MenuCleanEmptyIconsAsync().Forget();

        private static async UniTask MenuCleanUnusedIconsAsync()
        {
            const string root = ModularAvatarExtensionsIconGeneratorBase.FolderPath;

            if (!AssetDatabase.IsValidFolder(root))
            {
                await EditorUtils.DisplayDialogAsync(Util.SystemName, "There is no generated icon folder yet.");
                return;
            }

            // The scan below reads the serialized scenes and prefabs, which only works with text serialization.
            if (EditorSettings.serializationMode != SerializationMode.ForceText)
            {
                await EditorUtils.DisplayDialogAsync(Util.SystemName,
                    "Cleaning icons needs text serialization.\n" +
                    "Set Project Settings > Editor > Asset Serialization to Force Text first.");
                return;
            }

            var used = await CollectUsedIconNamesAsync();
            var candidates = Directory.GetFiles(root, "*.png")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => !string.IsNullOrEmpty(name) && !used.Contains(name!))
                .OrderBy(name => name)
                .ToArray();

            if (candidates.Length == 0)
            {
                await EditorUtils.DisplayDialogAsync(Util.SystemName, "Every generated icon is still used.");
                return;
            }

            if (await EditorUtils.DisplayDialogAsync(Util.SystemName,
                    $"Delete {candidates.Length} generated icon(s) that no scene or prefab references?",
                    "Delete", "Cancel"))
                DeleteIcons(root, candidates);
        }

        private static async UniTask MenuCleanEmptyIconsAsync()
        {
            const string root = ModularAvatarExtensionsIconGeneratorBase.FolderPath;

            if (!AssetDatabase.IsValidFolder(root))
            {
                await EditorUtils.DisplayDialogAsync(Util.SystemName, "There is no generated icon folder yet.");
                return;
            }

            var candidates = await FindEmptyIconsAsync(root);

            if (candidates.Length == 0)
            {
                await EditorUtils.DisplayDialogAsync(Util.SystemName, "There is no empty icon to clean.");
                return;
            }

            if (await EditorUtils.DisplayDialogAsync(Util.SystemName,
                    $"Delete {candidates.Length} empty icon(s)?\n" +
                    "An empty icon is a file with no usable name (an empty hash) or an icon that draws nothing.",
                    "Delete", "Cancel"))
                DeleteIcons(root, candidates);
        }

        /// <summary>
        ///     Whether a generated icon file is junk: its name is not the hash the generator writes (an empty hash leaves
        ///     files named just <c>.png</c>), its image is completely transparent, or only half of the pair is left.
        /// </summary>
        private static bool IsEmptyIcon(string root, string name)
        {
            if (string.IsNullOrEmpty(name) || !IconNamePattern.IsMatch(name)) return true;

            var png = $"{root}/{name}.png";
            if (!File.Exists(png)) return true;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(png))) return false;
                return !texture.GetPixels32().Any(pixel => pixel.a > 0);
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        private static async UniTask<string[]> FindEmptyIconsAsync(string root)
        {
            var names = Directory.GetFiles(root, "*.png").Select(Path.GetFileNameWithoutExtension)
                .Concat(Directory.GetFiles(root, "*.asset").Select(Path.GetFileNameWithoutExtension))
                .Distinct()
                .OrderBy(name => name)
                .ToArray();

            var empty = new List<string>();

            for (var i = 0; i < names.Length; i++)
            {
                if (IsEmptyIcon(root, names[i]!)) empty.Add(names[i]!);

                // Decoding a PNG costs a few milliseconds each; one frame every so often keeps the editor drawing.
                if (i % 32 != 31) continue;
                await UniTask.Yield();
            }

            return empty.ToArray();
        }

        private static void DeleteIcons(string root, IEnumerable<string> candidates)
        {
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
        private static async UniTask<HashSet<string>> CollectUsedIconNamesAsync()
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

            var files = roots.Where(Directory.Exists)
                .SelectMany(root => Directory.GetFiles(root, "*.unity", SearchOption.AllDirectories)
                    .Concat(Directory.GetFiles(root, "*.prefab", SearchOption.AllDirectories)))
                .ToArray();

            for (var i = 0; i < files.Length; i++)
            {
                foreach (Match match in pattern.Matches(File.ReadAllText(files[i])))
                {
                    var iconName = match.Groups[1].Value.Trim();
                    if (iconName.Length > 0)
                        used.Add(iconName);
                }

                // Reading every scene and prefab of the project is the slow part of the menu, so give the editor a
                // frame back while it runs instead of holding the main thread until the last file.
                if (i % 32 != 31) continue;
                await UniTask.Yield();
            }

            return used;
        }
    }
}