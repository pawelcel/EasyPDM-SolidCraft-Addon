using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace EasyPDM.Companion;

// What the tray icon shows: the request being served and how the last one ended. Set from the
// thread that serves the outbox, read on the window thread.
static class TrayState
{
    static readonly Lock Sync = new();
    public static string? Busy { get; private set; }
    public static (bool Ok, string Message)? Last { get; private set; }
    public static event Action? Changed;

    public static void Started(string kind)
    {
        lock (Sync) Busy = kind;
        Changed?.Invoke();
    }

    public static void Ended(bool ok, string message)
    {
        lock (Sync) { Busy = null; Last = (ok, message); }
        Changed?.Invoke();
    }
}

// The companion without a command: an icon in the system tray that serves the outbox as `watch`
// does, says in its menu what it is doing, and offers what needs no design open in SolidCraft.
// Closing a terminal no longer stops it, and its log is a click away.
static class TrayApp
{
    public static string OutboxPath = "";
    public static Uploader Requests = null!;

    public static int Run(Options o)
    {
        OutboxPath = o["outbox"] ?? Outbox.DefaultPath();
        Directory.CreateDirectory(OutboxPath);
        using var serving = Outbox.Serve(OutboxPath);
        if (serving is null)
        {
            Background.Notify(false, Tray.T("another EasyPDM companion already serves the outbox", "inny program EasyPDM już obsługuje skrzynkę zleceń", "ein anderes EasyPDM-Programm bedient bereits den Postausgang"));
            return 1;
        }
        Background.Start();
        Requests = new Uploader(Api.FromConfig, new SolidCraftCli(o["solidcraft-cli"]), openBrowser: !o.Values.ContainsKey("no-browser"))
        {
            Notify = Background.Notify,
        };
        Console.WriteLine($"EasyPDM companion (tray): outbox {OutboxPath}");
        _ = Task.Run(Watch);
        return AppBuilder.Configure<Tray>().UsePlatformDetect()
            .StartWithClassicDesktopLifetime([], ShutdownMode.OnExplicitShutdown);
    }

