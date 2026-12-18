using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using nadena.dev.ndmf;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.PluginDefinition
{
    // Copy from nadena.dev.modular_avatar.core.editor.ModularAvatarContext
    internal class ModularAvatarExtensionsContext : IExtensionContext
    {
        private readonly Dictionary<Type, object> _sharedData = new();
        private Retained _retained = null!;
        private IDisposable? _toDispose;
        internal MaexBuildContext? BuildContext { get; private set; }

        public void OnActivate(BuildContext context)
        {
            BuildContext ??= new(context);
            _retained = context.GetState<Retained>();
        }

        public void OnDeactivate(BuildContext context)
        {
            _toDispose?.Dispose();
            _toDispose = null;
        }

        [PublicAPI]
        public void AddComponent(AvatarMaexComponent component, string? path)
        {
            if (component == null) return;
            _retained.ComponentFullPathProps[component] = path ?? component.name;
        }

        /// <summary>
        ///     Returns the shared instance of <typeparamref name="T" /> for this build, creating it on first use.
        ///     The same context instance is used by every pass of the build.
        /// </summary>
        internal T GetSharedData<T>() where T : class, new()
        {
            if (_sharedData.TryGetValue(typeof(T), out var data)) return (T)data;
            var created = new T();
            _sharedData[typeof(T)] = created;
            return created;
        }

        /// <summary>Reads shared data without creating it.</summary>
        internal bool TryGetSharedData<T>(out T? data) where T : class
        {
            if (!_sharedData.TryGetValue(typeof(T), out var existing))
            {
                data = null;
                return false;
            }

            data = (T)existing;
            return true;
        }

        /// <summary>Replaces the shared instance of <typeparamref name="T" />.</summary>
        internal void SetSharedData<T>(T data) where T : class
        {
            _sharedData[typeof(T)] = data ?? throw new ArgumentNullException(nameof(data));
        }

        public class Retained
        {
            public readonly Dictionary<AvatarMaexComponent, string> ComponentFullPathProps = new();
        }
    }
}
