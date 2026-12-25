using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace MWatch.Services;

/// <summary>MWatch's own settings, in %APPDATA%\MWatch\settings.json. Everything about buffs and recordings lives in the web app.</summary>
public sealed class AppSettings
{
    public string WindowTitle { get; set; } = "MapleStory";
    /// <summary>The game program: empty for automatic (MapleStory Classic), else an exe name or the end of its path.</summary>
    public string GameExe { get; set; } = "";
    public bool OverlayOn { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    /// <summary>HP, MP and EXP drawn over the game (from the Vitals web page).</summary>
    public bool VitalsOn { get; set; } = true;
    /// <summary>0 = follow Windows, 1 = light, 2 = dark.</summary>
    public int Theme { get; set; }
    /// <summary>Extra zoom on top of the Windows display scale: 90, 100, 115 or 130 (%).</summary>
    public int Zoom { get; set; } = 100;
    /// <summary>The MapleStory cursor inside MWatch, like in the web apps.</summary>
    public bool MapleCursor { get; set; } = true;

    /// <summary>Key sending (W3): the rule ids the owner allowed, comma separated. The switch itself is never saved: it is off at every start.</summary>
    public string KeyRules { get; set; } = "";
    /// <summary>Aura ids switched off in MWatch (a local override of the overlay document).</summary>
    public List<string> AuraOff { get; set; } = [];

    private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MWatch");
    private static string File_ => Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try { return JsonSerializer.Deserialize(File.ReadAllText(File_), SettingsJson.Default.AppSettings) ?? new(); }
        catch (JsonException)
        {
            try { SafeFile.SetAside(File_); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        try { Directory.CreateDirectory(Dir); SafeFile.Write(File_, JsonSerializer.Serialize(this, SettingsJson.Default.AppSettings)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Start with Windows, for this user only (HKCU Run), minimised to the tray.</summary>
    public static bool StartWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("MWatch") is string; }
        set
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (k is null) return;
            if (value) k.SetValue("MWatch", $"\"{Environment.ProcessPath}\" --tray");
            else k.DeleteValue("MWatch", throwOnMissingValue: false);
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
