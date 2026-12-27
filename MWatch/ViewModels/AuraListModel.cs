using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using MWatch.Aura;
using MWatch.Services;

namespace MWatch.ViewModels;

/// <summary>One element in the list: read-only facts, the enable switch and test-fire.</summary>
public sealed partial class ElementRow : ObservableObject
{
    private readonly ElementHost _host; private readonly bool _init;
    public string Id { get; }
    public string Name { get; }
    public string Detail { get; }
    [ObservableProperty] public partial bool Enabled { get; set; }
    public ElementRow(ElementHost host, Element e, bool enabled) { _host = host; Id = e.Id; Name = e.Name; Detail = Describe(e); Enabled = enabled; _init = true; }
    partial void OnEnabledChanged(bool value) { if (_init) _host.SetEnabled(Id, value); }
    [RelayCommand] private void Test() => _host.Overlay.TestFire(Id);

    /// <summary>The trigger or content in plain words, with the watch area the element reads from.</summary>
    internal static string Describe(Element e)
    {
        if (e.IsStatic) return e.Clock is not null ? "current time" : "EXP cover";
        if (!e.IsAlert)
        {
            var sh = e.Show!; var on = new List<string>(); if (sh.Hp) on.Add("HP"); if (sh.Mp) on.Add("MP"); if (sh.Exp) on.Add("EXP"); if (sh.Details) on.Add("details"); if (sh.Map) on.Add("map"); if (sh.Buffs) on.Add("buffs");
            return "Vitals panel: " + string.Join(", ", on) + " (" + WatchAreaNames.Of("vitals") + ")";
        }
        var t = e.Trigger!;
        string area = WatchAreaNames.Of(t.Source == "buff" ? "buff" : t.Source);
        return $"{char.ToUpperInvariant(t.Source[0])}{t.Source[1..]} {t.When.Replace('-', ' ')}" + (t.When.EndsWith("below") || t.When == "above" ? $" {(t.Source == "exp" && t.When != "perHour-below" ? t.Value : t.Pct):0.##}" : "") + $" ({area})";
    }
}

/// <summary>The element lists of the Buffs and Vitals tabs: buff alerts and the buffs row on one; HP / MP / EXP alerts and the vitals panels on the other. Read-only plus enable and test-fire.</summary>
public sealed class AuraListModel
{
    public ObservableCollection<ElementRow> BuffAuras { get; } = [];
    public ObservableCollection<ElementRow> VitalAuras { get; } = [];
    private readonly ElementHost _host; private readonly DispatcherQueue _ui; private readonly AppSettings _settings;

    public AuraListModel(ElementHost host, AppSettings settings, DispatcherQueue ui)
    {
        _host = host; _ui = ui; _settings = settings;
        host.DocChanged += d => _ui.TryEnqueue(() => Load(d));
    }

    private void Load(ElementDoc? doc)
    {
        BuffAuras.Clear(); VitalAuras.Clear();
        if (doc is null) return;
        foreach (var e in doc.Elements)
        {
            var row = new ElementRow(_host, e, !_settings.AuraOff.Contains(e.Id));
            ((e.IsAlert ? e.Trigger!.Source == "buff" : e.Show is { Buffs: true, AnyBesidesBuffs: false }) ? BuffAuras : VitalAuras).Add(row);
        }
    }
}
