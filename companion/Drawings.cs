using System.Globalization;
using System.Text.Json.Nodes;

namespace EasyPDM.Companion;

// EasyPDM's title block on SolidCraft drawings (SolidCraft 0.66 and later).
//
// The same block as the FreeCAD and SolidWorks sheets (tools/build_templates.py in
// pawelcel/EasyPDM-FreeCAD-Addon): 180 x 44 mm in the bottom-right corner, the same cells in the
// same places. SolidCraft's own drawing border already puts that corner 10 mm from the paper's
// edges, as the other sheets do, so the server's stamp on review and release
// (DrawingStamp.cs in pawelcel/EasyPDM) lands in the right cells of a PDF exported from here too
// -- which is why the upload marks such a PDF with the same "easypdm-A3" layout.
//
// The cells read what SolidCraft knows itself wherever it has it, so the block stays right while
// the design is being worked on: material, mass, scale and sheet from the model and the sheet,
// and the drawing number, revision, name and company from the design properties the companion
// writes (part_number, revision, description, organization). What only EasyPDM knows -- who
// drew and who approved the current revision, and when -- is typed over its cells.
//
// A sheet counts as EasyPDM's when its block has the drawing number cell; other blocks (the
// built-in ISO 7200 one, a company's own) are left as they are.
static class EasyPdmSheet
{
    public const string Marker = "pdm_drawing_number";
    public const string LogoCell = "pdm_logo";

    // Landscape paper, as the other sheets come.
    public static readonly (string Name, double W, double H)[] Formats = [("A3", 420, 297), ("A2", 594, 420), ("A1", 841, 594)];

    public static string? FormatOf(JsonNode? sheet)
    {
        var size = sheet?["size_mm"]?.AsArray();
        if (size is not { Count: 2 }) return null;
        double a = size[0]!.GetValue<double>(), b = size[1]!.GetValue<double>();
        var (w, h) = (Math.Max(a, b), Math.Min(a, b));
        return Formats.FirstOrDefault(f => Math.Abs(f.W - w) < 1 && Math.Abs(f.H - h) < 1).Name;
    }

    public static bool IsEasyPdm(JsonNode? sheet) =>
        sheet?["title_block"]?["cells"]?.AsArray().Any(c => c?["name"]?.ToString() == Marker) == true;

    // The label keys are the server's document labels (titleblock.*), the same the other sheets
    // show; English when the server sends none.
    static readonly Dictionary<string, (string Key, string English)> Labels = new()
    {
        ["drawn_by"] = ("drawnBy", "Drawn by"), ["drawn_date"] = ("date", "Date"),
        ["approved_by"] = ("approvedBy", "Approved by"), ["approved_date"] = ("date", "Date"),
        ["material"] = ("material", "Material"), ["scale"] = ("scale", "Scale"), ["sheet"] = ("sheet", "Sheet"),
        ["mass"] = ("mass", "Mass"), ["company"] = ("company", "Company"), ["name"] = ("name", "Name"),
        ["drawing_number"] = ("drawingNumber", "Drawing number"), ["revision"] = ("revision", "Revision"),
        ["format"] = ("format", "Format"),
    };

