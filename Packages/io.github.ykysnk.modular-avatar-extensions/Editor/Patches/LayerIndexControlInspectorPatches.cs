using System;
using System.Reflection;
using HarmonyLib;
using io.github.ykysnk.utils.Editor.Patches;
using io.github.ykysnk.utils.NonUdon;
using JetBrains.Annotations;
using UnityEngine.UIElements;
using InspectorEditor = UnityEditor.Editor;

namespace io.github.ykysnk.ModularAvatarExtensions.Editor.Patches
{
    /// <summary>
    ///     Lets the UI Toolkit inspector of a layer index control render inside Unity's Animator state machine
    ///     inspector. That inspector calls <see cref="InspectorEditor.OnInspectorGUI" /> for every behaviour, so the UI
    ///     Toolkit tree never gets a chance to run; asking the inspector for its UI Toolkit root instead gives the
    ///     behaviour editor the same host as the other inspectors of this package.
    /// </summary>
    internal class LayerIndexControlInspectorPatches : Patch<LayerIndexControlInspectorPatches>
    {
        protected override void Execute(Harmony harmony)
        {
        }

        [UsedImplicitly]
        private class CreateInspectorGUI : PatchMethod<CreateInspectorGUI>
        {
            private static readonly MethodInfo? Target =
                ReflectionUtils.FindMethod(typeof(InspectorEditor), nameof(InspectorEditor.CreateInspectorGUI));

            public override MethodInfo? TargetMethod => Target;
            public override string PostfixMethod => nameof(Postfix);

            private static void Postfix(InspectorEditor __instance, ref VisualElement? __result)
            {
                if (__result != null || __instance == null) return;

                try
                {
                    var view = LayerIndexControlStateMachineInspector.Create(__instance);
                    if (view != null) __result = view;
                }
                catch (Exception e)
                {
                    LogWarning2($"Falling back to the IMGUI inspector: {e.Message}");
                }
            }
        }
    }
}