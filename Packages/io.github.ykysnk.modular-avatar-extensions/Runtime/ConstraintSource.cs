using System;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     One source of a <see cref="ModularAvatarExtensionsConstraintBase" />: the object to read the value from and how
    ///     much it contributes.
    /// </summary>
    [Serializable]
    public class ConstraintSource
    {
        /// <summary>Object to read from. Resolved after the other build steps moved the hierarchy around.</summary>
        public AvatarObjectReference? source;

        /// <summary>How much this source contributes, 0 to 1.</summary>
        [Range(0f, 1f)] public float weight = 1;

        /// <summary>Offset from the source, read by parent constraints only.</summary>
        public Vector3 positionOffset;

        /// <summary>Rotation offset from the source, read by parent constraints only.</summary>
        public Vector3 rotationOffset;
    }
}
