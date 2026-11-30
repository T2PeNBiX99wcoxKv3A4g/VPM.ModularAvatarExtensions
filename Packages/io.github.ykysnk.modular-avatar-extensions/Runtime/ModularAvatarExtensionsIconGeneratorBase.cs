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
using JetBrains.Annotations;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf.runtime;
using UnityEngine;
#if UNITY_EDITOR // Lets me sleep plz
using Progress = UnityEditor.Progress;
using UnityEditor;
using UnityEditor.Presets;
#endif

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [PublicAPI]
    [ExecuteInEditMode]
    public abstract class ModularAvatarExtensionsIconGeneratorBase : AvatarMaexComponent
    {
        public const string FolderPath = "Assets/ModularAvatarExtensionsIconGenerator";
        protected const int TargetLayer = 21;
        protected const int CaptureWidthAndHeight = 2048;
        protected const int ScaleWidthAndHeight = 256;

        [SerializeField] protected ModularAvatarMenuItem? modularAvatarMenuItem;
        [SerializeField] protected Texture2D? iconTexture;
        [SerializeField] protected List<ShapeKeyData> shapeKeyDatas = new();
        [SerializeField] protected List<GameObject>? objects = new();
        [SerializeField] protected string objectsHash = "";
        [SerializeField] protected string iconName = "";
        [SerializeField] protected int scaleWidth = ScaleWidthAndHeight;
        [SerializeField] protected int scaleHeight = ScaleWidthAndHeight;

        private bool _forceShouldGenerateIcon;
        private bool _shouldGenerateIcon;
#if UNITY_EDITOR
        private const float MinCheckInterval = 2f;
        private const float MaxCheckInterval = 10f;

        // One editor tick for every generator, so N components do not each own a 2 second loop. Idle generators
        // back off towards MaxCheckInterval and snap back on the next inspector change.
        private static readonly HashSet<ModularAvatarExtensionsIconGeneratorBase> CheckQueue = new();
        private static bool _tickerRunning;
        private double _nextCheckTime;
        private float _checkInterval = MinCheckInterval;
        private bool _needsRefresh = true;
        private string _lastIconNameWithLastTime = "";
#endif

        public Texture2D? IconTexture => iconTexture;

#if UNITY_EDITOR
        public Preset? Preset { get; set; }
#endif

        public string IconName => iconName;

        public bool IsFirst => this != null && GetComponents<ModularAvatarExtensionsIconGeneratorBase>().First() == this;

        public ModularAvatarExtensionsIconGeneratorBase? First =>
            this == null ? null : GetComponents<ModularAvatarExtensionsIconGeneratorBase>().First();

#if UNITY_EDITOR
        private static void Queue(ModularAvatarExtensionsIconGeneratorBase generator)
        {
            CheckQueue.Add(generator);
            if (_tickerRunning) return;
            _tickerRunning = true;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (CheckQueue.Count == 0)
            {
                _tickerRunning = false;
                EditorApplication.update -= Tick;
                return;
            }

            // Compiling or importing makes every answer of this tick stale, and the work would only be repeated.
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            foreach (var generator in CheckQueue.ToArray())
            {
                if (generator == null || !generator.enabled || !generator.gameObject.activeSelf ||
                    !generator.gameObject.IsSceneObject())
                {
                    CheckQueue.Remove(generator);
                    continue;
                }

                generator.TickCheck();
            }
        }

        private void TickCheck()
        {
            if (EditorApplication.timeSinceStartup < _nextCheckTime) return;
            if (!gameObject.IsSceneObject() || Utils.IsPlaying) return;

            _nextCheckTime = EditorApplication.timeSinceStartup + _checkInterval;
            _checkInterval = Mathf.Min(_checkInterval + 1f, MaxCheckInterval);

            if (_needsRefresh)
            {
                _needsRefresh = false;
                RefreshCache();
            }

            Check().Forget();
        }

        private void ResetCheckInterval()
        {
            _checkInterval = MinCheckInterval;
            _nextCheckTime = 0;
        }

        /// <summary>Creates the icon folder through the asset database, so the first icon can be written right away.</summary>
        private static void EnsureFolder()
        {
            if (AssetDatabase.IsValidFolder(FolderPath)) return;
            var parent = Path.GetDirectoryName(FolderPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent) || !AssetDatabase.IsValidFolder(parent)) return;
            AssetDatabase.CreateFolder(parent, Path.GetFileName(FolderPath));
        }
