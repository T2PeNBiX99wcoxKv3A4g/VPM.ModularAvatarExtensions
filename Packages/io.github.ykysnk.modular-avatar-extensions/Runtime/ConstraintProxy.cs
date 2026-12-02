#if UNITY_EDITOR
using System.Diagnostics.CodeAnalysis;
using io.github.ykysnk.utils.NonUdon.Reflection;
using JetBrains.Annotations;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [PublicAPI]
    public class ConstraintProxy
    {
        private readonly PropertyAccess _constraintActive;

        public ConstraintProxy(Component component, string propertyName = nameof(constraintActive)) =>
            _constraintActive = Reflect.For(component).Property(propertyName);

        [SuppressMessage("ReSharper", "InconsistentNaming")]
        public bool constraintActive
        {
            get => _constraintActive.Get<bool>();
            set => _constraintActive.Set(value);
        }
    }
}
#endif
