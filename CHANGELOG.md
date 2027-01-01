# Changelog

All notable changes to EasyPDM for SolidCraft are documented in this file. Version 0.9.0 was
released with EasyPDM itself; see the
[EasyPDM changelog](https://github.com/pawelcel/EasyPDM/blob/main/CHANGELOG.md#090) for it.

## [27.1.3]

**In short:** an older design no longer replaces a newer one in EasyPDM, and the new Lock command locks the open design's item.

Replace the companion, and install the plugin again to get its Lock command. The server needs no update.

### Added

- **Lock.** The plugin's new Lock command locks the open design's item for you, and releases the lock when it is yours. Somebody else's lock is named and left alone. Install the plugin again to get the command.

### Changed

- **Linked designs that were not found are named in the upload's message.** They are left out of the BOM, which until now only the log said.
- **The part a drawing shows is picked beforehand.** When a drawing is attached to an item, the item of the first model it shows is already chosen in the browser, and another one can be picked instead.

### Fixed

- **An older file no longer replaces a newer one.** Upload stops before anything is sent when somebody has uploaded a newer version of the design, or of a linked design it would send, since this computer last downloaded or uploaded it. The message names the file, who uploaded the newer one and when. Designs downloaded before this version are recognised after their next download or upload; a file brought from another computer may not be recognised.

## [27.1.2]

**In short:** send your own version of an item as a candidate, for the project's lead to pick from, keep one file name through all revisions, and upload drawings as items with a number of their own.

Replace the companion, and install the plugin again to get its Candidate command; the switch in the tray icon's menu works without that. All three functions need EasyPDM 27.1.2; with an older server the add-on works as before.

### Added
- **Candidate.** With the new Candidate switch on (the plugin's Candidate command or the tray icon's menu), Upload does not replace the item's file: your design, with its STEP, picture, 3D view, drawing PDF, mass, material and components, goes beside it as your candidate, and the project's lead picks in EasyPDM which one becomes valid. It works also while somebody else has the item locked or the item is released. Only the open design is sent, so its linked designs have to be in EasyPDM already. Needs EasyPDM 27.1.2.
- **One file name for the life of an item.** When EasyPDM is set to leave the revision out of the CAD file name (Settings → Numbering, from EasyPDM 27.1.2), the design of items created from then on is called `C0005.sc` in every revision, so assemblies need no repointing after a new one. STEP and PDF files keep the revision in their name. With an older EasyPDM nothing changes.
- **Drawings with a number of their own.** A design with a drawing and no bodies of its own, only linked designs, can be an item of the kind Drawing. With one linked design the browser asks one thing on the first upload: is it a new drawing, or does it belong to an existing item? With several, the form offers Drawing beside Assembly. The design and its PDF go there, and a drawing item is linked to the parts and assemblies it shows. Later uploads ask nothing and go to the same place; once a linked part has a new revision and you upload the drawing again with it, its "To be checked" mark goes away. Download brings a drawing together with the designs it shows. Needs EasyPDM 27.1.2.

## [26.12.31]

**In short:** Download no longer takes another `.sc` attachment for the item's own design.

Update: quit the companion (Quit in its icon's menu), unpack the new companion zip over the old one and start it again. The plugin has not changed: there is nothing to reinstall in SolidCraft. The EasyPDM server stays as it is.

### Fixed
- **Download takes the item's CAD file.** An ordinary attachment of the same revision, if it was a `.sc` file too, could be fetched instead of the item's own design. It is now taken only when the item has no CAD file. Of two CAD files of one revision, the newer one is fetched.

## [26.12.30]

**In short:** the material in EasyPDM follows SolidCraft on every upload until the item is released.

Update: quit the companion (Quit in its icon's menu), unpack the new companion zip over the old one and start it again. The plugin has not changed: there is nothing to reinstall in SolidCraft. The EasyPDM server stays as it is. Tried with SolidCraft 0.78.0.

### Changed
- **The material follows SolidCraft while the item is in progress** ([#3](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/issues/3)). Every upload now sets the item's material to the design's, as it always did with the mass and as the SolidWorks and FreeCAD add-ons do. Before, the bodies' material only filled an empty field, so a part changed to copper had a copper mass and an ABS material. A material picked in EasyPDM is replaced as well; a design without a material leaves the field alone, and a released item keeps its material until a new revision is started.

### Fixed
- **The bodies' material when one body has none** ([#3](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/issues/3)). With the "Material" property empty, the material comes from the bodies, but a body without a material, such as a tool body kept after a cut, counted as a second material and the item got none. Such bodies are now passed over. When the bodies have several materials the field still stays empty, and the companion's log names them.

## [26.12.24]

**In short:** the material of a SolidCraft part now reaches its item in EasyPDM.

Update: quit the companion (Quit in its icon's menu), unpack the new companion zip over the old one and start it again. The plugin has not changed: there is nothing to reinstall in SolidCraft. The EasyPDM server stays as it is.

### Fixed
- **The material reaches EasyPDM** ([#2](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/issues/2)). The "Material" design property was sent to the companion, which did not pass it on. It now fills the Material field of the new item's form and is saved on an item that already exists; a material EasyPDM does not know yet is added to its list. When the property is empty, the material of the bodies is used, provided they all have the same one; it only fills an empty field, so a grade chosen in EasyPDM is never replaced by a general "Steel". Assemblies have no material, as in EasyPDM.

## [26.12.23]

**In short:** downloading an item again no longer loses changes you made to its design. Updating is recommended for everyone who downloads designs with the companion.

This is 26.12.22.1 under a version number the SolidCraft Workshop accepts: it takes three numbers, not four. Whoever has 26.12.22.1 already needs nothing new.

Update: quit the companion (Quit in its icon's menu), unpack the new companion zip over the old one and start it again. The plugin has not changed: there is nothing to reinstall in SolidCraft. The EasyPDM server stays as it is.

### Fixed
- **Download keeps your changes.** Downloading an item again replaced a design you had changed since, without a word, and removed the `.bak` SolidCraft had made of it. A changed design is now kept beside the downloaded one as `… (mine date time).sc`, and the message says so; your `.bak` stays. The first download after this update keeps such a copy also of designs you did not change, because older versions did not note what they had downloaded.

## [26.12.22.1]

**In short:** downloading an item again no longer loses changes you made to its design. Updating is recommended for everyone who downloads designs with the companion.

Update: quit the companion (Quit in its icon's menu), unpack the new companion zip over the old one and start it again. The plugin has not changed: there is nothing to reinstall in SolidCraft. The EasyPDM server stays as it is.

### Fixed
- **Download keeps your changes.** Downloading an item again replaced a design you had changed since, without a word, and removed the `.bak` SolidCraft had made of it. A changed design is now kept beside the downloaded one as `… (mine date time).sc`, and the message says so; your `.bak` stays. The first download after this update keeps such a copy also of designs you did not change, because older versions did not note what they had downloaded.

## [26.12.22]

**In short:** on Windows, the companion in the background (the tray icon, or autostart) runs SolidCraft properly again.

Update: quit the companion (Quit in its icon's menu), unpack the new companion zip over the old one and start it again. The plugin has not changed: there is nothing to reinstall in SolidCraft. Linux is not affected.

### Fixed
- **Previews and uploads from the background on Windows.** Started at login (the tray icon, or `watch --background` before it), the companion could not start `solidcraft-cli` properly: it failed with "The request is not supported (os error 50)", so new items came without their 3D view and uploads to a linked item failed with "SolidCraft could not read …". It now gives `solidcraft-cli` streams and a hidden console of its own, as it has in a console window. ([#1](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/issues/1))

## [26.12.20]

**In short:** the companion gets an icon in the system tray, and Cancel in the browser stops a transfer.

Update: quit the running companion (`watch` in its terminal), unpack the new companion zip over the old one, start `easypdm-companion` without a command, and choose **Start with the computer** in the icon's menu (or run `easypdm-companion autostart` once) so the icon replaces the old `watch --background` entry at login. The plugin has not changed: there is nothing to reinstall in SolidCraft. Works with EasyPDM 26.12.18.

![The EasyPDM companion's menu in the system tray: status, last result, Download, Folder, Log out, Start with the computer, Show the log, Quit](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/companion-tray-menu.png)

### Added
- **The companion lives in the system tray.** Started without a command (a double click, or at login after `easypdm-companion autostart`), it shows an icon whose menu says what it is doing and how the last upload or download ended, with Download, Folder…, Log in / Log out, Start with the computer, Show the log and Quit; closing a terminal no longer stops it. Run `autostart` again once to switch from the old `watch --background` entry. `watch` in a terminal still works, and only one of them serves the outbox at a time.
- **Cancel in the browser stops the transfer.** The Cancel button of EasyPDM's transfer panel now stops an upload or download before the next file, and while the item is being chosen in the browser; what was already sent stays.

## [26.12.18]

**In short:** a Report a problem command for the open design.

Update: unpack the new companion zip over the old one, run `easypdm-companion setup-solidcraft` again and install the plugin zip it writes in SolidCraft (Preferences → Plugins → Install plugin…, granting the outbox folder as before; the plugin has a new command), then restart `easypdm-companion watch`. Update the EasyPDM server to 26.12.18 first.

![SolidCraft's Model ribbon with the new Report a problem command in EasyPDM's group](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/solidcraft-plugins-ribbon.png)

### Added
- **Report a problem.** The plugin's new command opens the design's item in the browser with EasyPDM's report form on it, where you say what is wrong and add a photo or a file. Needs EasyPDM 26.12.18, and both the new companion and the new plugin; an older server shows just the item.

### Changed
- **Download and Report a problem start with one click.** Their dialog only said "This entry has no settings" and waited for Run; from SolidCraft 0.62 on they run as soon as they are clicked. Log out still asks, as a misplaced click would sign the companion out.

### Fixed
- **No more red error in the commands' dialogs.** SolidCraft runs a command once as a preview while its dialog is open, without any of the plugin's permissions, so Upload showed "permission denied: command file.save_as needs the `file` permission" although access had been granted and Run worked. The commands change nothing to preview, so the Preview box is gone.
- **A design from another server says so.** Uploading a design whose item is not on the server the companion is signed in to ended with "GET /items/…: 404"; the message now says that the item was deleted there or the design was uploaded to another server.

## [26.12.17]

**In short:** SolidCraft drawings get EasyPDM's title block, filled in from the item, and go to EasyPDM as the drawing PDF; also a security check of the build tools.

Update: unpack the new companion zip over the old one, run `easypdm-companion setup-solidcraft` again and install the plugin zip it writes in SolidCraft (Preferences → Plugins → Install plugin…, granting the outbox folder as before), then restart `easypdm-companion watch`; the drawing templates appear in `Documents/EasyPDM/SolidCraft`. Drawings need SolidCraft 0.66; checked against SolidCraft 0.66.0 on Linux. More on the wiki: [Drawings](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Drawings).

![A SolidCraft drawing on EasyPDM's A3 sheet, its title block filled in from EasyPDM](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/solidcraft-drawing.png)

![EasyPDM's title block on a SolidCraft drawing, close up](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/solidcraft-title-block.png)

### Security
- **Build tool checked before use.** The release and check workflows downloaded `wasm-tools`, which builds the plugin, without checking it; its SHA-256 is now verified against the digest GitHub lists for that release. The companion itself needed no change: it already keeps only the last part of the file names the server sends.

### Added
- **Drawings with EasyPDM's title block** (SolidCraft 0.66 or later). The companion writes A3, A2 and A1 drawing templates into `Documents/EasyPDM/SolidCraft` with the same title block as the FreeCAD and SolidWorks sheets. Upload and Download fill it from the item: drawing number, revision, name (with its translations on a multilingual project), company and logo, who drew and approved the current revision and when; material, mass, scale and sheet come from SolidCraft itself. Upload also sends the design's first drawing as the item's drawing PDF, which the server stamps on review and release like the other add-ons' sheets. `easypdm-companion templates` writes the templates again. EasyPDM's buttons stay on the Model ribbon: SolidCraft 0.66 does not let plugins add buttons to the Drawing workspace, so a drawing is uploaded from the Design workspace.
- **The plugin on its own in each release.** `easypdm-plugin.zip` sits beside the companion packages, so the [community plugin list](https://tharje.github.io/solidcraft-plugins/) offers the plugin itself instead of the Linux companion. It still needs the companion, whose `setup-solidcraft` makes the copy with this computer's outbox filled in. Added to 26.12.10 as well.

## [26.12.10]

**In short:** a Folder command chooses once where Download saves designs, and the commands have icons of their own.

Update: unpack the new companion zip over the old one, run `easypdm-companion setup-solidcraft` again and install the plugin zip it writes in SolidCraft (Preferences → Plugins → Install plugin…, granting the outbox folder as before; the plugin has a new command), then restart `easypdm-companion watch`. Checked against SolidCraft 0.60.1 on Linux.

![SolidCraft's Model ribbon with EasyPDM's commands and their new icons, Folder among them](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/solidcraft-plugins-ribbon.png)

![The Folder command's form, with Browse…](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/solidcraft-folder.png)

### Added
- **A Folder command.** The plugin's new Folder command (with a Browse… button) chooses once where Download saves designs; the companion keeps it and uses it without asking, instead of always `Documents/EasyPDM/designs`. With the Flatpak the folder has to be inside Documents, the only folder it sees, and a folder outside is refused with that reason. `easypdm-companion folder [DIR]` shows or sets it from the command line. A chosen folder that has gone is reported before an item is picked, not created again.
- **Icons of their own.** Upload, Download, Folder, Log in and Log out show their own icons on the ribbon, in the menus and in their dialogs, instead of the same plug for all five; drawn in SolidCraft's icon style and palette, so they follow the light and dark themes. SolidCraft before 0.60 shows the plug as before.

## [26.12.1]

The first version numbered by date (year.month.day), like EasyPDM itself from 26.12.1; it follows 0.9.3.

**In short:** the companion also sends a light 3D model with each design, which EasyPDM 26.12.1 turns in the browser.

Update: unpack the new companion zip over the old one and restart `easypdm-companion watch` (or log out and in, with autostart). The plugin is unchanged; no need to reinstall it.

![The model turned in 3D in EasyPDM's preview box](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM/images/using-model-3d.png)

### Added
- **A model to turn in 3D in EasyPDM.** With each design the companion now also sends a light GLB, SolidCraft's own export at standard quality, which EasyPDM shows as a model to turn in the item panel next to the picture. Needs EasyPDM 26.12.1 or later and, on a server with a list of allowed file types, `.glb` in it; otherwise the upload goes through without the 3D view and the terminal says why.

## [0.9.3]

**In short:** a sturdier companion: signing in with an address typed without `http://` works, one failed request no longer ends `watch`, and on Windows the newest of two SolidCraft installs is used, which SolidCraft 0.52's new design format needs.

Update: unpack the new companion zip over the old one and restart `easypdm-companion watch` (or log out and in, with autostart). The plugin is unchanged; no need to reinstall it. The SolidCraft operations the companion runs were checked against SolidCraft 0.52.0 on Linux.

### Fixed
- **Signing in with an address without `http://`.** Typing the server as `192.168.1.10:5000` in SolidCraft's Log in box crashed `easypdm-companion watch` ("An invalid request URI was provided"). A missing scheme now means `http://`, and an address that still makes no sense is refused with a message.
- **The newer SolidCraft on Windows when two are installed.** With SolidCraft both in Program Files and installed for one user, the companion took the Program Files one even when it was older; since SolidCraft 0.52 saves designs in a format older versions cannot read, uploads failed. It now takes the most recently installed one.
- **`watch` keeps running after an unexpected error.** Any failure of one request now comes back to SolidCraft as a message, with the details in the terminal, instead of ending the companion; an unreachable server says "cannot reach the EasyPDM server" instead of printing a stack trace.

### Changed
- **No browser noise in the companion's terminal.** On Linux the browser the companion opens for signing in or picking an item wrote its own messages into the companion's terminal ("Fontconfig error", "ssl_client_socket_impl … handshake failed"), which read as if the companion had failed. The browser's output now goes nowhere.

## [0.9.2]

**In short:** the companion finds SolidCraft however it is installed, so uploads stop failing with "SolidCraft could not read … .sc" on a Linux whose Flatpak points to an uninstalled branch.

Update: unpack the new companion zip over the old one and restart `easypdm-companion watch` (or log out and in, with autostart). The plugin is unchanged; no need to reinstall it.

### Fixed
- **"app/io.tangencylabs.solidcraft/x86_64/master is not installed".** On Linux the companion ran SolidCraft's command-line program through a bare `flatpak run`, which takes whatever branch the app's "current" points to; on a computer where that was an uninstalled "master" every upload failed with "SolidCraft could not read … .sc". The companion now uses `solidcraft-cli` on PATH when there is one, and otherwise runs the Flatpak with the branch that is actually installed (preferring "stable"). On Windows it also looks in `%LOCALAPPDATA%\Programs\SolidCraft` (an install for one user) besides Program Files and PATH, and on every computer it prints which SolidCraft it uses. ([EasyPDM #9](https://github.com/pawelcel/EasyPDM/issues/9))

### Notes
- **"Preview: … permission denied" in the plugin's dialogs is expected.** SolidCraft 0.50 previews a command before it runs, with its **Preview** box ticked when the dialog opens, and a preview gets none of the plugin's folder or command-group grants, so the plugin's request cannot be written there. **Run** still works with the grants given at install; untick **Preview** to hide the message.

## [0.9.1]

**In short:** Log in, Log out and Download work again in newer SolidCraft versions, which refused them with "permission denied: read entry may not use the host import write-file".

Update: unpack the new companion zip over the old one, run `easypdm-companion setup-solidcraft` again and reinstall the plugin it writes (Preferences > Plugins), granting the same `file` command group and `outbox` folder.

### Fixed
- **"permission denied: read entry may not use the host import write-file".** Log in, Log out and Download were declared as read-only entries, yet each leaves its request for the companion in the outbox folder. SolidCraft now refuses file writes to read-only entries, whatever folders the plugin was granted, so they failed before doing anything. They are now declared as edit entries, like Upload; they still change nothing in the design. ([EasyPDM #9](https://github.com/pawelcel/EasyPDM/issues/9))

## [0.9.0]

**In short:** the first release of EasyPDM for SolidCraft from its own repository: the same plugin and companion as attached to [EasyPDM 0.9.0](https://github.com/pawelcel/EasyPDM/releases/tag/v0.9.0), now released here. Upload, Download, Log in and Log out in SolidCraft's Plugins menu, assemblies of linked designs, transparent previews, signing in through the browser. Needs SolidCraft 0.43 or later and an EasyPDM 0.9 server.

![SolidCraft's Plugins menu and ribbon with EasyPDM's Upload, Download, Log in and Log out](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM/images/solidcraft-plugins-menu.png)

![SolidCraft Preferences → Plugins with the EasyPDM plugin installed and turned on](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM/images/solidcraft-plugin-installed.png)

**Install:** download the companion zip for your system below (`win-x64` or `linux-x64`); it holds the companion program and the plugin, with nothing else to install. Then follow [installing step by step](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Installation) on the wiki: log in, set up the plugin, install it in SolidCraft, start the companion with your login.

### Changed
- **A repository of its own**, moved out of EasyPDM (`EasyPDM.SolidCraft/` became the top level and `plugin/`, `EasyPDM.Companion/` became `companion/`) with its history, released on its own as the FreeCAD and SolidWorks integrations are.
