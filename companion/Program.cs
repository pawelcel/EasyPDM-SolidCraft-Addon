// EasyPDM companion: does the network part for CAD programs whose plugins cannot reach the
// server themselves -- today SolidCraft, whose WebAssembly plugins have no network at all.
//
// The SolidCraft plugin writes an upload into the outbox folder: the design (.sc), a STEP and
// <id>.request.json. This program picks the request up and uploads it exactly the way the
// FreeCAD and SolidWorks macros upload a document (EasyPDM-FreeCAD-Addon/freecad/EasyPDM/upload.py):
//
//   - a design already linked to an item (request.easypdm.itemId) goes to that item; a released
//     one gets a new revision only when the request carries a comment, as the macros ask for one;
//   - otherwise the item is chosen in the browser: the request is offered to an EasyPDM tab this
//     run already opened (PUT /cad-requests), or a new tab opens through the one-time browser
//     login bridge, and the program waits for the browser to create or pick the item
//     (GET /create-tickets/{ticket});
//   - the design goes up as the item's "cad" attachment named "<record name>.<revision>.sc" (or without the revision, as the item says), the
//     STEP as its "step" attachment, a preview as its "image", a light GLB for the browser's 3D
//     view as its "mesh", and the mass into its properties.
//
// The outcome is written next to the request as <id>.result.json, and the processed files move
// to outbox/done, so a request is never uploaded twice.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace EasyPDM.Companion;

static class Program
{
    // Without a command (a double click, autostart): the icon in the system tray, which serves the
    // outbox as `watch` does and shows what happens. The window library needs the main thread.
    [STAThread]
    static int Main(string[] args) =>
        args.Length == 0 || args[0] == "tray" ? TrayApp.Run(Options.Parse(args.Skip(1).ToArray())) : Command(args).GetAwaiter().GetResult();

    static async Task<int> Command(string[] args)
    {
        var cmd = args.FirstOrDefault() ?? "help";
        var opts = Options.Parse(args.Skip(1).ToArray());
        try
        {
            switch (cmd)
            {
                case "login": return await Commands.Login(opts);
                case "setup-solidcraft": return await Setup.SolidCraftPlugin(opts);
                case "autostart": return Setup.Autostart(opts);
                case "logout": return await Commands.Logout();
                case "status": return await Commands.Status();
                case "process": return await Commands.Process(opts, watch: false);
                case "watch": return await Commands.Process(opts, watch: true);
                case "download": return await Commands.Download(opts);
                case "candidate": Console.WriteLine(Commands.Candidate(args.Skip(1).FirstOrDefault(a => !a.StartsWith("--")))); return 0;
                case "folder": return Commands.Folder(args.Skip(1).FirstOrDefault(a => !a.StartsWith("--")), opts);
                case "templates": return await Commands.WriteTemplates(opts);
                default:
                    Console.WriteLine("""
                        easypdm-companion                            the icon in the system tray (serves the outbox like `watch`)
                        easypdm-companion login --server http://host:port   approve the sign-in in the browser
                        easypdm-companion login --server URL --password [--user NAME]   sign in with the password instead
                        easypdm-companion logout
                        easypdm-companion candidate [on|off]        uploads go beside the item's valid design, for the project's lead to pick
                        easypdm-companion status
                        easypdm-companion process [--outbox DIR] [--no-browser]   upload what is waiting, then exit
                        easypdm-companion watch [--outbox DIR]     keep uploading what arrives
                        easypdm-companion download [--no-browser]  pick an item in the browser, open its design
                        easypdm-companion folder [DIR]               the folder downloads go to (shows it without DIR)
                        easypdm-companion templates                  the EasyPDM drawing templates (A3, A2, A1) in Documents/EasyPDM/SolidCraft
                        easypdm-companion setup-solidcraft [--plugin easypdm.zip]   the SolidCraft plugin, set up for this computer
                        easypdm-companion autostart [--off]          the tray icon when you log in
                        """);
                    return cmd == "help" ? 0 : 2;
            }
        }
        catch (CompanionException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        catch (HttpRequestException e)
        {
            // A wrong address, a stopped server or a firewall: say so instead of a stack trace.
            Console.Error.WriteLine($"cannot reach the EasyPDM server: {e.Message}");
            return 1;
        }
    }
}

class CompanionException(string message) : Exception(message);

static class Browser
{
    // The EasyPDM web app's page title (EasyPDM.Web/index.html); the browser window's caption
    // starts with it. The macros find the window the same way (APP_WINDOW_TITLE, AppActivate).
    public const string WindowTitle = "EasyPDM — CAD item browser";

    // On Linux the browser xdg-open starts inherits the companion's terminal, and Chrome writes
    // its own noise there ("Fontconfig error", "ssl_client_socket_impl ... handshake failed"),
    // which a user took for the companion failing. Its output goes to /dev/null instead -- not
    // to a pipe, which a long-lived browser could fill and block on.
    public static void Open(string url)
    {
        ProcessStartInfo psi;
        if (OperatingSystem.IsWindows())
            psi = new ProcessStartInfo(url) { UseShellExecute = true };
        else if (OperatingSystem.IsMacOS())
            psi = new ProcessStartInfo("open", url);
        else
        {
            psi = new ProcessStartInfo("sh");
            foreach (var a in new[] { "-c", "exec xdg-open \"$1\" >/dev/null 2>&1", "sh", url })
                psi.ArgumentList.Add(a);
        }
        Process.Start(psi);
    }

    // Brings the browser window with EasyPDM to the front. Needed when a request is handed to a
    // tab already open (nothing new opens, so nothing comes up by itself) and when a running
    // browser takes a new tab without raising its window. Best effort, never an error: on KDE
    // through a KWin script (X11 and Wayland, where no program may activate another's window but
    // the compositor can), else wmctrl / xdotool under X11, on Windows through the window API.
    public static void Raise()
    {
        try
        {
            if (OperatingSystem.IsWindows()) { RaiseWindows(); return; }
            if (OperatingSystem.IsLinux() && (RaiseKWin() || Try("wmctrl", "-a", WindowTitle)
                || Try("xdotool", "search", "--name", "^" + Regex.Escape(WindowTitle), "windowactivate")))
                return;
        }
        catch { /* the request is waiting in the tab either way */ }
    }

    static bool Try(string program, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return false;
            p.WaitForExit(3000);
            return p.HasExited && p.ExitCode == 0;
        }
        catch { return false; }
    }

    static (int Code, string Out) Run(string program, params string[] args)
    {
        var psi = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(3000);
        return (p.HasExited ? p.ExitCode : -1, output);
    }

    // As the FreeCAD add-on's _raise_via_kwin: load a one-line KWin script over D-Bus, run it,
    // unload it. Fails quietly outside KDE (no gdbus, no org.kde.KWin).
    static bool RaiseKWin()
    {
        const string plugin = "easypdm-companion-raise-browser";
        var path = Path.Combine(Path.GetTempPath(), $"easypdm-kwin-{Environment.ProcessId}.js");
        try
        {
            File.WriteAllText(path, $$"""
                const wins = workspace.windowList ? workspace.windowList() : workspace.clientList();
                for (const w of wins) {
                    if (w.normalWindow && (w.caption || "").indexOf({{JsonSerializer.Serialize(WindowTitle)}}) === 0) {
                        const active = workspace.activeWindow !== undefined ? workspace.activeWindow : workspace.activeClient;
                        if (active === w) break;  // already in front: a repeated raise changes nothing
                        if (workspace.activeWindow !== undefined) workspace.activeWindow = w;
                        else workspace.activeClient = w;
                        break;
                    }
                }
                """);
            string[] Call(string objectPath, string method, params string[] args) =>
                ["call", "--session", "--dest", "org.kde.KWin", "--object-path", objectPath, "--method", method, .. args];
            Run("gdbus", Call("/Scripting", "org.kde.kwin.Scripting.unloadScript", plugin));
            var (code, output) = Run("gdbus", Call("/Scripting", "org.kde.kwin.Scripting.loadScript", path, plugin));
            var id = Regex.Match(output, @"-?\d+");
            if (code != 0 || !id.Success || int.Parse(id.Value) < 0)
                return false;
            var (ran, _) = Run("gdbus", Call($"/Scripting/Script{id.Value}", "org.kde.kwin.Script.run"));
            Run("gdbus", Call("/Scripting", "org.kde.kwin.Scripting.unloadScript", plugin));
            return ran == 0;
        }
        catch { return false; }
        finally { try { File.Delete(path); } catch { } }
    }

    // Windows: the first visible top-level window whose title starts with the page title.
    // Windows may refuse a background program the foreground and flash the taskbar button
    // instead, which still shows where to look.
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void RaiseWindows()
    {
        IntPtr found = IntPtr.Zero;
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd)) return true;
            var text = new StringBuilder(512);
            Native.GetWindowText(hwnd, text, text.Capacity);
            if (!text.ToString().StartsWith(WindowTitle, StringComparison.Ordinal)) return true;
            found = hwnd;
            return false;
        }, IntPtr.Zero);
        if (found == IntPtr.Zero) return;
        if (Native.IsIconic(found)) Native.ShowWindow(found, 9 /* SW_RESTORE */);
        Native.SetForegroundWindow(found);
    }

    static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}

// The transfer panel in the web app (TransferProgressEndpoints.cs): the whole list first, then
// each file's state, then finished. A side line of information: a failed call is ignored, and a
// server without the endpoint simply shows nothing.
sealed class Progress
{
    public static readonly Progress None = new(null);
    readonly Api? api;
    string? current;

    public Progress(Api? api) => this.api = api;

    async Task Send(HttpMethod method, string path, object body)
    {
        if (api is null) return;
        try { await api.Send(method, path, body); } catch { /* information only */ }
    }

    public Task Start(string kind, IEnumerable<(string Key, string Label)> entries, IEnumerable<(string Parent, string Child)>? edges = null) =>
        Send(HttpMethod.Put, "/progress", new
        {
            kind,
            entries = entries.Select(e => new { key = e.Key, label = e.Label }).ToArray(),
            edges = edges?.Select(e => new { parent = e.Parent, child = e.Child }).ToArray(),
        });

    public Task Mark(string key, string status)
    {
        current = status == "active" ? key : current == key ? null : current;
        return Send(HttpMethod.Patch, "/progress", new { key, status });
    }

    // The file that was going when the run broke off.
    public Task FailCurrent() => current is { } key ? Mark(key, "failed") : Task.CompletedTask;

    // The Cancel button of the web app's transfer panel, for the run this program started.
    public async Task<bool> Cancelled()
    {
        if (api is null) return false;
        try { return (await api.GetRaw("/progress/cancelled")).Item2?["cancelled"]?.GetValue<int>() == 1; }
        catch { return false; }   // the panel is information: a failed question stops nothing
    }

    public Task Finish() => Send(HttpMethod.Post, "/progress/finish", new { });
}

sealed class Options
{
    public Dictionary<string, string> Values { get; } = new();
    public string? this[string key] => Values.TryGetValue(key, out var v) ? v : null;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
            if (args[i] is "--no-browser" or "--password" or "--off" or "--background")
                o.Values[args[i][2..]] = "1";
            else if (args[i].StartsWith("--") && i + 1 < args.Length)
                o.Values[args[i][2..]] = args[++i];
        return o;
    }
}

// Server address and macro token, in the user's own config folder. The token is a macro token
// (POST /auth/macro-login, client "EasyPDM companion"): listed and revocable in Settings > Users
// like any CAD macro's, and never the password.
sealed class Config
{
    public string? Server { get; set; }
    public string? Token { get; set; }
    public string? DisplayName { get; set; }
    // Where Download saves designs, chosen with the plugin's Folder entry (or `folder DIR`);
    // null means Documents/EasyPDM/designs.
    public string? DownloadFolder { get; set; }
    // Upload sends a candidate beside the item's valid design instead of replacing it: the switch in
    // the plugin's menu and in the tray's.
    public bool Candidate { get; set; }

    public static string Dir => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EasyPDM")
        : Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x
            ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "EasyPDM");
    static string FilePath => Path.Combine(Dir, "companion.json");

    public static Config Load() =>
        File.Exists(FilePath) ? JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new() : new();

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}

// What Download left in each file it wrote, so that the next one can tell a design somebody has
// worked on since from one it may simply replace.
static class KnownFiles
{
    static string FilePath => Path.Combine(Config.Dir, "solidcraft-files.json");

    static Dictionary<string, string> Load()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public static void Remember(string file)
    {
        var all = Load();
        all[Path.GetFullPath(file)] = Hash(file);
        Directory.CreateDirectory(Config.Dir);
        File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(FilePath + ".new", FilePath, overwrite: true);
    }

    // A file nothing is known about counts as changed: keeping one copy too many costs nothing.
    public static bool ChangedSince(string file) => Load().GetValueOrDefault(Path.GetFullPath(file)) != Hash(file);