#endif

        protected virtual async UniTask Check()
        {
#if UNITY_EDITOR
            if (_shouldGenerateIcon || _forceShouldGenerateIcon)
            {
                _shouldGenerateIcon = false;
                _forceShouldGenerateIcon = false;
                await GenerateIcon();
                ResetCheckInterval();
            }
            else
                _shouldGenerateIcon = ShouldGenerateIcon();

            if (!IsFirst)
            {
                iconTexture = First?.iconTexture;
                iconName = First?.iconName ?? "";
                return;
            }

            if (modularAvatarMenuItem == null || iconTexture == null ||
                iconTexture == modularAvatarMenuItem.PortableControl.Icon) return;

            Undo.RecordObject(modularAvatarMenuItem, "Change Icon");
            modularAvatarMenuItem.PortableControl.Icon = iconTexture;
            EditorUtility.SetDirty(modularAvatarMenuItem);
            ResetCheckInterval();
#endif
        }

        protected override void OnChange()
        {
#if UNITY_EDITOR
            // OnValidate runs on every inspector edit and during imports, so only flag the work here and let the
            // shared tick hash the meshes and touch the asset database once.
            _needsRefresh = true;
            ResetCheckInterval();
            Queue(this);
#endif
        }

        /// <summary>Rebuilds the cached object and shape key lists used by the icon hash.</summary>
        protected void RefreshCache()
        {
#if UNITY_EDITOR
            modularAvatarMenuItem = GetComponent<ModularAvatarMenuItem>();
            var guid = PlayerPrefs.GetString("ModularAvatarExtensionsIconGeneratorPresetGUID", "");
            Preset = AssetDatabase.LoadAssetAtPath<Preset>(AssetDatabase.GUIDToAssetPath(guid));
            if (!gameObject.activeSelf || !gameObject.IsSceneObject() || !IsFirst) return;
            objects = GetAllObjectsFromAllGenerator().Distinct().OrderBy(x => x.name).ToList();
            objectsHash = ListHash(objects.Select(RuntimeUtil.AvatarRootPath));
            shapeKeyDatas = GetAllShapeKeyDatasFromAllGenerator().Distinct().OrderBy(x => x.ShapeKeyName).ToList();
            var pngPath = $"{FolderPath}/{iconName}.png";
            iconTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            iconImporter = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            _lastIconNameWithLastTime =
                ModularAvatarExtensionsIcon.Load($"{FolderPath}/{iconName}.asset")?.iconNameWithLastTime ?? "";
            _shouldGenerateIcon = ShouldGenerateIcon();
#endif
        }

        protected bool ShouldGenerateIcon()
        {
#if UNITY_EDITOR
            // The checks below hash every mesh and read the material timestamps, so they have to come last: only the
            // first generator of a menu item can generate an icon, and nothing outside a scene can.
            if (objects == null || !IsFirst || !gameObject.IsSceneObject())
                return false;

            var meshDatas = objects.Select(obj => new MeshData(obj)).ToArray();
            var newIconName = GetIconName(meshDatas);
            var newIconNameWithLastTime = GetIconNameWithLastTime(meshDatas);
            return (iconName != newIconName || _lastIconNameWithLastTime != newIconNameWithLastTime ||
                    meshDatas.Length > 0 && iconTexture == null);
#else
            return false;
#endif
        }

        public static string ListHash<T>(IEnumerable<T> enumerable) =>
            HashUtils.ComputeHash(enumerable, HashUtils.HashType.SHA1);

        public static string StringHash(params string[] strings) =>
            HashUtils.ComputeHash(string.Join("|", strings), HashUtils.HashType.SHA1);

        public async UniTask ForceGenerateIcon()
        {
            if (!IsFirst) return;
            RefreshCache();
            _forceShouldGenerateIcon = true;
            await Check();
        }

        public static void ForceGenerateAllIcons() => ForceGenerateAllIconsAsync(CancellationToken.None).Forget();

        public static async UniTask ForceGenerateAllIconsAsync() =>
            await ForceGenerateAllIconsAsync(CancellationToken.None);

        public static async UniTask ForceGenerateAllIconsAsync(CancellationToken token)
        {
#if UNITY_EDITOR
            var iconGenerators = FindObjectsOfType<ModularAvatarExtensionsIconGeneratorBase>(true);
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
                Utils.Log(nameof(ModularAvatarExtensionsIconGeneratorBase), "Cancel requested by the user.");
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
                    await iconGenerator.ForceGenerateIcon();
                    await UniTask.Yield(token);
                }

                Progress.Finish(progressId);
            });

            result.OnFailure(ex =>
            {
                if (ex is OperationCanceledException)
                {
                    Progress.Finish(progressId, Progress.Status.Canceled);
                    Utils.LogWarning(nameof(ModularAvatarExtensionsIconGeneratorBase), "Generate was canceled.");
                }
                else
                {
                    Progress.Finish(progressId, Progress.Status.Failed);
                    Utils.LogError(nameof(ModularAvatarExtensionsIconGeneratorBase),
                        $"Generate Error: {ex.Message}\n{ex.StackTrace}");
                }
            });
