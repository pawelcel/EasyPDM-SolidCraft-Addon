<a href="#setting-it-up-on-a-computer"><img src="docs/images/banner.png" alt="EasyPDM for SolidCraft — upload and download your designs, with their linked parts. Free, open source." width="100%"></a>

# EasyPDM for SolidCraft

[<img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" width="136">](https://buymeacoffee.com/easypdm)

[![Release](https://img.shields.io/github/v/release/pawelcel/EasyPDM-SolidCraft-Addon?label=release)](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/releases/latest) [![License: MIT](https://img.shields.io/github/license/pawelcel/EasyPDM-SolidCraft-Addon)](LICENSE) [![Tests](https://img.shields.io/github/actions/workflow/status/pawelcel/EasyPDM-SolidCraft-Addon/check.yml?branch=main&label=tests)](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/actions/workflows/check.yml) [![Wiki](https://img.shields.io/badge/docs-wiki-blue)](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki)

Upload, Download, Folder, Log in and Log out, and EasyPDM's title block on drawings, for [SolidCraft](https://github.com/tangency-labs/solidcraft), against an
[EasyPDM](https://github.com/pawelcel/EasyPDM) server — a small, self-hosted PDM. Needs EasyPDM
0.9 or later. Until 0.9 this lived in the EasyPDM repository (`EasyPDM.SolidCraft/` and
`EasyPDM.Companion/`); its history came along.

![SolidCraft's Model ribbon with EasyPDM's Upload, Download, Folder, Log in and Log out in its Plugins group](https://raw.githubusercontent.com/wiki/pawelcel/EasyPDM-SolidCraft-Addon/images/solidcraft-plugins-ribbon.png)

**Installing step by step, with screenshots: [Installation](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Installation) on this add-on's wiki.**
Downloads: the companion zip for Windows or Linux from the [latest release](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/releases).

SolidCraft plugins are WebAssembly components with **no network access** (SolidCraft's plugin
RFC reserves it for signed plugins from a future curated index; EasyPDM asked for a path for
self-hosted servers in tangency-labs/solidcraft#17343). So the integration has two parts:

- **`plugin/`** — the SolidCraft plugin (Rust, `craft:plugin@0.1.0`). Its commands (Upload, Download, Folder, Log in, Log out)
  prepare an upload in a folder the user grants at install time (the *outbox*): the design as
  `.sc`, a STEP of it and a `<id>.request.json` with the design properties (part number,
  revision…) and EasyPDM's link to the item, kept under the design metadata key
  `io.github.pawelcel.easypdm`. The first upload gives the design a `designId` and writes
  `<designId>.link.json` into the outbox; the companion fills the item in once the upload has
  gone through, and the next upload reads it into the design, with the record name and
  revision as SolidCraft's own part number and revision. The plugin reads only that file, and
  only until the design knows its item: SolidCraft voids a whole plugin call when one of its
  reads fails, even one the plugin handles, so it never asks for a file that may not exist.
- **[`companion/`](companion/)** — the EasyPDM SolidCraft companion, a small EasyPDM program on the same
  computer (`easypdm-companion login | logout | status | process | watch`). It picks requests
  up and uploads them the way the FreeCAD and SolidWorks macros do: a design already linked to
  an item goes to it (a released item gets a new revision only with a comment), otherwise the
  item is created or picked in the browser through the macros' ticket flow; the design goes up
  as the `cad` attachment `<record name>.<revision>.sc`, with the STEP, a preview from
  `solidcraft-cli snapshot` (its background gradient cut out, as the FreeCAD add-on's preview is
  transparent) and the mass from `solidcraft-cli eval`. The outcome is written as
  `<id>.result.json` and the processed files move to `outbox/done`. Downloads are saved in
  `Documents/EasyPDM/designs`, or the folder chosen with the plugin's **Folder** command (inside
  Documents with the Flatpak, which sees only that folder), with the item link written in and opened in SolidCraft through its
  local control channel; login and logout come from the plugin's menu too, approved in the
  browser.

**Assemblies of linked designs** (`component.insert_design`): the companion uploads each
linked design first as an item of its own (recursively; a released one is used as it is),
relinks a copy of the assembly to the components' copies named `<record name>.<revision>.sc`
(`component.relink`), uploads that copy and sets the BOM from `assembly.bom` quantities. Download
fetches the BOM children's designs into the same folder and relinks where a link names an older
revision. Which item a linked design is: its own EasyPDM link, the link file of an earlier
upload of it on its own, or `Documents/EasyPDM/linked-designs.json` (written instead of the
component's file, which SolidCraft may have open). BOM positions the design no longer has are
only reported, never removed. Components living inside one design are not split into items.

**Drawings** (SolidCraft 0.66 or later): the companion writes `EasyPDM A3.scdwgt`, `EasyPDM A2.scdwgt`
and `EasyPDM A1.scdwgt` into `Documents/EasyPDM/SolidCraft` when it starts (or on
`easypdm-companion templates`): EasyPDM's title block, the same 180 × 44 mm block with the same
cells as the FreeCAD and SolidWorks sheets, for a new drawing from a template file. The cells read
what SolidCraft knows (material, mass, scale, sheet) and the design properties the companion
writes from the item (drawing number, revision, name, company); who drew and who approved the
current revision, with the dates, the name in the project's other languages and the company
logo come from EasyPDM. Upload fills them in the uploaded copy and sends the design's first
drawing as the item's drawing PDF, marked as an EasyPDM sheet, so the server writes the people
into it on review and release as it does for FreeCAD and SolidWorks; Download fills them in the
downloaded design. Sheets on another title block (SolidCraft's built-in ISO 7200 one, which
already shows the part number, legal owner and material from the same properties) are left as
they are, and their drawing goes up as an unmarked PDF. Step by step:
[Drawings](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Drawings) on the wiki.

## Setting it up on a computer

Step by step with screenshots, for Windows and Linux: [Installation](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki/Installation) on this add-on's wiki.

Needs **SolidCraft 0.60** or later, the version the Workshop lists; drawings need **0.66**.
Tested on 0.60.1 and 0.66.0 (see [Tested](#tested)); older versions are not tested any more.

1. `easypdm-companion login --server http://host:port` — allow the sign-in in the browser.
2. `easypdm-companion setup-solidcraft --plugin easypdm.zip` — writes
   `Documents/EasyPDM/easypdm-solidcraft.zip`, the plugin with this computer's outbox path set
   in its upload form (SolidCraft takes only absolute paths inside a granted folder, and a
   plugin cannot learn its grant's path).
3. SolidCraft: Preferences (the gear icon) > Plugins > Install plugin…, that file; allow the `file` command
   group and the `outbox` folder, read and write (SolidCraft's file commands see only folders
   granted both).
4. `easypdm-companion autostart`, so `watch` runs whenever you are logged in.
5. To open downloads in SolidCraft: Preferences > Assistant > Agents through MCP > Let AI agents connect.

**Upload / Download / Folder / Log in / Log out** are then buttons in the **Plugins** group of the
**Model** ribbon. They only leave requests in the outbox; the companion does the work, so keep
it running.

## Building the plugin

```bash
plugin/build.sh      # needs Rust (target wasm32-unknown-unknown) and wasm-tools
```

## Tested

- **SolidCraft 0.66.0**, Flatpak on Linux (2026-12-17), in its window against a test server: the
  plugin's buttons on the Model ribbon; the drawing templates written by the companion; a drawing
  uploaded to a released item with a comment (revision B, its title block and PDF with the people
  cleared); a released multilingual item downloaded through the browser and opened with drawn by,
  approved by, the dates, the PL and DE names and the logo in its title block. With its CLI: the
  PDF's DRAWN BY and APPROVED BY stamped by the server on review and release; Upload, Download,
  Folder and `plugin.check` after the security review. Plugins cannot put buttons on the Drawing
  workspace's ribbon in 0.66, so a drawing is uploaded from the Design workspace.
- **SolidCraft 0.60.1**, Linux (2026-12-10): the Folder command, the icons, Upload and Download.

Earlier rounds, on SolidCraft 0.42 to 0.50 (headless sessions, assemblies of linked designs, the
plugin menu, sign-in from SolidCraft), are in [`docs/DEVELOPMENT.md`](docs/DEVELOPMENT.md).

`plugin/wit/plugin.wit` is SolidCraft's plugin interface, copied unchanged from
[tangency-labs/solidcraft](https://github.com/tangency-labs/solidcraft)
(`crates/craft-plugin/wit/plugin.wit`, Apache License 2.0).
