using System.Runtime.InteropServices;
using MWatch.Services;

namespace MWatch.Aura;

/// <summary>
/// Joins the hub stream to the overlay window: buffs, vitals (with map and session) and the session switch feed the readings; a new overlay document (rev)
/// replaces the element list. When the hub gave no usable v4 or v3 document, <see cref="Active"/> stays false and the old alert and vitals windows keep working.
/// </summary>
public sealed class ElementHost : IDisposable
{
    private readonly AppSettings _settings;
    public ElementOverlay Overlay { get; } = new();
    /// <summary>A document with at least one element is in use (the old alert and vitals windows are then off).</summary>
    public bool Active { get; private set; }
    public ElementDoc? Doc { get; private set; }
    public event Action<bool>? ActiveChanged;
    public event Action<ElementDoc?>? DocChanged;

    public ElementHost(HubClient hub, AppSettings settings)
    {
        _settings = settings;
        lock (Overlay.Engine.Gate) Overlay.Engine.SeedOff(settings.AuraOff);
        Overlay.Engine.Chime += () => MessageBeep(0x30);   // the Windows "exclamation" sound, at the system volume
        hub.State += Overlay.Feed.OnState;
        hub.Vitals += Overlay.Feed.OnVitals;
        hub.Sound += PageSound.Play;   // the page is silent while MWatch is connected
        hub.SessionPaused += Overlay.Feed.SetSession;
        hub.ElementsLoaded += OnDoc;
        // the potion, key and text of HP / MP alert elements (the triggers come from the elements themselves; the old alert window is off then)
        hub.HpMp += j => Overlay.SetHpMp(j);
        hub.Connected += on => { if (on) { _ = hub.ReloadElementsAsync(true); _ = LoadHpMpAsync(hub); } else Overlay.Feed.Disconnect(); };
    }

    [DllImport("user32.dll")] private static extern bool MessageBeep(uint type);

    private async Task LoadHpMpAsync(HubClient hub) { if (await hub.HpMpConfigAsync().ConfigureAwait(false) is { } j) Overlay.SetHpMp(j); }

    private void OnDoc(ElementDoc? doc)
    {
        Doc = doc; Overlay.SetDoc(doc);
        bool on = doc is { Elements.Length: > 0 };
        DocChanged?.Invoke(doc);
        if (on != Active) { Active = on; ActiveChanged?.Invoke(on); }
    }

    /// <summary>Per-element switch in MWatch (a local override, kept in the settings; the page's document is not touched).</summary>
    public void SetEnabled(string id, bool on)
    {
        Overlay.SetOff(id, !on);
        if (on) _settings.AuraOff.Remove(id); else if (!_settings.AuraOff.Contains(id)) _settings.AuraOff.Add(id);
        _settings.Save();
    }

    public void Dispose() => Overlay.Dispose();
}