#endif
        }

        protected async UniTask GenerateIcon()
        {
#if UNITY_EDITOR
            EnsureFolder();
            if (objects == null) return;

            var progressId = Progress.Start(
                "Generate Icon",
                "Generating icon...",
                Progress.Options.Managed | Progress.Options.Indefinite
            );

            var result = await Try.Run(async () =>
            {
                var stopwatch = Stopwatch.StartNew();
                var shapeKeyValues = shapeKeyDatas.GroupBy(x => x.GameObject)
                    .ToDictionary(x => x.Key,
                        x => x.Select(y => new ShapeKeyValue(x.Key, y.ShapeKeyName, y.Value)).ToList());
                var meshDatas = objects.Select(obj => new MeshData(obj))
                    .ToArray();
                var newIconName = GetIconName(meshDatas);
                var newIconNameWithLastTime = GetIconNameWithLastTime(meshDatas);
                var newIconPath = $"{FolderPath}/{newIconName}";
                Progress.Report(progressId, 0, $"Generating: {newIconName}");
                var bytes = SaveMeshAsPng(meshDatas, shapeKeyValues, scaleWidth, scaleHeight);
                if (bytes != null) await File.WriteAllBytesAsync($"{newIconPath}.png", bytes);

                if (stopwatch.ElapsedMilliseconds > 30)
                {
                    await UniTask.Yield();
                    stopwatch.Restart();
                }

                var asset = ModularAvatarExtensionsIcon.GetOrCreate($"{newIconPath}.asset");
                iconName = newIconName;
                asset.iconNameWithLastTime = newIconNameWithLastTime;
                asset.Save();
                _lastIconNameWithLastTime = newIconNameWithLastTime;
                AssetDatabase.ImportAsset($"{newIconPath}.png", ImportAssetOptions.ForceUpdate);
                iconTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{newIconPath}.png");
                iconImporter = AssetImporter.GetAtPath($"{newIconPath}.png") as TextureImporter;
                if (iconImporter == null) return;
                iconImporter.alphaIsTransparency = true;
                iconImporter.alphaSource = TextureImporterAlphaSource.FromInput;
                Preset?.ApplyTo(iconImporter);
                iconImporter.SaveAndReimport();
                if (this != null)
                    EditorUtility.SetDirty(this);
                Progress.Finish(progressId);

                if (modularAvatarMenuItem == null || iconTexture == null ||
                    iconTexture == modularAvatarMenuItem.PortableControl.Icon) return;
                Undo.RecordObject(modularAvatarMenuItem, "Change Icon");
                modularAvatarMenuItem.PortableControl.Icon = iconTexture;
                EditorUtility.SetDirty(modularAvatarMenuItem);

                if (stopwatch.ElapsedMilliseconds > 30)
                    await UniTask.Yield();
            });

            result.OnFailure(ex =>
            {
                Progress.Finish(progressId, Progress.Status.Failed);
                Utils.LogError(nameof(ModularAvatarExtensionsIconGeneratorBase),
                    $"Generate Icon Error: {ex.Message}\n{ex.StackTrace}");
            });
#endif
        }

        protected static void ChangeLayer(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform) ChangeLayer(child.gameObject, layer);
        }

        // Refs: https://github.com/weasel-club/OneClickInventory/blob/main/Editor/Util/IconUtil.cs#L24
        protected static byte[]? SaveMeshAsPng(MeshData[] meshDatas,
            Dictionary<GameObject, List<ShapeKeyValue>> shapeKeyDatas, int scaleWidth, int scaleHeight)
        {
#if UNITY_EDITOR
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
                var clone = Instantiate(meshData.GameObject, tempObj.transform, true);
                clone.SetActive(true);
                if (shapeKeyDatas.TryGetValue(meshData.GameObject, out var shapeKeyValues))
                    cloneShapeKeyDatas.TryAdd(clone.gameObject, shapeKeyValues);
            }

            var renderer = tempObj.GetComponentsInChildren<Renderer>().ToList();
            var newMeshDatas = renderer.Select(r => new MeshData(r.gameObject)).ToList();

            ChangeLayer(tempObj, TargetLayer);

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
            cam.cullingMask = 1 << TargetLayer;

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

            var rt = new RenderTexture(CaptureWidthAndHeight, CaptureWidthAndHeight, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(cam.targetTexture.width, cam.targetTexture.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new(0, 0, cam.targetTexture.width, cam.targetTexture.height), 0, 0);
            tex.alphaIsTransparency = true;
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            DestroyImmediate(rt);
            DestroyImmediate(camObj);
            DestroyImmediate(tempObj);

            var trimTex = tex.TrimTransparentGPU();
            var scaleTex = trimTex.ScaleGPU(scaleWidth, scaleHeight);
            var bytes = scaleTex.EncodeToPNG();
            // The trim and scale helpers may hand back the texture they were given, and Unity treats an already
            // destroyed texture as null, so the same instance is not destroyed twice.
            foreach (var texture in new[]
                     {
                         scaleTex, trimTex, tex
                     })
                if (texture) DestroyImmediate(texture);
            return bytes;
#else
            return null;
#endif
        }

        protected abstract List<GameObject> GetAllObjects();

        protected abstract List<ShapeKeyData> GetAllShapeKeyDatas();

        protected IEnumerable<GameObject> GetAllObjectsFromAllGenerator() =>
            GetComponents<ModularAvatarExtensionsIconGeneratorBase>().SelectMany(x => x.GetAllObjects());

        protected IEnumerable<ShapeKeyData> GetAllShapeKeyDatasFromAllGenerator() =>
            GetComponents<ModularAvatarExtensionsIconGeneratorBase>().SelectMany(x => x.GetAllShapeKeyDatas());

