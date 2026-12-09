# Character Auto Login

Log in to a character from the FFXIV title screen. The plugin remembers your data center, world, character slot, and auto-login preference for each launcher account.

## Getting started

1. Add the [repository URL](https://github.com/Calamyr/DalamudPlugin#repository-url) under **Experimental** → **Custom Plugin Repositories** in `/xlsettings`. Save, then open `/xlplugins` and install **Character Auto Login**.
2. In the lobby, choose your **Data center**, **World**, and **Character index** (1–8). Use `/characterautologin` to reopen the window.
3. Click **Start** to start manually, or enable **Auto login** to start after the countdown. Click **Pause** to stop the current run.

With **Auto login** enabled, returning to the lobby after playing starts a fresh countdown. **Action delay (s)** sets the minimum wait before the first login action and between subsequent actions.

## Supported launchers

| Client | Launchers |
| --- | --- |
| Global | FFXIVStellarLauncher, FFXIVQuickLauncher, FFXIVSuperLauncher |
| China | FFXIVStellarLauncher, XIVLauncherCN (Soil), FFXIVSuperLauncher |

FFXIVSuperLauncher support covers the Windows portable edition.
