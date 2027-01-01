# Developing EasyPDM for SolidCraft

How the plugin and the companion work, why the plugin is declared the way it is, and what was
tested on the SolidCraft versions before 0.60. How to *use* it is on [the wiki](https://github.com/pawelcel/EasyPDM-SolidCraft-Addon/wiki). Conventions for changes are in [`CLAUDE.md`](../CLAUDE.md).

## How it works

SolidCraft plugins are WebAssembly components with **no network access** (SolidCraft's plugin
RFC reserves it for signed plugins from a future curated index; EasyPDM asked for a path for
self-hosted servers in tangency-labs/solidcraft#17343). So the integration has two parts:

- **`plugin/`** — the SolidCraft plugin (Rust, `craft:plugin@0.1.0`). Its commands (Upload, Candidate, Download, Folder, Log in, Log out)
  prepare an upload in a folder the user grants at install time (the *outbox*): the design as
  `.sc`, a STEP of it and a `<id>.request.json` with the design properties (part number,
  revision…) and EasyPDM's link to the item, kept under the design metadata key
  `io.github.pawelcel.easypdm`. The first upload gives the design a `designId` and writes
  `<designId>.link.json` into the outbox; the companion fills the item in once the upload has
  gone through, and the next upload reads it into the design, with the record name and
  revision as SolidCraft's own part number and revision. The plugin reads only that file, and
  only until the design knows its item: SolidCraft voids a whole plugin call when one of its
  reads fails, even one the plugin handles, so it never asks for a file that may not exist.
- **[`companion/`](../companion/)** — the EasyPDM SolidCraft companion, a small EasyPDM program on the same
  computer (`easypdm-companion login | logout | status | process | watch`, and without a command
  an icon in the system tray, `Tray.cs`, serving the outbox like `watch`). It picks requests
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

**Candidates**: the plugin's Candidate command and the tray menu switch one setting of the
companion (`Candidate` in `companion.json`), because a plugin command cannot show a state of its
own. While it is on, an upload goes to `/api/items/{id}/candidates` instead of the item, and the
linked designs are only looked up, never uploaded. The design in the outbox is a copy that does
not say where it came from, so what a candidate was made from is remembered by item
(`solidcraft-items.json`: the SHA-256 of the design last sent or downloaded here) and forgotten
when a download had to keep a changed copy beside the new one.

**Older files**: before anything is sent, `/api/items/cad-versions` is asked whether the design, or a
linked design, was made from a version somebody has replaced since; if so, the upload is refused. This
goes by design and not by item, because the copy open in SolidCraft can be older than the last
download: a download writes the SHA-256 of what it fetched into the design's link (`base`), and what
is uploaded from that design later is recorded in `solidcraft-versions.json` under its `designId` and
`base`. A design without a record whose `seq` shows earlier uploads came from another computer and is
let through, since nothing is known about it here.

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

A design with a drawing, linked designs and no bodies of its own is a drawing (`OnlyDrawing`), when `/api/config` says `drawingItems` (EasyPDM 27.1.2). It is sent with the role `drawing`, to a drawing item or beside the model of a part or an assembly under "<record> drawing"; a drawing item is then linked to what it shows (`shown-items`), and a link whose revision was drawn from is marked checked. Several linked designs open the form with `itemType=assembly,drawing`, as the file could be either.

## Building the plugin

```bash
plugin/build.sh      # needs Rust (target wasm32-unknown-unknown) and wasm-tools
```

## Why every entry is an "edit" entry

Every command writes its request file, so every entry is declared `"effect": "edit"`, even the
ones that change nothing in the design: since tangency-labs/solidcraft#18741 SolidCraft refuses
the `write-file` host import to a `read` entry whatever folders were granted ("read entry may not
use the host import write-file"), which broke Log in, Log out and Download before 0.9.1.

The names come from each entry's `menu` slot: SolidCraft 0.42 and 0.43 title a plugin command in
the Plugins menu with its menu slot's name, and 0.43 additionally moves an entry into its File or
Help menu when the slot names one of those -- labelled there `EasyPDM · upload`, with the entry's
id. Slots naming File made every command read "File…", so they name the command instead and stay
in the Plugins menu.

## Tested on earlier SolidCraft versions

- SolidCraft 0.42.0 installs, inspects and runs the plugin headless, but refuses the `file` group:
  0.42 has no way to grant a command group, headless or in its window (the Upload dialog says
  "permissions that have not been granted: file" and keeps Run off).
- With the 0.42 nightly (2026-11-15), which grants through `plugin.install`, the upload entry
  writes the `.sc`, the STEP and the request; the `.sc` reopens in 0.42 with its body intact.
- The companion, against a test server, with a script standing in for the browser: a new item
  created through the ticket gets the `.sc`, STEP, preview and mass; a linked item in progress
  takes the same revision again; a linked released item is refused without a comment and gets
  revision B with one.
- The round trip in one headless session (0.42 nightly) against the test server: the first
  upload creates the item through the browser ticket, the second writes the link and part
  number into the design and goes to the same item without the browser; two uploads in the
  same second before the companion runs get distinct requests, and both land in one item.
- The whole menu in one headless session against the test server, with the companion in
  `watch`: Log in (approved in the browser), Upload (new item through the ticket), Download
  (picked in the browser, saved with the link; opening checked against a stand-in control
  channel, since no SolidCraft window was running), Log out (token revoked on the server).
- An assembly linking one part twice: the part uploaded first as a component (`.sc`, STEP,
  preview), then the assembly with the BOM part × 2; download brought both into one folder with
  the link resolving to the downloaded part; uploading again went through without the browser.
- In SolidCraft 0.43's own window, installed through Plugins > Install plugin… with the `file`
  group and the outbox granted, against a real server: Upload created the item through the
  browser, Download picked it in the tab Upload had opened, saved it and opened it in SolidCraft
  once "Let AI agents connect" was on. Without that setting the design is saved and the result
  says why it was not opened.
- In SolidCraft 0.50's window: the old plugin's Log in refused with "read entry may not use the
  host import write-file"; plugin 0.9.1 installed from the ribbon-era Preferences > Plugins left its
  request, and the running companion opened the browser to approve the sign-in.
- Also in the window: Log in / Log out from the plugin's menu, and an assembly of two linked
  designs (components as items of their own, the assembly proposed as an Assembly in the form,
  the BOM set, the transfer panel showing the tree), the preview uploaded with its background
  cut out, and the browser brought to the front when Download asks for the item.