    // The block's definition, as drawing.sheet.set takes it. `translations` splits the name cell
    // for the name in the project's other languages, small under it, as the other sheets show it.
    public static JsonObject Definition(string? format, JsonNode? labels, bool translations)
    {
        string Label(string cell)
        {
            var (key, english) = Labels[cell];
            var text = labels?[key]?.ToString();
            return (string.IsNullOrWhiteSpace(text) ? english : text).ToUpper(CultureInfo.InvariantCulture);
        }
        // The FreeCAD layout: dx from the block's left edge, dy down from its top. SolidCraft
        // measures from the block's lower-right corner, y up.
        static JsonArray Rect(double x1, double y1, double x2, double y2) => [x1 - 180, 44 - y2, x2 - 180, 44 - y1];
        static JsonObject Field(string source, string key) => new()
        {
            ["field"] = new JsonObject { ["source"] = source, ["key"] = key, ["format"] = new JsonObject { ["decimals"] = null, ["unit"] = null } },
        };
        JsonObject Cell(string name, JsonArray rect, string? label, JsonArray content, double cap = 3.5, string align = "left") => new()
        {
            ["name"] = "pdm_" + name,
            ["rect_mm"] = rect,
            ["label"] = label is null ? null : new JsonObject { ["text"] = label, ["cap_mm"] = 2.0 },
            ["kind"] = new JsonObject
            {
                ["text"] = new JsonObject
                {
                    ["align"] = align, ["cap_mm"] = cap, ["content"] = content,
                    ["fit"] = new JsonObject { ["max_chars"] = null, ["wide_max_chars"] = null, ["wrap"] = false },
                },
            },
        };

        var cells = new JsonArray
        {
            Cell("drawn_by", Rect(0, 0, 46, 11), Label("drawn_by"), []),
            Cell("drawn_date", Rect(46, 0, 70, 11), Label("drawn_date"), []),
            Cell("approved_by", Rect(0, 11, 46, 22), Label("approved_by"), []),
            Cell("approved_date", Rect(46, 11, 70, 22), Label("approved_date"), []),
            Cell("material", Rect(0, 22, 70, 33), Label("material"), [Field("component", "material")]),
            Cell("scale", Rect(0, 33, 22, 44), Label("scale"), [Field("sheet", "scale")]),
            Cell("sheet", Rect(22, 33, 40, 44), Label("sheet"), [Field("sheet", "number"), new JsonObject { ["text"] = " / " }, Field("sheet", "count")]),
            Cell("mass", Rect(40, 33, 70, 44), Label("mass"), [Field("component", "mass")]),
            Cell("company", Rect(70, 0, 180, 11), Label("company"), [Field("drawing", "organization")]),
            Cell("logo", Rect(163, 11, 180, 28), null, []),
            Cell("drawing_number", Rect(70, 28, 140, 44), Label("drawing_number"), [Field("drawing", "number")], cap: 5),
            Cell("revision", Rect(140, 28, 163, 44), Label("revision"), [Field("component", "revision")], cap: 7, align: "centre"),
            Cell("format", Rect(163, 28, 180, 44), Label("format"), format is null ? [] : [new JsonObject { ["text"] = format }], cap: 5, align: "centre"),
        };
        if (translations)
        {
            cells.Add(Cell("name", Rect(70, 11, 163, 23), Label("name"), [Field("component", "description")], cap: 5));
            cells.Add(Cell("name_translations", Rect(70, 23, 163, 28), null, [], cap: 2.3));
        }
        else
            cells.Add(Cell("name", Rect(70, 11, 163, 28), Label("name"), [Field("component", "description")], cap: 6));
        return new JsonObject { ["size_mm"] = new JsonArray(180, 44), ["outline_line_mm"] = 0.7, ["cell_line_mm"] = 0.35, ["cells"] = cells };
    }

