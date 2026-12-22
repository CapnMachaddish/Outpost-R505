using Content.Shared._Mono.Radar;

namespace Content.Client._Mono.Radar;

/// <summary>Holds the blips bolted to each grid, which the server sends again only when that grid's change.</summary>
public sealed partial class RadarBlipsSystem
{
    /// <summary>Configs kept for held blips before asking for all of them again, to drop the ones out of use.</summary>
    private const int WGMaxPalette = 4096;

    /// <summary>Held blips by grid, with their configs' places in <see cref="_wgBoltedPalette"/>.</summary>
    private readonly Dictionary<NetEntity, List<BlipNetData>> _wgBolted = new();
    private readonly List<BlipConfig> _wgBoltedPalette = new();
    private readonly Dictionary<BlipConfig, ushort> _wgBoltedConfigs = new();
    private bool _wgHoldsBolted;

    /// <summary>Takes in an answer: the held blips brought up to date, then everything that was sent in full.</summary>
    private void WGTakeBlips(GiveBlipsEvent ev)
    {
        if (ev.WGFresh)
        {
            _wgBolted.Clear();
            _wgBoltedPalette.Clear();
            _wgBoltedConfigs.Clear();
        }

        foreach (var grid in ev.WGDropped)
        {
            _wgBolted.Remove(grid);
        }

        foreach (var blip in ev.WGBolted)
        {
            if (!_wgBolted.TryGetValue(blip.Position.NetEntity, out var held))
                _wgBolted[blip.Position.NetEntity] = held = new List<BlipNetData>();

            ushort? onGrid = blip.OnGridConfigIndex is { } index ? WGHoldConfig(ev.ConfigPalette[index]) : null;
            held.Add(blip with { ConfigIndex = WGHoldConfig(ev.ConfigPalette[blip.ConfigIndex]), OnGridConfigIndex = onGrid });
        }

        _wgHoldsBolted = _wgBoltedPalette.Count < WGMaxPalette;

        // The held configs go first, so the held blips' places stay as they are.
        var first = _wgBoltedPalette.Count;
        _configPalette = new List<BlipConfig>(first + ev.ConfigPalette.Count);
        _configPalette.AddRange(_wgBoltedPalette);
        _configPalette.AddRange(ev.ConfigPalette);

        _blips = new List<BlipNetData>();
        foreach (var held in _wgBolted.Values)
        {
            _blips.AddRange(held);
        }

        foreach (var blip in ev.Blips)
        {
            ushort? onGrid = blip.OnGridConfigIndex is { } index ? (ushort) (first + index) : null;
            _blips.Add(blip with { ConfigIndex = (ushort) (first + blip.ConfigIndex), OnGridConfigIndex = onGrid });
        }
    }

    private ushort WGHoldConfig(BlipConfig config)
    {
        if (_wgBoltedConfigs.TryGetValue(config, out var index))
            return index;

        index = (ushort) _wgBoltedPalette.Count;
        _wgBoltedPalette.Add(config);
        _wgBoltedConfigs[config] = index;
        return index;
    }
}
