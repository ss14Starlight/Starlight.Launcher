using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace Starlight.Launcher.UI.Components.Atoms.Settings;

/// <summary>
/// Daily time window that can be switched off.
/// </summary>
public partial class TimeRangeOption
{
    private const string TimeFormat = "HH:mm";

    private static readonly string[] _acceptedFormats = ["H:mm", TimeFormat];

    [Parameter] public string? Icon { get; set; }
    [Parameter] public string? Title { get; set; }
    [Parameter] public string? Description { get; set; }

    [Parameter, EditorRequired] public Func<Task<(bool Enabled, TimeOnly Start, TimeOnly End)>> Initialization { get; set; } = default!;
    [Parameter, EditorRequired] public Action<(bool Enabled, TimeOnly Start, TimeOnly End)> Changed { get; set; } = default!;

    private bool _enabled;
    private TimeOnly _start;
    private TimeOnly _end;

    private string _startText = "";
    private string _endText = "";

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();
        (_enabled, _start, _end) = await Initialization();
        _startText = Format(_start);
        _endText = Format(_end);
    }

    private void OnEnabledChanged(bool value)
    {
        _enabled = value;
        _startText = Format(_start);
        _endText = Format(_end);
        Changed((_enabled, _start, _end));
    }

    private void OnStartChanged(string text) => SetTime(text, ref _start, ref _startText);

    private void OnEndChanged(string text) => SetTime(text, ref _end, ref _endText);

    private void SetTime(string text, ref TimeOnly value, ref string shown)
    {
        shown = text;
        if (!TryParse(text, out var time))
            return;

        shown = Format(time);
        if (time == value)
            return;

        value = time;
        Changed((_enabled, _start, _end));
    }

    private string? Validate(string text) => TryParse(text, out _) ? null : L["settings-time-range-invalid"];

    private static string Format(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static bool TryParse(string? text, out TimeOnly time)
        => TimeOnly.TryParseExact(text?.Trim(), _acceptedFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
