using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MendSetup;

public sealed record PreparationProgress(int Percent, string Stage, string Component);

/// <summary>
/// Offline, read-only preparation. Decompresses and validates the actual bundled
/// application and its runtime/UI dependencies in memory. No downloads, runtime
/// installers, disk extraction, state files or outside-folder writes.
/// Standard .NET native extraction before managed startup remains framework-owned.
/// </summary>
public static class BundledPreparation
{
    internal const string ResourceName = "MendSetup.Payload.MendAntivirus.exe.gz";
    internal const int MaximumPayloadBytes = 512 * 1024 * 1024;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static PreparedPayload? verified;
    private static readonly byte[] BundleSignature = Convert.FromHexString(
        "8B1202B96A612038727B930214D7A03213F5B9E6EFAE3318EE3B2DCE24B36AAE");
    private static readonly string[] RequiredLibraries =
    [
        "MendCore.dll", "System.Private.CoreLib.dll", "System.Runtime.dll",
        "Avalonia.Base.dll", "Avalonia.Controls.dll", "Avalonia.Desktop.dll",
        "Avalonia.Win32.dll", "Avalonia.Skia.dll", "Avalonia.Themes.Fluent.dll",
        "Avalonia.Controls.ColorPicker.dll", "NAudio.Core.dll", "NAudio.Wasapi.dll",
        "SkiaSharp.dll", "HarfBuzzSharp.dll",
        "libSkiaSharp.dll", "libHarfBuzzSharp.dll", "av_libglesv2.dll"
    ];

    public static async Task PrepareAsync(
        IProgress<PreparationProgress> progress, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        _ = await GetVerifiedAsync(progress, ct).ConfigureAwait(false);
    }