    public static string Hash(string file)
    {
        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f));
    }
}

// The SHA-256 of the design EasyPDM and this computer last exchanged for an item: what a candidate
// sent from here was made from. By item and not by file, because an upload gets a copy in the outbox
// and never learns where the design itself is saved.
static class LastExchanged
{
    static string FilePath => Path.Combine(Config.Dir, "solidcraft-items.json");

    static Dictionary<string, string> Load()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public static string? Get(string itemId) => Load().GetValueOrDefault(itemId);

    // null: no longer known, and EasyPDM then says so instead of guessing.
    public static void Set(string itemId, string? hash)
    {
        var all = Load();
        if (hash is null) all.Remove(itemId); else all[itemId] = hash;
        Directory.CreateDirectory(Config.Dir);
        File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(FilePath + ".new", FilePath, overwrite: true);
    }
}

// Which version of its item's design a design here holds the work of. A download writes the SHA-256 of
// what it fetched into the design ("base" in its EasyPDM link); what is uploaded from that design later
// is recorded here, as an upload cannot write into the open design. Kept per design and not per item:
// the copy open in SolidCraft can be older than the one downloaded since.
static class DesignVersions
{
    static string FilePath => Path.Combine(Config.Dir, "solidcraft-versions.json");

    static Dictionary<string, string[]> Load()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    // `link`: the design's EasyPDM link; `file`: a linked design that has none yet.
    public static string? Key(JsonNode? link, string? file = null) =>
        link?["designId"]?.ToString() is { Length: > 0 } id ? $"{id}|{link["base"]}" : file is null ? null : Path.GetFullPath(file);

    // Without a record the base counts only while nothing was uploaded from the design (the plugin counts
    // in "seq"): after an upload from another computer it says nothing about the design any more.
    public static string[] Get(string? key, JsonNode? link) =>
        key is null ? [] : Load().GetValueOrDefault(key)
            ?? (link?["base"]?.ToString() is { Length: > 0 } b && (link["seq"]?.GetValue<long>() ?? 0) <= 1 ? [b] : []);

    public static void Set(string? key, params string[] hashes)
    {
        if (key is null || hashes.Length == 0) return;
        var all = Load();
        all[key] = hashes;
        Directory.CreateDirectory(Config.Dir);
        File.WriteAllText(FilePath + ".new", JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(FilePath + ".new", FilePath, overwrite: true);
    }
}

sealed class Api
{
    public const string SessionCookie = "pdm_session";
    readonly HttpClient _http;
    public string Base { get; }

    public Api(string server, string? token)
    {
        Base = server.TrimEnd('/') + "/api";
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        if (token is not null)
            _http.DefaultRequestHeaders.Add("Cookie", $"{SessionCookie}={token}");
    }

    // The address as people type it: SolidCraft's Log in box and --server take what is in the
    // address bar, which is often "192.168.1.10:5000" without the scheme. EasyPDM serves plain
    // HTTP unless a reverse proxy adds TLS, so a missing scheme means http. Anything that still
    // is not an absolute http(s) address is refused here, with a message, instead of reaching
    // HttpClient as a relative URI and failing there with an exception nobody can act on.
    public static string NormalizeServer(string server)
    {
        var s = server.Trim().TrimEnd('/');
        if (!s.Contains("://")) s = "http://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https") || uri.Host == "")
            throw new CompanionException($"\"{server.Trim()}\" is not a server address; give it like http://192.168.1.10:5000");
        return s;
    }

    public static Api FromConfig()
    {
        var c = Config.Load();
        if (c.Server is null || c.Token is null)
            throw new CompanionException("Not logged in: run `easypdm-companion login --server URL` first.");
        return new Api(c.Server, c.Token);
    }

    static async Task<HttpResponseMessage> Check(HttpResponseMessage r, string what)
    {
        if (r.IsSuccessStatusCode) return r;
        var body = await r.Content.ReadAsStringAsync();
        if (r.StatusCode == HttpStatusCode.Unauthorized)
            throw new CompanionException($"{what}: not logged in or the login has expired — run `easypdm-companion login` again.");
        throw new CompanionException($"{what}: {(int)r.StatusCode} {body.Trim()}");
    }

    public async Task<JsonNode?> Get(string path) =>
        JsonNode.Parse(await (await Check(await _http.GetAsync(Base + path), "GET " + path)).Content.ReadAsStringAsync());

    public async Task<(HttpStatusCode, JsonNode?)> GetRaw(string path)
    {
        var r = await _http.GetAsync(Base + path);
        var text = await r.Content.ReadAsStringAsync();
        // An error's text is not JSON ("Not logged in."): the status is the answer then.
        JsonNode? node = null;
        try { node = text.Length > 0 ? JsonNode.Parse(text) : null; } catch (JsonException) { }
        return (r.StatusCode, node);
    }

    public async Task<(HttpStatusCode, JsonNode?)> PostRaw(string path, object body)
    {
        var r = await _http.PostAsJsonAsync(Base + path, body);
        var text = await r.Content.ReadAsStringAsync();
        JsonNode? node = null;
        try { node = text.Length > 0 ? JsonNode.Parse(text) : null; } catch (JsonException) { }
        return (r.StatusCode, node);
    }

    public async Task<JsonNode?> Send(HttpMethod method, string path, object? body)
    {
        var req = new HttpRequestMessage(method, Base + path);
        if (body is not null) req.Content = JsonContent.Create(body);
        var text = await (await Check(await _http.SendAsync(req), $"{method} {path}")).Content.ReadAsStringAsync();
        return text.Length > 0 ? JsonNode.Parse(text) : null;
    }

    public async Task DownloadTo(string path, string target)
    {
        var r = await Check(await _http.GetAsync(Base + path, HttpCompletionOption.ResponseHeadersRead), "GET " + path);
        var temp = target + ".part";
        await using (var f = File.Create(temp))
            await r.Content.CopyToAsync(f);
        File.Move(temp, target, overwrite: true);
    }

    public async Task Upload(string path, string file, string fileName, IDictionary<string, string> fields)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (k, v) in fields) form.Add(new StringContent(v), k);
        var content = new StreamContent(File.OpenRead(file));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(content, "file", fileName);
        await Check(await _http.PostAsync(Base + path, form), "upload " + fileName);
    }
}

static class Commands
{
    public static async Task<int> Login(Options o)
    {
        var c = Config.Load();
        var server = Api.NormalizeServer(o["server"] ?? c.Server ?? throw new CompanionException("Give the server: --server http://host:port"));
        if (!o.Values.ContainsKey("password"))
        {
            Console.WriteLine(await DeviceLogin(server, openBrowser: !o.Values.ContainsKey("no-browser")));
            return 0;
        }
        var user = o["user"] ?? Prompt("Login: ");
        var password = ReadPassword("Password: ");
        var api = new Api(server, null);
        var reply = await api.Send(HttpMethod.Post, "/auth/macro-login",
            new { username = user, password, client = "EasyPDM companion" });
        var token = reply?["sessionToken"]?.GetValue<string>() ?? throw new CompanionException("The server returned no token.");
        c.Server = server; c.Token = token;
        c.DisplayName = reply?["displayName"]?.GetValue<string>() ?? user;
        c.Save();
        Console.WriteLine($"Logged in to {server} as {c.DisplayName}.");
        return 0;
    }

    // Sign in by approval in the browser (DeviceLoginEndpoints on the server): the person allows
    // this program on the EasyPDM page where they are logged in, and the program receives its
    // own macro token. The password never passes through this program or the outbox.
    public static async Task<string> DeviceLogin(string server, bool openBrowser)
    {
        server = Api.NormalizeServer(server);
        var api = new Api(server, null);
        var start = await api.Send(HttpMethod.Post, "/auth/device/start", new { client = "EasyPDM companion" })
            ?? throw new CompanionException("the server did not start a sign-in (is it older than 0.9?)");
        var deviceCode = start["deviceCode"]!.ToString();
        var userCode = start["userCode"]!.ToString();
        var url = server.TrimEnd('/') + start["verificationPath"]!.ToString();
        Console.WriteLine($"Approve the sign-in in the browser. Code: {userCode}");
        if (openBrowser) Browser.Open(url);
        else Console.WriteLine($"  open in the browser: {url}");
        var deadline = DateTime.UtcNow.AddSeconds(start["expiresIn"]?.GetValue<int>() ?? 600);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(2000);
            var (code, body) = await api.PostRaw("/auth/device/token", new { deviceCode });
            if (code == HttpStatusCode.Accepted) continue;
            if (code != HttpStatusCode.OK)
                throw new CompanionException(body?["detail"]?.ToString() ?? $"sign-in failed ({(int)code})");
            var c = Config.Load();
            c.Server = server;
            c.Token = body!["sessionToken"]!.ToString();
            c.DisplayName = body["displayName"]?.ToString() ?? body["username"]?.ToString();
            c.Save();
            return $"Logged in to {server} as {c.DisplayName}.";
        }
        throw new CompanionException("the sign-in was not approved within the time limit");
    }

    public static async Task<int> Logout()
    {
        var c = Config.Load();
        if (c.Server is not null && c.Token is not null)
        {
            try { await new Api(c.Server, c.Token).Send(HttpMethod.Post, "/auth/logout", null); } catch { /* signed out locally anyway */ }
        }
        c.Token = null; c.DisplayName = null; c.Save();
        Console.WriteLine("Logged out.");
        return 0;
    }

    public static async Task<int> Status()
    {
        var c = Config.Load();
        if (c.Token is null) { Console.WriteLine($"Not logged in{(c.Server is null ? "" : $" (server {c.Server})")}."); return 1; }
        var me = await Api.FromConfig().Get("/auth/me");
        Console.WriteLine($"Logged in to {c.Server} as {me?["displayName"] ?? me?["username"]}.");
        return 0;
    }

    public static async Task<int> Process(Options o, bool watch)
    {
        var outbox = o["outbox"] ?? Outbox.DefaultPath();
        Directory.CreateDirectory(outbox);
        // One program serves the outbox: `watch` in a terminal and the tray icon side by side would
        // both take the same request.
        using var serving = Outbox.Serve(outbox)
            ?? throw new CompanionException("another EasyPDM companion already serves this outbox (the tray icon or `watch`)");
        var background = o.Values.ContainsKey("background");
        if (background) Background.Start();
        var uploader = new Uploader(Api.FromConfig, new SolidCraftCli(o["solidcraft-cli"]), openBrowser: o.Values.ContainsKey("no-browser") is false)
        {
            Notify = background ? Background.Notify : null,
        };
        Console.WriteLine($"EasyPDM companion: outbox {outbox}");
        await Templates.Ensure(uploader.Cli);
        do
        {
            foreach (var request in Outbox.Pending(outbox))
                await uploader.Handle(outbox, request);
            if (watch) await Task.Delay(TimeSpan.FromSeconds(2));
        } while (watch);
        return 0;
    }

    public static async Task<int> WriteTemplates(Options o)
    {
        var written = await Templates.Write(new SolidCraftCli(o["solidcraft-cli"]), quiet: false);
        if (written.Count == 0)
        {
            Console.Error.WriteLine("no templates written: drawings need SolidCraft 0.66 or later");
            return 1;
        }
        foreach (var f in written) Console.WriteLine(f);
        return 0;
    }

    // on, off, or the other way round when neither is said (the menus' switch).
    public static string Candidate(string? to)
    {
        if (to is not (null or "on" or "off")) throw new CompanionException("say candidate on or candidate off");
        var c = Config.Load();
        c.Candidate = to is null ? !c.Candidate : to == "on";
        c.Save();
        return c.Candidate
            ? "Candidate is on: Upload leaves the item as it is and puts the design beside it, for the project's lead to pick"
            : "Candidate is off: Upload replaces the item's design";
    }

    public static int Folder(string? folder, Options o)
    {
        if (folder is null)
        {
            Console.WriteLine(Downloads.Folder());
            return 0;
        }
        Console.WriteLine(Downloads.Choose(folder, new SolidCraftCli(o["solidcraft-cli"])));
        return 0;
    }

    public static async Task<int> Download(Options o)
    {
        var r = await new Uploader(Api.FromConfig, new SolidCraftCli(o["solidcraft-cli"]), openBrowser: !o.Values.ContainsKey("no-browser")).Download();
        Console.WriteLine(r["message"]);
        return 0;
    }

    static string Prompt(string label)
    {
        Console.Write(label);
        return Console.ReadLine()?.Trim() ?? "";
    }

    static string ReadPassword(string label)
    {
        Console.Write(label);
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var sb = new StringBuilder();
        while (true)
        {
            var k = Console.ReadKey(intercept: true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
            sb.Append(k.KeyChar);
        }
        Console.WriteLine();
        return sb.ToString();
    }
}