    // "2026-11-12T09:14:03.5Z" -> "2026-11-12" in this computer's time zone, as the other sheets
    // write it.
    public static string? LocalDate(JsonNode? at) =>
        DateTimeOffset.TryParse(at?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

    // The design properties the block reads, from GET /api/items/{id}/title-block. A value
    // EasyPDM does not have is left as the design has it.
    public static JsonObject Properties(JsonNode tb)
    {
        var values = new JsonObject();
        void Put(string key, JsonNode? v) { if (v?.ToString() is { Length: > 0 } s) values[key] = s; }
        Put("part_number", tb["drawingNumber"]);
        Put("revision", tb["revisionLabel"]);
        Put("description", tb["name"]);
        Put("organization", tb["company"]?["name"]);
        return values;
    }

    // What is typed over the cells only EasyPDM fills; null drops a value an earlier fill
    // typed, as the people of a new revision are not known yet.
    public static JsonObject Overrides(JsonNode tb)
    {
        static JsonNode? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : JsonValue.Create(s);
        var o = new JsonObject
        {
            ["pdm_drawn_by"] = Text(tb["drawnBy"]?["name"]?.ToString()),
            ["pdm_drawn_date"] = Text(LocalDate(tb["drawnBy"]?["at"])),
            ["pdm_approved_by"] = Text(tb["approvedBy"]?["name"]?.ToString()),
            ["pdm_approved_date"] = Text(LocalDate(tb["approvedBy"]?["at"])),
        };
        if (Translations(tb) is { } tr) o["pdm_name_translations"] = tr;
        return o;
    }

    public static string? Translations(JsonNode tb)
    {
        var parts = (tb["nameTranslations"]?.AsArray() ?? [])
            .Where(x => x?["name"]?.ToString() is { Length: > 0 })
            .Select(x => $"{x!["languageCode"]}: {x["name"]}").ToList();
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }
}

// One drawing of a design: its sheets on EasyPDM's block (none for a drawing on another block),
// and the paper of its first sheet when that is one of them -- the layout its PDF is marked with.
sealed record EasyPdmDrawing(string Id, List<(string Sheet, string? Format)> Sheets, string? FirstFormat);

sealed partial class SolidCraftCli
{
    // The design's drawings, in SolidCraft's order. Empty for a design without drawings, and for
    // a SolidCraft older than 0.66, which has no drawings to read.
    public async Task<List<EasyPdmDrawing>> EasyPdmDrawings(string design)
    {
        var list = await RunScript(design, [Step("drawing.list")], save: false, quietFailure: true);
        var ids = (list?[0]?["drawings"]?.AsArray() ?? []).Select(d => d?["id"]?.ToString()).OfType<string>().ToList();
        if (ids.Count == 0) return [];
        var steps = new JsonArray();
        foreach (var id in ids)
        {
            steps.Add(Step("drawing.open", new JsonObject { ["drawing"] = id }));
            steps.Add(Step("drawing.close"));
        }
        var opened = await RunScript(design, steps, save: false);
        var found = new List<EasyPdmDrawing>();
        for (var i = 0; i < ids.Count; i++)
        {
            var all = opened?[2 * i]?["sheets"]?.AsArray() ?? [];
            var sheets = all.Where(EasyPdmSheet.IsEasyPdm)
                .Select(s => (s!["id"]!.ToString(), EasyPdmSheet.FormatOf(s)))
                .ToList();
            var first = all.FirstOrDefault();
            found.Add(new EasyPdmDrawing(ids[i], sheets, EasyPdmSheet.IsEasyPdm(first) ? EasyPdmSheet.FormatOf(first) : null));
        }
        return found;
    }

    // Fills EasyPDM's block on every such sheet from GET /api/items/{id}/title-block, with the
    // labels in the item's language, and saves the design. `logo`: the company logo file, or null
    // for none.
    public async Task<bool> FillEasyPdmDrawings(string design, List<EasyPdmDrawing> drawings, JsonNode tb, string? logo)
    {
        var translations = EasyPdmSheet.Translations(tb) is not null;
        var steps = new JsonArray();
        var props = EasyPdmSheet.Properties(tb);
        if (props.Count > 0) steps.Add(Step("document.metadata.set", new JsonObject { ["values"] = props }));
        foreach (var d in drawings.Where(d => d.Sheets.Count > 0))
        {
            steps.Add(Step("drawing.open", new JsonObject { ["drawing"] = d.Id, ["reply"] = "short" }));
            foreach (var (sheet, format) in d.Sheets)
                steps.Add(Step("drawing.sheet.set", new JsonObject
                {
                    ["sheet"] = sheet,
                    ["title_block"] = EasyPdmSheet.Definition(format, tb["labels"], translations),
                    ["title_block_overrides"] = EasyPdmSheet.Overrides(tb),
                }));
            steps.Add(Step("drawing.title_block.logo", new JsonObject
            {
                ["cell"] = EasyPdmSheet.LogoCell, ["file"] = logo,
                ["sheets"] = new JsonArray(d.Sheets.Select(s => (JsonNode?)JsonValue.Create(s.Sheet)).ToArray()),
            }));
            steps.Add(Step("drawing.close"));
        }
        return await RunScript(design, steps, save: true) is not null;
    }

