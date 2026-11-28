// Only the game host is stubbed. Tests compile the actual Setting.cs and use the
// installed game's JSON reader. These do not test native keybinding registration.
using System;

namespace Colossal.IO.AssetDatabase
{
    public sealed class FileLocationAttribute : Attribute { public FileLocationAttribute(string path) { } }
}
namespace Game.Modding { public interface IMod { } }
namespace Game.UI { public enum Unit { kInteger, kFloatTwoFractions, kFloatSingleFraction } }
namespace Game.Input
{
    public enum BindingKeyboard { F }
    public sealed class ProxyBinding { public string path { get; set; } = ""; }
}
namespace Game.Settings
{
    public abstract class ModSetting
    {
        protected ModSetting(Game.Modding.IMod mod) { }
        public abstract void SetDefaults();
        public void ResetKeyBindings() { }
    }
    public sealed class SettingsUIShowGroupNameAttribute : Attribute { public SettingsUIShowGroupNameAttribute(params string[] groups) { } }
    public sealed class SettingsUITabOrderAttribute : Attribute { public SettingsUITabOrderAttribute(params string[] tabs) { } }
    public sealed class SettingsUISectionAttribute : Attribute { public SettingsUISectionAttribute(string tab, string group) { } }
    public sealed class SettingsUIKeyboardBindingAttribute : Attribute { public SettingsUIKeyboardBindingAttribute(Game.Input.BindingKeyboard key, string action, bool alt = false) { } }
    public sealed class SettingsUISliderAttribute : Attribute
    {
        public float min, max, step, scalarMultiplier;
        public Game.UI.Unit unit;
    }
    public sealed class SettingsUIMultilineTextAttribute : Attribute { }
    public sealed class SettingsUIButtonAttribute : Attribute { }
    public sealed class SettingsUIConfirmationAttribute : Attribute { }
    public sealed class SettingsUIHiddenAttribute : Attribute { }
}
namespace Unity.Entities
{
    public sealed class World
    {
        public static World? DefaultGameObjectInjectionWorld => null;
        public T GetOrCreateSystemManaged<T>() where T : new() => new T();
    }
}
namespace FirstPersonCameraContinued.Systems
{
    public sealed class FirstPersonCameraActivatedUISystem { public void SetUISettingsGroupOptions() { } }
    public sealed class FirstPersonCameraPIPSystem { public enum PiPCorner { TopLeft, TopRight, BottomLeft, BottomRight } }
}
namespace FirstPersonCameraContinued
{
    public static class Mod { public const string kButtonActionName = "EnterFreeModeBinding"; }
}