static class Outbox
{
    // ~/Documents/EasyPDM/outbox, in the language-specific Documents folder (xdg-user-dir on
    // Linux): the SolidCraft Flatpak sees only the Documents folder.
    public static string DefaultPath() => Path.Combine(Documents(), "EasyPDM", "outbox");

    public static string Documents()
    {
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("xdg-user-dir", "DOCUMENTS") { RedirectStandardOutput = true });
                var line = p?.StandardOutput.ReadToEnd().Trim();
                p?.WaitForExit();
                if (!string.IsNullOrEmpty(line) && Directory.Exists(line)) docs = line;
            }
            catch { /* no xdg-user-dir: keep the default */ }
        }
        return docs;
    }

    // Held while a program serves the outbox; null when another one does.
    public static FileStream? Serve(string outbox)
    {
        try { return new FileStream(Path.Combine(outbox, ".served"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
    }

    public static IEnumerable<string> Pending(string outbox) =>
        Directory.EnumerateFiles(outbox, "*.request.json").Order(StringComparer.Ordinal).ToList();
}

// Where Download saves designs: the folder chosen with the plugin's Folder entry, kept in the
// config, or Documents/EasyPDM/designs while none is. Chosen once instead of asked on every
// download, as in the FreeCAD and SolidWorks add-ons.
static class Downloads
{
    public static string Folder()
    {
        var chosen = Config.Load().DownloadFolder;
        if (string.IsNullOrEmpty(chosen)) return Path.Combine(Path.GetDirectoryName(Outbox.DefaultPath())!, "designs");
        // Not re-created when it has gone: a removed or unmounted folder would otherwise come
        // back as an empty folder in its place, and the designs would land somewhere unexpected.
        if (!Directory.Exists(chosen))
            throw new CompanionException($"the download folder {chosen} no longer exists; choose another with EasyPDM > Folder");
        return chosen;
    }

    public static string Choose(string folder, SolidCraftCli cli)
    {
        folder = folder.Trim();
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            throw new CompanionException($"{folder} is not an existing folder");
        folder = Path.GetFullPath(folder);
        // The SolidCraft Flatpak sees only the Documents folder: a design saved elsewhere could be
        // neither opened nor given its EasyPDM link. Its folder picker hands out a folder outside
        // Documents as a document-portal path (/run/user/<uid>/doc/...), refused here the same way.
        if (cli.IsFlatpak)
        {
            var docs = Path.GetFullPath(Outbox.Documents()).TrimEnd('/') + "/";
            if (!(folder.TrimEnd('/') + "/").StartsWith(docs, StringComparison.Ordinal))
                throw new CompanionException($"the SolidCraft Flatpak sees only the Documents folder ({docs.TrimEnd('/')}); choose a folder inside it");
        }
        var c = Config.Load();
        c.DownloadFolder = folder;
        c.Save();
        return $"downloads go to {folder}";
    }
}

// The SolidCraft command-line program, for the preview image and the mass: the plugin cannot
// take a picture, and SolidCraft's own mass query comes back empty for a design without
// materials, while `eval` measures every body at its (default) material.
sealed partial class SolidCraftCli(string? configured)
{
    string[]? _cmd;

    // SolidCraft runs as a Flatpak, which sees only the Documents folder.
    public bool IsFlatpak => Command()?[0] == "flatpak";

    // Which solidcraft-cli to run, found once and reported, so a failure says what was tried.
    //   --solidcraft-cli, when given;
    //   Windows: the installer's places (Program Files, or %LOCALAPPDATA%\Programs for an install
    //            for one user; the newer when both exist), then PATH;
    //   Linux:   solidcraft-cli on PATH (a tarball, AppImage wrapper or package), then the Flatpak
    //            with the branch actually installed. A bare `flatpak run` takes whatever branch the
    //            app's "current" points to, and a user had it pointing to an uninstalled "master"
    //            ("app/io.tangencylabs.solidcraft/x86_64/master is not installed").
    string[]? Command()
    {
        if (_cmd is not null) return _cmd;
        _cmd = Find();
        Console.WriteLine($"  using SolidCraft: {string.Join(' ', _cmd)}");
        return _cmd;
    }

    string[] Find()
    {
        if (configured is not null) return [configured];
        if (OperatingSystem.IsWindows())
        {
            // Both places can hold an install: an older one for all users left in Program Files
            // and a newer one for this user. The newer SolidCraft writes designs in a format the
            // older one cannot read (0.52 moved to design format 75), so take the most recently
            // installed rather than the first found.
            var installed = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") }
                .Select(root => Path.Combine(root, "SolidCraft", "solidcraft-cli.exe"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            return [installed ?? OnPath("solidcraft-cli.exe") ?? "solidcraft-cli.exe"];
        }
        if (OnPath("solidcraft-cli") is { } onPath) return [onPath];
        const string app = "io.tangencylabs.solidcraft";
        var branch = FlatpakBranch(app);
        return branch is null
            ? ["flatpak", "run", "--command=solidcraft-cli", app]
            : ["flatpak", "run", $"--branch={branch}", "--command=solidcraft-cli", app];
    }

    static string? OnPath(string name)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, name);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    // The installed branch of the Flatpak ("stable" preferred), or null when it cannot be told.
    static string? FlatpakBranch(string app)
    {
        try
        {
            var psi = new ProcessStartInfo("flatpak") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "list", "--app", "--columns=application,branch" }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            var branches = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('\t', StringSplitOptions.TrimEntries))
                .Where(cols => cols.Length >= 2 && cols[0] == app)
                .Select(cols => cols[1])
                .ToList();
            return branches.Contains("stable") ? "stable" : branches.FirstOrDefault();
        }
        catch (Exception)
        {
            return null;
        }
    }

    Task<(int code, string stdout)> Run(params string[] args) => Run(quietFailure: false, args);

    async Task<(int code, string stdout)> Run(bool quietFailure, params string[] args)
    {
        var cmd = Command()!;
        // All three streams are pipes and the program gets a console of its own, hidden. In the
        // background (the tray icon, `watch --background`) this program has let go of its console
        // on Windows, and a solidcraft-cli started with that console's stale input could not start
        // solidcraft.exe in turn: "The request is not supported (os error 50)", issue #1.
        var psi = new ProcessStartInfo(cmd[0])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
        foreach (var a in cmd.Skip(1).Concat(args)) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new CompanionException("could not start solidcraft-cli");
        p.StandardInput.Close();
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0 && !quietFailure)
            Console.Error.WriteLine($"  solidcraft-cli {args[0]} failed ({p.ExitCode}): {(await stderr).Trim()}");
        return (p.ExitCode, await stdout);
    }

    // Where command scripts for `solidcraft-cli run` are written: a folder the SolidCraft Flatpak
    // can see (the outbox's work folder, in Documents).
    public string ScriptDir { get; set; } = Path.GetTempPath();

    // `design` null: a new, empty design that is not saved. `quietFailure`: a run expected to
    // fail on an older SolidCraft (a command it does not have) is not reported as an error.
    async Task<JsonArray?> RunScript(string? design, JsonArray steps, bool save, bool quietFailure = false)
    {
        Directory.CreateDirectory(ScriptDir);
        var script = Path.Combine(ScriptDir, $"script-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(script, steps.ToJsonString());
        try
        {
            var args = design is null ? new[] { "run", script, "--results" }
                : save ? new[] { "run", script, "--in", design, "--save", design, "--quiet" }
                : new[] { "run", script, "--in", design, "--results" };
            var (code, stdout) = save && design is not null ? await KeepingBackup(design, () => Run(quietFailure, args)) : await Run(quietFailure, args);
            if (code != 0) return null;
            return save ? [] : JsonNode.Parse(stdout)?.AsArray();
        }
        finally { File.Delete(script); }
    }

    // Saving over a design makes SolidCraft keep the previous file as .bak. The companion's own
    // saves change only links and the title block, so their backup is noise in the person's
    // folder -- but a .bak that was there before is the person's, made by their own save, and
    // stays as it was.
    static async Task<T> KeepingBackup<T>(string design, Func<Task<T>> save)
    {
        var backup = design + ".bak";
        var theirs = backup + ".easypdm";
        if (File.Exists(backup)) File.Move(backup, theirs, overwrite: true);
        try { return await save(); }
        finally
        {
            if (File.Exists(theirs)) File.Move(theirs, backup, overwrite: true);
            else if (File.Exists(backup)) File.Delete(backup);
        }
    }

    static JsonObject Step(string command, JsonObject? args = null) =>
        new() { ["command"] = command, ["params"] = args ?? new JsonObject() };

    // What a design links to (component.links), its top-level BOM (assembly.bom) and its design
    // properties with EasyPDM's link (document.metadata) -- one run of solidcraft-cli.
    public async Task<(JsonArray Links, JsonArray BomRows, JsonNode? Metadata)> Inspect(string design)
    {
        var r = await RunScript(design, new JsonArray(
            Step("component.links"),
            Step("assembly.bom", new JsonObject { ["levels"] = "top" }),
            Step("document.metadata")), save: false)
            ?? throw new CompanionException($"SolidCraft could not read {Path.GetFileName(design)}");
        return (r[0]?["links"]?.AsArray() ?? [], r[1]?["rows"]?.AsArray() ?? [], r[2]);
    }

    // Points linked components at other files and saves the design (component.relink keeps
    // their placements and joints).
    public async Task Relink(string design, IDictionary<int, string> targets)
    {
        var steps = new JsonArray();
        foreach (var (component, path) in targets)
            steps.Add(Step("component.relink", new JsonObject { ["component"] = component, ["path"] = path }));
        if (steps.Count > 0 && await RunScript(design, steps, save: true) is null)
            throw new CompanionException($"SolidCraft could not relink the components of {Path.GetFileName(design)}");
    }

    public async Task<bool> ExportStep(string design, string step) =>
        await RunScript(design, new JsonArray(Step("file.export_step", new JsonObject { ["path"] = step })), save: false) is not null
        && File.Exists(step);

    // The light mesh for EasyPDM's 3D view: SolidCraft's own GLB export at its standard quality
    // (a chord of 2e-4 of each body's size), which the server then quantizes. The browser never
    // reads the STEP; this is what it turns.
    public async Task<bool> ExportGlb(string design, string glb) =>
        await RunScript(design, new JsonArray(Step("file.export", new JsonObject
        {
            ["path"] = glb, ["format"] = "glb", ["quality"] = "standard", ["overwrite"] = true,
        })), save: false) is not null
        && File.Exists(glb);

    // The material of the bodies, when they all have the same one: the one picked from SolidCraft's
    // library, which is not the "Material" design property. "Default" is SolidCraft's word for
    // none: a body without a material, such as a tool body kept after a cut, says nothing about
    // the others and is passed over. A design of several materials has no single one to give the
    // item; the log says so, as the field then stays empty without another reason to be seen.
    public async Task<string?> BodyMaterial(string design)
    {
        try
        {
            var (code, json) = await Run("eval", design);
            if (code != 0) return null;
            var names = (JsonNode.Parse(json)?["bodies"]?.AsArray() ?? [])
                .Select(b => b?["material"]?.ToString().Trim() ?? "").Where(m => m.Length > 0 && m != "Default")
                .Distinct(StringComparer.Ordinal).ToList();
            if (names.Count > 1) Console.WriteLine($"  material not taken from the bodies: they have several ({string.Join(", ", names)})");
            return names is [var only] ? only : null;
        }
        catch (Exception e) { Console.Error.WriteLine($"  material not read: {e.Message}"); return null; }
    }

    // Nothing but a drawing of other designs: it has a drawing and every body is in a linked component.
    public async Task<bool> OnlyDrawing(string design)
    {
        var r = await RunScript(design, [Step("drawing.list"), Step("component.links"), Step("component.list", new JsonObject { ["compact"] = true })], save: false, quietFailure: true);
        if (r is null || r[0]?["drawings"]?.AsArray() is not { Count: > 0 }) return false;
        var linked = (r[1]?["links"]?.AsArray() ?? []).Select(l => l?["component"]?.ToString()).ToHashSet();
        var all = (r[2]?["components"]?.AsArray() ?? []).ToDictionary(c => c!["id"]!.ToString(), c => c!);
        bool Linked(JsonNode c)
        {
            for (var at = c; at is not null; at = all.GetValueOrDefault(at["parent"]?.ToString() ?? ""))
                if (linked.Contains(at["id"]!.ToString())) return true;
            return false;
        }
        static bool HasBodies(JsonNode c) => c["bodies"] is JsonArray names ? names.Count > 0 : c["bodies"]?.GetValue<double>() > 0;
        return linked.Count > 0 && all.Values.All(c => !HasBodies(c) || Linked(c));
    }

    public async Task<double?> MassKg(string design)
    {
        try
        {
            var (code, json) = await Run("eval", design);
            if (code != 0) return null;
            var bodies = JsonNode.Parse(json)?["bodies"]?.AsArray();
            if (bodies is null || bodies.Count == 0) return null;
            double grams = 0;
            foreach (var b in bodies)
                grams += b?["mass_g"]?.GetValue<double>() ?? 0;
            return grams > 0 ? grams / 1000 : null;
        }
        catch (Exception e) { Console.Error.WriteLine($"  mass not measured: {e.Message}"); return null; }
    }

    // Writes the item link into a downloaded design, so its next upload goes to the same item
    // without the browser: the same metadata key and shape the plugin keeps (see its META_KEY).
    public async Task<bool> SetLink(string design, JsonObject link)
    {
        var script = design + ".easypdm-link.json";
        var values = new JsonObject { ["io.github.pawelcel.easypdm"] = link.DeepClone() };
        if (link["recordName"] is JsonNode r) values["part_number"] = r.DeepClone();
        if (link["revision"] is JsonNode v) values["revision"] = v.DeepClone();
        await File.WriteAllTextAsync(script, new JsonArray(new JsonObject
        {
            ["command"] = "document.metadata.set", ["params"] = new JsonObject { ["values"] = values },
        }).ToJsonString());
        try
        {
            var (code, _) = await KeepingBackup(design, () => Run("run", script, "--in", design, "--save", design, "--quiet"));
            return code == 0;
        }
        catch (Exception e) { Console.Error.WriteLine($"  link not written into the design: {e.Message}"); return false; }
        finally { File.Delete(script); }
    }

    public async Task<bool> Snapshot(string design, string png)
    {
        try
        {
            var (code, _) = await Run("snapshot", "--in", design, "--out", png, "--view", "iso",
                "--width", "800", "--height", "600", "--no-grid", "--no-axes");
            if (code != 0 || !File.Exists(png))
                return false;
            // Without the viewport's gradient, as the FreeCAD add-on's preview (TransparentPreview.cs).
            TransparentPreview.Apply(png);
            return true;
        }
        catch (Exception e) { Console.Error.WriteLine($"  no preview: {e.Message}"); return false; }
    }
}

// The running SolidCraft app's control channel (docs/control-protocol.md in SolidCraft): TCP on
// 127.0.0.1, the port in control/current.port and a per-launch token in control/<port>.token,
// both in the app's data folder. Only on when the user enabled Preferences > Assistant > "Let AI
// agents connect" (or started SolidCraft with --control); otherwise downloads are only saved.
static class SolidCraftApp
{
    static IEnumerable<string> ControlDirs()
    {
        if (Environment.GetEnvironmentVariable("SOLIDCRAFT_CONTROL_DIR") is { Length: > 0 } d) yield return d;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SolidCraft", "control");
            yield break;
        }
        if (OperatingSystem.IsMacOS())
        {
            yield return Path.Combine(home, "Library", "Application Support", "SolidCraft", "control");
            yield break;
        }
        yield return Path.Combine(home, ".var", "app", "io.tangencylabs.solidcraft", "data", "solidcraft", "control");
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x ? x : Path.Combine(home, ".local", "share");
        yield return Path.Combine(data, "solidcraft", "control");
    }

    public static async Task<string?> Open(string path)
    {
        foreach (var dir in ControlDirs())
        {
            var portFile = Path.Combine(dir, "current.port");
            if (!File.Exists(portFile)) continue;
            var port = (await File.ReadAllTextAsync(portFile)).Trim();
            var tokenFile = Path.Combine(dir, port + ".token");
            if (!int.TryParse(port, out var p) || !File.Exists(tokenFile)) continue;
            var token = (await File.ReadAllTextAsync(tokenFile)).Trim();
            try
            {
                using var tcp = new System.Net.Sockets.TcpClient();
                await tcp.ConnectAsync(IPAddress.Loopback, p).WaitAsync(TimeSpan.FromSeconds(3));
                await using var stream = tcp.GetStream();
                var line = new JsonObject
                {
                    ["id"] = 1, ["method"] = "engine.execute", ["token"] = token,
                    ["params"] = new JsonObject { ["command"] = "doc.open", ["params"] = new JsonObject { ["path"] = path } },
                }.ToJsonString() + "\n";
                await stream.WriteAsync(Encoding.UTF8.GetBytes(line));
                using var reader = new StreamReader(stream, Encoding.UTF8);
                var reply = JsonNode.Parse(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)) ?? "{}");
                if (reply?["ok"]?.GetValue<bool>() == true) return null;
                return reply?["error"]?.ToString() ?? "SolidCraft did not open it";
            }
            catch (Exception e) { return $"SolidCraft is not answering ({e.Message})"; }
        }
        return "SolidCraft is not running with its control channel on (Preferences > Assistant > Let AI agents connect)";
    }
}

