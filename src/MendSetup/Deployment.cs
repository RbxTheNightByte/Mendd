using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MendSetup;

public sealed record InstallProgress(int Percent, string FileName, double MegabytesLeft);

/// <summary>
/// Offline installation into one explicitly selected local directory. There is
/// deliberately no updater, service, autostart entry, security change or uninstaller.
/// </summary>
public static class Deployment
{
    private const string ResourceName = BundledPreparation.ResourceName;
    private const string ProductFolder = "Mend Antivirus";
    private const string ApplicationFile = "MendAntivirus.exe";
    private const string MarkerFile = ".mend-install";
    private const string MarkerText = "Mend Antivirus installer ownership v1\n";
    private const long MiB = 1024 * 1024;
    private const long FallbackBytes = 180 * MiB;
    private const long MaximumPayloadBytes = BundledPreparation.MaximumPayloadBytes;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly Lazy<long> PayloadSize = new(ReadPayloadSize);

    private const string LicenseText = """
        MEND ANTIVIRUS — LICENSE / ЛИЦЕНЗИОННОЕ СОГЛАШЕНИЕ
        Version / Версия 1.67.67

        RU: Эта версия — демонстрационный прототип интерфейса, а не антивирусная
        защита. Результаты обнаружения и оценки угроз смоделированы, не являются
        диагнозом и не подтверждают заражение каких-либо файлов. Очистка не удаляет
        файлы. Не используйте эту программу вместо настоящего защитного ПО.
        Разрешается личное использование и изменение предоставленного исходного кода.
        Программа предоставляется «как есть», без гарантий защиты, пригодности или
        отсутствия ошибок, в пределах, разрешённых применимым законодательством.
        Сторонние библиотеки и материалы сохраняют собственные лицензии.
        Установщик создаёт файлы только в выбранной папке Mend Antivirus и явно
        запрошенные ярлыки на рабочем столе и в меню «Пуск». Он не меняет настройки
        безопасности и автозапуска. После успешного запуска приложения с запросом
        прав администратора будет удалён только запущенный EXE установщика.
        Для установки в защищённую папку выберите доступный для записи каталог.

        EN: This version is a UI demonstration prototype, not antivirus protection.
        Detections and threat scores are simulated, are not a diagnosis, and do not
        establish that any file is infected. Clean does not delete files. Do not use
        this program as a replacement for real security software.
        Personal use and modification of the supplied source code are permitted.
        The program is provided "as is", without warranties of protection, fitness
        or freedom from defects, to the extent permitted by applicable law.
        Third-party libraries and assets retain their respective licenses.
        Setup writes only inside the selected Mend Antivirus folder and creates the
        explicitly requested Desktop and Start Menu shortcuts. It does not change
        security settings or autostart entries. After the application is successfully
        launched with an administrator consent prompt, only the running setup EXE
        is scheduled for deletion. Choose a writable parent directory for installation.
        """;

    private const string NoticeText = """
        Mend Antivirus 1.67.67
        Read LICENSE.txt before use / Перед использованием прочитайте LICENSE.txt.
        Built with .NET 8 and Avalonia UI 11; their licenses remain applicable.
        .NET: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
        Avalonia: https://github.com/AvaloniaUI/Avalonia/blob/master/licence.md
        Third-party assets remain subject to their owners' terms.
        No automatic startup, background service or security-setting changes are installed.
        """;

    /// <summary>Payload bytes, own text files and 1 MiB write headroom; 180 MiB without a payload.</summary>
    public static long RequiredBytes => PayloadSize.Value > 0
        ? PayloadSize.Value + OwnTextBytes + MiB
        : FallbackBytes;

    private static long OwnTextBytes =>
        Encoding.UTF8.GetByteCount(LicenseText) +
        Encoding.UTF8.GetByteCount(NoticeText) +
        Encoding.UTF8.GetByteCount(MarkerText);

    public static (long Available, long Required) Space(string parent)
    {
        var destination = Destination(parent);
        var drive = new DriveInfo(Path.GetPathRoot(destination)
            ?? throw new IOException("Cannot determine the selected drive."));
        if (!drive.IsReady)
            throw new IOException("The selected drive is not ready.");
        return (drive.AvailableFreeSpace, RequiredBytes);
    }

