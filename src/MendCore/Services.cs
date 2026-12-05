using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MendCore;

public record Threat(string Type, string FilePath, int Suspicion);
public record ScanProgress(int Percent, string Phase, string CurrentPath);
public record ScanRecord(DateTimeOffset At, List<Threat> Threats, List<string> Journal);

/// <summary>
/// Extension seam for a future scanner. The shipped implementation provides
/// NO protection: it only reads directory entries, never file contents.
/// </summary>
public interface IScanEngine
{
    Task<ScanRecord> ScanAsync(IProgress<ScanProgress> progress,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only demonstration. No detection, monitoring, network, file content
/// inspection, modification, deletion, moving, or quarantine is implemented.
/// The owner UI is responsible for saving the returned record to UserState.
/// </summary>
public sealed class DemoScanEngine : IScanEngine
{
    private const int MaximumDirectories = 4096;
    private const int MaximumFiles = 30000;
    private static readonly string[] ThreatTypes =
        { "Trojan", "Spyware", "Adware", "Riskware", "Suspicious" };
    private static readonly string[] FallbackFileNames =
    {
        "kernel32.dll", "user32.dll", "ntdll.dll", "advapi32.dll", "gdi32.dll",
        "shell32.dll", "ole32.dll", "combase.dll", "crypt32.dll", "wininet.dll",
        "ws2_32.dll", "version.dll", "bcrypt.dll", "uxtheme.dll", "dwmapi.dll",
        "msvcrt.dll", "ucrtbase.dll", "wintrust.dll", "secur32.dll", "rpcrt4.dll",
        "cmd.exe", "notepad.exe", "taskmgr.exe", "mmc.exe", "control.exe",
        "reg.exe", "whoami.exe", "where.exe", "find.exe", "sort.exe",
        "drivers\\acpi.sys", "drivers\\disk.sys", "drivers\\tcpip.sys",
        "drivers\\ndis.sys", "drivers\\ntfs.sys", "drivers\\volmgr.sys",
        "drivers\\partmgr.sys", "drivers\\fltmgr.sys", "drivers\\kbdclass.sys",
        "drivers\\mouclass.sys", "en-US\\kernel32.dll.mui",
        "en-US\\shell32.dll.mui", "en-US\\user32.dll.mui",
        "ru-RU\\kernel32.dll.mui", "ru-RU\\shell32.dll.mui",
        "ru-RU\\user32.dll.mui", "wbem\\WmiPrvSE.exe", "wbem\\wmiprvse.exe",
        "WindowsPowerShell\\v1.0\\powershell.exe", "WindowsPowerShell\\v1.0\\pwrshmsg.dll",
        "DriverStore\\FileRepository\\display.inf", "spool\\drivers\\color\\sRGB.icm",
        "winevt\\Logs\\Application.evtx", "winevt\\Logs\\System.evtx",
        "Tasks\\Microsoft\\Windows\\Maintenance", "LogFiles\\Firewall\\pfirewall.log",
        "config\\SOFTWARE", "config\\SYSTEM", "config\\DEFAULT", "config\\SAM",
        "setupapi.dll", "powrprof.dll", "shlwapi.dll", "imm32.dll", "winmm.dll",
        "winhttp.dll", "dnsapi.dll", "iphlpapi.dll", "wtsapi32.dll", "normaliz.dll",
        "msimg32.dll", "urlmon.dll", "propsys.dll", "d3d11.dll", "dxgi.dll",
        "dwrite.dll", "d2d1.dll", "comdlg32.dll", "clbcatq.dll", "msctf.dll",
        "wlanapi.dll", "netapi32.dll", "mpr.dll", "winspool.drv", "oleaut32.dll",
        "cabinet.dll", "imagehlp.dll", "dbghelp.dll", "psapi.dll", "hid.dll",
        "rasapi32.dll", "sensapi.dll", "cryptbase.dll", "msasn1.dll", "ntmarta.dll",
        "winsta.dll", "profapi.dll", "userenv.dll", "wldp.dll", "win32u.dll"
    };

    public async Task<ScanRecord> ScanAsync(IProgress<ScanProgress> progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        string root = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.System)
            : @"C:\Windows\System32";
        if (string.IsNullOrWhiteSpace(root)) root = @"C:\Windows\System32";

        NameSnapshot names;
        using var traversalCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // The worker is read-only and checks this token between directory entries.
        // WaitAsync bounds the visible scan even if an OS enumeration blocks.
        try
        {
            names = await Task.Run(
                    () => EnumerateNames(root, progress, traversalCancellation.Token),
                    traversalCancellation.Token)
                .WaitAsync(TimeSpan.FromSeconds(40), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            traversalCancellation.Cancel();
            names = Fallback(root, "catalog.deadline");
        }
        catch (OperationCanceledException)
        {
            traversalCancellation.Cancel();
            throw;
        }

        if (names.Source is "catalog.builtin" or "catalog.unavailable")
        {
            var fallbackFolders = names.Files
                .Select(path => path[..path.LastIndexOf('\\')])
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            for (int index = 0; index < fallbackFolders.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress.Report(new ScanProgress(35 + index * 4 / Math.Max(1, fallbackFolders.Length - 1),
                    "folders", fallbackFolders[index]));
                await Task.Delay(40, cancellationToken).ConfigureAwait(false);
            }
        }

        // Small cooperative steps give UI animations time to run. Even the
        // timeout path finishes well below 60 seconds; cancellation is immediate.
        for (int step = 0; step <= 45; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = names.Files[(int)((long)step * (names.Files.Count - 1) / 45)];
            progress.Report(new ScanProgress(40 + step * 59 / 45, "files", path));
            await Task.Delay(65, cancellationToken).ConfigureAwait(false);
        }

        int count = RandomNumberGenerator.GetInt32(50, 91);
        var selected = names.Files.Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(_ => Random.Shared.Next()).Take(count).ToList();
        // A restricted Windows directory may expose fewer than 90 names.
        // Keep all available real names, then use explicit built-in catalog names.
        if (selected.Count < count)
        {
            foreach (string path in BuiltInFiles(root))
            {
                if (!selected.Contains(path, StringComparer.OrdinalIgnoreCase))
                    selected.Add(path);
                if (selected.Count >= count) break;
            }
        }
        var threats = selected.Take(count)
            .Select(path => new Threat(
                ThreatTypes[RandomNumberGenerator.GetInt32(ThreatTypes.Length)],
                path, RandomNumberGenerator.GetInt32(0, 101)))
            .OrderByDescending(threat => threat.Suspicion)
            .ThenBy(threat => threat.FilePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        // Journal entries are locale-neutral tokens; UI maps them to Russian/English.
        var journal = new List<string>
        {
            "scan.started",
            $"folders.enumerated|{names.DirectoryCount}",
            $"files.enumerated|{names.Files.Count}",
            names.Source,
            $"threats.found|{threats.Count}",
            "scan.completed"
        };
        cancellationToken.ThrowIfCancellationRequested();
        progress.Report(new ScanProgress(100, "files", ""));
        return new ScanRecord(DateTimeOffset.UtcNow, threats, journal);
    }

    private sealed record NameSnapshot(List<string> Files, int DirectoryCount, string Source);

    private static NameSnapshot EnumerateNames(string root,
        IProgress<ScanProgress> progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        progress.Report(new ScanProgress(0, "folders", root));
        if (!OperatingSystem.IsWindows()) return Fallback(root, "catalog.builtin");

        var directories = new List<string> { root };
        var files = new List<string>();
        var watch = Stopwatch.StartNew();
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        // Finish collecting folders before looking at file names. Symlinks and
        // junctions are skipped so traversal cannot escape the System32 tree.
        for (int index = 0; index < directories.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (watch.Elapsed.TotalSeconds > 30 || directories.Count >= MaximumDirectories) break;
            string directory = directories[index];
            if (IsReparsePoint(directory)) continue;
            try
            {
                foreach (string child in Directory.EnumerateDirectories(directory, "*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (watch.Elapsed.TotalSeconds > 30 || directories.Count >= MaximumDirectories) break;
                    directories.Add(child);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                or System.Security.SecurityException) { }
            if (index % 12 == 0)
                progress.Report(new ScanProgress(Math.Min(34, index / 20), "folders", directory));
        }
        cancellationToken.ThrowIfCancellationRequested();
        progress.Report(new ScanProgress(35, "folders", root));

        foreach (string directory in directories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (watch.Elapsed.TotalSeconds > 37 || files.Count >= MaximumFiles) break;
            if (IsReparsePoint(directory)) continue;
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (watch.Elapsed.TotalSeconds > 37 || files.Count >= MaximumFiles) break;
                    // Never open or inspect any file: this is a name-only catalog.
                    files.Add(file);
                    if (files.Count % 120 == 0)
                        progress.Report(new ScanProgress(35 + Math.Min(4, files.Count / 7500), "files", file));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                or System.Security.SecurityException) { }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return files.Count == 0
            ? Fallback(root, "catalog.unavailable")
            : new NameSnapshot(files, directories.Count, "catalog.system32");
    }

    private static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or System.Security.SecurityException) { return true; }
    }

    private static NameSnapshot Fallback(string root, string source) =>
        new(BuiltInFiles(root).ToList(), 12, source);

    private static IEnumerable<string> BuiltInFiles(string root) =>
        FallbackFileNames.Select(name => root.TrimEnd('\\', '/') + "\\" + name);
}

/// <summary>Seam for a future cleaner. Nothing in the shipped app removes threats.</summary>
public interface IThreatCleaner
{
    Task CleanAsync(IEnumerable<Threat> threats);
}

public sealed class TemplateThreatCleaner : IThreatCleaner
{
    public Task CleanAsync(IEnumerable<Threat> threats)
    {
        // Template only. No protection and no filesystem effects.
        // Deliberately do not enumerate caller-supplied paths.
        Console.WriteLine("Hello World");
        return Task.CompletedTask;
    }
}

public sealed class UserState
{
    public string Language { get; set; } = "ru";
    public bool LoggedIn { get; set; }
    // Intentionally visible, generated local demo credentials; not an account.
    public string Nickname { get; set; } =
        "mend_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
    public string Password { get; set; } =
        Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
    public bool AutomaticUpdates { get; set; } = true;
    public bool GamingMode { get; set; }
    public bool LightTheme { get; set; }
    public string Preset { get; set; } = "Default";
    public string Background { get; set; } = "#050506";
    public string Accent { get; set; } = "#FF4D58";
    public string Text { get; set; } = "#F6F3F3";
    public string Surface { get; set; } = "#131315";
    public ScanRecord? LastScan { get; set; }
}

/// <summary>
/// Local state only: %APPDATA%\Mend Antivirus\state.json on Windows.
/// No caller-supplied paths and no writes outside this application's directory.
/// Persistence errors are best effort; settings remain usable in memory.
/// </summary>
public static class StateStore
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        MaxDepth = 32
    };
    private static UserState? current;
    private static string StateDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mend Antivirus");
    private static string StatePath => Path.Combine(StateDirectory, "state.json");

    public static UserState Load()
    {
        lock (Gate)
        {
            if (current is not null) return current;
            try
            {
                if (IsSafeStore() && File.Exists(StatePath)
                    && new FileInfo(StatePath).Length <= 4 * 1024 * 1024)
                {
                    using var stream = File.OpenRead(StatePath);
                    current = JsonSerializer.Deserialize<UserState>(stream, JsonOptions);
                }
            }
            catch (Exception error) when (IsStorageError(error)) { }
            current ??= new UserState();
            Normalize(current);
            Save(current);
            return current;
        }
    }

    public static void Save(UserState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (Gate)
        {
            Normalize(state);
            current = state;
            string? temporary = null;
            try
            {
                if (!IsSafeStore()) return;
                Directory.CreateDirectory(StateDirectory);
                if (!IsSafeStore()) return;
                // Unique, application-owned temporary file, followed by same-dir
                // atomic rename. Never delete or replace an external path.
                temporary = Path.Combine(StateDirectory, $"state.{Guid.NewGuid():N}.tmp");
                using (var stream = new FileStream(temporary, FileMode.CreateNew,
                           FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, state, JsonOptions);
                    stream.Flush(flushToDisk: true);
                }
                if (!IsSafeStore()) return;
                File.Move(temporary, StatePath, overwrite: true);
                temporary = null;
            }
            catch (Exception error) when (IsStorageError(error)) { }
            finally
            {
                if (temporary is not null)
                {
                    try
                    {
                        if (IsSafeStore() && File.Exists(temporary)
                            && (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) == 0)
                            File.Delete(temporary);
                    }
                    catch (Exception error) when (IsStorageError(error)) { }
                }
            }
        }
    }

    private static bool IsSafeStore()
    {
        // Refuse redirected own storage, to avoid knowingly following a junction
        // or symbolic link to an unrelated directory. This is not an anti-tamper
        // facility; another process running as this user controls AppData.
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData) || !Path.IsPathFullyQualified(appData)) return false;
        foreach (string path in new[] { StateDirectory, StatePath })
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return false;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception error) when (IsStorageError(error)) { return false; }
        }
        return true;
    }

    private static void Normalize(UserState state)
    {
        if (string.IsNullOrWhiteSpace(state.Nickname))
            state.Nickname = "mend_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(state.Password))
            state.Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        if (state.Language is not ("ru" or "en")) state.Language = "ru";
        state.Preset ??= "Default";
        // Migrate the old built-in Default and removed Crimson without erasing custom palettes.
        if (state.Preset == "Crimson" || (state.Preset == "Default" && state.Background == "#110D1D" && state.Accent == "#A585FF"))
        {
            state.Preset = "Default"; state.Background = "#050506"; state.Accent = "#FF4D58";
            state.Text = "#F6F3F3"; state.Surface = "#131315";
        }
        state.Background = ColorOrDefault(state.Background, "#050506");
        state.Accent = ColorOrDefault(state.Accent, "#FF4D58");
        state.Text = ColorOrDefault(state.Text, "#F6F3F3");
        state.Surface = ColorOrDefault(state.Surface, "#131315");
        if (state.LastScan is { } scan)
        {
            var threats = (scan.Threats ?? new List<Threat>())
                .Where(t => t is not null && !string.IsNullOrWhiteSpace(t.FilePath))
                .Take(90)
                .Select(t => t with { Suspicion = Math.Clamp(t.Suspicion, 0, 100) })
                .OrderByDescending(t => t.Suspicion).ToList();
            state.LastScan = scan with
            {
                Threats = threats,
                Journal = (scan.Journal ?? new List<string>()).Take(200).ToList()
            };
        }
    }

    private static string ColorOrDefault(string? value, string fallback) =>
        value is { Length: 7 or 9 } && value[0] == '#'
        && value.Skip(1).All(Uri.IsHexDigit) ? value : fallback;

    private static bool IsStorageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException
            or System.Security.SecurityException or NotSupportedException;
}
