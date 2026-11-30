using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using io.github.ykysnk.utils;
using io.github.ykysnk.utils.NonUdon;
using JetBrains.Annotations;
using nadena.dev.modular_avatar.core;
using UnityEngine;

[assembly: InternalsVisibleTo("io.github.ykysnk.modular-avatar-extensions.Editor")]

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     Serialized state and data providers of an icon generator. Everything that hashes meshes, renders the icon or
    ///     touches the asset database lives in the editor assembly, in
    ///     <c>io.github.ykysnk.ModularAvatarExtensions.Editor.IconGeneratorEditorLogic</c>.
    /// </summary>
    [PublicAPI]
    [ExecuteInEditMode]
    public abstract class ModularAvatarExtensionsIconGeneratorBase : AvatarMaexComponent
    {
        public const string FolderPath = "Assets/ModularAvatarExtensionsIconGenerator";
        internal const int TargetLayer = 21;
        internal const int CaptureWidthAndHeight = 2048;
        protected const int ScaleWidthAndHeight = 256;

        [SerializeField] protected internal ModularAvatarMenuItem? modularAvatarMenuItem;
        [SerializeField] protected internal Texture2D? iconTexture;
        [SerializeField] protected internal List<ShapeKeyData> shapeKeyDatas = new();
        [SerializeField] protected internal List<GameObject>? objects = new();
        [SerializeField] protected internal string objectsHash = "";
        [SerializeField] protected internal string iconName = "";
        [SerializeField] protected internal int scaleWidth = ScaleWidthAndHeight;
        [SerializeField] protected internal int scaleHeight = ScaleWidthAndHeight;

        public Texture2D? IconTexture => iconTexture;

        public string IconName => iconName;

        public bool IsFirst => this != null && GetComponents<ModularAvatarExtensionsIconGeneratorBase>().First() == this;

        public ModularAvatarExtensionsIconGeneratorBase? First =>
            this == null ? null : GetComponents<ModularAvatarExtensionsIconGeneratorBase>().First();

        public static string ListHash<T>(IEnumerable<T> enumerable) =>
            HashUtils.ComputeHash(enumerable, HashUtils.HashType.SHA1);

        public static string StringHash(params string[] strings) =>
            HashUtils.ComputeHash(string.Join("|", strings), HashUtils.HashType.SHA1);

        /// <summary>Objects this generator draws into the icon.</summary>
        protected internal abstract List<GameObject> GetAllObjects();

        /// <summary>Shape keys this generator applies before drawing the icon.</summary>
        protected internal abstract List<ShapeKeyData> GetAllShapeKeyDatas();

        /// <summary>
        ///     Called by the editor tick before it decides whether to generate an icon, so a subclass can refresh the
        ///     data it derives from other components.
        /// </summary>
        protected internal virtual void OnBeforeEditorCheck()
        {
        }

        protected override void OnChange() => IconGeneratorEditorBridge.RaiseChanged(this);

        private void OnEnable() => IconGeneratorEditorBridge.RaiseEnabled(this);

        private void OnDisable() => IconGeneratorEditorBridge.RaiseDisabled(this);

        protected override void OnDestroy() => IconGeneratorEditorBridge.RaiseDisabled(this);
    }

    /// <summary>
    ///     Notifications the editor-only icon generator logic subscribes to. They exist in the runtime assembly so the
    ///     components do not have to reference the editor assembly.
    /// </summary>
    internal static class IconGeneratorEditorBridge
    {
        internal static event Action<AvatarMaexComponent>? Changed;
        internal static event Action<AvatarMaexComponent>? Enabled;
        internal static event Action<AvatarMaexComponent>? Disabled;

        internal static void RaiseChanged(AvatarMaexComponent component) => Changed?.Invoke(component);

        internal static void RaiseEnabled(AvatarMaexComponent component) => Enabled?.Invoke(component);

        internal static void RaiseDisabled(AvatarMaexComponent component) => Disabled?.Invoke(component);
    }
}
