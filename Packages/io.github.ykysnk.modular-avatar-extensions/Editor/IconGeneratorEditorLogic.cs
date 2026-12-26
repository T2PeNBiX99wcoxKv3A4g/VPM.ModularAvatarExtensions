using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using io.github.ykysnk.utils;
using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using io.github.ykysnk.utils.NonUdon.Extensions;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf.runtime;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Progress = UnityEditor.Progress;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    /// <summary>
    ///     Editor half of <see cref="ModularAvatarExtensionsIconGeneratorBase" />: the shared tick, the mesh hashing, the
    ///     icon rendering and everything that touches the asset database. The components only carry the serialized
    ///     state and notify this class through <see cref="IconGeneratorEditorBridge" />.
    /// </summary>
    [InitializeOnLoad]
    internal static class IconGeneratorEditorLogic
    {
        private const float MinCheckInterval = 2f;
        private const float MaxCheckInterval = 10f;
        private const double TickIntervalSeconds = 0.1;
        private const string PresetGuidKey = "ModularAvatarExtensionsIconGeneratorPresetGUID";

        private static readonly Dictionary<AvatarMaexComponent, GeneratorState> States = new();
        private static bool _tickerRunning;
        private static double _nextTickAt;

        static IconGeneratorEditorLogic()
        {
            IconGeneratorEditorBridge.Changed += OnChanged;
            IconGeneratorEditorBridge.Enabled += OnEnabled;
            IconGeneratorEditorBridge.Disabled += OnDisabled;
        }

        private static void OnEnabled(AvatarMaexComponent component)
        {
            if (!IsIconComponent(component)) return;
            States[component] = new();
            EnsureTicker();
        }

        private static void OnChanged(AvatarMaexComponent component)
        {
            if (!IsIconComponent(component)) return;

            if (!States.TryGetValue(component, out var state))
            {
                States[component] = state = new();
                EnsureTicker();
            }

            state.NeedsRefresh = true;
            state.Interval = MinCheckInterval;
            state.NextCheck = 0;
        }

        private static void OnDisabled(AvatarMaexComponent component) => States.Remove(component);

        private static bool IsIconComponent(AvatarMaexComponent component) =>
            component is ModularAvatarExtensionsIconGeneratorBase or ModularAvatarExtensionsIconGeneratorTarget;

        private static void EnsureTicker()
        {
            if (_tickerRunning) return;
            _tickerRunning = true;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (States.Count == 0)
            {
                _tickerRunning = false;
                _nextTickAt = 0;
                EditorApplication.update -= Tick;
                return;
            }

            // Compiling or importing makes every answer of this tick stale, and the work would only be repeated.
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _nextTickAt = 0;
                return;
            }

            var now = EditorApplication.timeSinceStartup;
            // Icon checks only need coarse time resolution (their intervals are seconds); walking all tracked
            // generators every editor frame costs milliseconds per frame for no benefit.
            if (now < _nextTickAt) return;
            _nextTickAt = now + TickIntervalSeconds;
            foreach (var pair in States.ToArray())
            {
                var component = pair.Key;
                if (component == null || !component.enabled || !component.gameObject.activeSelf ||
                    !component.gameObject.IsSceneObject())
                {
                    States.Remove(component!);
                    continue;
                }

                if (now < pair.Value.NextCheck) continue;

                pair.Value.NextCheck = now + pair.Value.Interval;
                pair.Value.Interval = Mathf.Min(pair.Value.Interval + 1f, MaxCheckInterval);

                try
                {
                    switch (component)
                    {
                        case ModularAvatarExtensionsIconGeneratorBase generator:
                            TickGenerator(generator, pair.Value);
                            break;
                        case ModularAvatarExtensionsIconGeneratorTarget target:
                            SyncTarget(target);
                            break;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        private static void TickGenerator(ModularAvatarExtensionsIconGeneratorBase generator, GeneratorState state)
        {
            if (state.NeedsRefresh)
            {
                state.NeedsRefresh = false;
                RefreshCache(generator, state);
            }

            generator.OnBeforeEditorCheck();

            if (!state.Generating && ShouldGenerateIcon(generator, state))
            {
                GenerateAndReset(generator, state).Forget();
                return;
            }

            if (!generator.IsFirst)
            {
                generator.iconTexture = generator.First?.iconTexture;
                generator.iconName = generator.First?.iconName ?? "";
                return;
            }

            if (generator.modularAvatarMenuItem == null || generator.iconTexture == null ||
                generator.iconTexture == generator.modularAvatarMenuItem.PortableControl.Icon) return;

            Undo.RecordObject(generator.modularAvatarMenuItem, "Change Icon");
            generator.modularAvatarMenuItem.PortableControl.Icon = generator.iconTexture;
            EditorUtility.SetDirty(generator.modularAvatarMenuItem);
            ResetInterval(state);
        }

        private static async UniTaskVoid GenerateAndReset(ModularAvatarExtensionsIconGeneratorBase generator,
            GeneratorState state)
        {
            if (state.Generating) return;

            state.Generating = true;
            try
            {
                await GenerateIcon(generator, state);
            }
            finally
            {
                state.Generating = false;
                ResetInterval(state);
            }
        }

        private static void ResetInterval(GeneratorState state)
        {
            state.Interval = MinCheckInterval;
            state.NextCheck = 0;
        }

        private static void SyncTarget(ModularAvatarExtensionsIconGeneratorTarget target)
        {
            var generator = target.iconGenerator;
            var menuItem = target.modularAvatarMenuItem;
            if (generator == null || menuItem == null) return;
            if (generator.IconTexture == null || menuItem.PortableControl.Icon == generator.IconTexture) return;

            Undo.RecordObject(menuItem, "Change Icon");
            menuItem.PortableControl.Icon = generator.IconTexture;
            EditorUtility.SetDirty(menuItem);
        }

        /// <summary>Rebuilds the cached object and shape key lists used by the icon hash.</summary>
        private static void RefreshCache(ModularAvatarExtensionsIconGeneratorBase generator, GeneratorState state)
        {
            generator.modularAvatarMenuItem = generator.GetComponent<ModularAvatarMenuItem>();
            if (!generator.gameObject.activeSelf || !generator.gameObject.IsSceneObject() || !generator.IsFirst) return;

            generator.objects = GetAllObjectsFromAllGenerator(generator).Distinct().OrderBy(x => x.name).ToList();
            generator.objectsHash =
                ModularAvatarExtensionsIconGeneratorBase.ListHash(generator.objects.Select(RuntimeUtil.AvatarRootPath));
            generator.shapeKeyDatas = GetAllShapeKeyDatasFromAllGenerator(generator).Distinct()
                .OrderBy(x => x.ShapeKeyName).ToList();

            var folder = ModularAvatarExtensionsIconGeneratorBase.FolderPath;
            generator.iconTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{generator.iconName}.png");
            state.LastIconNameWithLastTime =
                ModularAvatarExtensionsIcon.Load($"{folder}/{generator.iconName}.asset")?.iconNameWithLastTime ?? "";
        }

        private static IEnumerable<GameObject> GetAllObjectsFromAllGenerator(
            ModularAvatarExtensionsIconGeneratorBase generator) =>
            generator.GetComponents<ModularAvatarExtensionsIconGeneratorBase>().SelectMany(x => x.GetAllObjects());

        private static IEnumerable<ShapeKeyData> GetAllShapeKeyDatasFromAllGenerator(
            ModularAvatarExtensionsIconGeneratorBase generator) =>
            generator.GetComponents<ModularAvatarExtensionsIconGeneratorBase>()
                .SelectMany(x => x.GetAllShapeKeyDatas());

        private static bool ShouldGenerateIcon(ModularAvatarExtensionsIconGeneratorBase generator,
            GeneratorState state)
        {
            // The checks below hash every mesh and read the material timestamps, so they have to come last: only the
            // first generator of a menu item can generate an icon, and nothing outside a scene can.
            if (generator.objects == null || !generator.IsFirst || !generator.gameObject.IsSceneObject())
                return false;

            // A generator with nothing to draw would only write an icon named after an empty hash.
            if (!generator.objects.Any(obj => obj)) return false;

            var meshDatas = generator.objects.Select(obj => new MeshData(obj)).ToArray();
            if (meshDatas.All(meshData => meshData.Mesh == null)) return false;

            var newIconName = GetIconName(generator, meshDatas);
            var newIconNameWithLastTime = GetIconNameWithLastTime(generator, meshDatas);
            return generator.iconName != newIconName ||
                   state.LastIconNameWithLastTime != newIconNameWithLastTime ||
                   meshDatas.Length > 0 && generator.iconTexture == null;
        }

        internal static async UniTask ForceGenerate(ModularAvatarExtensionsIconGeneratorBase generator)
        {
            if (!generator.IsFirst) return;

            if (!States.TryGetValue(generator, out var state))
            {
                States[generator] = state = new();
                EnsureTicker();
            }

            state.NeedsRefresh = false;
            RefreshCache(generator, state);
            await GenerateIcon(generator, state);
            ResetInterval(state);
        }

        internal static async UniTask ForceGenerateAllInSceneAsync() =>
            await ForceGenerateAllInSceneAsync(CancellationToken.None);

        internal static async UniTask ForceGenerateAllInSceneAsync(CancellationToken token)
        {
            var iconGenerators = Object.FindObjectsOfType<ModularAvatarExtensionsIconGeneratorBase>(true);
            var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var progressId = Progress.Start(
                "Force Generate All Icons",
                "Force Generating all icons...",
                Progress.Options.Managed
            );

            Progress.RegisterCancelCallback(progressId, () =>
            {
                if (cts.IsCancellationRequested || EditorApplication.isCompiling || EditorApplication.isUpdating)
                    return false;
                Utils.Log(nameof(IconGeneratorEditorLogic), "Cancel requested by the user.");
                cts.Cancel();
                return true;
            });

            var result = await Try.Run(async () =>
            {
                for (var i = 0; i < iconGenerators.Length; i++)
                {
                    var iconGenerator = iconGenerators[i];
                    if (cts.IsCancellationRequested)
                        throw new OperationCanceledException(cts.Token);

                    Progress.Report(progressId, (float)i / iconGenerators.Length, $"Generating: {iconGenerator.name}");
                    await ForceGenerate(iconGenerator);
                    await UniTask.Yield(token);
                }

                Progress.Finish(progressId);
            });

            result.OnFailure(ex =>
            {
                if (ex is OperationCanceledException)
                {
                    Progress.Finish(progressId, Progress.Status.Canceled);
                    Utils.LogWarning(nameof(IconGeneratorEditorLogic), "Generate was canceled.");
                }
                else
                {
                    Progress.Finish(progressId, Progress.Status.Failed);
                    Utils.LogError(nameof(IconGeneratorEditorLogic),
                        $"Generate Error: {ex.Message}\n{ex.StackTrace}");
                }
            });

            Progress.UnregisterCancelCallback(progressId);
            cts.Dispose();
        }

        private static async UniTask GenerateIcon(ModularAvatarExtensionsIconGeneratorBase generator,
            GeneratorState state)
        {
            EnsureFolder();
            if (generator.objects == null) return;

            // Nothing to draw means nothing worth writing: the name would be a hash of an empty input.
            if (generator.objects.All(obj => !obj)) return;
            if (generator.objects.Select(obj => new MeshData(obj)).All(meshData => meshData.Mesh == null)) return;

            var folder = ModularAvatarExtensionsIconGeneratorBase.FolderPath;
            var progressId = Progress.Start(
                "Generate Icon",
                "Generating icon...",
                Progress.Options.Managed | Progress.Options.Indefinite
            );

            var result = await Try.Run(async () =>
            {
                var stopwatch = Stopwatch.StartNew();
                var shapeKeyValues = generator.shapeKeyDatas.GroupBy(x => x.GameObject)
                    .ToDictionary(x => x.Key,
                        x => x.Select(y => new ShapeKeyValue(x.Key, y.ShapeKeyName, y.Value)).ToList());
                var meshDatas = generator.objects.Select(obj => new MeshData(obj))
                    .ToArray();
                var newIconName = GetIconName(generator, meshDatas);
                var newIconNameWithLastTime = GetIconNameWithLastTime(generator, meshDatas);
                var newIconPath = $"{folder}/{newIconName}";
                Progress.Report(progressId, 0, $"Generating: {newIconName}");
                var bytes = SaveMeshAsPng(meshDatas, shapeKeyValues, generator.scaleWidth, generator.scaleHeight);
                if (bytes == null) throw new InvalidOperationException($"Failed to render icon '{newIconName}'.");
                await File.WriteAllBytesAsync($"{newIconPath}.png", bytes);

                if (stopwatch.ElapsedMilliseconds > 30)
                {
                    await UniTask.Yield();
                    stopwatch.Restart();
                }

                var asset = ModularAvatarExtensionsIcon.GetOrCreate($"{newIconPath}.asset");
                generator.iconName = newIconName;
                asset.iconNameWithLastTime = newIconNameWithLastTime;
                asset.Save();
                state.LastIconNameWithLastTime = newIconNameWithLastTime;
                AssetDatabase.ImportAsset($"{newIconPath}.png", ImportAssetOptions.ForceUpdate);
                generator.iconTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{newIconPath}.png");
                var iconImporter = AssetImporter.GetAtPath($"{newIconPath}.png") as TextureImporter;
                if (iconImporter == null) return;
                iconImporter.alphaIsTransparency = true;
                iconImporter.alphaSource = TextureImporterAlphaSource.FromInput;
                GetPreset()?.ApplyTo(iconImporter);
                iconImporter.SaveAndReimport();
                if (generator) EditorUtility.SetDirty(generator);
                Progress.Finish(progressId);

                if (generator.modularAvatarMenuItem == null || generator.iconTexture == null ||
                    generator.iconTexture == generator.modularAvatarMenuItem.PortableControl.Icon) return;
                Undo.RecordObject(generator.modularAvatarMenuItem, "Change Icon");
                generator.modularAvatarMenuItem.PortableControl.Icon = generator.iconTexture;
                EditorUtility.SetDirty(generator.modularAvatarMenuItem);

                if (stopwatch.ElapsedMilliseconds > 30)
                    await UniTask.Yield();
            });

            result.OnFailure(ex =>
            {
                Progress.Finish(progressId, Progress.Status.Failed);
                Utils.LogError(nameof(IconGeneratorEditorLogic),
                    $"Generate Icon Error: {ex.Message}\n{ex.StackTrace}");
            });
        }

        private static Preset? GetPreset()
        {
            var guid = PlayerPrefs.GetString(PresetGuidKey, "");
            return AssetDatabase.LoadAssetAtPath<Preset>(AssetDatabase.GUIDToAssetPath(guid));
        }

        private static void ChangeLayer(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform) ChangeLayer(child.gameObject, layer);
        }

        // Refs: https://github.com/weasel-club/OneClickInventory/blob/main/Editor/Util/IconUtil.cs#L24
        private static byte[]? SaveMeshAsPng(MeshData[] meshDatas,
            Dictionary<GameObject, List<ShapeKeyValue>> shapeKeyDatas, int scaleWidth, int scaleHeight)
        {
            var tempObj = new GameObject("TempObj")
            {
                transform =
                {
                    position = Vector3.zero
                },
                hideFlags = HideFlags.HideAndDontSave
            };

            var cloneShapeKeyDatas = new Dictionary<GameObject, List<ShapeKeyValue>>();

            foreach (var meshData in meshDatas)
            {
                var clone = Object.Instantiate(meshData.GameObject, tempObj.transform, true);
                clone.SetActive(true);
                if (shapeKeyDatas.TryGetValue(meshData.GameObject, out var shapeKeyValues))
                    cloneShapeKeyDatas.TryAdd(clone.gameObject, shapeKeyValues);
            }

            var renderer = tempObj.GetComponentsInChildren<Renderer>().ToList();
            var newMeshDatas = renderer.Select(r => new MeshData(r.gameObject)).ToList();

            ChangeLayer(tempObj, ModularAvatarExtensionsIconGeneratorBase.TargetLayer);

            foreach (var newMeshData in newMeshDatas)
            {
                if (newMeshData.Renderer is not SkinnedMeshRenderer skinnedMeshRenderer) continue;
                if (!cloneShapeKeyDatas.TryGetValue(skinnedMeshRenderer.gameObject, out var shapeKeyValues)) continue;
                foreach (var shapeKeyValue in shapeKeyValues)
                {
                    if (shapeKeyValue is not { ShapeKeyIndex: > -1, Value: > 0 }) continue;
                    skinnedMeshRenderer.SetBlendShapeWeight(shapeKeyValue.ShapeKeyIndex, shapeKeyValue.Value);
                }
            }

            var camObj = new GameObject("TempCam")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            var cam = camObj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Nothing;
            cam.backgroundColor = Color.clear;
            cam.nearClipPlane = 0.00001f;
            cam.cullingMask = 1 << ModularAvatarExtensionsIconGeneratorBase.TargetLayer;

            var boundList = newMeshDatas.Select(data =>
            {
                if (data.Renderer is not SkinnedMeshRenderer skinnedMeshRenderer)
                    return data.Renderer?.bounds ?? data.Mesh?.bounds ?? new();
                skinnedMeshRenderer.updateWhenOffscreen = true;
                if (skinnedMeshRenderer.sharedMesh == null) return new();
                return new(skinnedMeshRenderer.bounds.center, skinnedMeshRenderer.bounds.size);
            }).ToArray();

            var totalBounds = boundList.Length > 0 ? boundList[0] : new();

            foreach (var bounds in boundList.Skip(1))
                totalBounds.Encapsulate(bounds);

            cam.transform.eulerAngles = new(0, -180, 0);

            var maxExtent = totalBounds.extents.magnitude;
            var minDistance = maxExtent / Mathf.Sin(Mathf.Deg2Rad * cam.fieldOfView / 2);
            var center = totalBounds.center;

            cam.transform.position = center + Vector3.forward * minDistance;

            var size = ModularAvatarExtensionsIconGeneratorBase.CaptureWidthAndHeight;
            var rt = new RenderTexture(size, size, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(cam.targetTexture.width, cam.targetTexture.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new(0, 0, cam.targetTexture.width, cam.targetTexture.height), 0, 0);
            tex.alphaIsTransparency = true;
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camObj);
            Object.DestroyImmediate(tempObj);

            var trimTex = tex.TrimTransparentGPU();
            var scaleTex = trimTex.ScaleGPU(scaleWidth, scaleHeight);
            var bytes = scaleTex.EncodeToPNG();

            // The trim and scale helpers may hand back the texture they were given, and Unity treats an already
            // destroyed texture as null, so the same instance is not destroyed twice.
            foreach (var texture in new[]
                     {
                         scaleTex, trimTex, tex
                     })
                if (texture)
                    Object.DestroyImmediate(texture);

            return bytes;
        }

        private static string GetMaterialsSha256WithLastTime(MeshData meshData)
        {
            var guidWithTimes = meshData.Materials.Select(m =>
            {
                var path = AssetDatabase.GetAssetPath(m);
                var guid = AssetDatabase.AssetPathToGUID(path);
                var lastWriteTime = !string.IsNullOrEmpty(path) ? File.GetLastWriteTime(path) : DateTime.MinValue;
                return $"{guid}.{lastWriteTime:yyyyMMddHHmmss}";
            });
            return ModularAvatarExtensionsIconGeneratorBase.ListHash(guidWithTimes);
        }

        private static string GetMaterialsSha256(MeshData meshData)
        {
            var guidWithTimes = meshData.Materials.Select(m =>
            {
                var path = AssetDatabase.GetAssetPath(m);
                var guid = AssetDatabase.AssetPathToGUID(path);
                return guid;
            });
            return ModularAvatarExtensionsIconGeneratorBase.ListHash(guidWithTimes);
        }

        private static string GetAssetPathFromMesh(MeshData meshData)
        {
            var path = AssetDatabase.GetAssetPath(meshData.Mesh);
            var fbxPath = AssetDatabase.GetAssetPath(AssetDatabase.LoadMainAssetAtPath(path));
            return fbxPath;
        }

        private static string? GetFBXAssetSha256WithLastTime(MeshData meshData)
        {
            if (meshData.Mesh == null) return null;
            var assetPath = GetAssetPathFromMesh(meshData);
            if (string.IsNullOrEmpty(assetPath)) return null;
            var assetGuid = AssetDatabase.AssetPathToGUID(assetPath);
            var lastWriteTime = File.GetLastWriteTime(assetPath);
            return $"{assetGuid}.{lastWriteTime:yyyyMMddHHmmss}";
        }

        private static string? GetFBXAssetSha256(MeshData meshData)
        {
            if (meshData.Mesh == null) return null;
            var assetPath = GetAssetPathFromMesh(meshData);
            if (string.IsNullOrEmpty(assetPath)) return null;
            var assetGuid = AssetDatabase.AssetPathToGUID(assetPath);
            return assetGuid;
        }

        private static string GetIconNameWithLastTime(ModularAvatarExtensionsIconGeneratorBase generator,
            MeshData[] meshDatas)
        {
            var iconNames = meshDatas.Select(meshData =>
            {
                if (meshData.Mesh == null) return "";
                var fbxAssetGuid = GetFBXAssetSha256WithLastTime(meshData);
                var matsSha256 = GetMaterialsSha256WithLastTime(meshData);
                return $"{fbxAssetGuid}.{meshData.Mesh?.name}.{matsSha256}";
            });
            return ModularAvatarExtensionsIconGeneratorBase.StringHash(iconNames.ListString(),
                generator.shapeKeyDatas.Select(x =>
                        $"{RuntimeUtil.AvatarRootPath(x.GameObject)}/{x.ShapeKeyName}/{x.Value}")
                    .ListString());
        }

        private static string GetIconName(ModularAvatarExtensionsIconGeneratorBase generator, MeshData[] meshDatas)
        {
            var iconNames = meshDatas.Select(meshData =>
            {
                if (meshData.Mesh == null) return "";
                var fbxAssetGuid = GetFBXAssetSha256(meshData);
                var matsSha256 = GetMaterialsSha256(meshData);
                return $"{fbxAssetGuid}.{meshData.Mesh?.name}.{matsSha256}";
            });
            return ModularAvatarExtensionsIconGeneratorBase.StringHash(iconNames.ListString(),
                generator.shapeKeyDatas.Select(x =>
                        $"{RuntimeUtil.AvatarRootPath(x.GameObject)}/{x.ShapeKeyName}/{x.Value}")
                    .ListString());
        }

        /// <summary>Creates the icon folder through the asset database, so the first icon can be written right away.</summary>
        private static void EnsureFolder()
        {
            var folder = ModularAvatarExtensionsIconGeneratorBase.FolderPath;
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent) || !AssetDatabase.IsValidFolder(parent)) return;
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        internal static async UniTask ApplyPresetToAllAsync() => await ApplyPresetToAllAsync(CancellationToken.None);

        internal static async UniTask ApplyPresetToAllAsync(CancellationToken token)
        {
            var preset = GetPreset();
            if (preset == null) return;

            EnsureFolder();
            const string folder = ModularAvatarExtensionsIconGeneratorBase.FolderPath;
            var paths = Directory.GetFiles(folder, "*.png");
            var total = paths.Length;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var progressId = Progress.Start("Apply Preset To All Icon", "Applying preset to icons...",
                Progress.Options.Managed);

            Progress.RegisterCancelCallback(progressId, () =>
            {
                if (cts.IsCancellationRequested || EditorApplication.isCompiling || EditorApplication.isUpdating)
                    return false;
                Utils.Log(nameof(IconGeneratorEditorLogic), "Cancel requested by the user.");
                cts.Cancel();
                return true;
            });

            var result = await Try.Run(async () =>
            {
                var stopwatch = Stopwatch.StartNew();

                for (var i = 0; i < total; i++)
                {
                    if (cts.IsCancellationRequested)
                        throw new OperationCanceledException(cts.Token);

                    var path = paths[i];
                    var fullPath = Path.GetFullPath(path);
                    var cutPath = fullPath.LastPath("Assets\\") ?? fullPath.LastPath("Assets/") ?? "";

                    Progress.Report(progressId, (float)i / total, $"Applying: {cutPath}");

                    var iconImporter = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (iconImporter == null)
                        continue;

                    iconImporter.alphaIsTransparency = true;
                    iconImporter.alphaSource = TextureImporterAlphaSource.FromInput;

                    preset.ApplyTo(iconImporter);
                    iconImporter.SaveAndReimport();

                    if (stopwatch.ElapsedMilliseconds <= 30) continue;
                    await UniTask.Yield(token);
                    stopwatch.Restart();
                }

                Progress.Finish(progressId);
            });

            result.OnFailure(ex =>
            {
                if (ex is OperationCanceledException)
                {
                    Progress.Finish(progressId, Progress.Status.Canceled);
                    Utils.LogWarning(nameof(IconGeneratorEditorLogic), "Apply was canceled.");
                }
                else
                {
                    Progress.Finish(progressId, Progress.Status.Failed);
                    Utils.LogError(nameof(IconGeneratorEditorLogic),
                        $"Apply Error: {ex.Message}\n{ex.StackTrace}");
                }
            });

            Progress.UnregisterCancelCallback(progressId);
            cts.Dispose();
        }

        private sealed class GeneratorState
        {
            internal bool Generating;
            internal float Interval = MinCheckInterval;
            internal string LastIconNameWithLastTime = "";
            internal bool NeedsRefresh = true;
            internal double NextCheck;
        }
    }
}