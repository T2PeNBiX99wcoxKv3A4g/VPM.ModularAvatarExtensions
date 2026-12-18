#if MAEX_VRCSDK3_BASE
using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    /// <summary>
    ///     A head chop that is built into a <see cref="VRCHeadChop" />. The values are the ones the VRChat component has,
    ///     but every target bone transform is an <see cref="AvatarObjectReference" />, so it keeps pointing at the right
    ///     object while the avatar is edited and resolves to a real transform when the avatar is built.
    /// </summary>
    [AddComponentMenu("Modular Avatar EX/MAEX Head Chop")]
    [DisallowMultipleComponent]
    [PublicAPI]
    public class ModularAvatarExtensionsHeadChop : AvatarMaexComponent
    {
        /// <summary>One bone the head chop scales, with its own factor and apply condition.</summary>
        [Serializable]
        public class HeadChopBone
        {
            /// <summary>The bone to scale. The build resolves this reference to its transform.</summary>
            public AvatarObjectReference transform = new();

            /// <summary>How far the bone scales, from 0 (fully scaled away) to 1 (its usual scale).</summary>
            [Range(0f, 1f)]
            public float scaleFactor;

            /// <summary>When the bone is scaled.</summary>
            public VRCHeadChop.HeadChopBone.ApplyCondition applyCondition;
        }

        /// <summary>The bones scaled by this component.</summary>
        public List<HeadChopBone> targetBones = new();

        /// <summary>Factor applied to every targeted bone, from 0 (all scaled away) to 1 (their own factors win).</summary>
        [Range(0f, 1f)]
        public float globalScaleFactor = 1f;
    }
}
#endif
