param([switch]$VerifyPreviousWriterFails, [switch]$VerifyPreviousCaptureFails)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$file = 'MonoBehaviours/FirstPersonCameraController.cs'
$source = Get-Content -LiteralPath (Join-Path $root $file) -Raw

function Get-Method([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing production method: $signature" }
    $open = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $open + 1; $end -lt $text.Length; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
        if ($depth -eq 0) { return $text.Substring($start, $end - $start + 1) }
    }
    throw "Unterminated production method: $signature"
}

# Compile the actual production methods in a small deterministic host. The fake
# rig finishes its transition during Update, matching the engine callback order.
# This checks state handoff, not Unity rendering or Cinemachine blending.
$template = @'
using System;
using System.Reflection;
using Vector3 = System.Int32;
using float3 = System.Int32;
public class HOST_NAME {
    class Logger { public void Info(string message) {} }
    static class Mod { public static Logger log = new Logger(); }
    struct Entity {
        public int Id; public static Entity Null => default(Entity);
        public static bool operator ==(Entity a, Entity b) => a.Id == b.Id;
        public static bool operator !=(Entity a, Entity b) => a.Id != b.Id;
        public override bool Equals(object other) => other is Entity && this == (Entity)other;
        public override int GetHashCode() => Id;
    }
    class Manager { public int DeletedId; public bool Exists(Entity entity) => entity.Id != 0 && entity.Id != DeletedId; }
    class World {
        public static World DefaultGameObjectInjectionWorld = new World();
        public bool IsCreated = true;
        public Manager EntityManager = new Manager();
    }
    class Camera {
        public int pivot = 100;
        public virtual int rotation { get; set; } = 20;
        public float zoom = 400, xOffset = 1, yOffset = 2;
        public bool inputEnabled = true, controllerEnabled;
        Entity entity;
        public Entity followedEntity {
            get { return controllerEnabled ? entity : Entity.Null; }
            set { if (entity.Id != value.Id) { entity = value; xOffset = 0; yOffset = 0; } }
        }
    }
    struct float2 { public int yaw; }
    class OrbitCameraController : Camera {
        public enum Mode { Follow, PhotoMode }
        public Mode mode;
        public int targetYaw;
        private float2 m_Rotation;
        public override int rotation {
            get { return m_Rotation.yaw + (mode == Mode.PhotoMode && followedEntity.Id != 0 ? targetYaw : 0); }
            set { m_Rotation.yaw = value; }
        }
    }
    class UpdateSystem {
        public Camera gamePlayController = new Camera();
        public OrbitCameraController orbitCameraController = new OrbitCameraController { pivot = -9000, rotation = 70, zoom = 2000 };
        Camera active;
        public UpdateSystem() { activeCameraController = gamePlayController; }
        public Camera activeCameraController {
            get { return active; }
            set {
                gamePlayController.controllerEnabled = Object.ReferenceEquals(value, gamePlayController);
                orbitCameraController.controllerEnabled = Object.ReferenceEquals(value, orbitCameraController);
                active = value;
            }
        }
    }
    class Rotation { public int eulerAngles = 888; }
    class Transform { public int position = 777; public Rotation rotation = new Rotation(); }
    class Rig {
        public Transform RigTransform = new Transform();
        public Action DuringUpdate = () => {};
        public void Update(bool follow) { DuringUpdate(); }
        public Func<int?, bool, int?> PrepareExit = (focus, resumeFollow) => focus;
        public Action ReleaseToNativeCamera = () => {};
    }
    class Transformer {
        public int? riderPosition;
        public Transformer GetEntityFollower() => this;
        public bool TryGetPosition(out int position, out int bounds, out int rotation, out bool train) {
            position = riderPosition.GetValueOrDefault(); bounds = rotation = 0; train = false;
            return riderPosition.HasValue;
        }
        public void Apply() {}
    }
    static class math { public static bool all(bool value) => value; public static bool isfinite(int value) => true; }
    enum CameraMode { Manual, Follow }
    class Model { public CameraMode Mode; public Entity FollowEntity, AttachmentTarget; public bool IsTransitioningOut; }
    class AudioManager {
        public static AudioManager instance = new AudioManager();
        public void UpdateAudioListener(int position, Rotation rotation) {}
    }
    bool IsActive = true;
    Action restoreCameraState;
    Vector3? exitPivot;
    Entity entryNativeFollow;
    Entity exitNativeFollow;
    UpdateSystem _cameraUpdateSystem = new UpdateSystem();
    Transformer _transformer = new Transformer();
    Rig _rig = new Rig();
    Model _model = new Model();
    Transform transform = new Transform();

