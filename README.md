# WattFlip

A small Windows tray app that keeps your CPU cool and quiet at idle, and gives high-performance apps such as games full speed automatically.

Desktop CPUs often jump to their highest clock and voltage for every tiny background task. WattFlip adds an **Eco** power plan that caps the clock and lets unused cores sleep, then switches back to your normal plan when a high-performance app starts.

**Example:** on a Ryzen 9 5900XT with PBO, idle package power went from about 109 W and 68 °C to 56 W and 51 °C with a 3.6 GHz cap. That is one PC with a tuned CPU; your result will differ.

## Install

Download **WattFlip-Setup.exe** from the [latest release](https://github.com/hanyiabc/WattFlip/releases/latest). It needs no admin rights. Windows 11 includes everything it needs; Windows 10 needs .NET Framework 4.8.

The installer isn't code-signed, so Windows SmartScreen may warn you. Choose **More info → Run anyway** if you trust it, or build it yourself.

## Use

- **Left-click** the tray icon or press **Ctrl+Alt+P** to switch. Green leaf = Eco, red bolt = Performance.
- **Right-click → Auto** uses Eco, switches to Performance when a high-performance app starts, and goes back about 30 seconds after it closes. This is the default. Switching by hand turns Auto off.
- **Right-click → Auto-detect high-performance apps** adds newly installed games to the list; add other apps, such as video editors, in the settings. It uses the games Windows Game Bar has recognised and any Unity or Unreal games in your `app_folders`. Running Steam games are detected without being listed.

## Settings

**Right-click → Edit high-performance apps and settings** opens `%APPDATA%\WattFlip\config.json`. Changes apply a few seconds after saving; a new hotkey needs a restart of WattFlip.

| Setting | Meaning |
| --- | --- |
| `eco_clock_offset_mhz` | Eco clock cap, relative to your CPU's base clock. `0` = base clock, `300` = 300 MHz above it. |
| `eco_settings` | Extra processor settings for the Eco plan, by `powercfg` alias. `CPMINCORES` is the minimum percentage of cores kept awake; Windows chooses which cores to park. |
| `performance_apps` | High-performance apps: programs that trigger Performance |
| `ignored_apps` | Programs that auto-detect should never add |
| `app_folders` | Folders that auto-detect searches |
| `steam_apps` | Whether a running Steam app triggers Performance (`true` or `false`) |
| `steam_ignore_app_ids` | Steam app IDs that should not trigger it, such as Wallpaper Engine |
| `performance_plan` | Power plan used for Performance: the one that was active at first start |

WattFlip reads the base clock from Windows each time it starts, so nothing needs changing after a CPU upgrade. By default Eco doesn't boost at all; raise the offset if it feels slow. Going below the base clock may have no effect.

## Good to know

- WattFlip only switches Windows power plans. It doesn't touch the BIOS, voltages, overclocking or fan settings, and doesn't modify games.
- Tested on one AMD desktop. Intel hybrid CPUs and laptops are untested, and some laptops restrict custom power plans.
- Uninstalling restores your original plan and removes the Eco plan. Your settings stay in `%APPDATA%\WattFlip`.

## Build

Install the .NET SDK and run `dotnet build -c Release`. For the installer, run [Inno Setup 6](https://jrsoftware.org/isinfo.php) on `installer.iss` afterwards.

[MIT license](LICENSE)
