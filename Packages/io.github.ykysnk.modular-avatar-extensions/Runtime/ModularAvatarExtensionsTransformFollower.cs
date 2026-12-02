using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Transform Follower")]
    [ExecuteInEditMode]
    public class ModularAvatarExtensionsTransformFollower : AvatarMaexComponent
    {
        /// <summary>Whether the object follows at all. Turning it off leaves the object where it is.</summary>
        public bool isActive = true;

        /// <summary>
        ///     Keeps the offsets as they are, so the follower goes on putting the object where they say. While this is
        ///     off the offsets follow the object, the way the constraint wrappers behave: moving it in the editor keeps
        ///     it where it was put instead of being overwritten by the next update.
        /// </summary>
        public bool isLock;

        public AvatarObjectReference? reference;
        public Vector3 positionOffset = Vector3.zero;
        public Vector3 rotationOffset = Vector3.zero;
        public Vector3 scaleOffset = Vector3.one;
        public BooleanVector3 isLockPosition = BooleanVector3.True;
        public BooleanVector3 isLockRotation = BooleanVector3.True;
        public BooleanVector3 isLockScale = BooleanVector3.True;
        [SerializeField] [Range(0, 6)] private int positionDecimals = 4;
        [SerializeField] [Range(0, 6)] private int rotationDecimals = 4;
        [SerializeField] [Range(0, 6)] private int scaleDecimals = 4;

        private Vector3 _appliedPosition;
        private Quaternion _appliedRotation;
        private Vector3 _appliedScale;
        private bool _hasApplied;

        private void Update()
        {
            if (!gameObject.IsSceneObject() || !isActive) return;

            var target = reference?.Get(this)?.transform;
            if (target == null) return;

            // Unlocked, the offsets belong to the object: a move made in the editor is kept by baking it into them,
            // which is what the constraint wrappers do. Locked, the offsets stay and the follower drives the object.
            if (!isLock && _hasApplied && WasMovedSinceLastApply()) RebakeOffsets(target);

            Apply(target);

            _appliedPosition = transform.position;
            _appliedRotation = transform.rotation;
            _appliedScale = transform.lossyScale;
            _hasApplied = true;
        }

        private void Apply(Transform target)
        {
            // Everything is read the way a child of the target would read it: the position offset is turned and scaled
            // by the target, the rotation offset is turned by it, and the scale offset multiplies it.
            var objPosition = target.TransformPoint(positionOffset).Round(positionDecimals);
            var oldPosition = transform.position.Round(positionDecimals);
            var newPosition = oldPosition;

            if (isLockPosition.x) newPosition.x = objPosition.x;
            if (isLockPosition.y) newPosition.y = objPosition.y;
            if (isLockPosition.z) newPosition.z = objPosition.z;

            if (!newPosition.Equals(oldPosition)) transform.position = newPosition;

            var objRotation = (target.rotation * Quaternion.Euler(rotationOffset)).eulerAngles.Round(rotationDecimals);
            var oldRotation = transform.eulerAngles.Round(rotationDecimals);
            var newRotation = oldRotation;

            if (isLockRotation.x) newRotation.x = objRotation.x;
            if (isLockRotation.y) newRotation.y = objRotation.y;
            if (isLockRotation.z) newRotation.z = objRotation.z;

            // Euler angles wrap at 360, so 359.9999 and 0.0001 are the same rotation; comparing the numbers directly
            // would write the transform on every update and keep the object dirty.
            var tolerance = Mathf.Pow(10f, -rotationDecimals) * 0.5f;
            if (Mathf.Abs(Mathf.DeltaAngle(oldRotation.x, newRotation.x)) > tolerance ||
                Mathf.Abs(Mathf.DeltaAngle(oldRotation.y, newRotation.y)) > tolerance ||
                Mathf.Abs(Mathf.DeltaAngle(oldRotation.z, newRotation.z)) > tolerance)
                transform.eulerAngles = newRotation;

            // Scale is a world-space ratio (that is what RebakeOffsets stores), so it has to be read and written through
            // the lossy scale: using the target's local scale here would only be right while both parents have a scale
            // of one.
            var objScale = Vector3.Scale(target.lossyScale, scaleOffset).Round(scaleDecimals);
            var oldScale = transform.lossyScale.Round(scaleDecimals);
            var newScale = oldScale;

            if (isLockScale.x) newScale.x = objScale.x;
            if (isLockScale.y) newScale.y = objScale.y;
            if (isLockScale.z) newScale.z = objScale.z;

            if (!newScale.Equals(oldScale)) transform.SetLossyScale(newScale);
        }

        /// <summary>
        ///     Whether the object was moved by something else since the last update. The thresholds sit above the noise
        ///     of reading a world transform back after writing it, so an update that writes the same value never counts.
        /// </summary>
        private bool WasMovedSinceLastApply() =>
            (transform.position - _appliedPosition).sqrMagnitude > 1e-8f ||
            Quaternion.Angle(transform.rotation, _appliedRotation) > 1e-3f ||
            (transform.lossyScale - _appliedScale).sqrMagnitude > 1e-8f;

        /// <summary>Stores the offsets that put the object where it is now, relative to the target.</summary>
        private void RebakeOffsets(Transform target)
        {
            positionOffset = target.InverseTransformPoint(transform.position).Round(positionDecimals);
            rotationOffset = (Quaternion.Inverse(target.rotation) * transform.rotation).eulerAngles.DeltaAngle()
                .Round(rotationDecimals);
            scaleOffset = transform.lossyScale.Divide(target.lossyScale).Round(scaleDecimals);
        }

        protected override void OnChange() => FindBoneProxy();

        private void FindBoneProxy()
        {
            var boneProxy = GetComponent<ModularAvatarBoneProxy>();
            if (boneProxy == null || boneProxy.target == null) return;
            if (reference != null)
                reference.Set(boneProxy.target.gameObject);
            else
                reference = new(boneProxy.target.gameObject);

            boneProxy.attachmentMode = BoneProxyAttachmentMode.AsChildKeepWorldPose;
        }

        public void ActivateConstraint()
        {
            FindBoneProxy();
            var target = reference?.Get(this)?.transform;
            if (target == null) return;
            RebakeOffsets(target);
            isActive = true;
            isLock = true;
        }

        public void ZeroConstraint()
        {
            FindBoneProxy();
            positionOffset = Vector3.zero;
            rotationOffset = Vector3.zero;
            scaleOffset = Vector3.one;
            isActive = true;
            isLock = true;
        }
    }
}
