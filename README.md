# PC Dynamic Island v10

Based on the working PCIsland v9-custom3 project.

## Included in this update
- Optional lightweight snowfall inside the island, enabled from Settings → Effects → Snow on/off. The setting is saved in settings.json.
- A subtle scale-up animation when the pointer enters the island and a smooth return when it leaves.
- The expanded panel automatically collapses after 10 seconds without mouse activity over the island. Moving the pointer over the island resets the idle timer.
- Existing media, game statistics, themes, notification history and settings are retained.

## Platform integration notes
Windows notification listener can display notification text, but it does not expose Telegram's private sender avatar or provide a supported way to send a reply back into Telegram Desktop. A real inline reply requires a separate Telegram client integration (for example TDLib / Telegram API with user authorization); this project does not ask for or store Telegram credentials.

## Build
Build with .NET 8 SDK on Windows using the existing GitHub Actions workflow or `dotnet publish PCIsland.csproj -c Release -r win-x64 --self-contained -o publish`.

## v11 additions

- **Игры** tab: CPU/GPU utilization, CPU/GPU temperatures (via LibreHardwareMonitor), RAM, ping, free/total space for ready drives, and live network throughput.
- **Буфер** tab: last five text clipboard entries captured while PC Island is running. Each preview is limited to three lines; click an entry to copy its full text back to the clipboard.
- Snow setting now clearly shows its enabled/disabled state.
- Slightly stronger hover enlargement and cached system-stat sampling to reduce layout/value flicker.

Temperature sensors depend on hardware/driver support; unavailable readings are shown as `—`. Some sensors may require running PC Island with administrator privileges. Clipboard history starts collecting after the app launches and is stored only in memory (not persisted).
