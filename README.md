# Multi-Screen Calculator for Windows

A standard calculator whose display can be **split into several independent screens**, each with its own
calculation, so you can keep several sums going side by side (fuel, groceries, rent split…) in one window.

<p align="center">
  <img src="docs/screenshots/hero.png" width="540" alt="Six named, colored screens with separate calculations, a Σ total of all screens, and the tape for the active screen on the right">
  <br>
  <sub>Each screen has its own name, color and calculation. The tape tallies the active screen, and Σ adds up the screens.</sub>
</p>

## Install

Download from the [latest release](https://github.com/seenixh/MultiScreenCalculator/releases/latest):

- **`MultiScreenCalculator-Setup-<version>.exe`**: installer. Installs for your user only (no administrator prompt), adds a Start-menu shortcut, and can open `.mscalc` session files.
- **`MultiScreenCalc.exe`**: standalone app; no install needed, just run it.

Both include .NET, so nothing else needs to be installed. Requires 64-bit Windows 10 or 11.

**Updates:** the calculator checks this repository's releases about once a day. ☰ → Options → **Updates…** shows your version and when it last checked; you can check right away there, read what's new, and download and install a new version with one click, or skip it.

With **Install updates by themselves** on (the default), a new version is downloaded in the background and checked: its size and SHA-256 must match what GitHub published for it, and it must be a newer Multi-Screen Calculator. It then goes in with nothing shown, either once the PC has been left alone for a few minutes while the calculator isn't the window in front (or is minimized) or when you close it. It comes back as it was, with your screens, without taking the focus. While another copy of the calculator is open, the update waits for the last one. If an update ever doesn't go in, the app says so and tries again by itself a day later. With the setting off, an **Update** button in the toolbar tells you about a new version, and nothing is downloaded until you choose to. An installed copy updates with the release's installer; the standalone `MultiScreenCalc.exe` replaces itself. Your screens, sessions and settings are kept either way.

The check is an anonymous request to GitHub; nothing about you or your calculations is sent.

## Screenshots

<table>
  <tr>
    <td align="center" valign="top" width="33%">
      <img src="docs/screenshots/scientific.png" width="250" alt="Scientific mode: circle area, hypotenuse, sine, compound interest and a logarithm, each on its own screen"><br>
      <b>Scientific</b> (Alt+2)<br>
      <sub>π, powers, roots, logs and trigonometry</sub>
    </td>
    <td align="center" valign="top" width="33%">
      <img src="docs/screenshots/programmer.png" width="250" alt="Programmer mode in hex: packing an RGB color with shifts and OR, a byte mask, an XOR and a shift, with HEX, DEC, OCT and BIN readouts"><br>
      <b>Programmer</b> (Alt+3)<br>
      <sub>HEX, DEC, OCT and BIN at once, bitwise operators and shifts</sub>
    </td>
    <td align="center" valign="top" width="33%">
      <img src="docs/screenshots/time.png" width="250" alt="Time calculation: race splits, a work week, a flight with layover, a movie marathon and a running pace, with HRS, MIN, SEC and MS readouts"><br>
      <b>Time calculation</b> (Alt+5)<br>
      <sub>Add, multiply and divide times, shown in every unit</sub>
    </td>
  </tr>
  <tr>
    <td align="center" valign="top" colspan="2">
      <img src="docs/screenshots/graphing.png" width="520" alt="Graphing mode: a sine wave, a parabola and a line drawn in their screens' colors, with the trace showing each function's value at the pointer"><br>
      <b>Graphing</b> (Alt+6)<br>
      <sub>Every screen with x is a function in its own color; drag, zoom and hover to trace</sub>
    </td>
    <td align="center" valign="top">
      <img src="docs/screenshots/date.png" width="250" alt="Date calculation: 9 months, 1 week, 4 days (286 days) between March 13 and December 24, 2026"><br>
      <b>Date calculation</b> (Alt+4)<br>
      <sub>Days between dates, or add and subtract years, months and days</sub>
    </td>
  </tr>
  <tr>
    <td align="center" valign="top" colspan="3">
      <img src="docs/screenshots/customize.png" width="420" alt="A customized calculator: colored operator, clear and equals keys, gold digits, screens with their own background, digit and name colors, a gold highlight border and the tape on the left"><br>
      <b>Make it yours</b><br>
      <sub>Key colors, screen and name colors, the active-screen highlight, and the tape on either side</sub>
    </td>
  </tr>
</table>

## Features

| | |
|---|---|
| **Split screens** | The `+` button (Ctrl+N) adds a screen. By default, pressing `=` on the last screen opens a fresh one (turn this off under ☰ → Options). Six screens fit in the default window; more scroll, with the scrollbar in its own lane beside the screens. |
| **Resizing** | The keypad keeps its size. Making the window taller or shorter only changes the screen area, so a taller window shows more screens. |
| **Name screens** | Double-click a screen's name, press F2, or right-click → Rename. |
| **Screen colors** | Right-click a screen → Colors to set its background, digits or name color (swatches, a hex box, or "More colors…"), or reset them. The palette button on hover (or Ctrl+B) goes straight to the background. The active screen keeps a bright outline and bold name. |
| **Active screen highlight** | ☰ → Screen highlight: pick a different fill color for the active screen or turn the fill off, and pick a border color or turn the border off. |
| **Custom keypad** | Right-click any key to change its background or text color, or choose "Move this key…" and click the key it should swap places with. "Reset to default layout" and "Reset all key colors" undo it all. |
| **Key light-up** | Right-click a key → Light up when pressed (also under ☰ → Options): the character lights up in a color you choose, either quick on/quick off, quick on/fade off, or fade on/fade off. |
| **Key grow / bold** | Right-click a key → Grow / bold when pressed (also under ☰ → Options): turn it on or off, pick 1× (same size), 2×, 3× or 4×, add Bold, and choose whether the size change is animated or snaps. 1× + Bold makes keys just turn bold. Works together with light-up. |
| **Move screens** | Drag a screen (it lifts up and the others slide out of the way), use ▲ ▼ on hover, Ctrl+↑ / Ctrl+↓, or right-click → Move. |
| **Tape** | Ctrl+T (or the list button) shows an adding-machine style tape for the active screen, on the left or right (☰ → Tape). It lists each calculation line by line and tallies the one you're typing live. Double-click a value to reuse it. Right-click the tape to change its text color and size, switch sides, or put a calculation back on the screen. Drag the window edge on the tape's side to resize just the tape; it keeps that width when closed and reopened. |
| **Save states** | Everything is saved automatically and restored on next launch. Save named sessions (Ctrl+S / Ctrl+Shift+S), manage them (Ctrl+O), or import/export `.mscalc` files (☰ → Session). |
| **Undo / redo** | The ↶ ↷ buttons at the left of the status row, or Ctrl+Z / Ctrl+Y (or Ctrl+Shift+Z), undo and redo every change, including deleted screens, colors, and loading a session. The buttons dim when there's nothing to undo or redo. |
| **Σ total** | The status row shows the total of all screens; click it to insert the total. Right-click a screen → "Include in total" to leave it out. |
| **Use one screen's result in another** | Ctrl+click a screen (or right-click → Use in…) to drop its value into the active screen. |
| **Memory** | MC, MR, M+, M−, MS (shared by all screens). MC and MR are grayed out until memory holds a value. |
| **Scientific mode** | ☰ → Scientific (Alt+2) switches to a scientific keypad modelled on the Windows Calculator: 2nd, π, e, x², x³, 1/x, \|x\|, exp, mod, √x, ∛x, n!, xʸ, ʸ√x, 10ˣ, 2ˣ, eˣ, log, logᵧx, ln, plus a Trigonometry menu (sin, cos, tan, sec, csc, cot with inverse and hyperbolic versions) and a Function menu (\|x\|, floor, ceiling, random). DEG/RAD/GRAD sets the angle unit and F-E shows results in e-notation. Everyday arithmetic stays exact; answers too large for that (like 30!) switch to floating point instead of failing. ☰ → Standard (Alt+1) switches back. |
| **Programmer mode** | ☰ → Programmer (Alt+3). The active screen's value is shown in HEX, DEC, OCT and BIN at once; click a base to type in it (A–F unlock in HEX, digits a base doesn't have are grayed out). The Bitwise menu has AND, OR, NOT, NAND, NOR and XOR (keyboard & \| ^ ~), « and » shift (< >), and the Bit shift menu picks arithmetic, logical or rotating shifts. The word-size button cycles QWORD, DWORD, WORD and BYTE (64/32/16/8-bit, two's complement). Each screen still keeps its own calculation and tape. |
| **Date calculation** | ☰ → Date calculation (Alt+4). *Date difference* shows the years, months, weeks and days between two dates plus the total day count, which one click puts into the active screen. *Add or subtract* adds or subtracts years, months and days from a date. |
| **Time calculation** | ☰ → Time calculation (Alt+5). Type times in clock notation (1:30 is 1 hour 30 minutes, 1:30:15.5 adds seconds and milliseconds) or with the h, min, s and ms keys (1 h 30 min). Results show as h:mm:ss.fff, and the HRS, MIN, SEC and MS readouts show the same time as a total in each unit. Plain numbers added to a time count in the unit you pick there (minutes by default). Times can be multiplied and divided (1:30 × 2 = 3:00:00), and a time divided by a time gives a plain number (1:30 ÷ 0:15 = 6). Now inserts the current time of day. |
| **Graphing** | ☰ → Graphing (Alt+6). Type a function of x on any screen (the x key, or X on the keyboard) and it's drawn in the graph panel beside the screens, each in its own color shown as a stripe on the screen. Press = to keep it and start the next one. Drag to move the graph, scroll to zoom at the pointer, double-click to reset, and hover to trace the value of every function at that x. The panel's buttons zoom and copy the graph as an image, and RAD/DEG/GRAD sets the angle unit for trig functions. The scientific keypad works as usual for building functions. |
| **Keypad** | Laid out like the Windows 11 Calculator (% CE C ⌫ / ¹⁄x x² ²√x ÷ / digits / ± 0 . =), with "=" in your Windows accent color, plus ( ) on the memory row. Results use exact decimal math (0.1 + 0.2 = 0.3). |
| **Decimals** | The `Dec` chip switches between Auto, 0–8 places (default 2). Thousands separators can be toggled. |
| **Export** | Copy all screens or the tape as text (Ctrl+Shift+C), or export to CSV (☰ → Copy & export). |
| **Always on top** | Pin button or Ctrl+Shift+T. |
| **Logs** | The app keeps a log of errors, warnings and updates, with its own version and the Windows version. ☰ → Save logs… asks where to save it, puts it in one text file there, and tells you where the file is. Personal details (your name, folders, email and IP addresses, this PC's name) are masked as the log is written, and your calculations and the names of your screens and sessions are never in it. The log stays on your PC. |

Press **F1** in the app for the full keyboard shortcut list.

## Data

Settings, the autosave, saved sessions and the log live in `%APPDATA%\MultiScreenCalc`.
Set the environment variable `MULTISCREENCALC_DATA` to use a different folder (for example, a portable copy on a USB stick).

The log is `app.log`. At 512 KB it becomes `app.log.old` and a new one is started, so the two never take more than about 1 MB. Logs that versions up to 1.5.0 kept (`error.log` and `updates.log`) are moved into it, masked.

## Building

Needs the .NET 10 SDK. For the installer you also need [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
.\tools\build-release.ps1          # builds dist\MultiScreenCalc.exe, the installer and its .sha256
```

For a quick development build that uses the installed .NET runtime:

```powershell
dotnet publish src\MultiScreenCalc -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Built-in checks: `MultiScreenCalc.exe --selftest result.txt` runs over 400 checks of the calculation engine (standard, scientific, programmer and time), graphing, date math, the multi-screen behavior, the tape, and the log and its masking.
`--demo --screenshot out.png [--tape Right]` renders a sample window to an image without touching your saved data.
`.\tools\screenshots\capture.ps1` retakes the README screenshots from the sample sessions in `tools\screenshots\data`.

To try updates without touching a real install, build a test installer (`.\tools\build-release.ps1 -TestInstaller`, or `ISCC.exe /DAppVersion=<v> /DTestBuild installer\MultiScreenCalculator.iss`). It installs as "Multi-Screen Calculator Test", leaves the `.mscalc` file type alone, and starts the app only for a copy with its own data folder (`MULTISCREENCALC_DATA` set). Such a copy also reads `MULTISCREENCALC_TEST_API` (a stand-in for GitHub's latest-release URL, such as a local server on 127.0.0.1), `MULTISCREENCALC_TEST_VERSION` (the version it acts as) and `MULTISCREENCALC_TEST_QUICK=1` (checks and quiet moments in seconds instead of hours and minutes). What updates do is noted in `app.log` in the data folder. `MultiScreenCalc.exe --update-check out.txt [version] [--download]` checks GitHub as if it were that version, and with `--download` downloads and checks the update without running it.

### Making a release

1. Bump `<Version>` in `src/MultiScreenCalc/MultiScreenCalc.csproj`.
2. Run `.\tools\build-release.ps1`.
3. Create a GitHub release tagged `v<version>` and attach the three files from `dist\`: `MultiScreenCalculator-Setup-<version>.exe`, its `.sha256`, and `MultiScreenCalc.exe`, with those names (installed copies update with the installer, standalone ones with the `.exe`, and versions before 1.5.0 check the `.sha256`).
