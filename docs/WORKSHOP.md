# EasyPDM for SolidCraft

Keep your SolidCraft designs in [EasyPDM](https://easypdm.celmer.info/), a free, self-hosted PDM for
small design teams: part numbers, revisions, statuses and locks, and a BOM built from your
assemblies. Upload a design — with the designs it links — and download it back on any computer.
Its drawings get EasyPDM's title block, filled in from the item.

![SolidCraft's Model ribbon with EasyPDM's Upload, Download, Folder, Report a problem, Log in and Log out](https://raw.githubusercontent.com/pawelcel/EasyPDM-SolidCraft-Addon/main/docs/workshop/workshop-solidcraft-window.png)

## Before you install: you need two more things

SolidCraft plugins have no network access, so this plugin never talks to the server itself.

1. **An EasyPDM server** your computer can reach — on Windows, Linux or Docker, see
   [easypdm.celmer.info](https://easypdm.celmer.info/).
2. **The EasyPDM companion**, a small program on the same computer that does the uploading and
   downloading. Get `EasyPDM_SolidCraft_Companion_win-x64_….zip` (Windows) or `…linux-x64_….zip`
   (Linux) from the
   [latest release](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/releases/latest).
   Nothing else to install.

## Setting it up

1. Unpack the companion into a folder it can stay in and open a terminal there
   (on Windows use `.\easypdm-companion.exe` for `./easypdm-companion`).
2. `./easypdm-companion login --server http://your-server:5000` — EasyPDM opens in the browser;
   click **Allow** when it shows the same code as the terminal.
3. `./easypdm-companion setup-solidcraft` — writes `Documents/EasyPDM/easypdm-solidcraft.zip`, the
   plugin with this computer's outbox folder already filled in.
4. In SolidCraft: **Preferences → Plugins → Install plugin…**, pick that zip, tick **Reading and
   writing files** and choose `Documents/EasyPDM/outbox` for **outbox**.
5. `./easypdm-companion autostart` — the companion's icon sits in the system tray from your next login; start it now with `./easypdm-companion`.
6. To have downloads open by themselves: **Preferences → Assistant → Let AI agents connect**.

Installing straight from the Workshop gives you the same plugin without the outbox folder filled
in: Upload then asks you to type that folder's full path. Step 3 saves you that.

Step by step, with screenshots: [Installation](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Installation).

## What the buttons do

- **Upload** — sends the open design to EasyPDM, with a STEP, a preview, its mass and the designs it
  links. A new design gets its EasyPDM number in the browser; after that, Upload goes straight to its
  item. The file is named by EasyPDM, e.g. `12(Base plate).A.sc`.
- **Download** — pick an item in the browser; it is saved with its linked designs and opens in
  SolidCraft.
- **Folder** — chooses once where downloads are saved (with the Flatpak, a folder inside Documents).
- **Lock** — locks the open design's item for you, or releases your lock.
- **Report a problem** — opens the design's item in the browser with EasyPDM's report form on it: say what
  is wrong, add a photo (EasyPDM 26.12.18 or later).
- **Log in / Log out** — signs the companion in or out, approved in the browser.

## Drawings

SolidCraft 0.66 and later: the companion writes **EasyPDM A3, A2 and A1** drawing templates into
`Documents/EasyPDM/SolidCraft`. On every Upload and Download the title block is filled in from
EasyPDM — drawing number, revision, name, company and logo, who drew and who approved it — and the
first drawing goes to EasyPDM as the item's PDF, which the server signs on review and release.
EasyPDM's buttons stay on the Model ribbon: upload from the Design workspace.

![A SolidCraft drawing on EasyPDM's A3 sheet, its title block filled in from EasyPDM](https://raw.githubusercontent.com/pawelcel/EasyPDM-SolidCraft-Addon/main/docs/workshop/workshop-drawing.png)

Step by step: [Drawings](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Drawings).

## Permissions

Reading and writing files only in the outbox folder you choose, the clock (to name requests), and
SolidCraft's file commands (to save the design and export the STEP for an upload). No network.

## Help

[Troubleshooting](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Troubleshooting) ·
[report a problem](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/issues) ·
[EasyPDM videos](https://www.youtube.com/playlist?list=PLe2vSF7-ieUA). MIT licence.
