using System;
using UnityEngine.Rendering;

namespace FirstPersonCameraContinued.Rendering
{
    internal static class TerrainClipCompatibility
    {
        internal static string? GetValidatedBuild(Guid gameModule, Guid pipelineModule,
            string unityVersion, GraphicsDeviceType graphicsApi)
        {
            if (unityVersion != "2022.3.71f1" || graphicsApi != GraphicsDeviceType.Direct3D11)
                return null;

            if (gameModule == new Guid("e8325128-556a-460d-a950-497d90b3627c") &&
                pipelineModule == new Guid("09d612bf-3468-4c82-ac32-01d2a41cd40d"))
                return "1.6.3f1";

            // TerrainSystem, the HDRP prepass and RoadClip shader were rechecked for 1.6.4f1.
            if (gameModule == new Guid("46198354-d4f9-4d23-bf32-7e3c085d8b92") &&
                pipelineModule == new Guid("b890a9c8-c44c-4eee-a797-bb9dbf452172"))
                return "1.6.4f1";

            return null;
        }
    }
}
