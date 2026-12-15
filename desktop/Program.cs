using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SolitaireDesktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length != 0)
        {
            if (args.Length != 1) return 2;
            switch (args[0])
            {
                case "--smoke-test": case "--memory-test": case "--preview-test":
                case "--compatibility-test": return Test(args[0]);
                default: return 2;
            }
        }
        using var mutex = new Mutex(true, @"Local\SolitaireDesktopSingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("Solitaire is already running.", "Solitaire");
            return 0;
        }
        try
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Solitaire");
            Directory.CreateDirectory(root);
            string db = Path.Combine(root, "Solitaire.db");
            // Preserve a one-time copy on upgrade. Use SQLite's snapshot API to include committed WAL data.
            if (File.Exists(db) && !File.Exists(db + ".pre-native"))
                Backup(db, db + ".pre-native");
            using var form = new MainForm(root, false);
            Application.Run(form);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show("Solitaire couldn't open your saved games.\n\n" + ex.Message,
                "Solitaire", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static void Backup(string source, string target)
    {
        var temp = target + "." + Guid.NewGuid().ToString("N");
        using (var oldDb = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=source, Mode=SqliteOpenMode.ReadOnly, Pooling=false }.ToString()))
        using (var newDb = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=temp, Pooling=false }.ToString()))
        {
            oldDb.Open();
            newDb.Open();
            oldDb.BackupDatabase(newDb);
        }
        File.Move(temp, target);
    }

    private static int Test(string mode)
    {
        string dir = Environment.CurrentDirectory;
        var root = Path.Combine(dir, "profile-" + Guid.NewGuid().ToString("N"));
        string? error = null;
        try
        {
            Directory.CreateDirectory(root);
            if (mode == "--compatibility-test")
                Backup(Path.Combine(dir, "legacy.db"), Path.Combine(root, "Solitaire.db"));
            using var window = new MainForm(root, true);
            window.Shown += async (_, _) =>
            {
                try
                {
                    await Task.Yield();
                    if (mode == "--preview-test") window.Preview(dir);
                    else if (mode == "--compatibility-test") window.CheckCompatibility();
                    else await window.Exercise(mode == "--memory-test", dir);
                }
                catch (Exception ex) { error = ex.ToString(); }
                finally { window.Close(); }
            };
            Application.Run(window);
        }
        catch (Exception ex) { error = ex.ToString(); }
        finally { SqliteConnection.ClearAllPools(); }
        var report = new { passed=error==null, mode, error, profile=Path.GetFileName(root) };
        File.WriteAllText(Path.Combine(dir,"result.json"), JsonSerializer.Serialize(report));
        return error == null ? 0 : 1;
    }
}