    /// <summary>
    /// The parent must already exist, be a normal absolute local Windows directory,
    /// and contain no junctions/symlinks. This method never creates directories.
    /// </summary>
    public static string Destination(string parent)
    {
        if (string.IsNullOrWhiteSpace(parent))
            throw new ArgumentException("Select an existing parent directory.", nameof(parent));
        if (parent.Length < 3 || !char.IsAsciiLetter(parent[0]) ||
            parent[1] != ':' || (parent[2] != '\\' && parent[2] != '/'))
            throw new ArgumentException("Select a fully qualified local drive path, such as C:\\Users\\Name\\Apps.", nameof(parent));

        // Validate before normalization: never silently accept ADS, device names,
        // trailing dots/spaces, traversal, UNC shares, or Win32 device namespaces.
        var normalized = parent.Replace('/', '\\');
        foreach (var segment in normalized[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or ".." || segment.EndsWith(' ') || segment.EndsWith('.') ||
                segment.IndexOfAny(['<', '>', ':', '"', '|', '?', '*']) >= 0)
                throw new ArgumentException("The directory contains an unsafe path segment.", nameof(parent));
            foreach (var character in segment)
                if (char.IsControl(character))
                    throw new ArgumentException("Control characters are not allowed in paths.", nameof(parent));
            var stem = segment.Split('.')[0];
            if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
                IsNumberedDevice(stem, "COM") || IsNumberedDevice(stem, "LPT"))
                throw new ArgumentException("Windows device names are not valid installation directories.", nameof(parent));
        }