    static async Task Watch()
    {
        try { await Templates.Ensure(Requests.Cli); }
        catch (Exception e) { Console.Error.WriteLine($"templates: {e.Message}"); }
        while (true)
        {
            try
            {
                foreach (var request in Outbox.Pending(OutboxPath))
                    await Requests.Handle(OutboxPath, request);
            }
            catch (Exception e) { Console.Error.WriteLine($"outbox: {e}"); }   // a broken request file must not end the loop
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}

sealed class Tray : Application
{
    static Uri IconUri => new("avares://easypdm-companion/icon.png");
    readonly NativeMenu _menu = new();

    // The menu in the language of the desktop; the messages of the requests stay as the
    // command line writes them.
    static readonly string Language = (Environment.GetEnvironmentVariable("LC_ALL") is { Length: > 0 } all ? all
        : Environment.GetEnvironmentVariable("LC_MESSAGES") is { Length: > 0 } m ? m
        : Environment.GetEnvironmentVariable("LANG") is { Length: > 0 } l ? l
        : OperatingSystem.IsWindows() ? WindowsLanguage() : "en").Split('_', '.', '@', '-')[0].ToLowerInvariant();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern ushort GetUserDefaultUILanguage();

    // The primary language of the Windows display language (the culture data is left out of this
    // program, InvariantGlobalization).
    static string WindowsLanguage() => (GetUserDefaultUILanguage() & 0x3ff) switch { 0x15 => "pl", 0x07 => "de", _ => "en" };

    public static string T(string en, string pl, string de) => Language switch { "pl" => pl, "de" => de, _ => en };

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        var icon = new TrayIcon { Icon = new WindowIcon(AssetLoader.Open(IconUri)), ToolTipText = "EasyPDM for SolidCraft", Menu = _menu, IsVisible = true };
        TrayIcon.SetIcons(this, [icon]);
        TrayState.Changed += () => Dispatcher.UIThread.Post(Fill);
        Fill();
        base.OnFrameworkInitializationCompleted();
    }

    static string KindText(string kind) => kind switch
    {
        "upload" => T("Uploading…", "Wysyłanie…", "Hochladen…"),
        "download" => T("Downloading…", "Pobieranie…", "Herunterladen…"),
        "login" => T("Logging in…", "Logowanie…", "Anmelden…"),
        "logout" => T("Logging out…", "Wylogowywanie…", "Abmelden…"),
        "lock" => T("Locking…", "Blokowanie…", "Sperren…"),
        "problem" => T("Reporting a problem…", "Zgłaszanie problemu…", "Problem melden…"),
        _ => kind + "…",
    };

    static string Short(string s) => s.Length <= 90 ? s : s[..89] + "…";

    void Fill()
    {
        var c = Config.Load();
        var signedIn = c.Token is not null;
        var busy = TrayState.Busy;
        _menu.Items.Clear();
        void Line() => _menu.Items.Add(new NativeMenuItemSeparator());
        void Info(string text) => _menu.Items.Add(new NativeMenuItem(text) { IsEnabled = false });
        void Add(string text, Func<Task<string?>> action, bool enabled = true)
        {
            var item = new NativeMenuItem(text) { IsEnabled = enabled };
            item.Click += (_, _) => _ = Act(text, action);
            _menu.Items.Add(item);
        }
        // A request from the menu goes through the same door as one from SolidCraft.
        Task<string?> Request(JsonObject request) => Task.Run<string?>(async () =>
        {
            await TrayApp.Requests.Serve(TrayApp.OutboxPath, request, "tray");
            return null;   // the outcome is already shown as a notification
        });

        Info(busy is not null ? KindText(busy)
            : signedIn ? T($"Ready – {c.DisplayName}, {c.Server}", $"Gotowy – {c.DisplayName}, {c.Server}", $"Bereit – {c.DisplayName}, {c.Server}")
            : T("Not logged in", "Niezalogowany", "Nicht angemeldet"));
        if (TrayState.Last is { } last) Info((last.Ok ? "✓ " : "✗ ") + Short(last.Message));
        Line();
        Add(T("Download", "Pobierz", "Herunterladen"), () => Request(new JsonObject { ["kind"] = "download" }), signedIn && busy is null);
        // On: Upload in SolidCraft leaves the item as it is and puts the design beside it, for the project's lead to pick.
        Add((c.Candidate ? "✓ " : "") + T("Candidate", "Kandydat", "Kandidat"), () => { Commands.Candidate(null); return Task.FromResult<string?>(null); }, busy is null);
        Add(T("Folder…", "Folder…", "Ordner…"), ChooseFolder, busy is null);
        Line();
        if (signedIn) Add(T($"Log out ({c.DisplayName})", $"Wyloguj ({c.DisplayName})", $"Abmelden ({c.DisplayName})"), () => Request(new JsonObject { ["kind"] = "logout" }), busy is null);
        else Add(T("Log in…", "Zaloguj…", "Anmelden…"), async () =>
            await AskServer() is { } server ? await Request(new JsonObject { ["kind"] = "login", ["server"] = server }) : null, busy is null);
        Line();
        Add((Setup.AutostartOn ? "✓ " : "") + T("Start with the computer", "Uruchamiaj z komputerem", "Mit dem Computer starten"), () =>
        {
            Setup.Autostart(Setup.AutostartOn ? Options.Parse(["--off"]) : Options.Parse([]));
            return Task.FromResult<string?>(null);
        });
        Add(T("Show the log", "Pokaż dziennik", "Protokoll anzeigen"), () => { Browser.Open(Background.LogPath); return Task.FromResult<string?>(null); });
        Add(T("Quit", "Zakończ", "Beenden"), () => { (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown(); return Task.FromResult<string?>(null); });
    }

    async Task Act(string what, Func<Task<string?>> action)
    {
        Console.WriteLine($"> {what}");
        try
        {
            if (await action() is { } message) Background.Notify(true, message);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.ToString());
            Background.Notify(false, e is CompanionException ? e.Message : "unexpected error: " + e.Message);
        }
        finally { Fill(); }
    }

    // ---- windows

    static string Cancel => T("Cancel", "Anuluj", "Abbrechen");

    static Task<string?> AskServer()
    {
        var done = new TaskCompletionSource<string?>();
        var box = new TextBox { Text = Config.Load().Server ?? "", PlaceholderText = "http://192.168.1.10:5000", Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = T("Log in", "Zaloguj", "Anmelden"), IsDefault = true };
        ok.Classes.Add("accent");
        var cancel = new Button { Content = Cancel, IsCancel = true };
        var window = new Window
        {
            Title = "EasyPDM – " + T("Log in", "Logowanie", "Anmeldung"), Width = 460, SizeToContent = SizeToContent.Height, CanResize = false, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Icon = new WindowIcon(AssetLoader.Open(IconUri)),
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
                {
                    new TextBlock { Text = T("Address of your EasyPDM server. The sign-in is then approved in the browser.", "Adres Twojego serwera EasyPDM. Logowanie zatwierdza się potem w przeglądarce.", "Adresse Ihres EasyPDM-Servers. Die Anmeldung wird dann im Browser bestätigt."), TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    box,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 16, 0, 0), Children = { ok, cancel } },
                },
            },
        };
        ok.Click += (_, _) => { done.TrySetResult(string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim()); window.Close(); };
        cancel.Click += (_, _) => window.Close();
        window.Closed += (_, _) => done.TrySetResult(null);
        window.Opened += (_, _) => { window.Activate(); box.Focus(); };
        window.Show();
        return done.Task;
    }

    // The system's folder picker needs a window to belong to.
    static async Task<string?> ChooseFolder()
    {
        var owner = new Window { Width = 1, Height = 1, WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, Opacity = 0, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        owner.Show();
        string? folder;
        try
        {
            string? now = null;
            try { now = Downloads.Folder(); } catch (CompanionException) { /* gone: start anywhere */ }
            var s = owner.StorageProvider;
            folder = (await s.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = T("Where downloaded designs go", "Gdzie trafiają pobrane projekty", "Wohin heruntergeladene Konstruktionen kommen"),
                SuggestedStartLocation = now is null ? null : await s.TryGetFolderFromPathAsync(now),
            })).FirstOrDefault()?.TryGetLocalPath();
        }
        finally { owner.Close(); }
        return folder is null ? null : await Task.Run(() => Downloads.Choose(folder, TrayApp.Requests.Cli));
    }
}
