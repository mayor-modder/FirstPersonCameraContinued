using Cinemachine;
using FirstPersonCameraContinued.DataModels;
using Game;
using Game.Rendering;
using Game.SceneFlow;
using Game.Simulation;
using System;
using System.Reflection;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace FirstPersonCameraContinued
{
    /// <summary>
    /// Handles game object creation and rigging.
    /// </summary>
    public class VirtualCameraRig
    {
        internal bool IsActiveCamera(CinemachineBrain brain)
        {
            return _virtualCamera != null && ReferenceEquals(brain.ActiveVirtualCamera, _virtualCamera);
        }

        private float TRANSITION_DAMPEN = 3.5f;
        private float FOV_END = 70f;

        /// <summary>
        /// The core transform which handles position and rotation.
        /// </summary>
        public Transform Parent
        {
            get
            {
                return _target;
            }
        }

        /// <summary>
        /// A seperate GameObject that holds the virtual camera.
        /// </summary>
        public Transform CameraTransform
        {
            get;
            private set;
        }

        /// <summary>
        /// The child transform of the parent, used to represent
        /// pitch rotation.
        /// </summary>
        public Transform RigTransform
        {
            get;
            private set;
        }

        public float GetFOV()
        {
            return _virtualCamera.m_Lens.FieldOfView;
        }

        /// <summary>
        /// Event for transition end
        /// </summary>
        public Action<bool> OnTransitionComplete;

        private readonly CameraDataModel _model;
        private readonly Transform _target;
        private readonly CinemachineVirtualCamera _virtualCamera;
        private readonly CameraUpdateSystem _cameraUpdateSystem;

        private quaternion startRotation;
        private quaternion cinematicRotation;
        private float3 startPosition;
        private float3 entryPosition;
        private Vector3 entryPivot;
        private IGameCameraController? entryController;
        private bool entryOrbitInputEnabled;
        private float3 unfollowedOrbitEyeOffset;
        private float3 gameplayForward;
        private float gameplayZoom, gameplayMinZoom;
        private bool cinematicReturn;
        private Game.CinemachineRestrictToTerrain? cinematicTerrainRestriction;
        private float? cinematicMaxHeight;
        private float minFocusDistance, maxFocusDistance;
        private float startFOV;

        public VirtualCameraRig( CameraDataModel model, Transform target ) 
        {
            _model = model;

            var world = World.DefaultGameObjectInjectionWorld;
            _cameraUpdateSystem = world.GetExistingSystemManaged<CameraUpdateSystem>( );
            _target = target;

            RigTransform = new GameObject( "FirstPersonCamera_SubObject" ).transform;
            RigTransform.parent = target;
            RigTransform.position = target.position;

            CameraTransform = new GameObject( "FirstPersonCamera_VCam" ).transform;
            _virtualCamera = CameraTransform.gameObject.AddComponent<CinemachineVirtualCamera>( );
            _virtualCamera.Follow = target; 

            Configure( );
        }

        /// <summary>
        /// Configure the rig settings.
        /// </summary>
        private void Configure( )
        {
            // Get settings from the working camera
            var workingCamera = ( CinemachineVirtualCamera ) _cameraUpdateSystem.orbitCameraController.virtualCamera;
            _virtualCamera.m_Lens = workingCamera.m_Lens;

            _virtualCamera.Priority = 0;
            _virtualCamera.m_Lens.NearClipPlane = 0.03f;

            startFOV = workingCamera.m_Lens.FieldOfView;
            _virtualCamera.m_Lens.FieldOfView = startFOV;

            CameraTransform.position = _cameraUpdateSystem.activeCamera.transform.position;
            Parent.position = CameraTransform.position;

            _model.Position = Parent.position;
            _model.Rotation = Parent.rotation;
            _model.ChildRotation = RigTransform.localRotation;
        }

        /// <summary>
        /// Update the rig transforms, applying linear interpolation
        /// if specified and transitions.
        /// </summary>
        /// <param name="shouldLerp"></param>
        public void Update( bool noLerp = false )
        {
            //change FOV transitioning to if specified in settings
            if (Mod.FirstPersonModSettings != null)
            {
                FOV_END = Mod.FirstPersonModSettings.FOV;
                TRANSITION_DAMPEN = Mod.FirstPersonModSettings.TransitionSpeedFactor * 3.5f;
            }

            // Check if transitioning, we dampen the position more for smoothness
            if ( _model.IsTransitioningIn || _model.IsTransitioningOut )
            {
                // Transition to the target position
                if ( _model.IsTransitioningIn )
                {
                    Parent.position = Vector3.Lerp( Parent.position, _model.Position, TRANSITION_DAMPEN * Time.deltaTime );

                    Parent.rotation = Quaternion.Lerp( Parent.rotation, _model.Rotation, TRANSITION_DAMPEN * Time.deltaTime );
                    RigTransform.localRotation = Quaternion.Lerp( RigTransform.localRotation, _model.ChildRotation, TRANSITION_DAMPEN * Time.deltaTime );

                    CameraTransform.transform.position = RigTransform.position;
                    CameraTransform.transform.rotation = RigTransform.rotation;
                    
                    // math.lerp doesn't clamp, fast factors with frame hitches overshoot the FOV
                    _virtualCamera.m_Lens.FieldOfView = math.lerp( _virtualCamera.m_Lens.FieldOfView, FOV_END, math.saturate( TRANSITION_DAMPEN * Time.deltaTime ) );

                    // We've arrived
                    if ( Vector3.Distance( Parent.position, _model.Position ) <= 0.125f )
                    {
                        _virtualCamera.m_Lens.FieldOfView = FOV_END;
                        _model.IsTransitioningIn = false;
                        OnTransitionComplete?.Invoke( false );
                    }
                }
                // Transition to the orbit camera
                else if ( _model.IsTransitioningOut )
                {
                    Parent.position = Vector3.Lerp( Parent.position, startPosition, TRANSITION_DAMPEN * Time.deltaTime );
                    
                    Parent.rotation = Quaternion.Lerp( Parent.rotation, startRotation, TRANSITION_DAMPEN * Time.deltaTime );
                    RigTransform.localRotation = Quaternion.Lerp( RigTransform.localRotation, Quaternion.identity, TRANSITION_DAMPEN * Time.deltaTime );

                    CameraTransform.transform.position = RigTransform.position;
                    CameraTransform.transform.rotation = RigTransform.rotation;
                    
                    _virtualCamera.m_Lens.FieldOfView = math.lerp( _virtualCamera.m_Lens.FieldOfView, startFOV, math.saturate( TRANSITION_DAMPEN * Time.deltaTime ) );

                    // We've arrived
                    if ( Vector3.Distance( Parent.position, startPosition ) <= 0.125f )
                    {
                        _virtualCamera.m_Lens.FieldOfView = startFOV;
                        _model.IsTransitioningOut = false;
                        _virtualCamera.Priority = 0;
                        OnTransitionComplete?.Invoke( true );
                    }
                }
            }
            else
            {
                if ( !noLerp )
                    Parent.position = Vector3.Lerp( Parent.position, _model.Position, 10f * Time.deltaTime );
                else
                    Parent.position = _model.Position;

                Parent.rotation = Quaternion.Lerp( Parent.rotation, _model.Rotation, 12f * Time.deltaTime );
                RigTransform.localRotation = Quaternion.Lerp( RigTransform.localRotation, _model.ChildRotation, 12f * Time.deltaTime );

                CameraTransform.transform.position = RigTransform.position;
                CameraTransform.transform.rotation = RigTransform.rotation;
            }
        }

        /// <summary>
        /// Set the rig to active or disabled
        /// </summary>
        /// <param name="isActive"></param>
        public void SetActive(bool isActive)
        {
            if ( _model.IsTransitioningIn )
                _virtualCamera.Priority = 99999;
            // Update base position of FPS camera
            if ( isActive )
            {
                var cam = _cameraUpdateSystem.activeCamera;
                startRotation = cam.transform.rotation;
                startPosition = cam.transform.position;
                entryPosition = startPosition;
                var controller = _cameraUpdateSystem.activeCameraController;
                entryController = controller;
                entryOrbitInputEnabled = controller is Game.OrbitCameraController orbit && orbit.inputEnabled;
                entryPivot = controller.pivot;
                cinematicReturn = controller is Game.CinematicCameraController;
                if (controller is Game.CinematicCameraController cinematic)
                {
                    cinematicTerrainRestriction = cinematic.GetComponent<Game.CinemachineRestrictToTerrain>();
                    // Vanilla applies this serialized limit after clamping to terrain.
                    cinematicMaxHeight = typeof(Game.CinematicCameraController)
                        .GetField("m_MaxHeight", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.GetValue(cinematic) as float?;
                    // Cinemachine applies lens roll about the camera's local forward axis.
                    cinematicRotation = math.mul((quaternion)Quaternion.Euler(controller.rotation),
                        quaternion.RotateZ(math.radians(cinematic.lens.Dutch)));
                    minFocusDistance = cam.nearClipPlane;
                    maxFocusDistance = cam.farClipPlane;
                }
                else if (controller is Game.CameraController gameplay)
                {
                    gameplayForward = math.forward((quaternion)Quaternion.Euler(gameplay.rotation));
                    var zoomRange = gameplay.zoomRange;
                    gameplayZoom = math.clamp(gameplay.zoom, zoomRange.min, zoomRange.max);
                    gameplayMinZoom = zoomRange.min;
                }
                else if (controller is Game.OrbitCameraController orbitController)
                {
                    var vcam = orbitController.virtualCamera as CinemachineVirtualCamera;
                    var body = vcam?.GetCinemachineComponent<CinemachineOrbitalTransposer>();
                    float3 offset = body != null ? (float3)body.m_FollowOffset : default;
                    var zoomRange = orbitController.m_ZoomRange;
                    offset.z = -math.clamp(orbitController.zoom, zoomRange.x, zoomRange.y);
                    unfollowedOrbitEyeOffset = math.mul((quaternion)Quaternion.Euler(orbitController.rotation), offset);
                }
                startFOV = cam.fieldOfView;
                _virtualCamera.m_Lens.FieldOfView = startFOV;

                Parent.position = cam.transform.position;
                _model.Position = Parent.position;
            }
        }

        internal Vector3? PrepareExit(Vector3? focus, bool resumeNativeFollow = false)
        {
            if (!focus.HasValue) return null;
            if (cinematicReturn)
            {
                // Photo mode's pivot is its eye and its zoom is its altitude. Place the
                // eye at the saved height with the exit point on its forward ray.
                float3 forward = math.forward(cinematicRotation);
                if (math.abs(forward.y) < 0.0001f) return null;
                float distance = (focus.Value.y - entryPivot.y) / forward.y;
                if (!(distance > minFocusDistance && distance < maxFocusDistance)) return null;
                float3 eye = (float3)focus.Value - forward * distance;
                eye.y = entryPivot.y;
                // Predicting object collisions would update the game's shared collision smoothing.
                if (cinematicTerrainRestriction == null || cinematicTerrainRestriction.enableObjectCollisions ||
                    !cinematicMaxHeight.HasValue)
                    return null;
                float3 clamped = cinematicTerrainRestriction.ClampToTerrain(eye, true, out float terrainHeight);
                if (math.any(clamped != eye) || !(eye.y <= terrainHeight + cinematicMaxHeight.Value))
                    return null;

                startPosition = eye;
                startRotation = cinematicRotation;
                return (Vector3)startPosition;
            }

            if (entryController is Game.CameraController && TryResolveGameplayReturnPose(focus.Value, out var gameplayPivot, out var gameplayEye))
            {
                startPosition = gameplayEye;
                return gameplayPivot;
            }

            if (!resumeNativeFollow && TryResolveUnfollowedOrbitReturnPose(focus.Value, out var orbitPivot, out var orbitEye))
            {
                startPosition = orbitEye;
                return orbitPivot;
            }

            startPosition = entryPosition + (float3)(focus.Value - entryPivot);
            return focus;
        }

        private bool TryResolveUnfollowedOrbitReturnPose(Vector3 focus, out Vector3 pivot, out float3 eye)
        {
            pivot = focus;
            eye = default;
            if (!entryOrbitInputEnabled || !(entryController is Game.OrbitCameraController orbit))
                return false;

            var restriction = orbit.GetComponent<Game.CinemachineRestrictToTerrain>();
            var orbitHeightOffset = typeof(Game.OrbitCameraController)
                .GetField("kPivotVerticalOffset", BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null) as float?;
            if (restriction == null || !orbitHeightOffset.HasValue)
                return false;

            pivot = restriction.ClampToTerrain(focus, true, out float terrainHeight);
            pivot.y = terrainHeight + orbitHeightOffset.Value;
            eye = restriction.ClampToTerrain((float3)pivot + unfollowedOrbitEyeOffset, restriction.m_RestrictToMapArea, out _);
            return true;
        }

        private bool TryResolveGameplayReturnPose(Vector3 focus, out Vector3 pivot, out float3 eye)
        {
            pivot = focus;
            eye = default;
            var world = World.DefaultGameObjectInjectionWorld;
            var terrain = world?.GetExistingSystemManaged<TerrainSystem>();
            if (terrain == null || !(gameplayZoom > 0f)) return false;

            var heightData = terrain.GetHeightData();
            if (!heightData.isCreated) return false;
            var bounds = GameManager.instance.gameMode.IsEditor()
                ? TerrainUtils.GetEditorCameraBounds(terrain, ref heightData)
                : TerrainUtils.GetBounds(ref heightData);
            WaterSurfacesData surfaces = default;
            WaterSurfaceData<half> maxHeights = default;
            var water = world?.GetExistingSystemManaged<WaterSystem>();
            if (water != null && water.Loaded)
            {
                surfaces = water.GetSurfacesData(out var dependencies);
                dependencies.Complete();
                if (surfaces.depths.isCreated)
                {
                    maxHeights = water.GetMexHeightSurfaceData(out dependencies);
                    dependencies.Complete();
                }
            }

            float SampleSurface(float3 position) => surfaces.depths.isCreated
                ? WaterUtils.SampleHeight(ref maxHeights, ref surfaces, ref heightData, position)
                : TerrainUtils.SampleHeight(ref heightData, position);

            float3 surfacePivot = math.clamp(focus, bounds.min, bounds.max);
            surfacePivot.y = SampleSurface(surfacePivot);
            pivot = math.clamp(surfacePivot, bounds.min, bounds.max);

            // Vanilla applies clearance at the eye separately from the height at the pivot.
            float eyeOffset = gameplayMinZoom * 0.5f;
            eye = (float3)pivot - gameplayForward * gameplayZoom;
            eye.y += eyeOffset;
            float minimumHeight = SampleSurface(eye) + eyeOffset + (gameplayZoom - gameplayMinZoom) * 0.1f;
            float relativeHeight = (eye.y - minimumHeight) / gameplayZoom;
            eye.y += (math.sqrt(relativeHeight * relativeHeight + 0.2f) - relativeHeight) * (0.5f * gameplayZoom);
            return true;
        }

        /// <summary>
        /// Update the camera near clip plane
        /// </summary>
        /// <param name="nearClipPlane"></param>
        public void UpdateNearClipPlane( float nearClipPlane = 0.03f )
        {
            _virtualCamera.m_Lens.NearClipPlane = nearClipPlane;
        }

        public void UpdateFOV(int multiplier = 1)
        {
            float baseHalfRad = 0.5f * Mod.FirstPersonModSettings.FOV * Mathf.Deg2Rad;
            float newHalfRad = Mathf.Atan(Mathf.Tan(baseHalfRad) / multiplier);
            float newFovDeg = 2f * newHalfRad * Mathf.Rad2Deg;
            _virtualCamera.m_Lens.FieldOfView = newFovDeg;
        }
    }
}