#if UNITY_EDITOR
        private void OnEnable() => Queue(this);

        private void OnDisable() => CheckQueue.Remove(this);

        protected override void OnDestroy() => CheckQueue.Remove(this);
#endif

#if UNITY_EDITOR
        public static async UniTask ApplyPresetToAllIconsAsync(CancellationToken token)
        {
            var guid = PlayerPrefs.GetString("ModularAvatarExtensionsIconGeneratorPresetGUID", "");
            var preset = AssetDatabase.LoadAssetAtPath<Preset>(AssetDatabase.GUIDToAssetPath(guid));
            if (preset == null) return;
            EnsureFolder();
            var paths = Directory.GetFiles(FolderPath, "*.png");
            var total = paths.Length;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var progressId = Progress.Start("Apply Preset To All Icon", "Applying preset to icons...",
                Progress.Options.Managed);

            Progress.RegisterCancelCallback(progressId, () =>
            {
                if (cts.IsCancellationRequested || EditorApplication.isCompiling || EditorApplication.isUpdating)
                    return false;
                Utils.Log(nameof(ModularAvatarExtensionsIconGeneratorBase), "Cancel requested by the user.");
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
                    Utils.LogWarning(nameof(ModularAvatarExtensionsIconGeneratorBase), "Apply was canceled.");
                }
                else
                {
                    Progress.Finish(progressId, Progress.Status.Failed);
                    Utils.LogError(nameof(ModularAvatarExtensionsIconGeneratorBase),
                        $"Apply Error: {ex.Message}\n{ex.StackTrace}");
                }
            });
        }

        public static async UniTask ApplyPresetToAllIconsAsync() =>
            await ApplyPresetToAllIconsAsync(CancellationToken.None);

        public static void ApplyPresetToAllIcons() => ApplyPresetToAllIconsAsync().Forget();
