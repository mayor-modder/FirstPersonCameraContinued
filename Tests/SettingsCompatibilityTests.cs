using Colossal.Json;
using FirstPersonCameraContinued.Enums;
using Xunit;

namespace FirstPersonCameraContinued.Tests;

public class SettingsCompatibilityTests
{
    private static Setting Load(string json)
    {
        var settings = new Setting(null!);
        // The game's AssetDatabase.LoadSettings populates an initialized object
        // with this same reader, leaving absent options at constructor defaults.
        JSON.WriteInto(JSON.Load(json), settings);
        return settings;
    }

    [Fact]
    public void EarlyCameraSettingsKeepUserValuesAndGainTerrainDefault()
    {
        var settings = Load("""
            {"FOV":95,"MovementSpeed":4.5,"RunSpeed":5.0,"CimHeight":2.2,"TransitionSpeedFactor":1.0}
            """);
        Assert.Equal(95, settings.FOV);
        Assert.Equal(4.5f, settings.MovementSpeed);
        Assert.Equal(5f, settings.RunSpeed);
        Assert.Equal(2.2f, settings.CimHeight);
        Assert.Equal(1f, settings.TransitionSpeedFactor);
        Assert.True(settings.FixTerrainClipping);
    }

    [Fact]
    public void Version16PreferencesAreNotResetByTheNewFix()
    {
        var settings = Load("""
            {"FOV":82,"ShowGameUI":true,"ShowInfoBox":false,"ShowSpeed":false,
             "ShowExtraInfo":false,"ShowVehicleType":true,"InfoBoxSize":2,"SetUnits":2,
             "PIPSize":0.7,"PIPAspectRatio":1.6,"ShowPIPMarker":false,"ShowPIPUndergroundView":false,
             "ShowPIPOnEnter":true,"DisableVSync":false,"LastSeenChangelogVersion":"1.6.1.0"}
            """);
        Assert.Equal(82, settings.FOV);
        Assert.True(settings.ShowGameUI);
        Assert.False(settings.ShowInfoBox);
        Assert.False(settings.ShowSpeed);
        Assert.False(settings.ShowExtraInfo);
        Assert.True(settings.ShowVehicleType);
        Assert.Equal(InfoBoxSize.Large, settings.InfoBoxSize);
        Assert.Equal(ModUnits.USCustomary, settings.SetUnits);
        Assert.Equal(0.7f, settings.PIPSize);
        Assert.Equal(1.6f, settings.PIPAspectRatio);
        Assert.False(settings.ShowPIPMarker);
        Assert.False(settings.ShowPIPUndergroundView);
        Assert.True(settings.ShowPIPOnEnter);
        Assert.False(settings.DisableVSync);
        Assert.Equal("1.6.1.0", settings.LastSeenChangelogVersion);
        Assert.True(settings.FixTerrainClipping);
    }

    [Fact]
    public void ExplicitlyDisabledTerrainFixSurvivesReload()
    {
        Assert.False(Load("""{"FixTerrainClipping":false,"FOV":90}""").FixTerrainClipping);
    }

    [Fact]
    public void SavedShortcutDataIsPreserved()
    {
        var settings = Load("""{"FreeModeKeybind":{"path":"<Keyboard>/g"},"FOV":100}""");
        Assert.Equal("<Keyboard>/g", settings.FreeModeKeybind.path);
        Assert.Equal(100, settings.FOV);
    }

    [Fact]
    public void UnknownOldOptionsDoNotPreventLoadingCurrentPreferences()
    {
        var settings = Load("""{"OnlyShowSpeed":true,"FOV":88,"ShowGameUI":true}""");
        Assert.Equal(88, settings.FOV);
        Assert.True(settings.ShowGameUI);
        Assert.True(settings.FixTerrainClipping);
    }
}
