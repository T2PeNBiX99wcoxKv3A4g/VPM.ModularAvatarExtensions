using System;
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsTransformFollower))]
    [CanEditMultipleObjects]
    internal class TransformFollowerEditor : MaexEditor
    {
        private const string IsLockProp = "isLock";
        private const string ReferenceProp = "reference";
        private const string PositionOffsetProp = "positionOffset";
        private const string RotationOffsetProp = "rotationOffset";
        private const string ScaleOffsetProp = "scaleOffset";
        private const string IsLockPositionProp = "isLockPosition";
        private const string IsLockRotationProp = "isLockRotation";
        private const string IsLockScaleProp = "isLockScale";
        private const string PositionDecimalsProp = "positionDecimals";
        private const string RotationDecimalsProp = "rotationDecimals";
        private const string ScaleDecimalsProp = "scaleDecimals";

        [SerializeField] private VisualTreeAsset? uxml;

        private SerializedProperty? _isLock;
        private SerializedProperty? _isLockPosition;
        private SerializedProperty? _isLockRotation;
        private SerializedProperty? _isLockScale;
        private SerializedProperty? _positionDecimals;
        private SerializedProperty? _positionOffset;
        private SerializedProperty? _reference;
        private SerializedProperty? _rotationDecimals;
        private SerializedProperty? _rotationOffset;
        private SerializedProperty? _scaleDecimals;
        private SerializedProperty? _scaleOffset;

        protected override void OnEnable()
        {
            _isLock = serializedObject.FindProperty(IsLockProp);
            _reference = serializedObject.FindProperty(ReferenceProp);
            _positionOffset = serializedObject.FindProperty(PositionOffsetProp);
            _rotationOffset = serializedObject.FindProperty(RotationOffsetProp);
            _scaleOffset = serializedObject.FindProperty(ScaleOffsetProp);
            _isLockPosition = serializedObject.FindProperty(IsLockPositionProp);
            _isLockRotation = serializedObject.FindProperty(IsLockRotationProp);
            _isLockScale = serializedObject.FindProperty(IsLockScaleProp);
            _positionDecimals = serializedObject.FindProperty(PositionDecimalsProp);
            _rotationDecimals = serializedObject.FindProperty(RotationDecimalsProp);
            _scaleDecimals = serializedObject.FindProperty(ScaleDecimalsProp);
        }

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();

            tree.Q<Button>("activate").clicked += () => ApplyFromButton("Activate Transform Follower",
                follower => follower.ActivateConstraint(), tree);
            tree.Q<Button>("zero").clicked += () => ApplyFromButton("Zero Transform Follower",
                follower => follower.ZeroConstraint(), tree);

            // The Bone Proxy can be added or removed while the inspector stays open.
            tree.schedule.Execute(() => SetBoneProxyInfo(tree)).Every(100);
            SetBoneProxyInfo(tree);

            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());

            return tree;
        }

        private void ApplyFromButton(string undoName, Action<ModularAvatarExtensionsTransformFollower> action,
            VisualElement tree)
        {
            ApplyToTargets(undoName, action);

            // The buttons write the fields on the components themselves, so the serialized copy the bound fields read
            // from is stale until it is refreshed and the tree is bound to it again.
            serializedObject.Update();
            tree.Bind(serializedObject);
            SetBoneProxyInfo(tree);
        }

        private void ApplyToTargets(string undoName, Action<ModularAvatarExtensionsTransformFollower> action)
        {
            foreach (var follower in targets.OfType<ModularAvatarExtensionsTransformFollower>())
            {
                Undo.RecordObject(follower, undoName);
                action(follower);
                EditorUtility.SetDirty(follower);
            }
        }

        /// <summary>
        ///     The target comes from the Bone Proxy when there is one, so the reference field would only overwrite it.
        /// </summary>
        private void SetBoneProxyInfo(VisualElement tree)
        {
            if (target is not ModularAvatarExtensionsTransformFollower follower) return;

            var hasBoneProxy = follower.GetComponent<ModularAvatarBoneProxy>() != null &&
                               follower.reference is { referencePath: not null };

            // The reference is not a plain property field here: it may have been replaced by the reference field this
            // package draws, so the element is looked up by name.
            var reference = tree.Q("reference");
            if (reference != null)
                reference.style.display = hasBoneProxy ? DisplayStyle.None : DisplayStyle.Flex;

            var info = tree.Q<HelpBox>("boneProxyInfo");
            if (info != null)
                info.style.display = hasBoneProxy ? DisplayStyle.Flex : DisplayStyle.None;
        }

        protected override void OnInnerInspectorGUI()
        {
            var transformFollower = (ModularAvatarExtensionsTransformFollower)target;

            EditorGUILayout.BeginHorizontal();

            var activateButton = GUILayout.Button("label.transform_follower.activate_button".G());
            var zeroButton = GUILayout.Button("label.transform_follower.zero_button".G());

            EditorGUILayout.EndHorizontal();

            if (activateButton)
                ApplyToTargets("Activate Transform Follower", follower => follower.ActivateConstraint());
            else if (zeroButton)
                ApplyToTargets("Zero Transform Follower", follower => follower.ZeroConstraint());

            EditorGUILayout.PropertyField(_isLock, "label.transform_follower.is_lock".G());

            if (transformFollower.GetComponent<ModularAvatarBoneProxy>() != null &&
                transformFollower.reference is { referencePath: not null })
                EditorGUILayout.HelpBox("label.transform_follower.bone_proxy_found".S(), MessageType.Info, true);
            else
                EditorGUILayout.PropertyField(_reference, "label.transform_follower.reference".G());

            EditorGUILayout.PropertyField(_positionOffset, "label.transform_follower.position_offset".G());
            EditorGUILayout.PropertyField(_rotationOffset, "label.transform_follower.rotation_offset".G());
            EditorGUILayout.PropertyField(_scaleOffset, "label.transform_follower.scale_offset".G());
            EditorGUILayout.PropertyField(_isLockPosition, "label.transform_follower.is_lock_position".G());
            EditorGUILayout.PropertyField(_isLockRotation, "label.transform_follower.is_lock_rotation".G());
            EditorGUILayout.PropertyField(_isLockScale, "label.transform_follower.is_lock_scale".G());
            EditorGUILayout.PropertyField(_positionDecimals, "label.transform_follower.position_decimals".G());
            EditorGUILayout.PropertyField(_rotationDecimals, "label.transform_follower.rotation_decimals".G());
            EditorGUILayout.PropertyField(_scaleDecimals, "label.transform_follower.scale_decimals".G());
            EditorGUILayout.HelpBox("label.transform_follower.warning".S(), MessageType.Warning, true);
        }
    }
}