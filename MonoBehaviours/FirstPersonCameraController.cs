using FirstPersonCameraContinued.DataModels;
using FirstPersonCameraContinued.Enums;
using FirstPersonCameraContinued.Patches;
using FirstPersonCameraContinued.Systems;
using FirstPersonCameraContinued.Transforms;
using Game;
using Game.Audio;
using Game.Citizens;
using Game.Rendering;
using Game.Simulation;
using System;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace FirstPersonCameraContinued.MonoBehaviours
{
    /// <summary>
    /// A basic FPS controller toggled via CTRL + F.
    /// </summary>
    /// <remarks>
    /// (Is smoother and slower/more realistic as an FPS controller than Photo mode. This
    /// could be expanded much further as a proper mod.)
    /// </remarks>
    public class FirstPersonCameraController : MonoBehaviour
    {
        internal bool IsSettledFollowCamera(Cinemachine.CinemachineBrain brain)
        {
            return IsActive && _model != null && _model.Mode == CameraMode.Follow &&
                !_model.IsTransitioningIn && !_model.IsTransitioningOut && !brain.IsBlending &&
                _cameraUpdateSystem?.activeCamera == brain.OutputCamera &&
                _rig != null && _rig.IsActiveCamera(brain);
        }

        private bool IsActive
        {
            get;
            set;
        }

        public CameraTransformer GetTransformer()
        {
            return _transformer;
        }

        public CameraInput GetCameraInput()
        {
            return _input;
        }

        public Entity GetFollowEntity()
        {
            return _model.FollowEntity;
        }

        public Entity GetAttachmentTarget()
        {
            return _transformer?.GetEntityFollower().ResolveAttachmentTarget() ?? _model.AttachmentTarget;
        }

        public quaternion GetViewRotation()
        {
            return _model.Rotation;
        }

        public CameraMode GetMode()
        {
            return _model.Mode;
        }

        public VehicleType GetScopeVehicle()
        {
            return _model.ScopeVehicle;
        }

        public VirtualCameraRig GetRig()
        {
            return _rig;
        }

        public int CurrentZoomLevel{
            get;
            set;
        }

        private FirstPersonCameraSystem _firstPersonCameraSystem;
        private FirstPersonCameraActivatedUISystem _firstPersonCameraActivatedUISystem;
        private TerrainSystem terrainSystem;
        private RenderingSystem renderingSystem;

        private float storedLODScale;
        private float storedAmbienceVolume;
        private Action? restoreCameraState;
        private Vector3? exitPivot;
        private Vector3? exitFocus;
        private Entity entryNativeFollow;
        private Entity exitNativeFollow;

        private CameraDataModel _model;
        private CameraInput _input;
        private CameraTransformer _transformer;
        private VirtualCameraRig _rig;
        private CameraRaycaster _raycaster;
        private CameraUpdateSystem _cameraUpdateSystem;

        public void Awake()
        {
            _model = new CameraDataModel( );
            _input = new CameraInput( _model );
            _rig = new VirtualCameraRig( _model, transform );
            _transformer = new CameraTransformer( _rig, _model );
            _raycaster = new CameraRaycaster( );

            var world = World.DefaultGameObjectInjectionWorld;
            _cameraUpdateSystem = world.GetExistingSystemManaged<CameraUpdateSystem>( );
            terrainSystem = world.GetExistingSystemManaged<TerrainSystem>( );
            renderingSystem = world.GetOrCreateSystemManaged<RenderingSystem>( );
            _firstPersonCameraSystem = world.GetExistingSystemManaged<FirstPersonCameraSystem>( );
            _firstPersonCameraActivatedUISystem = world.GetExistingSystemManaged<FirstPersonCameraActivatedUISystem>();
            SetupEvents( );
        }

        /// <summary>
        /// Setup events for the camera
        /// </summary>
        private void SetupEvents( )
        {
            _input.OnToggle = Toggle;
            _input.OnFollow = ( ) => { FollowTrigger( true ); };
            _input.OnUnfollow = ( ) => { FollowTrigger( false ); };
            _input.OnToggleSelectionMode = _firstPersonCameraSystem.ToggleRaycasting;
            _rig.OnTransitionComplete = OnTransitionComplete;
            _transformer.OnScopeChanged = OnScopeChanged;
        }

        private void Start( )
        {
            DontDestroyOnLoad( this );
        }

        /// <summary>
        /// Update the camera
        /// </summary>
        public void UpdateCamera( )
        {
            if ( terrainSystem == null || !IsActive )
                return;

            InternalUpdate( );
        }

        /// <summary>
        /// Internal update logic
        /// </summary>
        private void InternalUpdate( )
        {
            _transformer.Apply( );
            if (_model.IsTransitioningOut)
                RefreshExitIfNativeFollowLost();
            _rig.Update( _model.Mode == CameraMode.Follow );

            AudioManager.instance?.UpdateAudioListener( transform.position, _rig.RigTransform.rotation );

            // The rig can finish exiting in this call. Leave the restored city view alone.
            if (!IsActive || _model.IsTransitioningOut)
                return;

            _cameraUpdateSystem.activeCameraController.rotation = _rig.RigTransform.rotation.eulerAngles;
            _cameraUpdateSystem.activeCameraController.pivot = transform.position;
            _cameraUpdateSystem.activeCameraController.zoom = 0f;
        }

        /// <summary>
        /// Toggle the camera on or off
        /// </summary>
        public void Toggle( )
        {
            // If a transition is in progress complete it
            if ( _model.IsTransitioningIn )
                OnTransitionComplete( false );
            else if ( _model.IsTransitioningOut )
                OnTransitionComplete( true );

            var isEnabled = !IsActive;// _model.Mode != CameraMode.Disabled;
            _model.IsTransitioningIn = isEnabled;
            _model.IsTransitioningOut = !isEnabled;

            // As we need to do transition we're always active when we begin a
            // transition in
            if (_model.IsTransitioningIn)
            {
                IsActive = true;
                CurrentZoomLevel = 1;
                _firstPersonCameraSystem.EntryInfo.Activated = true;
                _firstPersonCameraActivatedUISystem.SetActive();
            }

            if ( _model.IsTransitioningIn )
                Debug.Log( "IsTransitioningIn" );
            else if ( _model.IsTransitioningOut )
                Debug.Log( "IsTransitioningOut" );

            if (isEnabled)
            {
                exitPivot = null;
                exitFocus = null;
                exitNativeFollow = Entity.Null;
                CaptureCameraState();
            }
            else
            {
                PrepareCameraExit();
            }

            _rig.SetActive(isEnabled);

            // Update base position of FPS camera
            if ( isEnabled )
            {
                Cursor.lockState = CursorLockMode.Locked;
                storedLODScale = renderingSystem.levelOfDetail;
                renderingSystem.levelOfDetail = storedLODScale * 0.85f;

                // Lower ambience volume as it can be too loud
                storedAmbienceVolume = AudioManager.instance.ambienceVolume;
                AudioManager.instance.ambienceVolume = storedAmbienceVolume * 0.35f; 

                _cameraUpdateSystem.orbitCameraController.inputEnabled = false;
                OrbitCameraController_UpdateCameraPatch.overrideUpdate = true;
                _firstPersonCameraSystem.ToggleUI( IsActive );
            }
            else
                OrbitCameraController_UpdateCameraPatch.overrideUpdate = false;
        }

        /// <summary>
        /// Sets the followed entity
        /// </summary>
        /// <param name="follow"></param>
        private void FollowTrigger( bool follow )
        {
            if ( follow && _raycaster.TryRaycast( out var hit ) )
                _cameraUpdateSystem.orbitCameraController.followedEntity = hit.m_Owner;
            else if ( !follow && _model.Mode == CameraMode.Follow )
                _cameraUpdateSystem.orbitCameraController.followedEntity = Entity.Null;
        }

        private Vector3? GetExitPivot()
        {
            float3 position;
            if (_model.Mode == CameraMode.Manual)
                position = transform.position;
            else if (_model.Mode != CameraMode.Follow ||
                !_transformer.GetEntityFollower().TryGetPosition(out position, out _, out _, out _))
                return null;

            if (!math.all(math.isfinite(position))) return null;
            return (Vector3)position;
        }

        private void PrepareCameraExit()
        {
            exitFocus = GetExitPivot();
            exitNativeFollow = MatchesCurrentFollow(entryNativeFollow) && NativeFollowExists(entryNativeFollow)
                ? entryNativeFollow : Entity.Null;
            exitPivot = _rig.PrepareExit(exitFocus, exitNativeFollow != Entity.Null);
        }

        private void RefreshExitIfNativeFollowLost()
        {
            if (exitNativeFollow == Entity.Null || NativeFollowExists(exitNativeFollow))
                return;

            exitNativeFollow = Entity.Null;
            exitPivot = _rig.PrepareExit(exitFocus, false);
        }

        private static bool NativeFollowExists(Entity entity)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            return entity != Entity.Null && world != null && world.IsCreated && world.EntityManager.Exists(entity);
        }

        private void CaptureCameraState()
        {
            if (restoreCameraState != null)
                return;

            // EnterFollow switches to orbit after Toggle. Capture the camera visible now,
            // not a dormant orbit controller whose position may belong to an old session.
            var camera = _cameraUpdateSystem.activeCameraController;
            if (camera == null)
                return;
            var orbit = _cameraUpdateSystem.orbitCameraController;
            var pivot = camera.pivot;
            var rotation = camera.rotation;
            var zoom = camera.zoom;
            var followedEntity = orbit.followedEntity;
            entryNativeFollow = followedEntity;
            // Photo orbit adds the target's yaw to the stored orbit angle.
            var orbitRotationField = ReferenceEquals(camera, orbit) && orbit.mode == OrbitCameraController.Mode.PhotoMode &&
                followedEntity != Entity.Null
                ? typeof(OrbitCameraController).GetField("m_Rotation",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                : null;
            var orbitRotation = orbitRotationField?.GetValue(orbit) as float2?;
            var xOffset = orbit.xOffset;
            var yOffset = orbit.yOffset;
            var inputEnabled = camera.inputEnabled;
            var orbitInputEnabled = orbit.inputEnabled;
            Mod.log.Info($"First-person return captured: {camera.GetType().Name}; pivot={pivot}; zoom={zoom}; follow={followedEntity}");
            restoreCameraState = () =>
            {
                if (camera == null || orbit == null) return;
                _cameraUpdateSystem.activeCameraController = camera;
                RefreshExitIfNativeFollowLost();
                var nativeFollow = exitPivot.HasValue ? exitNativeFollow : followedEntity;
                orbit.followedEntity = NativeFollowExists(nativeFollow) ? nativeFollow : Entity.Null;
                camera.pivot = exitPivot ?? pivot;
                if (orbitRotation.HasValue && orbit.mode == OrbitCameraController.Mode.PhotoMode && orbit.followedEntity != Entity.Null)
                    orbitRotationField?.SetValue(orbit, orbitRotation.Value);
                else
                    camera.rotation = rotation;
                camera.zoom = zoom;
                orbit.xOffset = xOffset;
                orbit.yOffset = yOffset;
                orbit.inputEnabled = orbitInputEnabled;
                camera.inputEnabled = inputEnabled;
                Mod.log.Info($"First-person return restored: {camera.GetType().Name}; pivot={camera.pivot}; zoom={camera.zoom}; follow={orbit.followedEntity}");
            };
        }

        private bool MatchesCurrentFollow(Entity entity)
        {
            return entity != Entity.Null && (entity == _model.FollowEntity || entity == _model.AttachmentTarget);
        }

        /// <summary>
        /// When the scope changes adjust parameters accordingly
        /// </summary>
        private void OnScopeChanged( )
        {
            switch ( _model.Scope )
            {
                case CameraScope.Citizen:
                    _rig.UpdateNearClipPlane( 0.3f );
                    break;

                default:
                    _rig.UpdateNearClipPlane( );
                    break;
            }
        }

        /// <summary>
        /// Occurs when a transition is finished
        /// </summary>
        /// <param name="isTransitionOut"></param>
        private void OnTransitionComplete( bool isTransitionOut )
        {
            // Restore vanilla settings
            if ( isTransitionOut )
            {
                Cursor.lockState = CursorLockMode.None;
                renderingSystem.levelOfDetail = storedLODScale;
                AudioManager.instance.ambienceVolume = storedAmbienceVolume;
                _firstPersonCameraSystem.ToggleUI( false );
                IsActive = false; // Update the IsActive status to off now
                _firstPersonCameraSystem.EntryInfo.Activated = false;
                _firstPersonCameraSystem.EntryInfo.RandomFollow = false;
                CurrentZoomLevel = 1;
                GameObject.Destroy(GameObject.Find("toastTextFPC"));
                _firstPersonCameraActivatedUISystem.SetInactive();
                _model.Mode = CameraMode.Disabled;
                OrbitCameraController_UpdateCameraPatch.overrideUpdate = false;
                var restore = restoreCameraState;
                restoreCameraState = null;
                restore?.Invoke();
            }
            else
            {
                if (_model.Mode == CameraMode.Follow)
                {
                    FirstPersonCameraUISystem.PauseGameFollow(false);
                }
            }
        }
    }
}