    internal static async Task<PreparedPayload> GetVerifiedAsync(
        IProgress<PreparationProgress>? progress, CancellationToken ct)
    {
        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (verified is not null)
            {
                progress?.Report(new(100, "ready", ""));
                return verified;
            }
            // Task.Run prevents payload inflation and metadata work from blocking
            // the UI synchronization context. Progress<T> marshals updates back.
            var result = await Task.Run(async () =>
            {
                progress?.Report(new(0, "gettingAssets", ".NET 8 / Avalonia"));
                using var resource = typeof(BundledPreparation).Assembly.GetManifestResourceStream(ResourceName)
                    ?? throw new InvalidDataException("Bundled application missing. Rebuild with build.bat or build.sh; source previews must explicitly use preview mode.");
                var prepared = await VerifyPayloadAsync(resource, progress, ct).ConfigureAwait(false);

                // On the real Windows single-file setup, check its own bundle too.
                // DLL/headless source harnesses have no setup apphost to inspect.
                if (OperatingSystem.IsWindows() &&
                    Assembly.GetEntryAssembly()?.GetName().Name == "MendAntivirusSetup" &&
                    !string.IsNullOrEmpty(Environment.ProcessPath) &&
                    !Path.GetFileName(Environment.ProcessPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(Environment.ProcessPath).EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    progress?.Report(new(94, "checkingPayload", "MendAntivirusSetup.exe"));
                    using var setupFile = File.OpenRead(Environment.ProcessPath);
                    using var setup = await ReadBoundedAsync(setupFile, MaximumPayloadBytes, ct).ConfigureAwait(false);
                    VerifyBundle(setup, "MendAntivirusSetup", null, ct);
                }
                return prepared;
            }, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            verified = result; // A failure/cancellation is never cached as success.
            progress?.Report(new(100, "ready", ""));
            return result;
        }
        finally { Gate.Release(); }
    }

    internal sealed record PreparedPayload(long Bytes, byte[] Sha256);

    internal static async Task<PreparedPayload> VerifyPayloadAsync(
        Stream resource, IProgress<PreparationProgress>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!resource.CanSeek || resource.Length < 18)
            throw new InvalidDataException("Bundled gzip is missing or truncated.");
        resource.Position = 0;
        if (resource.ReadByte() != 0x1f || resource.ReadByte() != 0x8b || resource.ReadByte() != 8)
            throw new InvalidDataException("Bundled application is not gzip data.");
        resource.Seek(-4, SeekOrigin.End);
        var trailer = new byte[4];
        resource.ReadExactly(trailer);
        var declaredSize = BinaryPrimitives.ReadUInt32LittleEndian(trailer);
        if (declaredSize == 0 || declaredSize > MaximumPayloadBytes)
            throw new InvalidDataException("Bundled application size is invalid or exceeds 512 MiB.");
        resource.Position = 0;
        progress?.Report(new(5, "unpacking", "MendAntivirus.exe"));
        using var gzip = new GZipStream(resource, CompressionMode.Decompress, leaveOpen: true);
        using var application = new MemoryStream((int)declaredSize);
        var buffer = new byte[131072];
        int count;
        while ((count = await gzip.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (application.Length + count > declaredSize)
                throw new InvalidDataException("Bundled application exceeds its declared size.");
            application.Write(buffer, 0, count);
            progress?.Report(new(5 + (int)(application.Length * 50 / declaredSize), "unpacking", "MendAntivirus.exe"));
        }
        // Reading through EOF also validates gzip CRC32 and the length trailer.
        if (application.Length != declaredSize)
            throw new InvalidDataException("Bundled application is truncated.");
        progress?.Report(new(56, "checkingPayload", ".NET 8 / Avalonia"));
        VerifyBundle(application, "MendAntivirus", (done, total, name) =>
            progress?.Report(new(56 + done * 37 / total, "checkingPayload", name)), ct);
        ct.ThrowIfCancellationRequested();
        return new(application.Length, SHA256.HashData(application.GetBuffer().AsSpan(0, (int)application.Length)));
    }

    // .NET 8 uses the documented v6 single-file format (little-endian fields,
    // BinaryWriter UTF-8 strings, optional per-entry deflate compression).
    // Unknown formats fail closed: update/test this parser when changing the SDK.
    internal static void VerifyBundle(MemoryStream image, string applicationName,
        Action<int, int, string>? report, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var bytes = image.GetBuffer().AsSpan(0, checked((int)image.Length));
        VerifyPe(bytes, managed: false, requireX64: true);
        var marker = bytes.IndexOf(BundleSignature);
        if (marker < 8) throw new InvalidDataException("Application is not a .NET single-file bundle.");
        var header = BinaryPrimitives.ReadInt64LittleEndian(bytes.Slice(marker - 8, 8));
        if (header <= marker || header > image.Length - 12)
            throw new InvalidDataException("Invalid single-file bundle header offset.");
        image.Position = header;
        using var reader = new BinaryReader(image, Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != 6 || reader.ReadUInt32() != 0)
            throw new InvalidDataException("Expected the .NET 8 v6 single-file bundle format.");
        var number = reader.ReadInt32();
        if (number <= 0 || number > 4096) throw new InvalidDataException("Invalid bundle entry count.");
        if (reader.ReadString().Length is 0 or > 256) throw new InvalidDataException("Invalid bundle identifier.");
        // deps.json and runtimeconfig.json locations are checked against entries below.
        var depsOffset = reader.ReadInt64(); var depsSize = reader.ReadInt64();
        var configOffset = reader.ReadInt64(); var configSize = reader.ReadInt64();
        var flags = reader.ReadUInt64();
        if ((flags & 1) == 0) throw new InvalidDataException("Bundle must include all content for self extraction.");
        var entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        long totalInflated = 0;
        for (var i = 0; i < number; i++)
        {
            ct.ThrowIfCancellationRequested();
            var offset = reader.ReadInt64(); var length = reader.ReadInt64();
            var compressed = reader.ReadInt64(); var type = reader.ReadByte();
            var name = reader.ReadString();
            var stored = compressed == 0 ? length : compressed;
            if (name.Length is 0 or > 512 || name.Contains('\\') || name.Contains('/') ||
                name is "." or ".." || name.Contains(':') ||
                offset < marker + BundleSignature.Length || length <= 0 ||
                length > MaximumPayloadBytes || compressed < 0 || stored > header ||
                offset > header - stored || type > 5 ||
                !entries.TryAdd(name, new(offset, length, compressed, type)))
                throw new InvalidDataException($"Invalid or duplicate bundle entry: {name}");
            totalInflated += length;
            if (totalInflated > 2L * MaximumPayloadBytes)
                throw new InvalidDataException("Total inflated bundle content exceeds 1 GiB.");
        }
        foreach (var name in RequiredLibraries.Concat([applicationName + ".dll",
            applicationName + ".runtimeconfig.json", applicationName + ".deps.json"]))
            if (!entries.ContainsKey(name)) throw new InvalidDataException($"Required bundled dependency is missing: {name}");
        var configEntry = entries[applicationName + ".runtimeconfig.json"];
        var depsEntry = entries[applicationName + ".deps.json"];
        if (configOffset != configEntry.Offset || configSize != configEntry.Size || configEntry.Type != 4 ||
            depsOffset != depsEntry.Offset || depsSize != depsEntry.Size || depsEntry.Type != 3)
            throw new InvalidDataException("Bundle runtime/dependency manifest locations do not match.");

        var ranges = entries.Values.OrderBy(e => e.Offset).ToArray();
        for (int i = 1; i < ranges.Length; i++)
            if (ranges[i].Offset < ranges[i - 1].Offset + ranges[i - 1].Stored)
                throw new InvalidDataException("Overlapping bundle entries.");
        int done = 0;
        foreach (var (name, entry) in entries)
        {
            ct.ThrowIfCancellationRequested();
            using var data = ReadEntry(image, entry, ct);
            if (entry.Type is 1 or 2)
            {
                VerifyPe(data.GetBuffer().AsSpan(0, (int)data.Length), entry.Type == 1, entry.Type == 2);
                if (entry.Type == 1)
                {
                    using var pe = new PEReader(data, PEStreamOptions.LeaveOpen);
                    var metadata = pe.GetMetadataReader();
                    if (!string.Equals(metadata.GetString(metadata.GetAssemblyDefinition().Name),
                        Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"Bundled assembly identity does not match: {name}");
                }
            }
            if (name == applicationName + ".runtimeconfig.json") VerifyRuntimeConfig(data);
            if (name == applicationName + ".deps.json")
            {
                using var json = JsonDocument.Parse(data);
                var target = json.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString();
                if (target is null || !target.EndsWith("/win-x64", StringComparison.Ordinal))
                    throw new InvalidDataException("Application dependency manifest is not Windows x64.");
                // Check the resolved publish asset graph, not every optional
                // AssemblyRef in BCL facade/type-forwarder assemblies.
                var packages = json.RootElement.GetProperty("targets").GetProperty(target);
                foreach (var package in packages.EnumerateObject())
                    foreach (var group in new[] { ("runtime", (byte)1), ("native", (byte)2) })
                        if (package.Value.TryGetProperty(group.Item1, out var assets))
                            foreach (var asset in assets.EnumerateObject())
                            {
                                var leaf = asset.Name.Replace('\\', '/').Split('/')[^1];
                                if (leaf == "_._") continue;
                                if (!entries.TryGetValue(leaf, out var bundled) || bundled.Type != group.Item2)
                                    throw new InvalidDataException($"Published dependency missing from bundle: {asset.Name}");
                            }
            }
            report?.Invoke(++done, number, name);
        }
    }

    private sealed record Entry(long Offset, long Size, long Compressed, byte Type)
    {
        public long Stored => Compressed == 0 ? Size : Compressed;
    }

    private static MemoryStream ReadEntry(MemoryStream image, Entry entry, CancellationToken ct)
    {
        using var source = new MemoryStream(image.GetBuffer(), (int)entry.Offset, (int)entry.Stored, writable: false);
        using var inflater = entry.Compressed == 0 ? null : new DeflateStream(source, CompressionMode.Decompress);
        Stream input = inflater is null ? source : inflater;
        var output = new MemoryStream((int)entry.Size);
        try
        {
            var buffer = new byte[131072];
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                if (output.Length + count > entry.Size) throw new InvalidDataException("Oversized bundle entry.");
                output.Write(buffer, 0, count);
            }
            if (output.Length != entry.Size) throw new InvalidDataException("Truncated bundle entry.");
            output.Position = 0;
            return output;
        }
        catch { output.Dispose(); throw; }
    }

    private static void VerifyPe(ReadOnlySpan<byte> bytes, bool managed, bool requireX64)
    {
        if (bytes.Length < 64 || bytes[0] != 'M' || bytes[1] != 'Z')
            throw new InvalidDataException("Bundled executable/library has no DOS header.");
        var pe = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(0x3c, 4));
        if (pe < 64 || pe > bytes.Length - 26 || BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(pe, 4)) != 0x4550)
            throw new InvalidDataException("Bundled executable/library has no PE header.");
        if (requireX64 && BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(pe + 4, 2)) != 0x8664)
            throw new InvalidDataException("Bundled native executable/library is not x64.");
        if (managed)
        {
            using var stream = new MemoryStream(bytes.ToArray(), writable: false);
            using var reader = new PEReader(stream);
            if (!reader.HasMetadata || !reader.GetMetadataReader().IsAssembly)
                throw new InvalidDataException("Bundled managed library has no assembly metadata.");
        }
    }

    private static void VerifyRuntimeConfig(Stream data)
    {
        using var json = JsonDocument.Parse(data);
        var runtime = json.RootElement.GetProperty("runtimeOptions");
        if (runtime.GetProperty("tfm").GetString() != "net8.0" ||
            runtime.TryGetProperty("framework", out _) || runtime.TryGetProperty("frameworks", out _) ||
            !runtime.TryGetProperty("includedFrameworks", out var included) ||
            !included.EnumerateArray().Any(f => f.GetProperty("name").GetString() == "Microsoft.NETCore.App" &&
                f.GetProperty("version").GetString()?.StartsWith("8.", StringComparison.Ordinal) == true))
            throw new InvalidDataException(".NET 8 must be self-contained, not an external runtime requirement.");
    }

    private static async Task<MemoryStream> ReadBoundedAsync(Stream input, int limit, CancellationToken ct)
    {
        if (input.Length <= 0 || input.Length > limit) throw new InvalidDataException("Invalid setup bundle size.");
        var output = new MemoryStream((int)input.Length);
        try { await input.CopyToAsync(output, ct).ConfigureAwait(false); return output; }
        catch { output.Dispose(); throw; }
    }
}
