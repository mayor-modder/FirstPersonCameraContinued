using System;
using FirstPersonCameraContinued.Rendering;
using UnityEngine.Rendering;
using Xunit;

namespace FirstPersonCameraContinued.Tests
{
    public class TerrainClipCompatibilityTests
    {
        private static readonly Guid Game163 = new Guid("e8325128-556a-460d-a950-497d90b3627c");
        private static readonly Guid Pipeline163 = new Guid("09d612bf-3468-4c82-ac32-01d2a41cd40d");
        private static readonly Guid Game164 = new Guid("46198354-d4f9-4d23-bf32-7e3c085d8b92");
        private static readonly Guid Pipeline164 = new Guid("b890a9c8-c44c-4eee-a797-bb9dbf452172");
        private const string UnityVersion = "2022.3.71f1";

        [Fact]
        public void UpdatedGameCanInitializeTheValidatedCorrection()
        {
            Assert.Equal("1.6.4f1", TerrainClipCompatibility.GetValidatedBuild(
                Game164, Pipeline164, UnityVersion, GraphicsDeviceType.Direct3D11));
        }

        [Fact]
        public void PreviouslyValidatedGameRemainsSupported()
        {
            Assert.Equal("1.6.3f1", TerrainClipCompatibility.GetValidatedBuild(
                Game163, Pipeline163, UnityVersion, GraphicsDeviceType.Direct3D11));
        }

        [Fact]
        public void KnownAssembliesFromDifferentBuildsCannotBeCombined()
        {
            Assert.Null(TerrainClipCompatibility.GetValidatedBuild(
                Game163, Pipeline164, UnityVersion, GraphicsDeviceType.Direct3D11));
            Assert.Null(TerrainClipCompatibility.GetValidatedBuild(
                Game164, Pipeline163, UnityVersion, GraphicsDeviceType.Direct3D11));
        }

        [Fact]
        public void UnknownGameOrPipelineKeepsOriginalRendering()
        {
            Assert.Null(TerrainClipCompatibility.GetValidatedBuild(
                Guid.Empty, Pipeline164, UnityVersion, GraphicsDeviceType.Direct3D11));
            Assert.Null(TerrainClipCompatibility.GetValidatedBuild(
                Game164, Guid.Empty, UnityVersion, GraphicsDeviceType.Direct3D11));
        }

        [Fact]
        public void DifferentUnityVersionKeepsOriginalRendering()
        {
            Assert.Null(TerrainClipCompatibility.GetValidatedBuild(
                Game164, Pipeline164, "2022.3.72f1", GraphicsDeviceType.Direct3D11));
        }

        [Theory]
        [InlineData(GraphicsDeviceType.Direct3D12)]
        [InlineData(GraphicsDeviceType.Vulkan)]
        [InlineData(GraphicsDeviceType.Null)]
        public void OtherGraphicsApisKeepOriginalRendering(GraphicsDeviceType api)
        {
            Assert.Null(TerrainClipCompatibility.GetValidatedBuild(
                Game164, Pipeline164, UnityVersion, api));
        }
    }
}
