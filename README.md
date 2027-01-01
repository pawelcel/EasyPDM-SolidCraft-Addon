<a href="#setting-it-up-on-a-computer"><img src="docs/images/banner.png" alt="EasyPDM for SolidCraft — upload and download your designs, with their linked parts. Free, open source." width="100%"></a>

# EasyPDM for SolidCraft

[<img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" width="136">](https://buymeacoffee.com/easypdm)

[![Release](https://img.shields.io/github/v/release/pawelcel/EasyPDM-SolidCraft-Addon?label=release)](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/releases/latest) [![License: MIT](https://img.shields.io/github/license/pawelcel/EasyPDM-SolidCraft-Addon)](LICENSE) [![Tests](https://img.shields.io/github/actions/workflow/status/pawelcel/EasyPDM-SolidCraft-Addon/check.yml?branch=main&label=tests)](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/actions/workflows/check.yml) [![Wiki](https://img.shields.io/badge/docs-wiki-blue)](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki)

EasyPDM for [SolidCraft](https://github.com/tangency-labs/solidcraft): upload your designs to an
[EasyPDM](https://github.com/pawelcel/EasyPDM) server — a small, self-hosted PDM — and download them
back with their linked parts, and give drawings EasyPDM's title block, filled in from the item.
SolidCraft 0.60 or later (drawings 0.66), an EasyPDM server from 0.9.

![SolidCraft's Model ribbon with EasyPDM's Upload, Download, Folder, Report a problem, Log in and Log out in its Plugins group](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/solidcraft-plugins-ribbon.png)

**Everything step by step, with screenshots: [the wiki](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki).**

SolidCraft plugins have no network access, so it comes in two parts: the **plugin** in SolidCraft
leaves each action as a request in a folder, and the **EasyPDM companion**, a small program beside
SolidCraft, talks to the server. Keep the companion running.

## Setting it up on a computer

Get the companion zip for Windows or Linux from the
[latest release](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/releases/latest), unpack it, and:

1. `easypdm-companion login --server http://host:port` — allow the sign-in in the browser.
2. `easypdm-companion setup-solidcraft` — writes `Documents/EasyPDM/easypdm-solidcraft.zip`, the
   plugin with this computer's outbox folder filled in.
3. In SolidCraft: **Preferences → Plugins → Install plugin…**, pick that zip, allow **Reading and
   writing files** and choose `Documents/EasyPDM/outbox`.
4. `easypdm-companion autostart`, so its icon sits in the system tray whenever you are logged in.
5. To have downloads open by themselves: **Preferences → Assistant → Let AI agents connect**.

Step by step: [Installation](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Installation).

## What you get

| | |
|---|---|
| **Upload** | Sends the open design, with the designs it links, to EasyPDM; a new design gets its number in the browser, later uploads go straight to its item — [Upload and Download](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Upload-and-Download) |
| **Download** | Picks an item in the browser, saves it with its linked designs and opens it in SolidCraft |
| **Candidate** | While it is on, Upload leaves the item as it is and puts your design beside it; the project's lead picks the one that becomes valid (needs EasyPDM 27.1.2) |
| **Folder** | Chooses once where downloads are saved |
| **Lock** | Locks the open design's item for you, or releases your lock |
| **Report a problem** | Opens the design's item in the browser with EasyPDM's report form on it (EasyPDM 26.12.18) |
| **Log in / Log out** | Approved in the browser |
| **Drawings** | A3, A2 and A1 templates with EasyPDM's title block, filled in on every upload and download; the first drawing goes up as the item's PDF — [Drawings](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Drawings) |

## Tested

- **SolidCraft 0.78.0**, Flatpak on Linux (2026-12-30), without its window, against a test server:
  Upload of new and existing items, an assembly with its BOM, Download, a drawing with EasyPDM's
  title block, `plugin.check`; the material of the bodies on a new item, after a change, over one
  picked by hand, on a released item and in its next revision. The plugin's buttons in the window
  were not tried on this version.
- **SolidCraft 0.66.0**, Flatpak on Linux (2026-12-17), in its window against a test server: the
  plugin's buttons on the Model ribbon; the drawing templates written by the companion; a drawing
  uploaded to a released item with a comment (revision B, its title block and PDF with the people
  cleared); a released multilingual item downloaded through the browser and opened with drawn by,
  approved by, the dates, the PL and DE names and the logo in its title block. With its CLI: the
  PDF's DRAWN BY and APPROVED BY stamped by the server on review and release; Upload, Download,
  Folder and `plugin.check` after the security review. Plugins cannot put buttons on the Drawing
  workspace's ribbon in 0.66, so a drawing is uploaded from the Design workspace.
- **SolidCraft 0.60.1**, Linux (2026-12-10): the Folder command, the icons, Upload and Download.

Earlier rounds, on SolidCraft 0.42 to 0.50, are in [`docs/DEVELOPMENT.md`](docs/DEVELOPMENT.md).

## More

- Problems: [Troubleshooting](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Troubleshooting) and [issues](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/issues);
  security problems privately, see [`SECURITY.md`](SECURITY.md)
- How it works inside, building the plugin and the earlier tests: [`docs/DEVELOPMENT.md`](docs/DEVELOPMENT.md);
  changes: [`CHANGELOG.md`](CHANGELOG.md)
- `plugin/wit/plugin.wit` is SolidCraft's plugin interface, copied unchanged from
  [tangency-labs/solidcraft](https://github.com/tangency-labs/solidcraft)
  (`crates/craft-plugin/wit/plugin.wit`, Apache License 2.0). This add-on: MIT. Until 0.9 it lived
  in the EasyPDM repository; its history came along.
