using io.github.ykysnk.utils.Extensions;
using io.github.ykysnk.utils.NonUdon;
using UnityEngine;

namespace io.github.ykysnk.ModularAvatarExtensions
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Modular Avatar EX/MAEX Transform Lock")]
    [ExecuteInEditMode]
    public class ModularAvatarExtensionsTransformLock : AvatarMaexComponent
    {
        public bool isLock;
        public Vector3 lockPosition = Vector3.zero;
        public Vector3 lockRotation = Vector3.zero;
        public Vector3 lockScale = Vector3.one;
        public BooleanVector3 isLockPosition = BooleanVector3.True;
        public BooleanVector3 isLockRotation = BooleanVector3.True;
        public BooleanVector3 isLockScale = BooleanVector3.True;

        private void Update()
        {
            if (!gameObject.IsSceneObject() || !isLock) return;

            var oldPosition = transform.localPosition;
            var newPosition = oldPosition;

            if (isLockPosition.x) newPosition.x = lockPosition.x;
            if (isLockPosition.y) newPosition.y = lockPosition.y;
            if (isLockPosition.z) newPosition.z = lockPosition.z;

            if (newPosition != oldPosition) transform.localPosition = newPosition;

            var oldRotation = transform.localEulerAngles;
            var newRotation = oldRotation;

            // localEulerAngles reads back in [0, 360), so a stored negative angle (or 360) would never compare equal and
            // would rewrite the transform, dirtying the scene, on every update.
            if (isLockRotation.x) newRotation.x = Mathf.Repeat(lockRotation.x, 360f);
            if (isLockRotation.y) newRotation.y = Mathf.Repeat(lockRotation.y, 360f);
            if (isLockRotation.z) newRotation.z = Mathf.Repeat(lockRotation.z, 360f);

            if (newRotation != oldRotation) transform.localEulerAngles = newRotation;

            var oldScale = transform.localScale;
            var newScale = oldScale;

            if (isLockScale.x) newScale.x = lockScale.x;
            if (isLockScale.y) newScale.y = lockScale.y;
            if (isLockScale.z) newScale.z = lockScale.z;

            if (newScale != oldScale) transform.localScale = newScale;
        }

        public void ActivateConstraint()
        {
            lockPosition = transform.localPosition;
            lockRotation = transform.localEulerAngles;
            lockScale = transform.localScale;
            isLock = true;
        }

        public void ZeroConstraint()
        {
            lockPosition = Vector3.zero;
            lockRotation = Vector3.zero;
            lockScale = Vector3.one;
            isLock = true;
        }
    }
}