        var fullParent = Path.GetFullPath(normalized);
        var drive = new DriveInfo(Path.GetPathRoot(fullParent)
            ?? throw new ArgumentException("A local drive is required.", nameof(parent)));
        if (drive.DriveType is DriveType.Network or DriveType.Unknown or DriveType.NoRootDirectory)
            throw new ArgumentException("Mapped network drives and unavailable drives are not supported.", nameof(parent));
        if (!Directory.Exists(fullParent))
            throw new DirectoryNotFoundException("The selected parent directory does not exist.");
        RejectReparseAncestors(fullParent);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrEmpty(windows) && IsSameOrBelow(fullParent, windows))
            throw new ArgumentException("Do not install inside the Windows system directory.", nameof(parent));
        var destination = Path.Combine(fullParent, ProductFolder);
        RejectReparseAncestors(destination);
        if (File.Exists(destination))
            throw new IOException("A file already occupies the installation directory name.");
        return destination;
    }

    public static async Task InstallAsync(
        string parent, IProgress<InstallProgress> progress, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Installation is supported only on Windows.");
        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            // Fully inflate/CRC-check and inspect actual runtime/UI dependencies
            // before creating even the destination folder. Bootstrap uses this
            // same cached verification, but InstallAsync is safe on its own too.
            var prepared = await BundledPreparation.GetVerifiedAsync(null, ct).ConfigureAwait(false);
            using var resource = OpenPayload();
            if (PayloadSize.Value != prepared.Bytes)
                throw new InvalidDataException("The application payload is invalid. Rebuild using build.bat.");
            var destination = Destination(parent);
            var (available, required) = Space(parent);
            if (available < required)
                throw new IOException($"Not enough free space. Required: {required / (double)MiB:F1} MiB; available: {available / (double)MiB:F1} MiB.");
            EnsureOwnedOrEmpty(destination);
            var executable = Path.Combine(destination, ApplicationFile);
            if (string.Equals(executable, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Move the installer outside the application destination before installing.");
            Directory.CreateDirectory(destination); // The only directory created by installation.
            RejectReparseAncestors(destination);
            // CreateNew also prevents two setup processes from modifying the folder together.
            var lockPath = Path.Combine(destination, ".mend-install.lock");
            RejectReparseEntry(lockPath);
            using var installLock = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 1, FileOptions.DeleteOnClose);
            long written = 0;
            var total = PayloadSize.Value + OwnTextBytes;
            void Report(string file) => progress.Report(new InstallProgress(
                Math.Min(99, (int)(written * 100 / Math.Max(1, total))),
                file, Math.Max(0, total - written) / (double)MiB));
            async Task WriteFile(string name, Func<Stream, Task> write)
            {
                ct.ThrowIfCancellationRequested();
                RejectReparseAncestors(destination);
                var final = Path.Combine(destination, name);
                RejectReparseEntry(final);
                var staging = Path.Combine(destination, $".mend-{Guid.NewGuid():N}.tmp");
                try
                {
                    await using (var output = new FileStream(staging, FileMode.CreateNew,
                        FileAccess.Write, FileShare.None, 131072, FileOptions.Asynchronous))
                    {
                        await write(output).ConfigureAwait(false);
                        await output.FlushAsync(ct).ConfigureAwait(false);
                    }
                    ct.ThrowIfCancellationRequested();
                    RejectReparseAncestors(destination);
                    RejectReparseEntry(final);
                    // Replace the directory entry, never write through an existing hard link.
                    File.Move(staging, final, overwrite: true);
                }
                finally
                {
                    // Never recursively delete a folder, or follow a substituted reparse path.
                    RejectReparseAncestors(destination);
                    RejectReparseEntry(staging);
                    if (File.Exists(staging))
                        File.Delete(staging);
                }
            }
            async Task WriteText(string name, string text)
            {
                Report(name);
                var bytes = Encoding.UTF8.GetBytes(text);
                await WriteFile(name, async output =>
                {
                    await output.WriteAsync(bytes, ct).ConfigureAwait(false);
                    written += bytes.Length;
                    Report(name);
                }).ConfigureAwait(false);
            }
            // Leave ownership even if cancelled later, so a safe retry can complete.
            await WriteText(MarkerFile, MarkerText).ConfigureAwait(false);
            Report(ApplicationFile);
            await WriteFile(ApplicationFile, async output =>
            {
                using var gzip = new GZipStream(resource, CompressionMode.Decompress, leaveOpen: true);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[131072];
                long extracted = 0;
                int count;
                while ((count = await gzip.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    extracted += count;
                    if (extracted > PayloadSize.Value || extracted > MaximumPayloadBytes)
                        throw new InvalidDataException("The embedded payload exceeds its declared size.");
                    if (extracted == count && (count < 2 || buffer[0] != 'M' || buffer[1] != 'Z'))
                        throw new InvalidDataException("The embedded payload is not a Windows executable.");
                    await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, count);
                    written += count;
                    Report(ApplicationFile);
                }
                if (extracted != PayloadSize.Value)
                    throw new InvalidDataException("The embedded payload is truncated.");
                if (!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), prepared.Sha256))
                    throw new InvalidDataException("The application differs from the verified bundled payload.");
            }).ConfigureAwait(false);
            await WriteText("LICENSE.txt", LicenseText).ConfigureAwait(false);
            await WriteText("NOTICE.txt", NoticeText).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            Report("Mend Antivirus.lnk");
            CreateShortcuts(executable, destination);
            progress.Report(new InstallProgress(100, ApplicationFile, 0));
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// Returns only after Windows has accepted the elevated app launch and the
    /// delayed deletion command has started. A rejected UAC prompt throws: do not
    /// close setup or delete it in that case. The UI closes itself after success.
    /// </summary>
    public static void LaunchAndSelfDelete(string parent)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Launching is supported only on Windows.");
        var destination = Destination(parent);
        EnsureOwned(destination);
        var executable = Path.Combine(destination, ApplicationFile);
        RejectReparseEntry(executable);
        if (!File.Exists(executable))
            throw new FileNotFoundException("Install Mend Antivirus before launching it.", executable);
        var setup = Environment.ProcessPath;
        // In IDE / dotnet-hosted runs never delete the host, DLL, or installed app.
        var mayDelete = !string.IsNullOrEmpty(setup) &&
            Assembly.GetEntryAssembly()?.GetName().Name == "MendAntivirusSetup" &&
            Path.GetExtension(setup).Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !Path.GetFileName(setup).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) &&
            !setup.Equals(executable, StringComparison.OrdinalIgnoreCase);
        using var application = Process.Start(new ProcessStartInfo(executable)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = destination
        }) ?? throw new IOException("Windows did not confirm application launch; setup was not deleted.");
        if (!mayDelete)
            return;
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var powershell = Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe");
        // Environment-variable expansion avoids interpolating a path into command
        // syntax. /v:off preserves !; no CALL means percent signs are not re-expanded.
        // PowerShell provides a reliable delay without loopback traffic or timeout's
        // redirected-input limitation. The detached cmd deletes just this setup EXE.
        var cleanup = new ProcessStartInfo(Path.Combine(system, "cmd.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = system,
            Arguments = $"/d /q /v:off /c \"\"{powershell}\" -NoLogo -NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 4\" & del /f /q \"%MEND_SETUP_DELETE%\" >nul 2>&1\""
        };
        cleanup.Environment["MEND_SETUP_DELETE"] = setup!;
        using var deletion = Process.Start(cleanup)
            ?? throw new IOException("The app launched, but setup cleanup could not start. Delete setup manually after closing it.");
    }

    private static Stream OpenPayload() =>
        typeof(Deployment).Assembly.GetManifestResourceStream(ResourceName)
        ?? throw new InvalidOperationException("The application payload is missing. Run build.bat (or build.sh) from the complete source folder, then use dist/MendAntivirusSetup.exe.");

    private static long ReadPayloadSize()
    {
        using var resource = typeof(Deployment).Assembly.GetManifestResourceStream(ResourceName);
        if (resource is null || !resource.CanSeek || resource.Length < 18)
            return 0;
        if (resource.ReadByte() != 0x1f || resource.ReadByte() != 0x8b || resource.ReadByte() != 8)
            return 0;
        resource.Seek(-4, SeekOrigin.End);
        Span<byte> footer = stackalloc byte[4];
        resource.ReadExactly(footer);
        var bytes = BinaryPrimitives.ReadUInt32LittleEndian(footer);
        return bytes > 0 && bytes <= MaximumPayloadBytes ? bytes : 0;
    }

    private static bool IsNumberedDevice(string stem, string prefix) =>
        stem.Length == 4 && stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
        (stem[3] is >= '0' and <= '9' or '\u00b9' or '\u00b2' or '\u00b3');

    private static bool IsSameOrBelow(string path, string ancestor) =>
        path.Equals(ancestor, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.TrimEndingDirectorySeparator(ancestor) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static void RejectReparseAncestors(string path)
    {
        for (var current = new DirectoryInfo(path); current is not null; current = current.Parent)
            RejectReparseEntry(current.FullName);
    }

    private static void RejectReparseEntry(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Links and junctions are not permitted in installation paths: {path}");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private static void EnsureOwnedOrEmpty(string destination)
    {
        if (!Directory.Exists(destination))
            return;
        using var entries = Directory.EnumerateFileSystemEntries(destination).GetEnumerator();
        if (entries.MoveNext())
            EnsureOwned(destination);
    }

    private static void EnsureOwned(string destination)
    {
        var marker = Path.Combine(destination, MarkerFile);
        RejectReparseEntry(marker);
        if (!File.Exists(marker) || new FileInfo(marker).Length > 128 ||
            File.ReadAllText(marker, Encoding.UTF8) != MarkerText)
            throw new IOException("The destination is not an empty folder or a Mend-owned installation. Choose a different parent; existing unrelated files will not be overwritten.");
    }

    [SupportedOSPlatform("windows")]
    private static void CreateShortcuts(string executable, string destination)
    {
        object? shell = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)
                ?? throw new IOException("Windows shortcut support is unavailable.");
            shell = Activator.CreateInstance(type)
                ?? throw new IOException("Could not create the Windows shortcut object.");
            foreach (var folder in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs)
            })
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                    throw new IOException("The current user's Desktop or Start Menu folder is unavailable.");
                var shortcutPath = Path.Combine(folder, "Mend Antivirus.lnk");
                RejectReparseEntry(shortcutPath);
                object? shortcut = null;
                try
                {
                    shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod,
                        null, shell, [shortcutPath])
                        ?? throw new IOException("Could not create a shortcut.");
                    var shortcutType = shortcut.GetType();
                    if (File.Exists(shortcutPath))
                    {
                        var target = shortcutType.InvokeMember("TargetPath", BindingFlags.GetProperty,
                            null, shortcut, null) as string;
                        if (!string.Equals(target, executable, StringComparison.OrdinalIgnoreCase))
                            throw new IOException($"A different shortcut already exists and will not be replaced: {shortcutPath}");
                        continue; // Do not rewrite even an existing matching shortcut.
                    }
                    void Set(string name, string value) => shortcutType.InvokeMember(
                        name, BindingFlags.SetProperty, null, shortcut, [value]);
                    Set("TargetPath", executable);
                    Set("WorkingDirectory", destination);
                    Set("Description", "Mend Antivirus");
                    Set("IconLocation", executable + ",0");
                    shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                }
                finally
                {
                    if (shortcut is not null && Marshal.IsComObject(shortcut))
                        Marshal.FinalReleaseComObject(shortcut);
                }
            }
        }
        finally
        {
            if (shell is not null && Marshal.IsComObject(shell))
                Marshal.FinalReleaseComObject(shell);
        }
    }
}