    PRODUCTION_CAPTURE
    PRODUCTION_UPDATE
    PRODUCTION_EXIT_PIVOT
    PRODUCTION_MATCHES_FOLLOW
    PRODUCTION_PREPARE_CAMERA_EXIT
    PRODUCTION_EXIT_TO_NATIVE
    PRODUCTION_NATIVE_FOLLOW_EXISTS

    void Restore() {
        IsActive = false;
        var restore = restoreCameraState;
        restoreCameraState = null;
        restore();
    }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Run() {
        GameplayEntryRestoresOriginalController();
        FreeCameraExitUsesLastPosition();
        OrbitEntryRestoresNativeFollow();
        PhotoOrbitRestoresTargetRelativeYaw();
        DeletedNativeFollowTargetIsCleared();
        ExitTransitionLeavesReturnStateAlone();
        FollowExitUsesRiderLocation();
        NativeBlendStartsAfterRestoration();
    }
    static void PhotoOrbitRestoresTargetRelativeYaw() {
        var host = new HOST_NAME();
        var orbit = host._cameraUpdateSystem.orbitCameraController;
        host._cameraUpdateSystem.activeCameraController = orbit;
        orbit.followedEntity = new Entity { Id = 42 };
        orbit.mode = OrbitCameraController.Mode.PhotoMode;
        orbit.targetYaw = 90;
        orbit.rotation = 20;
        host.CaptureCameraState();
        orbit.rotation = 150;
        host._model.Mode = CameraMode.Follow;
        host._model.FollowEntity = new Entity { Id = 42 };
        host._transformer.riderPosition = 123;
        host.PrepareCameraExit();
        host.Restore();
        Check(orbit.rotation == 110, "Restoring photo orbit used world yaw as a relative yaw");
    }
    static void GameplayEntryRestoresOriginalController() {
        var host = new HOST_NAME();
        var city = host._cameraUpdateSystem.gamePlayController;
        var orbit = host._cameraUpdateSystem.orbitCameraController;
        host.CaptureCameraState();
        // EnterFollow switches to orbit only AFTER the controller captures the return state.
        host._cameraUpdateSystem.activeCameraController = orbit;
        orbit.pivot = 5; orbit.rotation = 6; orbit.zoom = 0;
        orbit.followedEntity = new Entity { Id = 9001 };
        orbit.inputEnabled = false;
        host.CaptureCameraState(); // repeated entry must keep the original controller
        host._rig.DuringUpdate = host.Restore;
        host.InternalUpdate();
        Check(Object.ReferenceEquals(host._cameraUpdateSystem.activeCameraController, city),
            "Returned to the dormant orbit camera instead of the original gameplay camera");
        Check(city.pivot == 100 && city.rotation == 20 && city.zoom == 400,
            "Final exit frame overwrote the restored city camera");
        Check(city.inputEnabled && orbit.inputEnabled, "Camera input state was not restored");
        Check(!orbit.controllerEnabled && city.controllerEnabled, "Both cameras were left enabled");
        host._cameraUpdateSystem.activeCameraController = orbit;
        Check(orbit.followedEntity.Id == 0, "Transient first-person follow survived a gameplay-camera return");
        host._cameraUpdateSystem.activeCameraController = city;

        host.IsActive = true;
        city.zoom = 800;
        host.CaptureCameraState();
        city.zoom = 0;
        host.Restore();
        Check(city.zoom == 800, "A later session reused an old return snapshot");
    }
    static void FreeCameraExitUsesLastPosition() {
        var host = new HOST_NAME();
        var city = host._cameraUpdateSystem.gamePlayController;
        city.inputEnabled = false;
        host.CaptureCameraState();
        host._transformer.riderPosition = 1234;
        host.transform.position = 8600;
        host.PrepareCameraExit();
        host.transform.position = 8800; // the blend must keep the point captured at Escape
        city.pivot = 5; city.rotation = 6; city.zoom = 0;
        city.inputEnabled = true;
        host._rig.DuringUpdate = host.Restore;
        host.InternalUpdate();
        Check(city.pivot == 8600 && city.rotation == 20 && city.zoom == 400,
            "Free camera exit did not center the final FPCC position with the original angle and zoom");
        Check(!city.inputEnabled, "Free camera exit changed the original input-enabled state");
    }
    static void FollowExitUsesRiderLocation() {
        foreach (int nativeId in new int[] { 0, 42, 73, 99 }) {
            var host = new HOST_NAME();
            var orbit = host._cameraUpdateSystem.orbitCameraController;
            if (nativeId != 0) host._cameraUpdateSystem.activeCameraController = orbit;
            var city = host._cameraUpdateSystem.activeCameraController;
            city.rotation = 22; city.zoom = 450;
            orbit.followedEntity = new Entity { Id = nativeId };
            host.CaptureCameraState();
            host._cameraUpdateSystem.activeCameraController = orbit;
            host._model.Mode = CameraMode.Follow;
            host._model.FollowEntity = new Entity { Id = 42 };
            host._model.AttachmentTarget = new Entity { Id = 73 };
            host._transformer.riderPosition = 6700;
            host.PrepareCameraExit();
            host._rig.DuringUpdate = host.Restore;
            host.InternalUpdate();
            Check(city.pivot == 6700 && city.rotation == 22 && city.zoom == 450, "Follow exit did not frame the rider at the end of the ride");
            Check(orbit.followedEntity.Id == (nativeId == 99 ? 0 : nativeId), "Restored an unrelated native follow or lost the rider");
        }
    }
    void OnTransitionComplete(bool exiting) {
        Check(exiting, "Expected an exit");
        Restore();
    }
    static void NativeBlendStartsAfterRestoration() {
        var host = new HOST_NAME();
        var orbit = host._cameraUpdateSystem.orbitCameraController;
        var gameplay = host._cameraUpdateSystem.gamePlayController;
        host.CaptureCameraState();
        host._cameraUpdateSystem.activeCameraController = orbit;
        host._model.Mode = CameraMode.Follow;
        host._transformer.riderPosition = 6700;
        bool released = false;
        host._rig.ReleaseToNativeCamera = () => {
            Check(Object.ReferenceEquals(host._cameraUpdateSystem.activeCameraController, gameplay) &&
                gameplay.pivot == 6700 && !host.IsActive, "Released FPCC before restoring the destination controller");
            released = true;
        };
        host.ExitToNativeCamera();
        Check(released, "Never released FPCC for the native blend");
    }
    static void OrbitEntryRestoresNativeFollow() {
        var host = new HOST_NAME();
        var orbit = host._cameraUpdateSystem.orbitCameraController;
        host._cameraUpdateSystem.activeCameraController = orbit;
        orbit.pivot = 100; orbit.rotation = 20; orbit.zoom = 400;
        orbit.followedEntity = new Entity { Id = 42 };
        orbit.xOffset = 1; orbit.yOffset = 2;
        host.CaptureCameraState();
        orbit.pivot = 5; orbit.rotation = 6; orbit.zoom = 0;
        orbit.followedEntity = new Entity { Id = 9001 };
        orbit.xOffset = 9; orbit.yOffset = 10; orbit.inputEnabled = false;
        host.CaptureCameraState(); // repeated entry must not replace the return snapshot
        host._rig.DuringUpdate = host.Restore;
        host.InternalUpdate();
        Check(orbit.pivot == 100 && orbit.rotation == 20 && orbit.zoom == 400,
            "Final exit frame overwrote the restored city camera");
        Check(orbit.followedEntity.Id == 42 && orbit.xOffset == 1 && orbit.yOffset == 2 && orbit.inputEnabled,
            "Original follow, offsets or input state were not restored");
        Check(Object.ReferenceEquals(host._cameraUpdateSystem.activeCameraController, orbit),
            "Native follow camera was not restored");
    }
    static void DeletedNativeFollowTargetIsCleared() {
        var host = new HOST_NAME();
        var orbit = host._cameraUpdateSystem.orbitCameraController;
        host._cameraUpdateSystem.activeCameraController = orbit;
        orbit.followedEntity = new Entity { Id = 42 };
        host.CaptureCameraState();
        World.DefaultGameObjectInjectionWorld.EntityManager.DeletedId = 42;
        host.Restore();
        Check(orbit.followedEntity.Id == 0, "Deleted native follow target was restored");
        World.DefaultGameObjectInjectionWorld.EntityManager.DeletedId = 0;
    }
    static void ExitTransitionLeavesReturnStateAlone() {
        var host = new HOST_NAME();
        var city = host._cameraUpdateSystem.gamePlayController;
        host.IsActive = true;
        host._model.IsTransitioningOut = true;
        host._rig.DuringUpdate = () => {};
        host.InternalUpdate();
        Check(city.pivot == 100 && city.rotation == 20 && city.zoom == 400,
            "An exit transition still wrote first-person values into the city camera");
    }
}
'@

