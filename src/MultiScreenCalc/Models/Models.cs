using System;
using System.Collections.Generic;

namespace MultiScreenCalc.Models;

/// <summary>Everything needed to restore a workspace: all screens, memory and which screen is active.</summary>
public sealed class SessionState
{
    public int Version { get; set; } = 1;
    public string? Name { get; set; }
    public bool Dirty { get; set; }
    public DateTime SavedAt { get; set; }
    public int ActiveIndex { get; set; }
    public decimal Memory { get; set; }
    public bool HasMemory { get; set; }
    public List<ScreenState> Screens { get; set; } = new();
}

public sealed class ScreenState
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Color { get; set; }
    public string? DigitsColor { get; set; }
    public string? NameColor { get; set; }
    public string? Expression { get; set; }
    public bool JustEvaluated { get; set; }
    public bool IncludeInTotal { get; set; } = true;
    public List<HistoryItem> History { get; set; } = new();
}

public sealed class HistoryItem
{
    public string Expression { get; set; } = "";
    public decimal Result { get; set; }
    /// <summary>Set instead of <see cref="Result"/> when the answer was too large for decimal (e.g. 30!).</summary>
    public double? Approx { get; set; }
    public DateTime Time { get; set; }
}

public sealed class AppSettings
{
    public const int CurrentVersion = 3;
    public int Version { get; set; }
    /// <summary>-1 = automatic.</summary>
    public int DecimalPlaces { get; set; } = 2;
    public bool UseGrouping { get; set; } = true;
    public bool NewScreenOnEquals { get; set; } = true;
    public bool AlwaysOnTop { get; set; }
    /// <summary>"Off", "Left" or "Right".</summary>
    public string TapeSide { get; set; } = "Off";
    public string LastTapeSide { get; set; } = "Right";
    public double TapeWidth { get; set; } = 220;
    /// <summary>Width of the calculator part while the tape is shown (the tape takes the rest).</summary>
    public double CalcWidth { get; set; } = 320;
    public double TapeFontSize { get; set; } = 13.5;
    public string? TapeTextColor { get; set; }
    /// <summary>Key tags in display order (7 memory-row slots, then 24 keypad slots); null = default layout.</summary>
    public List<string>? KeyLayout { get; set; }
    public Dictionary<string, KeyColorSetting>? KeyColors { get; set; }
    /// <summary>Active screen fill: "#RRGGBB", "None" (no fill highlight), or null for the default blue.</summary>
    public string? HighlightFill { get; set; }
    /// <summary>Active screen border: "#RRGGBB", "None" (no border), or null for the default.</summary>
    public string? HighlightBorder { get; set; }
    /// <summary>Key light-up when pressed: "Off", "Flash" (quick on/off), "QuickFade" (quick on, fade off), "Fade" (fade on/off).</summary>
    public string KeyGlowMode { get; set; } = "Off";
    public string KeyGlowColor { get; set; } = "#6FD3FF";
    /// <summary>Grow/bold effect on key press is enabled.</summary>
    public bool KeyGrowOnPress { get; set; }
    /// <summary>How big the character grows: 1 (stays the same size), 2, 3 or 4.</summary>
    public double KeyGrowFactor { get; set; } = 4;
    /// <summary>The character turns bold while pressed.</summary>
    public bool KeyGrowBold { get; set; }
    /// <summary>Smoothly animate the size change (otherwise it snaps).</summary>
    public bool KeyGrowAnimate { get; set; } = true;
    /// <summary>Look for a newer release on GitHub about once a day (Updates: "Check for updates automatically").</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>A new version is downloaded and put in by itself, at a quiet moment or on exit.</summary>
    public bool InstallUpdatesAutomatically { get; set; } = true;
    /// <summary>When GitHub was last asked for the newest release.</summary>
    public DateTime? LastUpdateCheck { get; set; }
    /// <summary>The version the user chose to skip ("1.5.0").</summary>
    public string? SkipVersion { get; set; }
    /// <summary>The version an installer was started for, until the next start sees whether it went in.</summary>
    public string? UpdateInstalling { get; set; }
    public int UpdateInstallerPid { get; set; }
    /// <summary>The version that didn't go in last time, and when (it's tried again by itself a day later).</summary>
    public string? UpdateFailed { get; set; }
    public DateTime? UpdateFailedAt { get; set; }
    /// <summary>"Standard", "Scientific", "Programmer", "Date", "Time" or "Graphing".</summary>
    public string Mode { get; set; } = "Standard";
    /// <summary>Time mode: the unit plain numbers are typed in ("Hours", "Minutes", "Seconds" or "Milliseconds").</summary>
    public string TimeUnit { get; set; } = "Minutes";
    /// <summary>Graphing mode: angle unit for trigonometry ("Rad", "Deg" or "Grad").</summary>
    public string GraphAngle { get; set; } = "Rad";
    /// <summary>Width of the graph panel beside the calculator.</summary>
    public double GraphWidth { get; set; } = 440;
    /// <summary>The tape was open when Graphing mode hid it; it comes back when leaving Graphing mode.</summary>
    public bool TapeHiddenByGraph { get; set; }
    /// <summary>Programmer mode input/display base: 16, 10, 8 or 2.</summary>
    public int ProgrammerBase { get; set; } = 10;
    /// <summary>Programmer mode word size in bits: 64, 32, 16 or 8.</summary>
    public int WordBits { get; set; } = 64;
    /// <summary>"Arithmetic", "Logical" or "Rotate".</summary>
    public string ShiftKind { get; set; } = "Arithmetic";
    /// <summary>"Deg", "Rad" or "Grad" for trigonometry.</summary>
    public string AngleMode { get; set; } = "Deg";
    /// <summary>Show results in e-notation (F-E).</summary>
    public bool ScientificNotation { get; set; }
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }
}

public sealed class KeyColorSetting
{
    public string? Background { get; set; }
    public string? Foreground { get; set; }
}

public sealed class SessionInfo
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public DateTime Modified { get; init; }
    public int ScreenCount { get; init; }
}
