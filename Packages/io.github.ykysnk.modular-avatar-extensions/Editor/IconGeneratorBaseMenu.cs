using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.utils;
using io.github.ykysnk.utils.Editor;
using UnityEditor;
using UnityEngine;
using Progress = UnityEditor.Progress;
using Object = UnityEngine.Object;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    internal static class IconGeneratorBaseMenu
    {
        private static readonly Regex IconNamePattern = new("^[0-9a-f]{40}$", RegexOptions.Compiled);
        private const int ReadBatchSize = 64;
        private const int DeleteBatchSize = 128;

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

            var names = EnumerateIconNames(root);
            if (names.Length == 0)
            {
                await EditorUtils.DisplayDialogAsync(Util.SystemName, "There is no generated icon yet.");
                return;
            }

            using var cancelSource = new CancellationTokenSource();
            var token = cancelSource.Token;
            var progressId = StartProgress("Clean Unused Icons", "Scanning scenes and prefabs...", cancelSource);
            var status = Progress.Status.Succeeded;
            try
            {
                var candidateSet = new HashSet<string>(names, StringComparer.Ordinal);
                var used = await CollectUsedIconNamesAsync(candidateSet, progressId, token);
                var candidates = names.Where(name => !used.Contains(name)).OrderBy(name => name).ToArray();

                if (candidates.Length == 0)
                {
                    Progress.Report(progressId, 1f, "No unused icons found.");
                    await EditorUtils.DisplayDialogAsync(Util.SystemName, "Every generated icon is still used.");
                    return;
                }

                Progress.Report(progressId, 1f, "Waiting for confirmation...");
                if (!await EditorUtils.DisplayDialogAsync(Util.SystemName,
                        $"Delete {candidates.Length} generated icon file(s) that no scene or prefab references?",
                        "Delete", "Cancel"))
                {
                    status = Progress.Status.Canceled;
                    return;
                }

                await DeleteIconsAsync(root, candidates, progressId, token);
                Progress.Report(progressId, 1f, "Unused icons cleaned.");
            }
            catch (OperationCanceledException)
            {
                status = Progress.Status.Canceled;
            }
            catch (Exception exception)
            {
                status = Progress.Status.Failed;
                Utils.LogError(nameof(IconGeneratorBaseMenu),
                    $"Failed to clean unused icons: {exception.Message}");
            }
            finally
            {
                FinishProgress(progressId, status);
            }
        }

        private static async UniTask MenuCleanEmptyIconsAsync()
        {
            const string root = ModularAvatarExtensionsIconGeneratorBase.FolderPath;

            if (!AssetDatabase.IsValidFolder(root))
            {
                await EditorUtils.DisplayDialogAsync(Util.SystemName, "There is no generated icon folder yet.");
                return;
            }

            using var cancelSource = new CancellationTokenSource();
            var token = cancelSource.Token;
            var progressId = StartProgress("Clean Empty Icons", "Checking generated icons...", cancelSource);
            var status = Progress.Status.Succeeded;
            try
            {
                var candidates = await FindEmptyIconsAsync(root, progressId, token);

                if (candidates.Length == 0)
                {
                    Progress.Report(progressId, 1f, "No empty icons found.");
                    await EditorUtils.DisplayDialogAsync(Util.SystemName, "There is no empty icon to clean.");
                    return;
                }

                Progress.Report(progressId, 1f, "Waiting for confirmation...");
                if (!await EditorUtils.DisplayDialogAsync(Util.SystemName,
                        $"Delete {candidates.Length} empty icon(s)?\n" +
                        "An empty icon is a file with no usable name (an empty hash) or an icon that draws nothing.",
                        "Delete", "Cancel"))
                {
                    status = Progress.Status.Canceled;
                    return;
                }

                await DeleteIconsAsync(root, candidates, progressId, token);
                Progress.Report(progressId, 1f, "Empty icons cleaned.");
            }
            catch (OperationCanceledException)
            {
                status = Progress.Status.Canceled;
            }
            catch (Exception exception)
            {
                status = Progress.Status.Failed;
                Utils.LogError(nameof(IconGeneratorBaseMenu),
                    $"Failed to clean empty icons: {exception.Message}");
            }
            finally
            {
                FinishProgress(progressId, status);
            }
        }

        private static int StartProgress(string title, string description, CancellationTokenSource cancelSource)
        {
            var progressId = Progress.Start(title, description, Progress.Options.Managed);
            if (progressId >= 0)
            {
                Progress.RegisterCancelCallback(progressId, () =>
                {
                    if (cancelSource.IsCancellationRequested ||
                        EditorApplication.isCompiling || EditorApplication.isUpdating) return false;
                    cancelSource.Cancel();
                    return true;
                });
            }

            return progressId;
        }

        private static void FinishProgress(int progressId, Progress.Status status)
        {
            if (progressId < 0) return;
            Progress.UnregisterCancelCallback(progressId);
            Progress.Finish(progressId, status);
        }

        private static string[] EnumerateIconNames(string root)
        {
            return Directory.GetFiles(root, "*.png").Select(Path.GetFileNameWithoutExtension)
                .Concat(Directory.GetFiles(root, "*.asset").Select(Path.GetFileNameWithoutExtension))
                .Where(name => !string.IsNullOrEmpty(name))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray()!;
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

        private static async UniTask<string[]> FindEmptyIconsAsync(string root, int progressId,
            CancellationToken cancellationToken)
        {
            var names = EnumerateIconNames(root);
            var empty = new List<string>();
            var stopwatch = Stopwatch.StartNew();

            for (var i = 0; i < names.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsEmptyIcon(root, names[i])) empty.Add(names[i]);

                if (stopwatch.ElapsedMilliseconds < 30) continue;

                Progress.Report(progressId, names.Length > 0 ? (float)(i + 1) / names.Length : 1f,
                    $"Checking generated icons ({i + 1}/{names.Length})...");
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                stopwatch.Restart();
            }

            Progress.Report(progressId, 1f, "Generated icons checked.");
            return empty.ToArray();
        }

        private static async UniTask DeleteIconsAsync(string root, string[] names, int progressId,
            CancellationToken cancellationToken)
        {
            for (var start = 0; start < names.Length; start += DeleteBatchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var end = Math.Min(start + DeleteBatchSize, names.Length);
                var paths = new List<string>((end - start) * 2);

                for (var i = start; i < end; i++)
                {
                    var name = names[i];
                    var png = $"{root}/{name}.png";
                    if (File.Exists(png)) paths.Add(png);
                    var asset = $"{root}/{name}.asset";
                    if (File.Exists(asset)) paths.Add(asset);
                }

                if (paths.Count > 0)
                {
                    var failed = new List<string>();
                    if (!AssetDatabase.DeleteAssets(paths.ToArray(), failed) || failed.Count > 0)
                    {
                        foreach (var path in failed)
                            Utils.LogWarning(nameof(IconGeneratorBaseMenu), $"Could not delete icon asset '{path}'.");
                    }
                }

                Progress.Report(progressId, (float)end / names.Length,
                    $"Deleting generated icons ({end}/{names.Length})...");
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
            }
        }

        /// <summary>
        ///     Names of every icon a generator refers to: the loaded components (open scenes, prefab stages) plus the
        ///     <c>iconName</c> fields serialized in every scene and prefab of the project. File enumeration and content
        ///     reads run on background threads in batches, so the editor stays responsive.
        /// </summary>
        private static async UniTask<HashSet<string>> CollectUsedIconNamesAsync(
            HashSet<string> candidateNames, int progressId, CancellationToken cancellationToken)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);

            foreach (var generator in Resources.FindObjectsOfTypeAll<ModularAvatarExtensionsIconGeneratorBase>())
            {
                var iconName = generator.IconName;
                if (!string.IsNullOrEmpty(iconName) && candidateNames.Contains(iconName)) used.Add(iconName);
            }

            var dataPath = Application.dataPath;
            var projectRoot = Path.GetDirectoryName(dataPath) ?? string.Empty;
            var packagesRoot = Path.Combine(projectRoot, "Packages");

            var files = await UniTask.RunOnThreadPool(() =>
            {
                var result = new List<string>();
                foreach (var root in new[] { dataPath, packagesRoot })
                {
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                    try
                    {
                        result.AddRange(Directory.GetFiles(root, "*.unity", SearchOption.AllDirectories));
                    }
                    catch (Exception)
                    {
                        // Ignore unreadable folders.
                    }

                    try
                    {
                        result.AddRange(Directory.GetFiles(root, "*.prefab", SearchOption.AllDirectories));
                    }
                    catch (Exception)
                    {
                        // Ignore unreadable folders.
                    }
                }

                return result.ToArray();
            }, true, cancellationToken);

            if (files.Length == 0) return used;

            for (var start = 0; start < files.Length; start += ReadBatchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var end = Math.Min(start + ReadBatchSize, files.Length);
                var batch = new string[end - start];
                Array.Copy(files, start, batch, 0, batch.Length);

                var found = await UniTask.RunOnThreadPool(
                    () => FindIconNamesInFiles(batch, candidateNames, cancellationToken),
                    true, cancellationToken);

                foreach (var name in found) used.Add(name);
                Progress.Report(progressId, (float)end / files.Length,
                    $"Scanning scenes and prefabs ({end}/{files.Length})...");
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
            }

            return used;
        }

        private static readonly byte[] IconNameFieldBytes = Encoding.ASCII.GetBytes("iconName:");

        private static List<string> FindIconNamesInFiles(string[] files, HashSet<string> candidateNames,
            CancellationToken cancellationToken)
        {
            var found = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
            var options = new ParallelOptions { CancellationToken = cancellationToken };
            Parallel.For(0, files.Length, options, i =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[] bytes;
                try
                {
                    bytes = File.ReadAllBytes(files[i]);
                }
                catch (Exception)
                {
                    return;
                }

                // A byte-span IndexOf scan is much faster than decoding the large scene/prefab YAML and running a regex.
                ReadOnlySpan<byte> span = bytes;
                var search = 0;
                while (search < span.Length)
                {
                    var relative = span.Slice(search).IndexOf(IconNameFieldBytes);
                    if (relative < 0) break;
                    var index = search + relative;
                    search = index + IconNameFieldBytes.Length;

                    var lineStart = index;
                    while (lineStart > 0 && span[lineStart - 1] != (byte)'\n' && span[lineStart - 1] != (byte)'\r')
                        lineStart--;
                    var prefix = lineStart;
                    while (prefix < index && (span[prefix] == (byte)' ' || span[prefix] == (byte)'\t')) prefix++;
                    if (prefix != index) continue;

                    var valueStart = index + IconNameFieldBytes.Length;
                    var valueEnd = valueStart;
                    while (valueEnd < span.Length && span[valueEnd] != (byte)'\r' && span[valueEnd] != (byte)'\n')
                        valueEnd++;
                    while (valueStart < valueEnd && (span[valueStart] == (byte)' ' || span[valueStart] == (byte)'\t'))
                        valueStart++;
                    while (valueEnd > valueStart &&
                           (span[valueEnd - 1] == (byte)' ' || span[valueEnd - 1] == (byte)'\t'))
                        valueEnd--;
                    if (valueEnd <= valueStart) continue;

                    var iconName = Encoding.ASCII.GetString(span.Slice(valueStart, valueEnd - valueStart));
                    if (!candidateNames.Contains(iconName)) continue;
                    found.TryAdd(iconName, 0);
                }
            });
            return found.Keys.ToList();
        }
    }
}
