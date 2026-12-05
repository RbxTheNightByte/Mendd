using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using MendSetup;

int passed = 0;
void Check(bool test, string name)
{
    if (!test) throw new Exception("FAIL: " + name);
    passed++;
    Console.WriteLine("PASS: " + name);
}
async Task Reject(Func<Task> action, string name)
{
    Exception? failure = null;
    try { await action(); } catch (Exception error) { failure = error; }
    Check(failure is InvalidDataException or EndOfStreamException or BadImageFormatException
        or OperationCanceledException or System.Text.Json.JsonException, name);
}
using var source = typeof(BundledPreparation).Assembly.GetManifestResourceStream(BundledPreparation.ResourceName)
    ?? throw new Exception("Run build.sh or build.bat to generate the payload before these tests.");
using var packed = new MemoryStream();
source.CopyTo(packed);
byte[] compressed = packed.ToArray();
using var unpacked = new MemoryStream();
using (var gzip = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress))
    gzip.CopyTo(unpacked);
byte[] raw = unpacked.ToArray();
byte[] Pack(byte[] bytes)
{
    using var output = new MemoryStream();
    using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true)) gzip.Write(bytes);
    return output.ToArray();
}
Task Verify(byte[] bytes, CancellationToken ct = default) =>
    BundledPreparation.VerifyPayloadAsync(new MemoryStream(bytes), null, ct);

var events = new List<PreparationProgress>();
var progress = new ImmediateProgress<PreparationProgress>(events.Add);
await BundledPreparation.PrepareAsync(progress);
Check(events.Count > 200 && events[0].Percent == 0 && events[^1].Percent == 100,
    "real embedded payload produces work-based progress from 0 to 100");
Check(events.Zip(events.Skip(1)).All(p => p.First.Percent <= p.Second.Percent),
    "preparation progress is monotonic");
Check(events.Any(e => e.Stage == "unpacking") && events.Any(e => e.Component == "libSkiaSharp.dll")
    && events.Any(e => e.Component == "System.Private.CoreLib.dll"),
    "real runtime, native UI and gzip preparation reported");
events.Clear();
await BundledPreparation.PrepareAsync(progress);
Check(events.Count == 1 && events[0].Percent == 100, "only successfully verified result is cached");
using (var resource = new MemoryStream(compressed))
{
    var result = await BundledPreparation.VerifyPayloadAsync(resource, null, default);
    Check(result.Bytes == raw.Length && result.Sha256.SequenceEqual(SHA256.HashData(raw)),
        $"verified {raw.Length} actual EXE bytes and SHA256");
}
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
await Reject(() => BundledPreparation.PrepareAsync(progress, cancelled.Token),
    "cancellation honored even for cached preparation");
await Reject(() => Verify(compressed, cancelled.Token), "payload cancellation honored");
await Reject(() => Verify([]), "missing payload rejected");
await Reject(() => Verify(compressed[..10]), "short gzip rejected");
var badHeader = (byte[])compressed.Clone(); badHeader[0] = 0;
await Reject(() => Verify(badHeader), "invalid gzip header rejected");
var badCrc = (byte[])compressed.Clone(); badCrc[^8] ^= 0x80;
await Reject(() => Verify(badCrc), "gzip CRC corruption rejected");
await Reject(() => Verify(compressed[..^32]), "truncated gzip rejected");
var tooLarge = (byte[])compressed.Clone();
BinaryPrimitives.WriteUInt32LittleEndian(tooLarge.AsSpan(tooLarge.Length - 4), 600 * 1024 * 1024);
await Reject(() => Verify(tooLarge), "oversized gzip metadata rejected");
var mzOnly = new byte[4096]; mzOnly[0] = 77; mzOnly[1] = 90;
await Reject(() => Verify(Pack(mzOnly)), "MZ-only fake executable rejected");

var signature = Convert.FromHexString("8B1202B96A612038727B930214D7A03213F5B9E6EFAE3318EE3B2DCE24B36AAE");
var marker = raw.AsSpan().IndexOf(signature);
var bundleHeader = (int)BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan(marker - 8, 8));
var badBundle = (byte[])raw.Clone(); badBundle[marker] ^= 1;
await Reject(() => Verify(Pack(badBundle)), "non-bundled PE rejected");
badBundle = (byte[])raw.Clone(); badBundle[bundleHeader] = 7;
await Reject(() => Verify(Pack(badBundle)), "unknown .NET bundle version rejected");
badBundle = (byte[])raw.Clone();
BinaryPrimitives.WriteInt64LittleEndian(badBundle.AsSpan(marker - 8, 8), raw.Length + 100L);
await Reject(() => Verify(Pack(badBundle)), "invalid bundle header offset rejected");

// Rename critical metadata leaves without changing string lengths. CRC remains
// valid, so these specifically exercise dependency inspection, not gzip checks.
foreach (var dependency in new[] { "MendCore.dll", "System.Private.CoreLib.dll", "libSkiaSharp.dll", "Avalonia.Controls.ColorPicker.dll" })
{
    badBundle = (byte[])raw.Clone();
    var name = System.Text.Encoding.UTF8.GetBytes(dependency);
    var offset = raw.AsSpan(bundleHeader).IndexOf(name);
    Check(offset >= 0, "fixture locates manifest entry " + dependency);
    badBundle[bundleHeader + offset] = (byte)'X';
    await Reject(() => Verify(Pack(badBundle)), "missing bundled dependency rejected: " + dependency);
}
// A non-hardcoded runtime dependency must also be required by deps.json.
badBundle = (byte[])raw.Clone();
var optionalName = System.Text.Encoding.UTF8.GetBytes("System.Net.Http.dll");
var optionalOffset = raw.AsSpan(bundleHeader).IndexOf(optionalName);
Check(optionalOffset >= 0, "fixture locates resolved runtime dependency");
badBundle[bundleHeader + optionalOffset] = (byte)'X';
await Reject(() => Verify(Pack(badBundle)), "resolved deps.json graph enforced");

// Framework-dependent runtime config is not an offline self-contained release.
badBundle = (byte[])raw.Clone();
var configAt = raw.AsSpan().IndexOf("\"tfm\": \"net8.0\""u8);
Check(configAt > 0, "fixture locates runtimeconfig");
badBundle[configAt + 11] = (byte)'7';
await Reject(() => Verify(Pack(badBundle)), "wrong target runtime config rejected");

if (args.Length > 0)
{
    using var setupFile = File.OpenRead(args[0]);
    using var setup = new MemoryStream();
    setupFile.CopyTo(setup);
    int checkedEntries = 0;
    BundledPreparation.VerifyBundle(setup, "MendAntivirusSetup", (_, _, _) => checkedEntries++, default);
    Check(checkedEntries >= 200, "actual published setup runtime/UI bundle verified");
}
if (!OperatingSystem.IsWindows())
{
    try { await Deployment.InstallAsync(@"C:\Users\Test", new ImmediateProgress<InstallProgress>(_ => { })); }
    catch (PlatformNotSupportedException) { Check(true, "non-Windows install writes blocked"); }
}
Console.WriteLine($"PASS: {passed} preparation assertions; no installation/launch/cleanup performed.");

sealed class ImmediateProgress<T>(Action<T> callback) : IProgress<T>
{
    public void Report(T value) => callback(value);
}
