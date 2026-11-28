using Game.Modding;
using Game;
using HarmonyLib;
using Colossal.Logging;
using Colossal.IO.AssetDatabase;
using Game.SceneFlow;
using Game.Settings;
using static Cinemachine.CinemachineTriggerAction;
using Game.Input;
using FirstPersonCameraContinued.Systems;
using Game.Rendering;
using Unity.Entities;

namespace FirstPersonCameraContinued
{
    public class Mod : IMod
    {
        private Harmony? _harmony;
        private Rendering.TerrainClipFix? _terrainClipFix;

        public static Setting? FirstPersonModSettings;

        public static ILog log = LogManager.GetLogger($"{nameof(FirstPersonCameraContinued)}.{nameof(Mod)}").SetShowsErrorsInUI(true);

        public const string kButtonActionName = "EnterFreeModeBinding";

        public void OnLoad(UpdateSystem updateSystem)
        {
            _harmony = new($"{nameof(FirstPersonCameraContinued)}.{nameof(Mod)}");
            _harmony.PatchAll(typeof(Mod).Assembly);

            FirstPersonModSettings = new Setting(this);
            FirstPersonModSettings.RegisterInOptionsUI();

            Localization.LoadTranslations(FirstPersonModSettings, log);

            FirstPersonModSettings.RegisterKeyBindings();

            AssetDatabase.global.LoadSettings(nameof(FirstPersonCameraContinued), FirstPersonModSettings, new Setting(this));

            _terrainClipFix = new Rendering.TerrainClipFix();
            _terrainClipFix.Start();

            updateSystem.UpdateBefore<FirstPersonCameraActivatedUISystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<FirstPersonCameraPIPSystem>(SystemUpdatePhase.Rendering);
        }

        public void OnDispose()
        {
            _terrainClipFix?.Dispose();
            _terrainClipFix = null;
            _harmony?.UnpatchAll($"{nameof(FirstPersonCameraContinued)}.{nameof(Mod)}");
        }
    }
}
