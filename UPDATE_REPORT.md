## NotchFlow Update

### Changes
- **12-Hour Clock Format:** Updated the clock display across the home view, game strip, and idle collapsed pill from 24-hour (`HH:mm`) to 12-hour (`h:mm tt`).
- **Live Network Speed in Game Strip:** Replaced the battery percentage indicator in the fullscreen game strip with real-time download/upload speed (e.g., `↓1.2M ↑0.3M` / `↓420K ↑12K`), calculated across active non-loopback/non-tunnel network interfaces.
- **Build:** Rebuilt `dist/NotchFlow.exe` (`173 KB`) with `build.ps1`.

### Modified Files
- `src/NotchWindow.cs`
  - Changed clock formatting in the timer tick to `now.ToString("h:mm tt")`.
  - Added `ReadNetSpeedText()` and `FormatNetSpeed()` using `System.Net.NetworkInformation`.
  - Swapped `_gsBat.Text` in the game strip to show live network speeds.

### Known Notes
- For fullscreen games like **Valorant**, set Display Mode to **Windowed Fullscreen** (borderless) so the game strip overlay stays visible. Exclusive Fullscreen bypasses standard topmost overlays.