#endif

#if UNITY_EDITOR
        protected static string GetMaterialsSha256WithLastTime(MeshData meshData)
        {
            var guidWithTimes = meshData.Materials.Select(m =>
            {
                var path = AssetDatabase.GetAssetPath(m);
                var guid = AssetDatabase.AssetPathToGUID(path);
                var lastWriteTime = !string.IsNullOrEmpty(path) ? File.GetLastWriteTime(path) : DateTime.MinValue;
                return $"{guid}.{lastWriteTime:yyyyMMddHHmmss}";
            });
            return ListHash(guidWithTimes);
        }

        protected static string GetMaterialsSha256(MeshData meshData)
        {
            var guidWithTimes = meshData.Materials.Select(m =>
            {
                var path = AssetDatabase.GetAssetPath(m);
                var guid = AssetDatabase.AssetPathToGUID(path);
                return guid;
            });
            return ListHash(guidWithTimes);
        }

        protected static string GetAssetPathFromMesh(MeshData meshData)
        {
            var path = AssetDatabase.GetAssetPath(meshData.Mesh);
            var fbxPath = AssetDatabase.GetAssetPath(AssetDatabase.LoadMainAssetAtPath(path));
            return fbxPath;
        }

        protected static string? GetFBXAssetSha256WithLastTime(MeshData meshData)
        {
            if (meshData.Mesh == null) return null;
            var assetPath = GetAssetPathFromMesh(meshData);
            if (string.IsNullOrEmpty(assetPath)) return null;
            var assetGuid = AssetDatabase.AssetPathToGUID(assetPath);
            var lastWriteTime = File.GetLastWriteTime(assetPath);
            return $"{assetGuid}.{lastWriteTime:yyyyMMddHHmmss}";
        }

        protected static string? GetFBXAssetSha256(MeshData meshData)
        {
            if (meshData.Mesh == null) return null;
            var assetPath = GetAssetPathFromMesh(meshData);
            if (string.IsNullOrEmpty(assetPath)) return null;
            var assetGuid = AssetDatabase.AssetPathToGUID(assetPath);
            return assetGuid;
        }

        protected string GetIconNameWithLastTime(MeshData[] meshData2)
        {
            var iconNames = meshData2.Select(meshData =>
            {
                if (meshData.Mesh == null) return "";
                var fbxAssetGuid = GetFBXAssetSha256WithLastTime(meshData);
                var matsSha256 = GetMaterialsSha256WithLastTime(meshData);
                return $"{fbxAssetGuid}.{meshData.Mesh?.name}.{matsSha256}";
            });
            return StringHash(iconNames.ListString(),
                shapeKeyDatas.Select(x => $"{RuntimeUtil.AvatarRootPath(x.GameObject)}/{x.ShapeKeyName}/{x.Value}")
                    .ListString());
        }

        protected string GetIconName(MeshData[] meshData2)
        {
            var iconNames = meshData2.Select(meshData =>
            {
                if (meshData.Mesh == null) return "";
                var fbxAssetGuid = GetFBXAssetSha256(meshData);
                var matsSha256 = GetMaterialsSha256(meshData);
                return $"{fbxAssetGuid}.{meshData.Mesh?.name}.{matsSha256}";
            });
            return StringHash(iconNames.ListString(),
                shapeKeyDatas.Select(x => $"{RuntimeUtil.AvatarRootPath(x.GameObject)}/{x.ShapeKeyName}/{x.Value}")
                    .ListString());
        }

        [SerializeField] protected TextureImporter? iconImporter;
#endif
    }
}