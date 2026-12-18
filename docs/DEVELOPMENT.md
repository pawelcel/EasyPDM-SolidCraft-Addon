# Developing EasyPDM for SolidCraft

Notes that were in the README: why the plugin is declared the way it is, and what was tested on
the SolidCraft versions before 0.60. Conventions for changes are in [`CLAUDE.md`](../CLAUDE.md).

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
