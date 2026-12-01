using System;
using System.Linq;
using io.github.ykysnk.Localization.Editor;
using io.github.ykysnk.ModularAvatarExtensions.Editor.UIElements;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor
{
    [CustomEditor(typeof(ModularAvatarExtensionsTransformLock))]
    [CanEditMultipleObjects]
    internal class TransformLockEditor : MaexEditor
    {
        private const string IsLockProp = "isLock";
        private const string LockPositionProp = "lockPosition";
        private const string LockRotationProp = "lockRotation";
        private const string LockScaleProp = "lockScale";
        private const string IsLockPositionProp = "isLockPosition";
        private const string IsLockRotationProp = "isLockRotation";
        private const string IsLockScaleProp = "isLockScale";

        [SerializeField] private VisualTreeAsset? uxml;

        private SerializedProperty? _isLock;
        private SerializedProperty? _isLockPosition;
        private SerializedProperty? _isLockRotation;
        private SerializedProperty? _isLockScale;
        private SerializedProperty? _lockPosition;
        private SerializedProperty? _lockRotation;
        private SerializedProperty? _lockScale;

        protected override void OnEnable()
        {
            _isLock = serializedObject.FindProperty(IsLockProp);
            _lockPosition = serializedObject.FindProperty(LockPositionProp);
            _lockRotation = serializedObject.FindProperty(LockRotationProp);
            _lockScale = serializedObject.FindProperty(LockScaleProp);
            _isLockPosition = serializedObject.FindProperty(IsLockPositionProp);
            _isLockRotation = serializedObject.FindProperty(IsLockRotationProp);
            _isLockScale = serializedObject.FindProperty(IsLockScaleProp);
        }

        protected override VisualElement CreateInnerInspectorGUI()
        {
            var tree = uxml!.CloneTree();

            tree.Q<Button>("activate").clicked += () => ApplyFromButton("Activate Transform Lock",
                transformLock => transformLock.ActivateConstraint(), tree);
            tree.Q<Button>("zero").clicked += () => ApplyFromButton("Zero Transform Lock",
                transformLock => transformLock.ZeroConstraint(), tree);

            MaexSectionState.Bind(tree, targets.OfType<AvatarMaexComponent>());

            return tree;
        }

        private void ApplyFromButton(string undoName, Action<ModularAvatarExtensionsTransformLock> action,
            VisualElement tree)
        {
            ApplyToTargets(undoName, action);

            // The buttons write the fields on the components themselves, so the serialized copy the bound fields read
            // from is stale until it is refreshed and the tree is bound to it again.
            serializedObject.Update();
            tree.Bind(serializedObject);
        }

        private void ApplyToTargets(string undoName, Action<ModularAvatarExtensionsTransformLock> action)
        {
            foreach (var transformLock in targets.OfType<ModularAvatarExtensionsTransformLock>())
            {
                Undo.RecordObject(transformLock, undoName);
                action(transformLock);
                EditorUtility.SetDirty(transformLock);
            }
        }

        protected override void OnInnerInspectorGUI()
        {
            EditorGUILayout.BeginHorizontal();

            var activateButton = GUILayout.Button("label.transform_lock.activate_button".G());
            var zeroButton = GUILayout.Button("label.transform_lock.zero_button".G());

            EditorGUILayout.EndHorizontal();

            if (activateButton)
                ApplyToTargets("Activate Transform Lock", transformLock => transformLock.ActivateConstraint());
            else if (zeroButton)
                ApplyToTargets("Zero Transform Lock", transformLock => transformLock.ZeroConstraint());

            EditorGUILayout.PropertyField(_isLock, "label.transform_lock.is_lock".G());
            EditorGUILayout.PropertyField(_lockPosition, "label.transform_lock.lock_position".G());
            EditorGUILayout.PropertyField(_lockRotation, "label.transform_lock.lock_rotation".G());
            EditorGUILayout.PropertyField(_lockScale, "label.transform_lock.lock_scale".G());
            EditorGUILayout.PropertyField(_isLockPosition, "label.transform_lock.is_lock_position".G());
            EditorGUILayout.PropertyField(_isLockRotation, "label.transform_lock.is_lock_rotation".G());
            EditorGUILayout.PropertyField(_isLockScale, "label.transform_lock.is_lock_scale".G());
            EditorGUILayout.HelpBox("label.transform_lock.warning".S(), MessageType.Warning, true);
        }
    }
}
