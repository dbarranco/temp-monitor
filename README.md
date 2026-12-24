# Temp Monitor

A read-only Windows tray app for [Fan Control](https://getfancontrol.com/). Record a gaming session, find a temperature spike, then switch to fan RPM or CPU power to see what happened around it.

## Get started

1. Use 64-bit Windows 10 or 11 with .NET Framework 4.8. Start Fan Control and install the [FanControl.MCP plugin](https://github.com/huelsevoort/fancontrol-mcp) using its setup instructions. Fan Control alone does not provide the required endpoint.
2. Keep the plugin on loopback. The app expects an unauthenticated local JSON endpoint at `http://127.0.0.1:48620/mcp`. Write access is unnecessary. Keep it disabled where possible. Do not expose the port to your network or disable authentication on a shared machine.
3. Download the source ZIP, extract it, and run `build.cmd` from the extracted directory. The script uses the Windows .NET Framework compiler, builds the app and runs the offline tests. No NuGet packages are needed.
4. Open `bin\TempMonitor.exe`. Look for **Recording** and a sensor count in the status bar. Each launch starts a new session.

For a different loopback port, set the environment variable `TEMP_MONITOR_PORT` before starting the app. Invalid values fall back to 48620.

## Review a match

- Expand a device to see current, minimum and maximum readings. **Reset min/max** starts a fresh live range without deleting saved data.
- Double-click a sensor to plot it. Selecting a different unit replaces the current graph. Use the checklist to hide individual lines. The color legend matches the hover readout.
- Drag across an interval to zoom, right-drag to pan, or use the wheel. Pinch support depends on the device. **Reset zoom** returns to the most recent 15 minutes live or the full saved session.
- Sampling defaults to two seconds. Choose five or ten seconds for longer runs. Brief spikes between polls may be missed.
- Closing the window keeps recording in the tray. Double-click the icon to reopen it. Right-click and select **Exit** to finish. On the next launch, select the previous recording in **Session**.
- Compare the same game, scene and frame cap at similar room temperatures. RPM is a useful comparison, but cannot measure noise in decibels.

## Data and limits

The app calls only `list_temperatures`, `list_fans` and `list_hardware_sensors` through the local MCP server. It never writes fan curves. Available sensors and labels depend on the plugin and hardware. Automatic CPU/GPU selection is a best guess. Choose sensors manually if needed.

**Log folder** opens `%LOCALAPPDATA%\TempMonitor\Sessions`. Each JSONL line contains a Unix timestamp in seconds and a map of sensor IDs to values. New IDs have metadata including model names and units. Review recordings before sharing them. No automatic uploads or log deletion. Live history keeps at most 43,200 samples per sensor. Opening an old recording loads it into memory.

If the connection fails, check Fan Control's log for the MCP listener and confirm the port. The app retries automatically. A missing fan reading can indicate an unconnected header. The app cannot detect physical fan placement.

## Development

Run `build.cmd` after changes. Tests use synthetic inputs for Intel, Ryzen, Radeon, GeForce, Arc, missing sensors, port selection and history retention. These tests do not certify physical hardware compatibility.

With the plugin running, run `bin\TempMonitor.exe --validate` and check for a fresh `bin\validation.txt` or `bin\startup-error.log`. A local smoke test with Fan Control 290 and MCP 1.1.0 discovered 99 sensors. Test other versions before relying on them.

Independent project. Fan Control and its plugin are separate dependencies distributed under their own terms.

[MIT license](LICENSE)

## Optional GitHub Actions build

Move `windows-ci.yml.example` to `.github/workflows/windows.yml` to enable builds on Windows runners. The workflow runs the same offline tests and uploads the executable as an artifact.
