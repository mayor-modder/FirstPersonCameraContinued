using System;
using System.IO;
using System.Reflection;
using Cinemachine;
using FirstPersonCameraContinued.Systems;
using Game.Rendering;
using Game.Simulation;
using HarmonyLib;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FirstPersonCameraContinued.Rendering
{
    /// <summary>
    /// Corrects road cutout parity when the follow camera is inside the clipping volume.
    /// Only the main camera's terrain prepass uses depth-fail stencil inversion. The
    /// ordinary camera, transitions, PiP and terrain cascade/shadow passes keep the game material.
    /// </summary>
    internal sealed class TerrainClipFix : IDisposable
    {
        private const string ShaderName = "Hidden/FirstPersonCameraContinued/RoadClip";
        private const string BundleResource = "FirstPersonCameraContinued.TerrainRoadClip.bundle";
        private static TerrainClipFix? _current;
        private readonly Harmony _harmony = new Harmony("FirstPersonCameraContinued.TerrainClipping");
        private FieldInfo? _clipMaterial;
        private FieldInfo? _hdCamera;
        private AssetBundle? _bundle;
        private Shader? _shader;
        private Material? _replacement;
        private Material? _source;
        private bool _failed;
        private bool _loggedApplied;
        private Action<CommandBuffer, HDCamera>? _lastDraw;
        private Action<CommandBuffer, HDCamera>? _lastWrapper;
        private Camera? _lastCamera;
        private TerrainSystem? _lastTerrain;

        internal void Start()
        {
            // These private renderer APIs and the embedded shader were checked on each accepted build.
            // A game update must not apply old bytecode to a different rendering pipeline.
            var gameModule = typeof(TerrainSystem).Module.ModuleVersionId;
            var pipelineModule = typeof(HDRenderPipeline).Module.ModuleVersionId;
            var unityVersion = Application.unityVersion;
            var graphicsApi = SystemInfo.graphicsDeviceType;
            var validatedBuild = TerrainClipCompatibility.GetValidatedBuild(
                gameModule, pipelineModule, unityVersion, graphicsApi);
            if (validatedBuild == null)
            {
                Mod.log.Warn("Terrain clipping fix inactive: this game build or renderer has not been validated. " +
                    $"Game={gameModule}; HDRP={pipelineModule}; Unity={unityVersion}; API={graphicsApi}");
                return;
            }

            try
            {
                var method = AccessTools.Method(typeof(HDRenderPipeline), "RenderTerrainPrePass");
                _clipMaterial = AccessTools.Field(typeof(TerrainSystem), "m_ClipMaterial");
                _hdCamera = method == null ? null : AccessTools.Field(method.GetParameters()[0].ParameterType, "hdCamera");
                if (method == null || _clipMaterial?.FieldType != typeof(Material) || _hdCamera?.FieldType != typeof(HDCamera))
                    throw new InvalidOperationException("Terrain render hook signature changed");

                // Installed explicitly instead of PatchAll so compatibility failures leave FPC usable.
                _harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(TerrainClipFix), nameof(BeforeTerrainPass)) { priority = Priority.Last },
                    finalizer: new HarmonyMethod(typeof(TerrainClipFix), nameof(AfterTerrainPass)));
                _current = this;
                Mod.log.Info($"Built-in terrain clipping fix ready for game {validatedBuild} " +
                    "(road depth-fail stencil, follow camera only).");
            }
            catch (Exception error)
            {
                _harmony.UnpatchAll(_harmony.Id);
                Fail(error);
            }
        }

        private struct Restore
        {
            internal TerrainSurface? Surface;
            internal Action<CommandBuffer, HDCamera>? Draw;
        }

        private static void BeforeTerrainPass(object __0, out Restore __state)
        {
            __state = default;
            var fix = _current;
            if (fix == null || fix._failed || Mod.FirstPersonModSettings?.FixTerrainClipping != true) return;
            try
            {
                var hd = fix._hdCamera!.GetValue(__0) as HDCamera;
                var camera = hd?.camera;
                if (camera == null || camera.cameraType != CameraType.Game) return;
                var world = World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated) return;
                var controller = world.GetExistingSystemManaged<FirstPersonCameraSystem>()?.Controller;
                var brain = camera.GetComponent<CinemachineBrain>();
                if (controller == null || brain == null || !controller.IsSettledFollowCamera(brain)) return;
                var surface = TerrainSurface.GetValidSurface();
                if (surface == null || !surface.enableClipping || surface.RenderClipAreas == null) return;
                var terrain = world.GetExistingSystemManaged<TerrainSystem>();
                if (terrain == null) return;

                var draw = surface.RenderClipAreas;
                var wrapped = fix.Wrap(draw, camera, terrain);
                __state = new Restore { Surface = surface, Draw = draw };
                surface.RenderClipAreas = wrapped;
            }
            catch (Exception error) { fix.Fail(error); }
        }

        private static Exception? AfterTerrainPass(Restore __state, Exception? __exception)
        {
            if (__state.Surface != null) __state.Surface.RenderClipAreas = __state.Draw;
            return __exception;
        }

        private Action<CommandBuffer, HDCamera> Wrap(Action<CommandBuffer, HDCamera> draw,
            Camera camera, TerrainSystem terrain)
        {
            var original = _clipMaterial!.GetValue(terrain) as Material;
            if (original == null || original.shader == null || original.shader.name != "Hidden/TerrainCascade/RoadClip" ||
                original.passCount != 5)
                throw new InvalidOperationException("Unexpected original RoadClip material");
            if (_lastDraw == draw && _lastCamera == camera && _lastTerrain == terrain &&
                _source == original && _replacement != null && _lastWrapper != null)
                return _lastWrapper;

            if (_shader == null)
            {
                using var stream = typeof(TerrainClipFix).Assembly.GetManifestResourceStream(BundleResource)
                    ?? throw new InvalidOperationException("Embedded RoadClip bundle missing");
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                _bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
                _shader = _bundle?.LoadAsset<Shader>("assets/fpc-terrain/road-clip.shader");
                if (_shader == null || _shader.name != ShaderName || !_shader.isSupported || _shader.passCount != 5)
                    throw new InvalidOperationException("Embedded RoadClip shader unsupported");
            }
            if (_source != original || _replacement == null)
            {
                if (_replacement != null) UnityEngine.Object.Destroy(_replacement);
                _replacement = new Material(original) { shader = _shader };
                _source = original;
            }

            var replacement = _replacement;
            Action<CommandBuffer, HDCamera> wrapper = (cmd, hd) =>
            {
                if (hd.camera != camera)
                {
                    draw(cmd, hd);
                    return;
                }
                // Read the current value at invocation so nested calls also restore their caller's material.
                var previous = _clipMaterial.GetValue(terrain);
                _clipMaterial.SetValue(terrain, replacement);
                try
                {
                    draw(cmd, hd);
                    if (!_loggedApplied)
                    {
                        _loggedApplied = true;
                        Mod.log.Info("Built-in terrain clipping fix applied to the first-person follow camera.");
                    }
                }
                finally { _clipMaterial.SetValue(terrain, previous); }
            };
            _lastDraw = draw;
            _lastCamera = camera;
            _lastTerrain = terrain;
            return _lastWrapper = wrapper;
        }

        private void Fail(Exception error)
        {
            if (_failed) return;
            _failed = true;
            Mod.log.Warn("Terrain clipping fix disabled; keeping original rendering: " + error);
        }

        public void Dispose()
        {
            if (ReferenceEquals(_current, this)) _current = null;
            _harmony.UnpatchAll(_harmony.Id);
            if (_replacement != null) UnityEngine.Object.Destroy(_replacement);
            if (_bundle != null) _bundle.Unload(false);
            if (_shader != null) UnityEngine.Object.Destroy(_shader);
            _replacement = null;
            _shader = null;
            _bundle = null;
            _source = null;
            _lastDraw = null;
            _lastWrapper = null;
            _lastCamera = null;
            _lastTerrain = null;
        }
    }
}
