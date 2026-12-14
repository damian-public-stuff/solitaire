using System.Drawing;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SolitaireDesktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--smoke-test")
        {
            RunSmokeTest();
            return;
        }
        using var instance = new Mutex(true, "Local\\SolitaireDesktopSingleInstance", out var first);
        if (!first)
        {
            MessageBox.Show("Solitaire is already running.", "Solitaire", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }

    private static void RunSmokeTest()
    {
        var token = Guid.NewGuid().ToString("N");
        var root = Path.Combine(Path.GetTempPath(), "solitaire-smoke-" + token);
        var report = Path.Combine(Environment.CurrentDirectory, "desktop-smoke-" + token + ".json");
        Directory.CreateDirectory(root);
        ApplicationConfiguration.Initialize();
        using var form = new MainForm(root, true);
        Application.Run(form);
        form.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        string? cleanupError = null;
        // WebView2 may retain the profile lock briefly after the form closes.
        // Bound cleanup by elapsed time so slow browser shutdown can complete.
        var shutdown = System.Diagnostics.Stopwatch.StartNew();
        while (shutdown.Elapsed < TimeSpan.FromSeconds(15))
        {
            try { Directory.Delete(root, true); cleanupError = null; break; }
            catch (DirectoryNotFoundException) { cleanupError = null; break; }
            catch (IOException ex) { cleanupError = ex.Message; Thread.Sleep(200); }
            catch (UnauthorizedAccessException ex) { cleanupError = ex.Message; Thread.Sleep(200); }
        }
        var result = new { passed = form.SmokePassed && cleanupError == null, detail = form.SmokeDetail, cleanupError };
        using (var file = new FileStream(report, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            JsonSerializer.Serialize(file, result, new JsonSerializerOptions { WriteIndented = true });
        Environment.ExitCode = result.passed ? 0 : 1;
    }
}

internal sealed class MainForm : Form
{
    private const string Origin = "https://solitaire.local/";
    private readonly WebView2 view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(7, 52, 40) };
    private FormBorderStyle previousBorder;
    private FormWindowState previousState;
    private Rectangle previousBounds;
    private bool fullScreen;
    private readonly string? testRoot;
    private readonly bool smoke;
    private int smokeStage;
    private readonly System.Windows.Forms.Timer smokeTimer = new() { Interval = 30000 };
    internal bool SmokePassed { get; private set; }
    internal string SmokeDetail { get; private set; } = "Smoke test did not finish.";

    internal MainForm(string? testRoot = null, bool smoke = false)
    {
        this.testRoot = testRoot;
        this.smoke = smoke;
        Text = "Solitaire";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.FromArgb(7, 52, 40);
        ClientSize = new Size(1280, 820);
        MinimumSize = new Size(720, 520);
        StartPosition = FormStartPosition.CenterScreen;
        if (smoke)
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            ShowInTaskbar = false;
            Opacity = 0;
            smokeTimer.Tick += (_, _) => FinishSmoke(false, "Timed out waiting for WebView2 checks.");
            smokeTimer.Start();
        }
        Controls.Add(view);
        Shown += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var dataRoot = testRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Solitaire");
            Directory.CreateDirectory(dataRoot);
            var vault = new Vault(Path.Combine(dataRoot, "Solitaire.db"));
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(dataRoot, "WebView2"));
            await view.EnsureCoreWebView2Async(environment);
            var core = view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreHostObjectsAllowed = true;
            core.AddHostObjectToScript("vault", vault);
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) =>
            {
                if (e.ResourceContext == CoreWebView2WebResourceContext.Document && e.Request.Uri == Origin && e.Request.Method == "GET")
                {
                    var html = Assembly.GetExecutingAssembly().GetManifestResourceStream("Solitaire.html")
                        ?? throw new InvalidOperationException("The embedded Solitaire document is missing.");
                    e.Response = environment.CreateWebResourceResponse(html, 200, "OK", "Content-Type: text/html; charset=utf-8\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; font-src data:; connect-src 'none'; frame-src 'none'; form-action 'none'; base-uri 'none'\r\nX-Content-Type-Options: nosniff");
                }
                else
                {
                    e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
                }
            };
            core.NavigationStarting += (_, e) => { if (e.Uri != Origin) e.Cancel = true; };
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            if (smoke) core.NavigationCompleted += async (_, e) => await SmokeNavigationAsync(e);
            core.WebMessageReceived += (_, e) =>
            {
                if (e.Source != Origin || core.Source != Origin) return;
                switch (e.WebMessageAsJson)
                {
                    case "\"enter-fullscreen\"": SetFullScreen(true); break;
                    case "\"leave-fullscreen\"": SetFullScreen(false); break;
                    default: return;
                }
            };
            core.ContainsFullScreenElementChanged += (_, _) => SetFullScreen(core.ContainsFullScreenElement);
            core.Navigate(Origin);
        }
        catch (Exception ex)
        {
            if (smoke) { FinishSmoke(false, "Startup failed: " + ex); return; }
            MessageBox.Show("Solitaire could not start. Check that the Microsoft Edge WebView2 Runtime is installed and local storage is available.\n\n" + ex.Message,
                "Solitaire", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    private void SetFullScreen(bool enabled)
    {
        if (enabled != fullScreen)
        {
            fullScreen = enabled;
            if (enabled)
            {
                var display = Screen.FromControl(this);
                previousBorder = FormBorderStyle;
                previousState = WindowState;
                previousBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                Bounds = display.Bounds;
            }
            else
            {
                FormBorderStyle = previousBorder;
                Bounds = previousBounds;
                WindowState = previousState;
            }
        }
        view.CoreWebView2.PostWebMessageAsString(enabled ? "fullscreen-on" : "fullscreen-off");
    }

    private async Task SmokeNavigationAsync(CoreWebView2NavigationCompletedEventArgs e)
    {
        try
        {
            if (!e.IsSuccess) throw new InvalidOperationException("Navigation failed: " + e.WebErrorStatus);
            if (smokeStage == 0)
            {
                smokeStage = 1;
                const string first = """
                    (() => {
                      const vault = window.chrome.webview.hostObjects.sync.vault;
                      if (location.href !== 'https://solitaire.local/' || !document.querySelector('#home [data-play="klondike"]')) throw Error('HTML or navigation mismatch');
                      const initial = JSON.parse(vault.Load());
                      if (!Array.isArray(initial.events) || initial.events.length !== 0) throw Error('Database is not fresh');
                      if (!game.play({type:'draw', count:1}) || !game.restart()) throw Error('Game action failed');
                      const saved = JSON.parse(vault.Load());
                      if (typeof saved.snapshot !== 'string' || saved.events.length !== 1 || saved.events[0].result !== 'abandoned' || saved.events[0].mode !== 'klondike' || typeof saved.events[0].number !== 'string') throw Error('Game persistence failed');
                      const event = saved.events[0];
                      if (vault.Commit(saved.snapshot, JSON.stringify([event])) !== true) throw Error('Idempotent commit failed');
                      const conflict = {...event, moves:event.moves + 1};
                      const newEvent = {...event, id:event.id + '-rollback-probe'};
                      let rejected = false;
                      const changedSnapshot = JSON.parse(saved.snapshot);
                      changedSnapshot.smokeProbe = true;
                      try { vault.Commit(JSON.stringify(changedSnapshot), JSON.stringify([newEvent, conflict])); } catch (_) { rejected = true; }
                      if (!rejected) throw Error('Conflicting event was accepted');
                      const after = JSON.parse(vault.Load());
                      if (after.snapshot !== saved.snapshot || after.events.length !== 1 || JSON.stringify(after.events[0]) !== JSON.stringify(event)) throw Error('Conflict was not rolled back');
                      return 'ok';
                    })()
                    """;
                var result = await view.CoreWebView2.ExecuteScriptAsync(first);
                if (result != "\"ok\"") throw new InvalidOperationException("Initial JS checks failed: " + result);
                var originalSize = Size;
                foreach (var enter in new[] { true, false })
                {
                    await view.CoreWebView2.ExecuteScriptAsync("document.querySelector('#expand').click()");
                    for (int wait = 0; wait < 40 && fullScreen != enter; wait++) await Task.Delay(25);
                    if (fullScreen != enter || (enter && FormBorderStyle != FormBorderStyle.None) ||
                        (!enter && (FormBorderStyle == FormBorderStyle.None || Size != originalSize)))
                        throw new InvalidOperationException("Native full-screen transition failed.");
                }
                view.CoreWebView2.Reload();
            }
            else if (smokeStage == 1)
            {
                smokeStage = 2;
                const string second = """
                    (() => {
                      const saved = JSON.parse(window.chrome.webview.hostObjects.sync.vault.Load());
                      if (saved.events.length !== 1 || saved.events[0].result !== 'abandoned' || typeof saved.snapshot !== 'string') throw Error('Reloaded vault mismatch');
                      if (!game.progress('klondike') || !game.persistent) throw Error('Game did not restore');
                      return 'ok';
                    })()
                    """;
                var result = await view.CoreWebView2.ExecuteScriptAsync(second);
                if (result != "\"ok\"") throw new InvalidOperationException("Reload JS checks failed: " + result);
                FinishSmoke(true, "Navigation, native full screen, restore, game persistence, idempotency, conflict rollback, and reload passed.");
            }
        }
        catch (Exception ex) { FinishSmoke(false, ex.ToString()); }
    }

    private void FinishSmoke(bool passed, string detail)
    {
        smokeTimer.Stop();
        SmokePassed = passed;
        SmokeDetail = detail;
        Close();
    }
}
