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

        /// <summary>How much this source contributes. Not clamped to 0..1 while this source's Free Edit is on.</summary>
        public float weight = 1;

        /// <summary>Lets this source's weight be typed as any value instead of being limited to 0..1.</summary>
        public bool freeEdit;

        /// <summary>Offset from the source, read by parent constraints only.</summary>
        public Vector3 positionOffset;

        /// <summary>Rotation offset from the source, read by parent constraints only.</summary>
        public Vector3 rotationOffset;
    }
}