$capture = Get-Method $source 'private void CaptureCameraState('
$template = $template.Replace('PRODUCTION_EXIT_PIVOT', (Get-Method $source 'private Vector3? GetExitPivot('))
$template = $template.Replace('PRODUCTION_MATCHES_FOLLOW', (Get-Method $source 'private bool MatchesCurrentFollow('))
$template = $template.Replace('PRODUCTION_PREPARE_CAMERA_EXIT', (Get-Method $source 'private void PrepareCameraExit('))
$template = $template.Replace('PRODUCTION_EXIT_TO_NATIVE', (Get-Method $source 'private void ExitToNativeCamera('))
$template = $template.Replace('PRODUCTION_NATIVE_FOLLOW_EXISTS', (Get-Method $source 'private static bool NativeFollowExists('))
$update = Get-Method $source 'private void InternalUpdate('
$currentCode = $template.Replace('HOST_NAME', 'CurrentCameraReturnHost').Replace('PRODUCTION_CAPTURE', $capture).Replace('PRODUCTION_UPDATE', $update)
Add-Type -TypeDefinition $currentCode -IgnoreWarnings -WarningAction SilentlyContinue
[CurrentCameraReturnHost]::Run()
$rigSource = Get-Content -LiteralPath (Join-Path $root 'VirtualCameraRig.cs') -Raw
$setActive = Get-Method $rigSource 'public void SetActive(bool isActive)'
$prepareExit = Get-Method $rigSource 'internal Vector3? PrepareExit('
$resolveCityPivot = Get-Method $rigSource 'private Vector3 ResolveUnfollowedOrbitReturnPivot('
$resolveGameplayPivot = Get-Method $rigSource 'private static Vector3 ResolveGameplayReturnPivot('
$releaseToNative = Get-Method $rigSource 'internal void ReleaseToNativeCamera('
$exitBlendSource = Get-Content -LiteralPath (Join-Path $root 'NativeCameraExitBlend.cs') -Raw
$requestBlend = (Get-Method $exitBlendSource 'internal void Request(').Replace('ICinemachineCamera?', 'Camera')
$clearBlend = Get-Method $exitBlendSource 'internal void Clear('
$takeBlend = (Get-Method $exitBlendSource 'internal bool TryTake(').Replace('ICinemachineCamera', 'Camera')
$blendHost = @'
using System;
using System.Reflection;
using Unity.Mathematics;
using Vector3 = Unity.Mathematics.float3;
public class ReturnBlendHost {
    class Mod {
        public class Settings { public float TransitionSpeedFactor = 3f; }
        public static Settings FirstPersonModSettings = new Settings();
    }
    class NativeCameraExitBlend {
        Camera output, destination;
        float duration;
        PRODUCTION_REQUEST_BLEND
        PRODUCTION_CLEAR_BLEND
        PRODUCTION_TAKE_BLEND
    }
    class CinemachineBrain { public Camera OutputCamera; }
    class Pose { public float3 position; public quaternion rotation = quaternion.identity; }
    class Camera {
        public Pose transform = new Pose();
        public float fieldOfView, nearClipPlane = 0.1f, farClipPlane = 1000;
        public float3 pivot, rotation;
        public Camera virtualCamera => this;
    }
    class Game {
        public class CameraController : Camera {}
        public class OrbitCameraController : Camera {
            private static readonly float kPivotVerticalOffset = 10f;
            public bool inputEnabled = true;
            public CinemachineRestrictToTerrain restriction = new CinemachineRestrictToTerrain();
            public T GetComponent<T>() where T : class => restriction as T;
        }
        public class CinematicCameraController : Camera {
            private float m_MaxHeight = 5000f;
            public CinemachineRestrictToTerrain restriction = new CinemachineRestrictToTerrain();
            public T GetComponent<T>() where T : class => restriction as T;
            public float zoom { get { return pivot.y; } set { pivot.y = value; } }
        }
        public class CinemachineRestrictToTerrain {
            public float terrainAtDestination;
            public bool enableObjectCollisions;
            public float hillBelowEye;
            public float3 ClampToTerrain(float3 eye, bool restrictToMapArea, out float terrainHeight) {
                terrainHeight = eye.x > 6000f ? (eye.z < 450f ? hillBelowEye : terrainAtDestination) : 0f;
                eye.y = math.max(eye.y, terrainHeight);
                if (restrictToMapArea) eye.x = math.clamp(eye.x, -7000f, 7000f);
                return eye;
            }
        }
    }
    class World {
        public static World DefaultGameObjectInjectionWorld = new World();
        public static bool useWater;
        public T GetExistingSystemManaged<T>() where T : new() => new T();
    }
    class GameManager {
        public static GameManager instance = new GameManager();
        public GameManager gameMode => this;
        public bool IsEditor() => false;
    }
    class TerrainSystem { public TerrainHeightData GetHeightData() => new TerrainHeightData {isCreated = true}; }
    struct TerrainHeightData { public bool isCreated; }
    struct Bounds { public float3 min, max; }
    static class TerrainUtils {
        public static Bounds GetBounds(ref TerrainHeightData data) => new Bounds{min = new float3(-7000), max = new float3(7000)};
        public static Bounds GetEditorCameraBounds(TerrainSystem terrain, ref TerrainHeightData data) => GetBounds(ref data);
        public static float SampleHeight(ref TerrainHeightData data, float3 position) => position.z < 450f ? 75f : 15f;
    }
    struct Dependencies { public void Complete() {} }
    struct WaterSurfacesData { public TerrainHeightData depths; }
    struct WaterSurfaceData<T> { public float height; }
    class WaterSystem {
        public bool Loaded => World.useWater;
        public WaterSurfacesData GetSurfacesData(out Dependencies deps) {
            deps = default;
            return new WaterSurfacesData {depths = new TerrainHeightData {isCreated = true}};
        }
        public WaterSurfaceData<half> GetMexHeightSurfaceData(out Dependencies deps) {
            deps = default;
            return new WaterSurfaceData<half> {height = 22f};
        }
    }
    static class WaterUtils {
        public static float SampleHeight(ref WaterSurfaceData<half> maxHeight, ref WaterSurfacesData surfaces, ref TerrainHeightData data, float3 position) => maxHeight.height;
    }
    static class Quaternion { public static quaternion Euler(float3 euler) => quaternion.EulerZXY(math.radians(euler)); }
    class SystemState { public Camera activeCamera = new Camera(), activeCameraController = new Camera(); }
    class Model { public bool IsTransitioningIn; public float3 Position; }
    class Lens { public float FieldOfView; }
    class VirtualCamera { public Lens m_Lens = new Lens(); public int Priority; }
    SystemState _cameraUpdateSystem = new SystemState();
    VirtualCamera _virtualCamera = new VirtualCamera();
    Model _model = new Model();
    Pose Parent = new Pose();
    NativeCameraExitBlend _nativeExitBlend = new NativeCameraExitBlend();
    float3 entryPivot, cinematicForward;
    Camera entryController;
    bool entryOrbitInputEnabled;
    bool cinematicReturn;
    Game.CinemachineRestrictToTerrain cinematicTerrainRestriction;
    float? cinematicMaxHeight;
    float startFOV, minFocusDistance, maxFocusDistance;
    PRODUCTION_SET_ACTIVE
    PRODUCTION_PREPARE_EXIT
    PRODUCTION_CITY_PIVOT
    PRODUCTION_GAMEPLAY_PIVOT
    PRODUCTION_RELEASE_TO_NATIVE
    static void Near(float3 actual, float3 expected) {
        if (!(math.distance(actual, expected) < 0.01f))
            throw new Exception("Expected " + expected + " but got " + actual);
    }
    public static void Run() {
        var host = new ReturnBlendHost();
        var system = host._cameraUpdateSystem;
        system.activeCamera.transform.position = new float3(80, 75, 20);
        system.activeCameraController.pivot = new float3(100, 10, 30);
        var focus = new float3(6700, 20, 500);
        host.SetActive(true);
        Near(host.PrepareExit(focus).Value, focus);
        host.SetActive(true);
        if (host.PrepareExit(null).HasValue) throw new Exception("Reused the prior exit target");

        var orbit = new Game.OrbitCameraController();
        orbit.pivot = new float3(100, 10, 30);
        system.activeCameraController = orbit;
        system.activeCamera.transform.position = new float3(100, 10, -120);
        host.SetActive(true);
        Near(host.PrepareExit(new float3(6700, 200, 500)).Value, new float3(6700, 10, 500));
        orbit.restriction.hillBelowEye = 25f;
        Near(host.PrepareExit(new float3(6700, 200, 500)).Value, new float3(6700, 10, 500));
        host.SetActive(true);
        Near(host.PrepareExit(new float3(6700, 200, 500), true).Value, new float3(6700, 200, 500));
        orbit.inputEnabled = false;
        host.SetActive(true);
        Near(host.PrepareExit(new float3(6700, 200, 500)).Value, new float3(6700, 200, 500));

        var gameplay = new Game.CameraController();
        gameplay.pivot = orbit.pivot;
        gameplay.rotation = default;
        system.activeCameraController = gameplay;
        host.SetActive(true);
        Near(host.PrepareExit(new float3(6700, -70, 500)).Value, new float3(6700, 15, 500));
        World.useWater = true;
        Near(host.PrepareExit(new float3(7500, -70, 500)).Value, new float3(7000, 22, 500));
        World.useWater = false;

        var photo = new Game.CinematicCameraController();
        system.activeCameraController = photo;
        var savedEye = new float3(15, 120, 40);
        photo.pivot = savedEye;
        photo.rotation = new float3(45, 0, 0);
        system.activeCamera.transform.position = savedEye;
        var savedZoom = photo.zoom;
        host.SetActive(true);
        var handoff = host.PrepareExit(focus).Value;
        photo.pivot = handoff;
        photo.zoom = savedZoom;
        Near(photo.pivot, new float3(6700, 120, 400));
        Near(math.normalize(focus - photo.pivot), math.forward(Quaternion.Euler(photo.rotation)));

        photo.pivot = savedEye;
        host.SetActive(true);
        if (host.PrepareExit(new float3(7100, 20, 500)).HasValue)
            throw new Exception("Accepted a cinematic eye the game would clamp to the map");

        photo.restriction.hillBelowEye = 130f;
        host.SetActive(true);
        if (host.PrepareExit(focus).HasValue)
            throw new Exception("Accepted a cinematic eye below the terrain");

        photo.restriction.hillBelowEye = -5000f;
        host.SetActive(true);
        if (host.PrepareExit(focus).HasValue)
            throw new Exception("Accepted a cinematic eye above the altitude cap");

        photo.restriction = null;
        host.SetActive(true);
        if (host.PrepareExit(focus).HasValue)
            throw new Exception("Accepted a cinematic eye without a terrain restriction");

        photo.restriction = new Game.CinemachineRestrictToTerrain();
        photo.restriction.enableObjectCollisions = true;
        var renderedEye = new float3(16, 121, 45);
        system.activeCamera.transform.position = renderedEye;
        host.SetActive(true);
        if (host.PrepareExit(focus).HasValue)
            throw new Exception("Reframed the cinematic view with object collisions enabled");
        Near(photo.pivot, savedEye);

        photo.restriction.enableObjectCollisions = false;
        system.activeCamera.transform.position = savedEye;
        host.SetActive(true);
        Near(host.PrepareExit(focus).Value, new float3(6700, 120, 400));

        foreach (var pitch in new float[] { 0, -45, 1 }) {
            photo.pivot = savedEye;
            photo.rotation = new float3(pitch, 0, 0);
            host.SetActive(true);
            if (host.PrepareExit(focus).HasValue) throw new Exception("Expected saved photo pose fallback");
        }
        host._virtualCamera.Priority = 99999;
        host.ReleaseToNativeCamera();
        var brain = new CinemachineBrain { OutputCamera = system.activeCamera };
        var otherBrain = new CinemachineBrain { OutputCamera = new Camera() };
        if (host._virtualCamera.Priority != 0 ||
            host._nativeExitBlend.TryTake(otherBrain, photo, out _) ||
            host._nativeExitBlend.TryTake(brain, gameplay, out _) ||
            !host._nativeExitBlend.TryTake(brain, photo, out float duration) || duration != 0.5f ||
            host._nativeExitBlend.TryTake(brain, photo, out _))
            throw new Exception("Exit blend did not release FPCC or match its output and destination exactly once");
    }
}
'@
$managed = [Environment]::GetEnvironmentVariable('CSII_MANAGEDPATH','User')
$references = @('Unity.Mathematics.dll','UnityEngine.CoreModule.dll') | ForEach-Object { Join-Path $managed $_ }
foreach ($reference in $references) { [void][Reflection.Assembly]::LoadFrom($reference) }
$references += Join-Path $PSHOME 'ref/mscorlib.dll'
$references += Join-Path $PSHOME 'ref/netstandard.dll'
$blendCode = $blendHost.Replace('PRODUCTION_SET_ACTIVE', $setActive).Replace('PRODUCTION_PREPARE_EXIT', $prepareExit).
    Replace('PRODUCTION_CITY_PIVOT', $resolveCityPivot).Replace('PRODUCTION_GAMEPLAY_PIVOT', $resolveGameplayPivot).
    Replace('PRODUCTION_RELEASE_TO_NATIVE', $releaseToNative).Replace('PRODUCTION_REQUEST_BLEND', $requestBlend).
    Replace('PRODUCTION_CLEAR_BLEND', $clearBlend).Replace('PRODUCTION_TAKE_BLEND', $takeBlend)
