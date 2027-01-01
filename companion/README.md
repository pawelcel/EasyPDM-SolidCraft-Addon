# EasyPDM companion

A small program on a CAD workstation that does the network part for CAD integrations that
cannot reach the EasyPDM server themselves — today [SolidCraft](../README.md),
whose plugins have no network access.

```
easypdm-companion login --server http://host:port   approve the sign-in in the browser
easypdm-companion setup-solidcraft --plugin easypdm-solidcraft-plugin.zip
easypdm-companion                                    the icon in the system tray (serves the outbox like `watch`)
easypdm-companion autostart [--off]                  the tray icon when you log in
easypdm-companion watch                              process what the SolidCraft plugin sends, in a terminal
easypdm-companion status | logout | process | download
```

- **Login** goes through the browser (device login, `DeviceLoginEndpoints.cs` on the server):
  the companion shows a code, EasyPDM opens in the browser and you allow it there. It then holds
  its own macro token (client "EasyPDM companion"), listed and revocable in Settings → Users.
  `--password` signs in with the password instead. The token is kept in
  `~/.config/EasyPDM/companion.json` (`%APPDATA%\EasyPDM` on Windows), readable only by you.
- **In the system tray** (the program without a command, what `autostart` sets up — the per-user
  Run key on Windows, `~/.config/autostart` on Linux): an icon whose menu shows what the
  companion is doing and how the last request ended, with Download, Candidate, Folder…, Log in / Log out,
  Start with the computer, Show the log and Quit. The output goes to
  `%LOCALAPPDATA%\EasyPDM\companion.log` (`~/.local/state/EasyPDM/companion.log`), started afresh
  each time, and every outcome — uploaded, or why not — appears as a desktop notification. One
  program serves the outbox at a time: a second one (another icon, or `watch`) says so and stops.
- **Outbox**: `Documents/EasyPDM/outbox` (the language-specific Documents folder; the SolidCraft
  Flatpak sees only that folder). Each request is processed once; its files then move to
  `outbox/done` and its outcome is written as `<id>.result.json`.
- **Uploads** follow the FreeCAD add-on and the SolidWorks macros: linked designs go to their item, new
  ones are created or picked in the browser through the macros' ticket flow, a released item
  gets a new revision only with a comment. The material of a part follows the design on every
  upload while its item is in progress. The preview, the mass and the material of the bodies come from `solidcraft-cli`
  (the Flatpak on Linux, `Program Files\SolidCraft` on Windows; `--solidcraft-cli PATH` to
  override).
- **Downloads** go to `Documents/EasyPDM/designs`, or to the folder chosen once with the plugin's
  Folder command or `easypdm-companion folder DIR` (inside Documents with the Flatpak), with the item link written into the design,
  and open in the running SolidCraft through its local control channel when that is on.

Releases carry `EasyPDM_SolidCraft_Companion_win-x64_vX.zip` and
`EasyPDM_SolidCraft_Companion_linux-x64_vX.zip` (named after SolidCraft, the program it is for):
one self-contained program (no .NET to install) with the SolidCraft plugin package beside it,
which `setup-solidcraft` picks up by itself. Installing step by step:
[Installation](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Installation) on this add-on's wiki.

Build: `dotnet build companion` (.NET 10, no other dependencies).