sealed class Uploader(Func<Api> apiFactory, SolidCraftCli cli, bool openBrowser)
{
    // Read from the config on each request: a login or logout from the SolidCraft menu changes it
    // while `watch` runs.
    Api api = null!;

    // Running in the background nobody sees the console, so each outcome is also shown as a
    // desktop notification ("the item is released: add a comment" must reach the person).
    public Action<bool, string>? Notify { get; init; }
    public SolidCraftCli Cli => cli;
    // One per run of this program, like the macros' runId: an EasyPDM tab this run opened takes
    // the next request itself instead of a new tab opening for every upload.
    readonly string _runId = Guid.NewGuid().ToString("N");
    bool _tabOpened;

    // One request at a time, whether it came from SolidCraft or from the tray menu.
    public static readonly SemaphoreSlim Gate = new(1, 1);

    // Cancel in the browser's transfer panel, asked before every file and while the browser is
    // waited for, as the FreeCAD add-on asks. What has gone stays.
    sealed class CancelledInBrowser() : CompanionException("cancelled in the browser; what was already sent stays in EasyPDM");

    async Task StopIfCancelled()
    {
        if (await progress.Cancelled()) throw new CancelledInBrowser();
    }

    public async Task Handle(string outbox, string requestPath)
    {
        var request = JsonNode.Parse(await File.ReadAllTextAsync(requestPath))!;
        var id = request["id"]?.ToString() ?? Path.GetFileName(requestPath).Split('.')[0];
        var result = await Serve(outbox, request, id);
        result["id"] = id;
        await File.WriteAllTextAsync(Path.Combine(outbox, $"{id}.result.json"), result.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        var done = Path.Combine(outbox, "done");
        Directory.CreateDirectory(done);
        foreach (var f in Directory.EnumerateFiles(outbox, id + ".*"))
            if (!f.EndsWith(".result.json"))
                File.Move(f, Path.Combine(done, Path.GetFileName(f)), overwrite: true);
    }

    // One request, from the outbox or from the tray menu; the outcome is reported, never thrown.
    public async Task<JsonObject> Serve(string outbox, JsonNode request, string id)
    {
        var kind = request["kind"]?.ToString() ?? "upload";
        Console.WriteLine($"[{id}] {kind}");
        await Gate.WaitAsync();
        TrayState.Started(kind);
        JsonObject result = new() { ["ok"] = false, ["message"] = "" };
        try
        {
            result = kind switch
            {
                "upload" => await Upload(outbox, request),
                "download" => await Download(),
                "login" => await Login(request),
                "logout" => await Logout(),
                "problem" => await ReportProblem(outbox, request),
                "lock" => await ToggleLock(outbox, request),
                "candidate" => new JsonObject { ["ok"] = true, ["message"] = Commands.Candidate(null) },
                "folder" => new JsonObject { ["ok"] = true, ["message"] = Downloads.Choose(request["folder"]?.ToString() ?? "", cli) },
                _ => throw new CompanionException($"unknown request kind {kind}"),
            };
            Console.WriteLine($"[{id}] {result["message"]}");
            Notify?.Invoke(true, result["message"]?.ToString() ?? "");
        }
        catch (CompanionException e)
        {
            Console.Error.WriteLine($"[{id}] failed: {e.Message}");
            Notify?.Invoke(false, e.Message);
            result = new JsonObject { ["ok"] = false, ["message"] = e.Message };
        }
        catch (HttpRequestException e)
        {
            var message = $"cannot reach the EasyPDM server: {e.Message}";
            Console.Error.WriteLine($"[{id}] failed: {message}");
            Notify?.Invoke(false, message);
            result = new JsonObject { ["ok"] = false, ["message"] = message };
        }
        catch (Exception e)
        {
            // A bug or an unforeseen state of one request must not end `watch`: the person sees
            // the message in SolidCraft, the trace goes to the terminal for a bug report, and the
            // next request is served as usual.
            Console.Error.WriteLine($"[{id}] failed unexpectedly: {e}");
            var message = $"unexpected error: {e.Message}";
            Notify?.Invoke(false, message);
            result = new JsonObject { ["ok"] = false, ["message"] = message };
        }
        finally
        {
            TrayState.Ended(result["ok"]?.GetValue<bool>() == true, result["message"]?.ToString() ?? "");
            Gate.Release();
        }
        return result;
    }

    async Task<JsonObject> Upload(string outbox, JsonNode request)
    {
        // Before anything can fail: the next try of the same design no longer looks like its first upload.
        var link = request["easypdm"];
        DesignVersions.Set(DesignVersions.Key(link), DesignVersions.Get(DesignVersions.Key(link), link));
        api = apiFactory();
        var design = Path.Combine(outbox, request["design"]?.ToString() ?? throw new CompanionException("the request names no design"));
        if (!File.Exists(design)) throw new CompanionException($"{design} is missing");
        var work = Path.Combine(outbox, "work", request["id"]?.ToString() ?? Guid.NewGuid().ToString("N"));
        cli.ScriptDir = work;
        _inspected.Clear();
        _currentHere.Clear();
        _leftOut.Clear();
        _candidate = null;
        var asCandidate = Config.Load().Candidate;
        progress = new Progress(api);
        try
        {
            if (asCandidate)
            {
                await progress.Start("upload", [(design, DesignName(request))], []);
                return await SendCandidate(outbox, request, design, work);
            }
            // The whole tree first, as the macros report it: a list that grew while files were
            // going would turn "3 of 3" into "3 of 9" halfway through.
            var entries = new List<(string, string)>();
            var edges = new List<(string, string)>();
            await ScanTree(design, DesignName(request), entries, edges, new HashSet<string>(StringComparer.Ordinal));
            await progress.Start("upload", entries, edges);
            await RefuseOutdated(outbox, request, design, entries.Select(e => e.Item1));
            return await UploadTop(outbox, request, design, work);
        }
        catch (Exception e) when (e is not CancelledInBrowser)
        {
            await progress.FailCurrent();
            throw;
        }
        finally
        {
            await progress.Finish();
            try { if (Directory.Exists(work)) Directory.Delete(work, recursive: true); } catch { /* a leftover work folder is harmless */ }
        }
    }

    // The candidate being sent, or null for an ordinary upload: its id, and the properties that go with it.
    sealed class Sending(string id)
    {
        public string Id => id;
        public Dictionary<string, string> Values { get; } = new();
    }
    Sending? _candidate;
    bool _forCandidate;     // the linked designs are only looked up, not uploaded

    string FilesOf(string itemId) => _candidate is null ? $"/items/{itemId}/attachments" : $"/candidates/{_candidate.Id}/files";

    // A candidate: this person's version of the design, beside the item's valid one until the project's
    // lead picks it. Nothing on the item changes, so it goes also while somebody else holds the item or
    // the item is released. Only the design itself goes: its linked designs are items of their own, and
    // each can have candidates of its own.
    async Task<JsonObject> SendCandidate(string outbox, JsonNode request, string design, string work)
    {
        var itemId = request["easypdm"]?["itemId"]?.ToString() ?? LinkedItem(outbox, request["easypdm"]?["designId"]?.ToString())
            ?? throw NotInEasyPdm("this design");
        var item = await ItemAsync(itemId);
        string toUpload;
        Dictionary<string, decimal> bom;
        int linkedCount;
        _forCandidate = true;
        try { (toUpload, bom, linkedCount) = await PrepareAssembly(design, work, new HashSet<string>(StringComparer.Ordinal), outbox); }
        finally { _forCandidate = false; }
        await StopIfCancelled();
        await progress.Mark(design, "active");

        var (status, started) = await api.PostRaw($"/items/{itemId}/candidates", new { });
        if (status is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
            throw new CompanionException("this EasyPDM server does not know candidates yet; switch Candidate off to upload");
        // Anything else that is not a yes: asked again so that the server's own words reach the person.
        if (status != HttpStatusCode.Created) started = await api.Send(HttpMethod.Post, $"/items/{itemId}/candidates", new { });
        _candidate = new Sending(started!["id"]!.ToString());

        var record = item["recordName"]?.ToString() ?? $"{item["itemNumber"]}({item["name"]})";
        var revision = item["revisionLabel"]?.ToString() ?? "A";
        var baseName = $"{Sanitize(record)}.{revision}";
        var drawings = await FillDrawings(itemId, toUpload);
        await api.Upload(FilesOf(itemId), toUpload, CadName(item, record, baseName), new Dictionary<string, string> { ["role"] = "cad" });
        var sent = KnownFiles.Hash(toUpload);
        if (request["step"]?.ToString() is { Length: > 0 } s && Path.Combine(outbox, s) is var step && File.Exists(step))
            await api.Upload(FilesOf(itemId), step, baseName + ".step", new Dictionary<string, string> { ["role"] = "step" });
        await UploadDrawingPdf(itemId, toUpload, drawings, Path.Combine(work, baseName + ".pdf"));
        await UploadPreviewAndMass(itemId, toUpload, baseName, Path.Combine(outbox, Path.GetFileNameWithoutExtension(design) + ".png"));
        await StopIfCancelled();
        await api.Send(HttpMethod.Post, $"/candidates/{_candidate.Id}/submit", new
        {
            bom = linkedCount > 0 ? bom.Select(b => new { itemId = b.Key, quantity = b.Value }) : null,
            mass = _candidate.Values.GetValueOrDefault("mass"),
            material = await MaterialOf(design, request["properties"], assembly: item["itemType"]?.ToString() != "part"),
            comment = request["comment"]?.ToString(),
            baseHash = LastExchanged.Get(itemId),
        });
        // The next candidate from here is made from what has just gone.
        LastExchanged.Set(itemId, sent);
        // Until somebody picks it, the item's design is still the one the candidate was made from.
        var key = DesignVersions.Key(request["easypdm"]);
        DesignVersions.Set(key, [sent, .. DesignVersions.Get(key, request["easypdm"]).TakeLast(1)]);
        await progress.Mark(design, "done");
        return new JsonObject
        {
            ["ok"] = true, ["itemId"] = itemId, ["recordName"] = record, ["revision"] = revision, ["candidate"] = true,
            ["message"] = $"sent as a candidate for {baseName}; the item itself has not changed" + LeftOut(),
        };
    }

    static CompanionException NotInEasyPdm(string what) =>
        new($"{what} is not in EasyPDM yet and a candidate needs an item that is there: switch Candidate off and upload it first");

    // The item the link file of an earlier upload names, while the design does not carry it yet.
    static string? LinkedItem(string outbox, string? designId) =>
        designId is { Length: > 0 } && !designId.Contains('/') && !designId.Contains('\\')
            && Path.Combine(outbox, designId + ".link.json") is var file && File.Exists(file)
            ? JsonNode.Parse(File.ReadAllText(file))?["itemId"]?.ToString() : null;

    // The web app's transfer panel (PUT/PATCH /api/progress), as the FreeCAD and SolidWorks
    // uploads and downloads fill it; for this run only.
    Progress progress = Progress.None;

    // cli.Inspect of the original files, kept for one upload: the tree is scanned for the
    // progress list first and walked again to upload it.
    readonly Dictionary<string, (JsonArray Links, JsonArray BomRows, JsonNode? Metadata)> _inspected = new(StringComparer.Ordinal);

    async Task<(JsonArray Links, JsonArray BomRows, JsonNode? Metadata)> Inspected(string file)
    {
        if (!_inspected.TryGetValue(file, out var found))
            _inspected[file] = found = await cli.Inspect(file);
        return found;
    }

    static string DesignName(JsonNode request)
    {
        var props = request["properties"];
        return props?["description"]?.ToString() is { Length: > 0 } d ? d
            : props?["part_number"]?.ToString() is { Length: > 0 } pn ? pn : "SolidCraft design";
    }

    // The item's material: the "Material" design property, else what the bodies are made of.
    async Task<string?> MaterialOf(string design, JsonNode? props, bool assembly)
    {
        if (assembly) return null;  // as in EasyPDM, only a part has a material
        if (props?["material"]?.ToString().Trim() is { Length: > 0 } typed) return typed;
        return await cli.BodyMaterial(design);
    }

    // As the SolidWorks and FreeCAD add-ons do it: while the item is in progress its material is
    // the CAD's, like its mass, on every upload; a released item keeps the one it was released
    // with. A design without a material leaves the field as it is. The server adds a material it
    // does not know to its list.
    async Task SetMaterial(string itemId, string? material)
    {
        if (material is null) return;
        try
        {
            var item = await api.Get($"/items/{itemId}");
            if (item?["itemType"]?.ToString() != "part" || item["status"]?.ToString() != "w_pracy") return;
            if (item["properties"]?["material"]?.ToString().Trim() == material) return;
            await api.Send(HttpMethod.Patch, $"/items/{itemId}/properties", new Dictionary<string, string> { ["material"] = material });
        }
        catch (CompanionException e) { Console.Error.WriteLine($"  material not saved: {e.Message}"); }
    }

    async Task ScanTree(string file, string label, List<(string, string)> entries, List<(string, string)> edges, HashSet<string> seen)
    {
        if (!seen.Add(file)) return;
        entries.Add((file, label));
        var (links, _, _) = await Inspected(file);
        foreach (var l in links)
        {
            if (l?["found"]?.GetValue<bool?>() != true || l["file"]?.ToString() is not { } child) continue;
            edges.Add((file, child));
            await ScanTree(child, Path.GetFileNameWithoutExtension(child), entries, edges, seen);
        }
    }

    async Task<JsonObject> UploadTop(string outbox, JsonNode request, string design, string work)
    {
        // An assembly's linked designs go first, each as an item of its own -- as the macros send
        // an assembly's components before its main file -- and the copy uploaded in its place
        // points at them under their EasyPDM names.
        var (toUpload, bom, linkedCount) = await PrepareAssembly(design, work, new HashSet<string>(StringComparer.Ordinal), outbox);
        await StopIfCancelled();
        await progress.Mark(design, "active");
        var step = request["step"]?.ToString() is { Length: > 0 } s ? Path.Combine(outbox, s) : null;
        var comment = request["comment"]?.ToString();
        var props = request["properties"];
        var name = DesignName(request);
        var onlyDrawing = bom.Count > 0 && await KnowsDrawings() && await cli.OnlyDrawing(design);
        var material = await MaterialOf(design, props, assembly: linkedCount > 0);

        // Which item: the design's own link; the link file an earlier upload of the same design
        // left (when that upload went through after the plugin last ran, so the design does not
        // carry the item yet); or the browser.
        var designId = request["easypdm"]?["designId"]?.ToString();
        var linkFile = designId is { Length: > 0 } && !designId.Contains('/') && !designId.Contains('\\')
            ? Path.Combine(outbox, designId + ".link.json") : null;
        var itemId = request["easypdm"]?["itemId"]?.ToString();
        if (itemId is null && linkFile is not null && File.Exists(linkFile))
            itemId = JsonNode.Parse(await File.ReadAllTextAsync(linkFile))?["itemId"]?.ToString();
        var existing = itemId is not null;
        var exportStep = true;
        // Sent before as the drawing of a part or an assembly: it goes there as one again.
        var asDrawing = onlyDrawing && existing && (await Drawings(itemId!)).Count > 0;
        if (itemId is null)
        {
            // A design that links others is an assembly: say so, as the macros do, so the form
            // proposes the right kind instead of Part. One that only draws another design is a
            // drawing; of several designs it could as well be their assembly, so the form offers both.
            var ticket = await ChooseInBrowser(name, itemType: onlyDrawing ? bom.Count == 1 ? "drawing" : "assembly,drawing" : linkedCount > 0 ? "assembly" : "part", material: material,
                // The first design it draws: picked beforehand when the drawing is attached.
                suggested: onlyDrawing ? (await ItemAsync(bom.Keys.First()))["itemNumber"]?.GetValue<int>() : null);
            asDrawing = onlyDrawing && bom.Count == 1;
            itemId = ticket["itemId"]!.ToString();
            existing = ticket["existing"]?.GetValue<bool>() ?? false;
            exportStep = ticket["exportStep"]?.GetValue<bool?>() ?? true;
        }

        var item = await ItemAsync(itemId!);
        // A part has no components, so a design that shows others can only be its drawing.
        asDrawing |= IsDrawing(item) || onlyDrawing && item["itemType"]?.ToString() == "part";
        if (existing && (item["isLocked"]?.GetValue<bool>() ?? false))
        {
            var status = item["status"]?.ToString();
            if (status is not ("wydany" or "anulowana"))
                throw new CompanionException($"the item is {status} and cannot take a new file now");
            if (string.IsNullOrWhiteSpace(comment))
                throw new CompanionException("the item is released: upload again with a comment to start a new revision");
            await api.Send(HttpMethod.Patch, $"/items/{itemId}/status", new { status = "w_pracy", comment });
            item = await api.Get($"/items/{itemId}") ?? item;
        }

        var record = item["recordName"]?.ToString() ?? $"{item["itemNumber"]}({item["name"]})";
        var revision = item["revisionLabel"]?.ToString() ?? "A";
        var baseName = $"{Sanitize(record)}.{revision}";
        // Beside a part or an assembly the drawing has a name of its own, so that it is not the model's.
        if (asDrawing && !IsDrawing(item)) baseName = $"{Sanitize(record)}{DrawingSuffix}.{revision}";
        var cadName = CadName(item, asDrawing && !IsDrawing(item) ? record + DrawingSuffix : record, baseName);

        var drawings = await FillDrawings(itemId!, toUpload);
        await api.Upload(FilesOf(itemId!), toUpload, cadName, new Dictionary<string, string> { ["role"] = asDrawing ? "drawing" : "cad" });
        if (!asDrawing || IsDrawing(item))
        {
            LastExchanged.Set(itemId!, KnownFiles.Hash(toUpload));
            DesignVersions.Set(DesignVersions.Key(request["easypdm"]), KnownFiles.Hash(toUpload));
        }
        if (!asDrawing && exportStep && step is not null && File.Exists(step))
            await api.Upload(FilesOf(itemId!), step, baseName + ".step", new Dictionary<string, string> { ["role"] = "step" });
        await UploadDrawingPdf(itemId!, toUpload, drawings, Path.Combine(work, baseName + ".pdf"));
        var bomNote = "";
        if (asDrawing)
        {
            if (IsDrawing(item)) await LinkShown(itemId!, bom.Keys);
        }
        else
        {
            await SetMaterial(itemId!, material);
            await UploadPreviewAndMass(itemId!, toUpload, baseName, Path.Combine(outbox, Path.GetFileNameWithoutExtension(design) + ".png"));
            bomNote = await SetBom(itemId!, bom);
        }

        // The plugin reads this back into the design on its next upload (see the plugin's
        // link_file): the design learns which item it is without the user doing anything.
        if (linkFile is not null)
            await File.WriteAllTextAsync(linkFile, new JsonObject
            {
                ["designId"] = designId, ["itemId"] = itemId, ["recordName"] = record, ["revision"] = revision,
            }.ToJsonString());

        await progress.Mark(design, "done");
        return new JsonObject
        {
            ["ok"] = true,
            ["itemId"] = itemId,
            ["recordName"] = record,
            ["revision"] = revision,
            ["message"] = $"uploaded as {cadName}" + (linkedCount > 0 ? $" with {linkedCount} linked design(s)" : "") + bomNote + LeftOut(),
        };
    }

    // ---- a drawing of its own

    // A design that only draws others is a drawing item, or the drawing of the part or assembly it
    // was attached to; EasyPDM knows such items since 27.1.2.
    async Task<bool> KnowsDrawings() => (await api.Get("/config"))?["drawingItems"]?.GetValue<bool>() == true;

    static bool IsDrawing(JsonNode item) => item["itemType"]?.ToString() == "drawing";

    const string DrawingSuffix = " drawing";

    async Task<List<JsonNode?>> Drawings(string itemId) => ((await api.Get($"/items/{itemId}/attachments"))?.AsArray() ?? [])
        .Where(a => a?["role"]?.ToString() == "drawing" && (a["fileName"]?.ToString() ?? "").EndsWith(".sc", StringComparison.OrdinalIgnoreCase)).ToList();

    // Components whose design here is the item's current revision.
    readonly HashSet<string> _currentHere = new(StringComparer.Ordinal);

    // What a drawing item shows is only added to: a link made in the browser stays. What was drawn
    // in its current revision is checked with it.
    async Task LinkShown(string itemId, IEnumerable<string> shown)
    {
        var known = ((await api.Get($"/items/{itemId}/drawing-links"))?.AsArray() ?? []).ToDictionary(r => r!["id"]!.ToString());
        foreach (var id in shown)
            if (!known.TryGetValue(id, out var row))
                await api.Send(HttpMethod.Post, $"/items/{itemId}/shown-items", new { itemId = id });
            else if (row!["toCheck"]?.GetValue<bool>() == true && _currentHere.Contains(id))
                await api.Send(HttpMethod.Post, $"/items/{itemId}/shown-items/{id}/checked", new { revision = row["shownRevision"]!.GetValue<int>() });
    }

    // The ids of what the item's design links to: its BOM, or what a drawing shows.
    async Task<List<string>> ChildIds(JsonNode item) => ((await api.Get($"/items/{item["id"]}/{(IsDrawing(item) ? "drawing-links" : "children")}"))?.AsArray() ?? [])
        .Select(c => (c?["item"] ?? c)?["id"]?.ToString()).OfType<string>().ToList();

    // EasyPDM's title block on the design's drawings, filled from the item and saved into
    // `design` (see Drawings.cs). Drawings are an extra: a server without the title block (older
    // than 0.8) or a SolidCraft that cannot fill it is reported and the upload goes on.
    async Task<List<EasyPdmDrawing>> FillDrawings(string itemId, string design)
    {
        var drawings = await cli.EasyPdmDrawings(design);
        if (!drawings.Any(d => d.Sheets.Count > 0)) return drawings;
        try
        {
            var tb = await api.Get($"/items/{itemId}/title-block") ?? throw new CompanionException("no title block data");
            if (!await cli.FillEasyPdmDrawings(design, drawings, tb, await CompanyLogo(tb)))
                Console.Error.WriteLine("  the drawing's title block was not filled");
        }
        catch (CompanionException e) { Console.Error.WriteLine($"  the drawing's title block was not filled: {e.Message}"); }
        return drawings;
    }

    // The company logo from Settings > Company, into the work folder (the SolidCraft Flatpak
    // reads only Documents). Fetched once per upload or download.
    string? _logo;

    async Task<string?> CompanyLogo(JsonNode tb)
    {
        if (tb["company"]?["hasLogo"]?.GetValue<bool>() != true) return null;
        if (_logo is not null && File.Exists(_logo) && _logo.StartsWith(cli.ScriptDir, StringComparison.Ordinal)) return _logo;
        Directory.CreateDirectory(cli.ScriptDir);
        var raw = Path.Combine(cli.ScriptDir, "company-logo");
        await api.DownloadTo("/settings/company/logo", raw);
        // PNG or JPEG only (the server takes nothing else); SolidCraft goes by the extension.
        var head = new byte[4];
        await using (var f = File.OpenRead(raw)) await f.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);
        var file = raw + (head[0] == 0x89 && head[1] == (byte)'P' && head[2] == (byte)'N' && head[3] == (byte)'G' ? ".png" : ".jpg");
        File.Move(raw, file, overwrite: true);
        return _logo = file;
    }

    // The first drawing as the item's drawing PDF (role "pdf", one file per item as the macros
    // send it). Marked with its EasyPDM layout when its first sheet is on EasyPDM's block, so the
    // server writes the people into it on review and release, as it does for FreeCAD and
    // SolidWorks; a drawing on another block goes unmarked and is never stamped.
    async Task UploadDrawingPdf(string itemId, string design, List<EasyPdmDrawing> drawings, string pdf)
    {
        if (drawings.FirstOrDefault() is not { } first) return;
        Directory.CreateDirectory(Path.GetDirectoryName(pdf)!);
        if (!await cli.ExportDrawingPdf(design, first.Id, pdf))
        {
            Console.Error.WriteLine("  the drawing's PDF was not exported");
            return;
        }
        var fields = new Dictionary<string, string> { ["role"] = "pdf" };
        if (first.FirstFormat is { } format) fields["sheetLayout"] = "easypdm-" + format;
        await api.Upload(FilesOf(itemId!), pdf, Path.GetFileName(pdf), fields);
    }

    async Task UploadPreviewAndMass(string itemId, string design, string baseName, string png)
    {
        if (await cli.Snapshot(design, png))
            await api.Upload(FilesOf(itemId!), png, baseName + ".png", new Dictionary<string, string> { ["role"] = "image" });
        await UploadMesh(itemId, design, baseName, Path.ChangeExtension(png, ".glb"));
        if (await cli.MassKg(design) is double kg)
        {
            if (_candidate is not null) { _candidate.Values["mass"] = MassText(kg); return; }
            try { await api.Send(HttpMethod.Patch, $"/items/{itemId}/properties", new Dictionary<string, string> { ["mass"] = MassText(kg) }); }
            catch (CompanionException e) { Console.Error.WriteLine($"mass not saved: {e.Message}"); }
        }
    }

    // The 3D view is an extra: a server older than 26.12.1 refuses the "mesh" role and one with an
    // allow-list of file types may not take .glb yet. Either way the upload itself has gone
    // through, so this only says once per run why there is no 3D view, and carries on.
    bool _meshRefused;

    async Task UploadMesh(string itemId, string design, string baseName, string glb)
    {
        if (_meshRefused || !await cli.ExportGlb(design, glb)) return;
        try
        {
            await api.Upload(FilesOf(itemId!), glb, baseName + ".glb", new Dictionary<string, string> { ["role"] = "mesh" });
        }
        catch (CompanionException e)
        {
            _meshRefused = true;
            Console.Error.WriteLine($"  no 3D view: the server did not take the mesh ({e.Message}); EasyPDM 26.12.1 or later is needed, and .glb in its allowed file types if it has a list");
        }
    }

    // The design's own file. Settings -> Numbering in EasyPDM can leave the revision out of it, so that
    // the links to it survive a new revision; the STEP, the PDF and the rest always carry it. An
    // EasyPDM before that setting does not send the field.
    static string CadName(JsonNode item, string record, string baseName) =>
        (item["revisionInFileName"]?.GetValue<bool>() ?? true ? baseName : Sanitize(record)) + ".sc";

    sealed record Linked(string ItemId, string Record, string Revision, string WorkPath);

    // The designs `design` links to, each uploaded as its own item (recursively, so a linked
    // sub-assembly brings its own parts), and the design to upload in its place: a copy in the
    // flat work folder whose links point at the components' copies there, under their EasyPDM
    // names -- downloaded together into one folder, the links resolve again. Also the BOM
    // {item: quantity} from SolidCraft's own count of occurrences. A design without links comes
    // back unchanged.
    async Task<(string Design, Dictionary<string, decimal> Bom, int Linked)> PrepareAssembly(string design, string work, HashSet<string> chain, string outbox)
    {
        var (links, rows, _) = await Inspected(design);
        var bom = new Dictionary<string, decimal>();
        var found = links.Where(l => l?["found"]?.GetValue<bool?>() == true && l?["file"] is not null).ToList();
        foreach (var l in links.Except(found))
        {
            Console.Error.WriteLine($"  linked design {l?["path"]} not found ({l?["state"] ?? "missing"}); left out");
            _leftOut.Add(Path.GetFileName((l?["path"]?.ToString() ?? "?").Replace('\\', '/')));
        }
        if (found.Count == 0) return (design, bom, 0);

        Directory.CreateDirectory(work);
        var byComponent = new Dictionary<int, Linked>();
        var byFile = new Dictionary<string, Linked>(StringComparer.Ordinal);
        foreach (var l in found)
        {
            var file = l!["file"]!.ToString();
            if (!byFile.TryGetValue(file, out var linked))
            {
                if (!chain.Add(file))
                    throw new CompanionException($"{Path.GetFileName(file)} links back to itself through its components");
                linked = await UploadComponent(file, work, chain, outbox);
                chain.Remove(file);
                byFile[file] = linked;
            }
            byComponent[l["component"]!.GetValue<int>()] = linked;
        }

        var copy = Path.Combine(work, $"{Guid.NewGuid():N}.sc");
        File.Copy(design, copy, overwrite: true);
        await cli.Relink(copy, byComponent.ToDictionary(kv => kv.Key, kv => kv.Value.WorkPath));

        foreach (var row in rows)
        {
            var component = row?["components"]?.AsArray().Select(c => c?.GetValue<int>()).FirstOrDefault(c => c is not null && byComponent.ContainsKey(c.Value));
            if (component is null) continue;   // a component inside the design itself, not a linked file
            var itemId = byComponent[component.Value].ItemId;
            bom[itemId] = bom.GetValueOrDefault(itemId) + (row!["count"]?.GetValue<decimal>() ?? 1);
        }
        return (copy, bom, byFile.Count);
    }

    // Linked designs not found in this upload, said in its message: the item's BOM lacks them.
    readonly SortedSet<string> _leftOut = new(StringComparer.Ordinal);
    string LeftOut() => _leftOut.Count == 0 ? "" : $"; linked designs not found and left out: {string.Join(", ", _leftOut)}";

    static string? ComponentItem(string file, JsonNode? link, string outbox) =>
        link?["itemId"]?.ToString() ?? LinkedItem(outbox, link?["designId"]?.ToString()) ?? LinkStore.Get(file);

    // Somebody has uploaded a newer design since this computer last exchanged this one: sending it would
    // put the older work over the newer. An assembly sends its linked designs too, so all of them are
    // asked about before anything goes. Only what the server recognises as an earlier version is refused;
    // a design it does not know (brought from another computer) goes as before.
    async Task RefuseOutdated(string outbox, JsonNode request, string design, IEnumerable<string> files)
    {
        var asked = new List<(string Name, string ItemId, string Hash)>();
        foreach (var file in files)
        {
            var top = file == design;
            var link = top ? request["easypdm"] : (await Inspected(file)).Metadata?["metadata"]?["io.github.pawelcel.easypdm"];
            var itemId = top ? link?["itemId"]?.ToString() ?? LinkedItem(outbox, link?["designId"]?.ToString()) : ComponentItem(file, link, outbox);
            if (!Guid.TryParse(itemId, out _)) continue;
            asked.AddRange(DesignVersions.Get(DesignVersions.Key(link, top ? null : file), link)
                .Select(hash => (top ? link?["recordName"]?.ToString() ?? DesignName(request) : Path.GetFileName(file), itemId!, hash)));
        }
        var old = new List<string>();
        foreach (var part in asked.Chunk(1000))
        {
            var (status, reply) = await api.PostRaw("/items/cad-versions", new { components = part.Select(a => new { itemId = a.ItemId, fileHash = a.Hash }) });
            if (status != HttpStatusCode.OK || reply is not JsonArray rows || rows.Count != part.Length) return;   // a server that cannot tell
            foreach (var one in part.Zip(rows).GroupBy(x => (x.First.Name, x.First.ItemId)))
            {
                if (one.Any(x => x.Second?["local"]?.ToString() == "current")) continue;
                if (one.FirstOrDefault(x => x.Second?["local"]?.ToString() == "older").Second is not { } row) continue;
                var current = row["current"];
                var when = DateTime.TryParse(current?["uploadedAt"]?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
                    ? at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "?";
                old.Add($"{one.Key.Name} ({current?["uploadedBy"] ?? "?"}, {when}, revision {current?["revisionLabel"] ?? "?"})");
            }
        }
        if (old.Count > 0)
            throw new CompanionException($"nothing was sent: EasyPDM has a newer version than this design of {string.Join(", ", old)}. Download it first; a changed file is kept beside it. With Candidate on, yours goes beside the newer one");
    }

    // One linked design: its item from its own EasyPDM link (a downloaded design carries one),
    // from the link file of an earlier upload of it on its own, from this computer's record of
    // components uploaded before, or else chosen in the browser as a component. A released item
    // is used as it is, not uploaded again (as the macros leave released components alone).
    async Task<Linked> UploadComponent(string file, string work, HashSet<string> chain, string outbox)
    {
        var (_, _, metadata) = await Inspected(file);
        var link = metadata?["metadata"]?["io.github.pawelcel.easypdm"];
        var props = metadata?["properties"];
        var itemId = ComponentItem(file, link, outbox);

        if (_forCandidate)
        {
            if (itemId is null) throw NotInEasyPdm(Path.GetFileName(file));
            var known = await ItemAsync(itemId);
            var knownRecord = known["recordName"]?.ToString() ?? $"{known["itemNumber"]}({known["name"]})";
            var knownRevision = known["revisionLabel"]?.ToString() ?? "A";
            var named = Path.Combine(work, CadName(known, knownRecord, $"{Sanitize(knownRecord)}.{knownRevision}"));
            File.Copy(file, named, overwrite: true);
            return new Linked(itemId, knownRecord, knownRevision, named);
        }

        var (toUpload, bom, _) = await PrepareAssembly(file, work, chain, outbox);
        await StopIfCancelled();
        await progress.Mark(file, "active");

        var existing = itemId is not null;
        var exportStep = true;
        var material = await MaterialOf(file, props, assembly: bom.Count > 0);
        if (itemId is null)
        {
            var name = props?["description"]?.ToString() is { Length: > 0 } d ? d
                : props?["part_number"]?.ToString() is { Length: > 0 } pn ? pn : Path.GetFileNameWithoutExtension(file);
            var ticket = await ChooseInBrowser(name, component: true, itemType: bom.Count > 0 ? "assembly" : "part", material: material);
            itemId = ticket["itemId"]!.ToString();
            existing = ticket["existing"]?.GetValue<bool>() ?? false;
            exportStep = ticket["exportStep"]?.GetValue<bool?>() ?? true;
        }
        var item = await ItemAsync(itemId!);
        var record = item["recordName"]?.ToString() ?? $"{item["itemNumber"]}({item["name"]})";
        var revision = item["revisionLabel"]?.ToString() ?? "A";
        var baseName = $"{Sanitize(record)}.{revision}";
        var cadName = CadName(item, record, baseName);
        var copy = Path.Combine(work, cadName);
        File.Copy(toUpload, copy, overwrite: true);

        if (existing && (item["isLocked"]?.GetValue<bool>() ?? false))
        {
            Console.WriteLine($"  {record} is {item["status"]}: used as it is");
            if (link?["revision"]?.ToString() == revision) _currentHere.Add(itemId!);
            await progress.Mark(file, "skipped");
        }
        else
        {
            Console.WriteLine($"  component {record}");
            var drawings = await FillDrawings(itemId!, copy);
            await api.Upload(FilesOf(itemId!), copy, cadName, new Dictionary<string, string> { ["role"] = "cad" });
            LastExchanged.Set(itemId!, KnownFiles.Hash(copy));
            DesignVersions.Set(DesignVersions.Key(link, file), KnownFiles.Hash(copy));
            var step = Path.Combine(work, baseName + ".step");
            if (exportStep && await cli.ExportStep(copy, step))
                await api.Upload(FilesOf(itemId!), step, baseName + ".step", new Dictionary<string, string> { ["role"] = "step" });
            await UploadDrawingPdf(itemId!, copy, drawings, Path.Combine(work, baseName + ".pdf"));
            await SetMaterial(itemId!, material);
            await UploadPreviewAndMass(itemId!, copy, baseName, Path.Combine(work, baseName + ".png"));
            await SetBom(itemId!, bom);
            _currentHere.Add(itemId!);
        }
        LinkStore.Set(file, itemId!);
        await progress.Mark(file, "done");
        return new Linked(itemId!, record, revision, copy);
    }

    // The assembly's BOM positions with SolidCraft's quantities. Positions in EasyPDM that the
    // design no longer has are only reported: the macros ask before removing them, and there is
    // nobody to ask here, so removing stays a decision made in the browser.
    async Task<string> SetBom(string parentId, Dictionary<string, decimal> bom)
    {
        if (bom.Count == 0) return "";
        try
        {
            foreach (var (childId, quantity) in bom)
                await api.Send(HttpMethod.Post, $"/items/{parentId}/children", new { childId, quantity });
        }
        catch (CompanionException e)
        {
            return $"; BOM not updated: {e.Message}";
        }
        var current = (await api.Get($"/items/{parentId}/children"))?.AsArray() ?? [];
        var stale = current.Select(c => c?["item"] ?? c).Where(c => c?["id"]?.ToString() is { } id && !bom.ContainsKey(id))
            .Select(c => c?["recordName"]?.ToString() ?? c?["name"]?.ToString()).ToList();
        return stale.Count == 0 ? ""
            : $"; still in its EasyPDM BOM but no longer in the design: {string.Join(", ", stale)} (remove them in the browser if they should go)";
    }

    // Download: the item is picked in the browser (as the FreeCAD Download macro does, mode
    // "download"), its current revision's .sc goes into the download folder (Downloads) with the item link written into it,
    // and the running SolidCraft opens it.
    async Task<JsonObject> Login(JsonNode request)
    {
        var server = request["server"]?.ToString() is { Length: > 0 } s ? s.Trim()
            : Config.Load().Server ?? throw new CompanionException("give the EasyPDM server address");
        var message = await Commands.DeviceLogin(server, openBrowser);
        return new JsonObject { ["ok"] = true, ["message"] = message };
    }

    // The item a design says it belongs to. A design uploaded to one server and then used with
    // another, or whose item was deleted, names an item this server does not have; a bare
    // "404" left the person guessing.
    async Task<JsonNode> ItemAsync(string itemId)
    {
        var (status, item) = await api.GetRaw($"/items/{Uri.EscapeDataString(itemId)}");
        if (status == HttpStatusCode.OK && item is not null) return item;
        if (status == HttpStatusCode.NotFound)
            throw new CompanionException($"this design belongs to an item that is not on {api.Base[..^"/api".Length]}: it was deleted there, or the design was uploaded to another server");
        // Anything else as the other calls report it (a login that has expired, say).
        return await api.Get($"/items/{Uri.EscapeDataString(itemId)}") ?? throw new CompanionException("item not found");
    }

    // "Report a problem": the design's item in the browser with EasyPDM's report form on it, signed
    // in through the one-time login bridge as the uploads are. A server without the form (before
    // the release after 26.12.17) shows just the item.
    async Task<JsonObject> ReportProblem(string outbox, JsonNode request)
    {
        var (itemId, item) = await RequestItem(outbox, request);
        var login = await api.Send(HttpMethod.Post, "/auth/browser-bridge-ticket", new { });
        var redirect = Uri.EscapeDataString($"/?item={Uri.EscapeDataString(itemId)}&report=1");
        var url = $"{api.Base}/auth/browser-login?ticket={Uri.EscapeDataString(login!["ticket"]!.ToString())}&redirect={redirect}";
        if (openBrowser) Browser.Open(url);
        else Console.WriteLine($"  open in the browser: {url}");
        return new JsonObject
        {
            ["ok"] = true, ["itemId"] = itemId,
            ["message"] = $"{item["recordName"]?.ToString() ?? "the item"} is open in the browser: say what is wrong there",
        };
    }

    // The item of the design a request was made from. Uploaded once and not since, the design knows only
    // its own id, and the upload left the item beside it.
    async Task<(string Id, JsonNode Item)> RequestItem(string outbox, JsonNode request)
    {
        api = apiFactory();
        var link = request["easypdm"];
        var itemId = link?["itemId"]?.ToString() ?? LinkedItem(outbox, link?["designId"]?.ToString())
            ?? throw new CompanionException("this design is not in EasyPDM yet: upload it first");
        return (itemId, await ItemAsync(itemId));
    }

    // One command both ways, as in the FreeCAD and SolidWorks add-ons: it locks a free item for this
    // person and releases their own lock. Somebody else's lock is left alone, also for an administrator,
    // who can take it over in the browser.
    async Task<JsonObject> ToggleLock(string outbox, JsonNode request)
    {
        var (itemId, item) = await RequestItem(outbox, request);
        var name = item["recordName"]?.ToString() ?? "the item";
        if (item["status"]?.ToString() is "wydany" or "anulowana")
            throw new CompanionException($"{name} is released or cancelled and cannot be locked");
        var locked = item["ownerLocked"]?.GetValue<bool>() ?? false;
        if (locked && item["ownerId"]?.ToString() != (await api.Get("/auth/me"))?["id"]?.ToString())
            throw new CompanionException($"{name} is locked by {item["ownerDisplayName"]?.ToString() ?? "somebody else"}");
        await api.Send(HttpMethod.Post, $"/items/{itemId}/{(locked ? "release" : "lock")}", new { });
        return new JsonObject { ["ok"] = true, ["itemId"] = itemId, ["locked"] = !locked, ["message"] = locked ? $"lock released: {name}" : $"locked for you: {name}" };
    }

    static async Task<JsonObject> Logout()
    {
        await Commands.Logout();
        return new JsonObject { ["ok"] = true, ["message"] = "logged out" };
    }

    public async Task<JsonObject> Download()
    {
        api = apiFactory();
        // Before the browser, so a folder that has gone is said before an item is picked for nothing.
        var folder = Downloads.Folder();
        // No transfer panel until the item is chosen, so nothing of this run to cancel yet; the
        // previous run's panel must not answer for it.
        progress = Progress.None;
        var picked = await ChooseInBrowser("", mode: "download");
        var itemId = picked["itemId"]!.ToString();
        Directory.CreateDirectory(folder);
        cli.ScriptDir = Path.Combine(Path.GetDirectoryName(Outbox.DefaultPath())!, "outbox", "work", "download-" + Guid.NewGuid().ToString("N"));
        progress = new Progress(api);
        try
        {
            // The item and everything under it, keyed by item id: the server lays the list out as
            // the BOM tree itself when the keys are ids (TransferProgressEndpoints).
            var entries = new List<(string, string)>();
            await ScanItems(itemId, entries, new HashSet<string>(StringComparer.Ordinal));
            await progress.Start("download", entries);
            var downloaded = new Dictionary<string, string>();
            _kept.Clear();
            var (target, record, revision) = await DownloadItem(itemId, folder, downloaded)
                ?? throw new CompanionException("the item has no SolidCraft design (.sc) to download");
            await DownloadItem(itemId, folder, downloaded, drawing: true);
            var openError = await SolidCraftApp.Open(target);
            var parts = downloaded.Count > 1 ? $" with {downloaded.Count - 1} linked design(s)" : "";
            var kept = _kept.Count > 0 ? "; changed here since the last download, kept beside as " + string.Join(", ", _kept) : "";
            return new JsonObject
            {
                ["ok"] = true, ["itemId"] = itemId, ["recordName"] = record, ["revision"] = revision, ["path"] = target,
                ["message"] = openError is null ? $"opened {Path.GetFileName(target)}{parts} in SolidCraft{kept}" : $"saved {target}{parts}; {openError}{kept}",
            };
        }
        catch (Exception e) when (e is not CancelledInBrowser)
        {
            await progress.FailCurrent();
            throw;
        }
        finally
        {
            await progress.Finish();
            try { if (Directory.Exists(cli.ScriptDir)) Directory.Delete(cli.ScriptDir, recursive: true); } catch { }
        }
    }

    // The designs of this download that were worked on since the last one, under their new names.
    readonly List<string> _kept = [];

    // Puts the server's design at `target`. A design there that is not as the last download left
    // it holds somebody's work, uploaded or not, and is kept beside under a name that says so.
    async Task FetchDesign(string attachmentId, string target)
    {
        var fresh = target + ".download";
        try
        {
            await api.DownloadTo($"/attachments/{attachmentId}/file", fresh);
            if (File.Exists(target) && KnownFiles.ChangedSince(target))
            {
                var mine = $"{Path.GetFileNameWithoutExtension(target)} (mine {DateTime.Now:yyyy-MM-dd HH.mm.ss}).sc";
                File.Move(target, Path.Combine(Path.GetDirectoryName(target)!, mine));
                _kept.Add(mine);
            }
            File.Move(fresh, target, overwrite: true);
        }
        finally { File.Delete(fresh); }
    }

    async Task ScanItems(string itemId, List<(string, string)> entries, HashSet<string> seen)
    {
        if (!seen.Add(itemId)) return;
        var item = await api.Get($"/items/{itemId}");
        entries.Add((itemId, item?["recordName"]?.ToString() ?? itemId));
        if (item is null) return;
        foreach (var childId in await ChildIds(item))
            await ScanItems(childId, entries, seen);
    }

    // The item's current .sc into `folder`, then the designs it links to beside it (its BOM
    // children that have one), relinked to those files where the link names an older revision.
    // Everything lands flat in one folder, like the FreeCAD Download macro does.
    // `drawing`: the drawing sent for a part or an assembly as a design of its own, which shows the item.
    async Task<(string Path, string Record, string Revision)?> DownloadItem(string itemId, string folder, Dictionary<string, string> downloaded, bool drawing = false)
    {
        var key = drawing ? itemId + DrawingSuffix : itemId;
        if (downloaded.TryGetValue(key, out var already)) return (already, "", "");
        var item = await ItemAsync(itemId!);
        if (drawing && IsDrawing(item)) return null;  // its own file, fetched already
        var atts = (await api.Get($"/items/{itemId}/attachments"))?.AsArray() ?? [];
        var files = atts.Where(a => (a?["fileName"]?.ToString() ?? "").EndsWith(".sc", StringComparison.OrdinalIgnoreCase)).ToList();
        // The item's CAD file; an ordinary attachment only when it has none (files from before roles).
        var designs = files.Where(a => a?["role"]?.ToString() == "cad").ToList();
        if (designs.Count == 0) designs = files.Where(a => a?["role"] is null).ToList();
        if (IsDrawing(item)) designs = await Drawings(itemId);
        if (drawing) designs = (await Drawings(itemId)).Where(a => a!["revisionNumber"]?.GetValue<int?>() == item["revisionNumber"]?.GetValue<int>()).ToList();
        if (drawing && designs.Count == 0) return null;
        if (designs.Count == 0)
        {
            await progress.Mark(itemId, "skipped");  // no SolidCraft design to fetch
            return null;
        }
        await StopIfCancelled();
        await progress.Mark(itemId, "active");
        var rev = item["revisionNumber"]?.GetValue<int>();
        // Oldest first, so the last one is the current file, as the server sees it.
        var current = designs.LastOrDefault(a => a?["revisionNumber"]?.GetValue<int?>() == rev) ?? designs.Last();
        var target = Path.Combine(folder, Path.GetFileName(current!["fileName"]!.ToString()));
        var keptBefore = _kept.Count;
        await FetchDesign(current["id"]!.ToString(), target);
        var fetched = KnownFiles.Hash(target);
        // With a copy of somebody's work kept beside it, it is not known which of the two goes on.
        if (!drawing) LastExchanged.Set(itemId, _kept.Count == keptBefore ? KnownFiles.Hash(target) : null);
        downloaded[key] = target;
        var record = item["recordName"]?.ToString() ?? "";
        var revision = item["revisionLabel"]?.ToString() ?? "A";

        var byRecord = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var childId in drawing ? [itemId] : await ChildIds(item))
        {
            if (await DownloadItem(childId, folder, downloaded) is { } got && (await ItemAsync(childId))["recordName"]?.ToString() is { } childRecord)
                byRecord[Sanitize(childRecord)] = got.Path;
        }
        if (byRecord.Count > 0)
        {
            var (links, _, _) = await cli.Inspect(target);
            var relink = new Dictionary<int, string>();
            foreach (var l in links)
            {
                var name = Path.GetFileName(l?["path"]?.ToString() ?? "");
                var match = byRecord.FirstOrDefault(kv => name.StartsWith(kv.Key + ".", StringComparison.Ordinal));
                if (match.Value is not null && !string.Equals(l?["file"]?.ToString(), match.Value, StringComparison.Ordinal))
                    relink[l!["component"]!.GetValue<int>()] = match.Value;
            }
            await cli.Relink(target, relink);
        }
        await cli.SetLink(target, new JsonObject
        {
            ["designId"] = "i" + itemId, ["itemId"] = itemId, ["recordName"] = record, ["revision"] = revision, ["base"] = fetched,
        });
        // As the other add-ons refresh their sheets on download: an approval given since the
        // upload reaches the drawing the next time it is opened.
        await FillDrawings(itemId, target);
        KnownFiles.Remember(target);
        await progress.Mark(itemId, "done");
        return (target, record, revision);
    }

    // The same two-step dance as the macros' submit_via_browser: offer the form to a tab this run
    // already opened, otherwise open one through the one-time login bridge, then wait for the
    // browser to create the item or attach the upload to an existing one.
    async Task<JsonNode> ChooseInBrowser(string name, string mode = "create", bool component = false, string? itemType = null, string? material = null, int? suggested = null)
    {
        var ticket = Guid.NewGuid().ToString();
        var taken = false;
        if (_tabOpened)
        {
            await api.Send(HttpMethod.Put, "/cad-requests", new { runId = _runId, ticket, mode, name, component, itemType = mode == "download" ? "drawing" : itemType, material, suggestedItemNumber = suggested });
            for (var i = 0; i < 15 && !taken; i++)
            {
                await Task.Delay(400);
                var (_, probe) = await api.GetRaw($"/cad-requests/taken?ticket={Uri.EscapeDataString(ticket)}");
                taken = probe?["taken"]?.GetValue<int>() == 1;
            }
            if (!taken)
                try { await api.Send(HttpMethod.Delete, $"/cad-requests?ticket={Uri.EscapeDataString(ticket)}", null); } catch { }
            else if (openBrowser)
                Browser.Raise();  // nothing new opens: show the tab that took the request
        }
        if (!taken)
        {
            var deepLink = mode == "download"
                ? $"/?ticket={Uri.EscapeDataString(ticket)}&mode=download&itemType=drawing&runId={_runId}"
                : $"/?ticket={Uri.EscapeDataString(ticket)}&name={Uri.EscapeDataString(name)}&runId={_runId}" + (component ? "&component=1" : "")
                  + (itemType is null ? "" : $"&itemType={itemType}")
                  + (suggested is null ? "" : $"&suggestedItemNumber={suggested}")
                  + (material is null ? "" : $"&material={Uri.EscapeDataString(material)}");
            var login = await api.Send(HttpMethod.Post, "/auth/browser-bridge-ticket", new { });
            var url = $"{api.Base}/auth/browser-login?ticket={Uri.EscapeDataString(login!["ticket"]!.ToString())}&redirect={Uri.EscapeDataString(deepLink)}";
            if (openBrowser)
            {
                Browser.Open(url);
                // A browser already running takes the tab without raising its window. The window
                // is found by the page's title, which the tab has only once the login bridge has
                // redirected and the app has loaded -- 2.5 s was not always enough in practice --
                // so try a few times; a raise of a window already in front does nothing.
                foreach (var wait in new[] { 1500, 2000, 3000, 4000 })
                {
                    await Task.Delay(wait);
                    Browser.Raise();
                }
            }
            else Console.WriteLine($"  open in the browser: {url}");
            _tabOpened = true;
        }
        Console.WriteLine("  waiting for the item to be chosen in the browser…");
        var deadline = DateTime.UtcNow.AddMinutes(10);
        while (DateTime.UtcNow < deadline)
        {
            var (code, data) = await api.GetRaw($"/create-tickets/{ticket}");
            if (code == HttpStatusCode.OK && data?["itemId"] is not null) return data;
            await StopIfCancelled();
            await Task.Delay(1000);
        }
        throw new CompanionException("nobody chose the item in the browser within 10 minutes");
    }


    static string Sanitize(string name)
    {
        var cleaned = Regex.Replace(name, @"[\\/:*?""<>|]+", "_").Trim();
        return cleaned.Length > 0 ? cleaned : "unnamed";
    }

    // As the macros write it: kg with a dot, four decimals, three significant digits for tiny parts.
    static string MassText(double kg)
    {
        var text = kg.ToString("F4", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
        if (text is "" or "0")
            text = decimal.Parse(kg.ToString("G3", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture)
                .ToString(CultureInfo.InvariantCulture);
        return text;
    }
}

// One-time set-up on a CAD workstation.
static class Setup
{
    // The SolidCraft plugin with this computer's outbox written into its upload form. SolidCraft's
    // file commands take absolute paths inside the granted folder only (a relative one is refused),
    // and a plugin cannot learn its grant's path, so the path goes into the package: as the only
    // value of the form's outbox field, which SolidCraft draws as a fixed choice -- nothing to type
    // and nothing to get wrong.
    public static async Task<int> SolidCraftPlugin(Options o)
    {
        var source = o["plugin"] ?? Path.Combine(AppContext.BaseDirectory, "easypdm-solidcraft-plugin.zip");
        if (!File.Exists(source))
            throw new CompanionException($"{source} not found: give the plugin package with --plugin");
        var outbox = o["outbox"] ?? Outbox.DefaultPath();
        Directory.CreateDirectory(outbox);
        var target = Path.Combine(Path.GetDirectoryName(outbox)!, "easypdm-solidcraft.zip");

        using (var input = System.IO.Compression.ZipFile.OpenRead(source))
        using (var output = System.IO.Compression.ZipFile.Open(target + ".part", System.IO.Compression.ZipArchiveMode.Create))
        {
            foreach (var entry in input.Entries)
            {
                var copy = output.CreateEntry(entry.FullName, System.IO.Compression.CompressionLevel.Optimal);
                await using var to = copy.Open();
                await using var from = entry.Open();
                if (Path.GetFileName(entry.FullName) != "plugin.json")
                {
                    await from.CopyToAsync(to);
                    continue;
                }
                var manifest = JsonNode.Parse(from)!;
                foreach (var e in manifest["runtime"]!["entries"]!.AsArray())
                    if (e?["input_schema"]?["properties"]?["outbox_path"] is JsonObject field)
                    {
                        field["enum"] = new JsonArray(outbox);
                        field["default"] = outbox;
                    }
                await to.WriteAsync(Encoding.UTF8.GetBytes(manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
            }
        }
        File.Move(target + ".part", target, overwrite: true);
        Console.WriteLine($"""
            SolidCraft plugin ready: {target}

            In SolidCraft: Preferences > Plugins > Install plugin…, pick that file and allow:
              - the "file" command group;
              - the "outbox" folder: {outbox} (read and write).
            Then File > EasyPDM: Log in, and keep `easypdm-companion watch` running
            (`easypdm-companion autostart` starts it when you log in).
            """);
        return 0;
    }

    // Starts the tray icon at login: a desktop entry in ~/.config/autostart on Linux, the user's Run
    // key on Windows. --off removes it. (Before the icon it started `watch --background`.)
    public static bool AutostartOn
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return File.Exists(AutostartFile);
            using var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            return run?.GetValue("EasyPDM companion") is not null;
        }
    }

    static string AutostartFile => Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x
        ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "autostart", "easypdm-companion.desktop");

    public static int Autostart(Options o)
    {
        var exe = Environment.ProcessPath ?? throw new CompanionException("cannot tell where this program is");
        var dll = Path.Combine(AppContext.BaseDirectory, "easypdm-companion.dll");
        var command = Path.GetFileNameWithoutExtension(exe) is "dotnet" ? $"\"{exe}\" \"{dll}\" tray" : $"\"{exe}\" tray";
        if (OperatingSystem.IsWindows())
        {
            // The per-user Run key starts the program directly, without a .cmd window; in the
            // background it then lets go of its own console (Background.Start).
            using var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if (o.Values.ContainsKey("off"))
            {
                run.DeleteValue("EasyPDM companion", false);
                Console.WriteLine("Autostart removed.");
            }
            else
            {
                run.SetValue("EasyPDM companion", command);
                Console.WriteLine("The EasyPDM companion's tray icon starts when you log in.");
            }
            return 0;
        }
        var file = AutostartFile;
        var content = $"[Desktop Entry]\nType=Application\nName=EasyPDM companion\nComment=Uploads and downloads for CAD programs\nExec={command}\nTerminal=false\nX-GNOME-Autostart-enabled=true\n";
        if (o.Values.ContainsKey("off"))
        {
            if (File.Exists(file)) File.Delete(file);
            Console.WriteLine($"Autostart removed ({file}).");
            return 0;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        Console.WriteLine($"The EasyPDM companion's tray icon starts when you log in ({file}).");
        return 0;
    }
}

// `watch --background`: what autostart runs. No console to look at, so output goes to a log
// file and each outcome to a desktop notification.
static class Background
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool FreeConsole();

    public static string LogPath => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyPDM", "companion.log")
        : Path.Combine(Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } x
            ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state"), "EasyPDM", "companion.log");

    public static void Start()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        // A fresh log each start, so it never grows without bound.
        var log = new StreamWriter(new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        var stamped = TextWriter.Synchronized(new StampedWriter(log));
        Console.SetOut(stamped);
        Console.SetError(stamped);
        if (OperatingSystem.IsWindows()) FreeConsole();
    }

    public static void Notify(bool ok, string message)
    {
        var title = ok ? "EasyPDM" : "EasyPDM: not done";
        try
        {
            if (OperatingSystem.IsWindows())
            {
                // A balloon from a short-lived tray icon: needs nothing beyond Windows itself.
                var script = "Add-Type -AssemblyName System.Windows.Forms; $n = New-Object System.Windows.Forms.NotifyIcon; "
                    + "$n.Icon = [System.Drawing.SystemIcons]::Information; $n.Visible = $true; "
                    + $"$n.ShowBalloonTip(8000, '{title.Replace("'", "''")}', '{message.Replace("'", "''")}', "
                    + (ok ? "'Info'" : "'Warning'") + "); Start-Sleep -Seconds 9; $n.Dispose()";
                var psi = new ProcessStartInfo("powershell", "-NoProfile -WindowStyle Hidden -Command -") { RedirectStandardInput = true, CreateNoWindow = true };
                using var p = Process.Start(psi);
                p?.StandardInput.Write(script);
                p?.StandardInput.Close();
            }
            else
            {
                var psi = new ProcessStartInfo("notify-send") { UseShellExecute = false };
                psi.ArgumentList.Add("--app-name=EasyPDM");
                if (!ok) psi.ArgumentList.Add("--urgency=critical");
                psi.ArgumentList.Add(title);
                psi.ArgumentList.Add(message);
                Process.Start(psi);
            }
        }
        catch { /* no notifier on this desktop: the log still has it */ }
    }

    sealed class StampedWriter(TextWriter inner) : TextWriter
    {
        public override Encoding Encoding => inner.Encoding;
        public override void Write(char value) => inner.Write(value);
        public override void WriteLine(string? value) => inner.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {value}");
    }
}

// This computer's record of which EasyPDM item each linked design file was uploaded as, for
// components first uploaded as part of an assembly: writing the link into a component's own file
// could clash with SolidCraft having that file open, so the record stays here, beside the outbox.
static class LinkStore
{
    static string FilePath => Path.Combine(Path.GetDirectoryName(Outbox.DefaultPath())!, "linked-designs.json");

    static Dictionary<string, string> Load()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public static string? Get(string file) => Load().GetValueOrDefault(Path.GetFullPath(file));

    public static void Set(string file, string itemId)
    {
        var map = Load();
        map[Path.GetFullPath(file)] = itemId;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }));
    }
}