Add-Type -ReferencedAssemblies $references -TypeDefinition $blendCode -IgnoreWarnings -WarningAction SilentlyContinue
[ReturnBlendHost]::Run()
Write-Output 'Camera return checks passed: rider and free-camera exit, photo framing and fallback, native follow, deleted target, final frame and later sessions.'

if ($VerifyPreviousWriterFails) {
    # Frozen example of the former bug for the negative control.
    $oldUpdate = @'
        private void InternalUpdate( )
        {
            _transformer.Apply( );
            _rig.Update( _model.Mode == CameraMode.Follow );

            AudioManager.instance?.UpdateAudioListener( transform.position, _rig.RigTransform.rotation );
            _cameraUpdateSystem.activeCameraController.rotation = _rig.RigTransform.rotation.eulerAngles;
            _cameraUpdateSystem.activeCameraController.pivot = transform.position;
            _cameraUpdateSystem.activeCameraController.zoom = 0f;
        }
'@
    $oldCode = $template.Replace('HOST_NAME', 'PreviousCameraReturnHost').Replace('PRODUCTION_CAPTURE', $capture).Replace('PRODUCTION_UPDATE', $oldUpdate)
    Add-Type -TypeDefinition $oldCode -IgnoreWarnings -WarningAction SilentlyContinue
    $failedForExpectedReason = $false
    try { [PreviousCameraReturnHost]::Run() } catch {
        $failedForExpectedReason = $_.Exception.ToString().Contains('Final exit frame overwrote the restored city camera')
        if (-not $failedForExpectedReason) { throw }
    }
    if (-not $failedForExpectedReason) { throw 'The old writer unexpectedly passed the regression.' }
    Write-Output 'Confirmed regression: the previous writer overwrites the restored city camera on the final exit frame.'
}

