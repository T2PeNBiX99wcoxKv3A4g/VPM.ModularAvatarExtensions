using System.Collections.Generic;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     Base of the constraint components of this package.
    ///     <para>
    ///         They exist so a constraint can be authored before the build decides what it becomes: the build turns every
    ///         one of them into the matching VRChat constraint, or into a Unity constraint when the VRChat SDK is missing.
    ///         Because they are only a wrapper, they hold everything either of those components can.
    ///     </para>
    /// </summary>
    public abstract class ModularAvatarExtensionsConstraintBase : AvatarMaexComponent
    {
        /// <summary>Whether the constraint is solved at all.</summary>
        public bool isActive = true;

        /// <summary>Overall weight of the constraint, 0 to 1.</summary>
        [Range(0f, 1f)] public float weight = 1;

        /// <summary>Stops the constraint from changing the value, keeping what it currently holds.</summary>
        public bool locked;

        /// <summary>Solve in the local space of the constrained object instead of world space. VRChat only.</summary>
        public bool solveInLocalSpace;

        /// <summary>Ignore the parent's movement while the constraint runs. VRChat only.</summary>
        public bool freezeToWorld;

        /// <summary>Recompute the offsets once the constraint is unfrozen again. VRChat only.</summary>
        public bool rebakeOffsetsWhenUnfrozen;

        /// <summary>How much the constraint smooths between frames, 0 for none. VRChat only.</summary>
        [Range(0f, 1f)] public float smoothingFactor;

        /// <summary>Object the constraint is solved for. Empty means the object the component sits on. VRChat only.</summary>
        public AvatarObjectReference? targetTransform;

        /// <summary>Objects the constrained value is taken from.</summary>
        public List<ConstraintSource> sources = new();
    }
}
