using Cinemachine;
using HarmonyLib;
using UnityEngine;

namespace FirstPersonCameraContinued
{
    internal sealed class NativeCameraExitBlend : MonoBehaviour
    {
        private Camera? output;
        private ICinemachineCamera? destination;
        private float duration;

        internal void Request(Camera camera, ICinemachineCamera? nativeCamera, float blendDuration)
        {
            output = camera;
            destination = nativeCamera;
            duration = blendDuration;
        }

        internal void Clear()
        {
            output = null;
            destination = null;
        }

        internal bool TryTake(CinemachineBrain brain, ICinemachineCamera target, out float blendDuration)
        {
            blendDuration = duration;
            if (output == null || destination == null || brain.OutputCamera != output || !ReferenceEquals(destination, target))
                return false;

            Clear();
            return true;
        }

        [HarmonyPatch(typeof(CinemachineBrain), "LookupBlend")]
        private static class LookupBlendPatch
        {
            private static void Postfix(CinemachineBrain __instance, ICinemachineCamera fromKey,
                ICinemachineCamera toKey, ref CinemachineBlendDefinition __result)
            {
                if (fromKey is CinemachineVirtualCamera from &&
                    from.TryGetComponent<NativeCameraExitBlend>(out var exit) &&
                    exit.TryTake(__instance, toKey, out float blendDuration))
                    __result = new CinemachineBlendDefinition(CinemachineBlendDefinition.Style.EaseInOut, blendDuration);
            }
        }
    }
}