    // Every sheet of one drawing as a PDF, one page a sheet.
    public async Task<bool> ExportDrawingPdf(string design, string drawing, string pdf) =>
        await RunScript(design, [
            Step("drawing.open", new JsonObject { ["drawing"] = drawing, ["reply"] = "short" }),
            Step("drawing.export", new JsonObject { ["path"] = pdf, ["format"] = "pdf" }),
            Step("drawing.close"),
        ], save: false) is not null && File.Exists(pdf);

    // "EasyPDM A3.scdwgt" etc. in `folder`, for SolidCraft's new drawing from a template file. A
    // template can only be saved from a drawing, and a drawing needs something to draw, so a
    // throwaway box is drawn and the template keeps none of it (drawing.template.save clears the
    // views). English labels: a download or upload puts the item's own language in.
    public async Task<List<string>> WriteTemplates(string folder, bool quietFailure)
    {
        Directory.CreateDirectory(folder);
        var steps = new JsonArray(Step("solid.box", new JsonObject { ["name"] = "Box", ["length"] = "10", ["width"] = "10", ["height"] = "10" }));
        var written = new List<string>();
        foreach (var (name, _, _) in EasyPdmSheet.Formats)
        {
            var path = Path.Combine(folder, $"EasyPDM {name}.scdwgt");
            steps.Add(Step("drawing.create", new JsonObject { ["name"] = $"EasyPDM {name}", ["first_sheet_name"] = "Sheet 1", ["reply"] = "short" }));
            steps.Add(Step("drawing.sheet.set", new JsonObject
            {
                ["sheet"] = "Sheet 1",
                ["size"] = new JsonObject { ["standard"] = name.ToLowerInvariant() },
                ["orientation"] = "landscape",
                ["title_block"] = EasyPdmSheet.Definition(name, null, translations: false),
            }));
            steps.Add(Step("drawing.template.save", new JsonObject { ["path"] = path }));
            steps.Add(Step("drawing.close"));
            written.Add(path);
        }
        if (await RunScript(null, steps, save: false, quietFailure) is null) return [];
        return written.Where(File.Exists).ToList();
    }
}

// The EasyPDM templates in Documents/EasyPDM/SolidCraft (beside the SolidWorks add-in's
// Documents\EasyPDM\SolidWorks), where the SolidCraft Flatpak can read them too. Written when the
// companion starts serving and they are missing or from another companion version, so a new
// layout reaches them by itself; `easypdm-companion templates` writes them again on demand.
static class Templates
{
    public static string Folder => Path.Combine(Outbox.Documents(), "EasyPDM", "SolidCraft");

    static string Version =>
        typeof(Templates).Assembly.GetName().Version?.ToString() ?? "";

    public static async Task Ensure(SolidCraftCli cli)
    {
        var stamp = Path.Combine(Folder, ".templates-version");
        var current = File.Exists(stamp) && (await File.ReadAllTextAsync(stamp)).Trim() == Version
            && EasyPdmSheet.Formats.All(f => File.Exists(Path.Combine(Folder, $"EasyPDM {f.Name}.scdwgt")));
        if (!current) await Write(cli, quiet: true);
    }

    public static async Task<List<string>> Write(SolidCraftCli cli, bool quiet)
    {
        var previous = cli.ScriptDir;
        cli.ScriptDir = Path.Combine(Folder, ".work");
        try
        {
            var written = await cli.WriteTemplates(Folder, quiet);
            if (written.Count == EasyPdmSheet.Formats.Length)
                await File.WriteAllTextAsync(Path.Combine(Folder, ".templates-version"), Version);
            return written;
        }
        finally
        {
            try { if (Directory.Exists(cli.ScriptDir)) Directory.Delete(cli.ScriptDir, recursive: true); } catch { }
            cli.ScriptDir = previous;
        }
    }
}
