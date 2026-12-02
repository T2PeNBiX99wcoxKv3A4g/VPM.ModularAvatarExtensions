#if UNITY_EDITOR
using System.Diagnostics.CodeAnalysis;
using io.github.ykysnk.utils.NonUdon.Reflection;
using JetBrains.Annotations;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [PublicAPI]
    public class RootTransformProxy
    {
        private readonly FieldAccess _rootTransform;

        public RootTransformProxy(Component component, string fieldName = nameof(rootTransform)) =>
            _rootTransform = Reflect.For(component).Field(fieldName);

        [SuppressMessage("ReSharper", "InconsistentNaming")]
        public Transform? rootTransform
        {
            get => _rootTransform.Get<Transform>();
            set => _rootTransform.Set(value);
        }
    }
}
#endif