if ($VerifyPreviousCaptureFails) {
    # Frozen example of the former bug for the negative control.
    $oldCapture = @'
        private void CaptureCameraState()
        {
            if (restoreCameraState != null)
                return;

            var orbit = _cameraUpdateSystem.orbitCameraController;
            var pivot = orbit.pivot;
            var rotation = orbit.rotation;
            var zoom = orbit.zoom;
            var followedEntity = orbit.followedEntity;
            var xOffset = orbit.xOffset;
            var yOffset = orbit.yOffset;
            var inputEnabled = orbit.inputEnabled;
            restoreCameraState = () =>
            {
                if (orbit == null) return;
                var world = World.DefaultGameObjectInjectionWorld;
                orbit.followedEntity = world != null && world.IsCreated && world.EntityManager.Exists(followedEntity)
                    ? followedEntity : Entity.Null;
                orbit.pivot = pivot;
                orbit.rotation = rotation;
                orbit.zoom = zoom;
                orbit.xOffset = xOffset;
                orbit.yOffset = yOffset;
                orbit.inputEnabled = inputEnabled;
            };
        }
'@
    $oldCode = $template.Replace('HOST_NAME', 'PreviousCameraCaptureHost').Replace('PRODUCTION_CAPTURE', $oldCapture).Replace('PRODUCTION_UPDATE', $update)
    Add-Type -TypeDefinition $oldCode -IgnoreWarnings -WarningAction SilentlyContinue
    $failedForExpectedReason = $false
    try { [PreviousCameraCaptureHost]::Run() } catch {
        $failedForExpectedReason = $_.Exception.ToString().Contains('Returned to the dormant orbit camera instead of the original gameplay camera')
        if (-not $failedForExpectedReason) { throw }
    }
    if (-not $failedForExpectedReason) { throw 'The old snapshot unexpectedly passed the distinct-controller regression.' }
    Write-Output 'Confirmed regression: the previous snapshot returns to the dormant orbit controller instead of the original city camera.'
}
