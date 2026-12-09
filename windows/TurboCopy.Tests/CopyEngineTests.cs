using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TurboCopy.Core;
using Xunit;

namespace TurboCopy.Tests;

public sealed class CopyEngineTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TurboCopyTests-" + Guid.NewGuid().ToString("N"));

    public CopyEngineTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void ParallelCopyResumeExclusionsAndSparsebundle()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        var sub = Path.Combine(src, "sub");
        var bundle = Path.Combine(src, "Backup.sparsebundle");
        Directory.CreateDirectory(sub);
        Directory.CreateDirectory(bundle);
        Directory.CreateDirectory(Path.Combine(src, "$RECYCLE.BIN"));
        Directory.CreateDirectory(Path.Combine(src, "System Volume Information"));
        Directory.CreateDirectory(Path.Combine(src, ".Spotlight-V100"));
        Directory.CreateDirectory(Path.Combine(src, ".Trashes"));
        Directory.CreateDirectory(Path.Combine(src, ".fseventsd"));
        Directory.CreateDirectory(Path.Combine(src, ".TemporaryItems"));
        Directory.CreateDirectory(Path.Combine(src, ".AppleDouble"));

        var data1 = new byte[64 * 1024];
        var data2 = new byte[128 * 1024];
        Array.Fill(data1, (byte)0x41);
        Array.Fill(data2, (byte)0x42);
        var file1 = Path.Combine(src, "file1.bin");
        var file2 = Path.Combine(sub, "file2.bin");
        File.WriteAllBytes(file1, data1);
        File.WriteAllBytes(file2, data2);
        var mtime = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file1, mtime);
        File.SetLastWriteTimeUtc(file2, mtime);

        File.WriteAllText(Path.Combine(src, ".keep"), "keep");
        File.WriteAllText(Path.Combine(src, ".DS_Store"), "junk");
        File.WriteAllText(Path.Combine(src, "._file1.bin"), "apple");
        File.WriteAllText(Path.Combine(src, "Thumbs.db"), "thumb");
        File.WriteAllText(Path.Combine(src, "desktop.ini"), "ini");
        File.WriteAllText(Path.Combine(src, ".VolumeIcon.icns"), "icon");
        File.WriteAllText(Path.Combine(src, ".AppleDB"), "db");
        File.WriteAllText(Path.Combine(src, "$RECYCLE.BIN", "gone.txt"), "bin");
        File.WriteAllText(Path.Combine(src, "System Volume Information", "gone.txt"), "vol");
        File.WriteAllText(Path.Combine(src, ".Spotlight-V100", "gone.txt"), "spot");
        File.WriteAllText(Path.Combine(src, ".Trashes", "gone.txt"), "trash");
        File.WriteAllText(Path.Combine(src, ".fseventsd", "gone.txt"), "fs");
        File.WriteAllText(Path.Combine(src, ".TemporaryItems", "gone.txt"), "tmp");
        File.WriteAllText(Path.Combine(src, ".AppleDouble", "gone.txt"), "double");
        File.WriteAllText(Path.Combine(bundle, "band0"), "band");
        if (!OperatingSystem.IsWindows())
            File.WriteAllText(Path.Combine(src, "thumbs.DB"), "thumb2");

        var sourceBytes = File.ReadAllBytes(file1);
        var sourceMtime = File.GetLastWriteTimeUtc(file1);
        var engine = new CopyEngine();
        var cfg = new CopyConfiguration(src, dst, workers: 4, bufferMB: 1, resume: true, includeJunk: false, excludeSparsebundle: true);

        var snap1 = engine.Run(cfg);
        Assert.Equal(0, snap1.FilesFailed);
        Assert.Equal(3, snap1.FilesCopied);
        Assert.Equal(0, snap1.FilesSkipped);
        Assert.Equal(data1, File.ReadAllBytes(Path.Combine(dst, "file1.bin")));
        Assert.Equal(data2, File.ReadAllBytes(Path.Combine(dst, "sub", "file2.bin")));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(dst, ".keep")));
        Assert.Equal(sourceBytes, File.ReadAllBytes(file1));
        Assert.Equal(Unix(sourceMtime), Unix(File.GetLastWriteTimeUtc(file1)));
        Assert.InRange(Math.Abs(Unix(File.GetLastWriteTimeUtc(Path.Combine(dst, "file1.bin"))) - Unix(mtime)), 0, 2);
        Assert.False(File.Exists(Path.Combine(dst, ".DS_Store")));
        Assert.False(File.Exists(Path.Combine(dst, "._file1.bin")));
        Assert.False(File.Exists(Path.Combine(dst, "Thumbs.db")));
        Assert.False(File.Exists(Path.Combine(dst, "desktop.ini")));
        Assert.False(File.Exists(Path.Combine(dst, ".VolumeIcon.icns")));
        Assert.False(Directory.Exists(Path.Combine(dst, "$RECYCLE.BIN")));
        Assert.False(Directory.Exists(Path.Combine(dst, "System Volume Information")));
        Assert.False(Directory.Exists(Path.Combine(dst, ".Spotlight-V100")));
        Assert.False(Directory.Exists(Path.Combine(dst, ".Trashes")));
        Assert.False(Directory.Exists(Path.Combine(dst, ".fseventsd")));
        Assert.False(Directory.Exists(Path.Combine(dst, ".TemporaryItems")));
        Assert.False(Directory.Exists(Path.Combine(dst, ".AppleDouble")));
        Assert.False(Directory.Exists(Path.Combine(dst, "Backup.sparsebundle")));
        Assert.Empty(TempFiles(dst));

        var snap2 = engine.Run(cfg);
        Assert.Equal(0, snap2.FilesCopied);
        Assert.Equal(3, snap2.FilesSkipped);
        Assert.Equal(0, snap2.FilesFailed);

        File.SetLastWriteTimeUtc(Path.Combine(dst, "file1.bin"), mtime.AddSeconds(5));
        var snapLate = engine.Run(cfg);
        Assert.Equal(1, snapLate.FilesCopied);
        Assert.Equal(2, snapLate.FilesSkipped);

        File.SetLastWriteTimeUtc(Path.Combine(dst, "file1.bin"), mtime.AddSeconds(2));
        var snapClose = engine.Run(cfg);
        Assert.Equal(0, snapClose.FilesCopied);
        Assert.Equal(3, snapClose.FilesSkipped);

        var bigger = new byte[data1.Length + 10];
        Array.Fill(bigger, (byte)0x43);
        File.WriteAllBytes(file1, bigger);
        File.SetLastWriteTimeUtc(file1, mtime);
        var snapSize = engine.Run(cfg);
        Assert.Equal(1, snapSize.FilesCopied);
        Assert.Equal(bigger, File.ReadAllBytes(Path.Combine(dst, "file1.bin")));

        var cfgBundle = new CopyConfiguration(src, dst, workers: 4, bufferMB: 1, resume: true, includeJunk: false, excludeSparsebundle: false);
        var snap3 = engine.Run(cfgBundle);
        Assert.Equal(1, snap3.FilesCopied);
        Assert.Equal(3, snap3.FilesSkipped);
        Assert.Equal("band", File.ReadAllText(Path.Combine(dst, "Backup.sparsebundle", "band0")));
        Assert.Empty(TempFiles(dst));
    }

    [Fact]
    public void DryRunWritesNothing()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        File.WriteAllBytes(Path.Combine(src, "a.bin"), new byte[1024]);
        File.WriteAllText(Path.Combine(src, ".DS_Store"), "no");
        var engine = new CopyEngine();

        var dry = engine.Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, resume: true, dryRun: true));
        Assert.Equal(1, dry.FilesCopied);
        Assert.Equal(0, dry.FilesSkipped);
        Assert.False(Directory.Exists(dst));

        var real = engine.Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, resume: true));
        Assert.Equal(1, real.FilesCopied);
        var before = File.ReadAllBytes(Path.Combine(dst, "a.bin"));

        var again = engine.Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, resume: true, dryRun: true));
        Assert.Equal(0, again.FilesCopied);
        Assert.Equal(1, again.FilesSkipped);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(dst, "a.bin")));
        Assert.Empty(TempFiles(dst));
    }

    [Fact]
    public async Task CancelLeavesTempFileAndDoesNotPublishDestination()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        var payload = new byte[64 * 1024];
        new Random(7).NextBytes(payload);
        File.WriteAllBytes(Path.Combine(src, "big.bin"), payload);

        var engine = new CopyEngine();
        var seen = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);
        engine.OnTempFileCreated = _ =>
        {
            seen.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };

        var task = Task.Run(() => engine.Run(new CopyConfiguration(src, dst, workers: 1, bufferMB: 1, resume: false)));
        var arrived = seen.Wait(TimeSpan.FromSeconds(10));
        if (arrived)
            engine.Cancel();
        release.Set();
        var snap = await task;

        Assert.True(arrived);
        Assert.True(snap.WasCancelled);
        Assert.True(snap.IsFinished);
        Assert.Equal(0, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        Assert.False(File.Exists(Path.Combine(dst, "big.bin")));
        Assert.Single(TempFiles(dst));
    }

    [Fact]
    public void WorkersCopyInParallel()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        for (var i = 0; i < 8; i++)
            File.WriteAllText(Path.Combine(src, $"f{i}.txt"), new string('x', 64));

        var current = 0;
        var max = 0;
        var gate = new ManualResetEventSlim(false);
        var engine = new CopyEngine();
        engine.OnTempFileCreated = _ =>
        {
            var now = Interlocked.Increment(ref current);
            int observed;
            do
            {
                observed = Volatile.Read(ref max);
                if (now <= observed)
                    break;
            }
            while (Interlocked.CompareExchange(ref max, now, observed) != observed);

            if (Volatile.Read(ref max) >= 2)
                gate.Set();
            gate.Wait(TimeSpan.FromSeconds(5));
            Interlocked.Decrement(ref current);
        };

        var snap = engine.Run(new CopyConfiguration(src, dst, workers: 4, bufferMB: 1, resume: false));
        Assert.True(max >= 2, $"max concurrency was {max}");
        Assert.Equal(8, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        Assert.Empty(TempFiles(dst));
    }

    [Fact]
    public void RejectsDestinationInsideSource()
    {
        var src = Path.Combine(_root, "src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.txt"), "a");
        var nested = Path.Combine(src, "nested");
        var engine = new CopyEngine();

        Assert.Throws<DestinationInsideSourceException>(() =>
            engine.Run(new CopyConfiguration(src, nested, workers: 1, bufferMB: 1)));
        Assert.Throws<DestinationInsideSourceException>(() =>
            engine.Run(new CopyConfiguration(src + Path.DirectorySeparatorChar, src, workers: 1, bufferMB: 1)));
        Assert.False(Directory.Exists(nested));
    }

    [Fact]
    public void AllowsSiblingWhoseNameStartsWithTheSourceName()
    {
        var src = Path.Combine(_root, "src");
        var src2 = Path.Combine(_root, "src2");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.txt"), "z");
        var snap = new CopyEngine().Run(new CopyConfiguration(src, src2, workers: 2, bufferMB: 1));
        Assert.Equal(1, snap.FilesCopied);
        Assert.Equal("z", File.ReadAllText(Path.Combine(src2, "a.txt")));
    }

    [Fact]
    public void RejectsDestinationInsideSourceViaSymlink()
    {
        var real = Path.Combine(_root, "real");
        Directory.CreateDirectory(real);
        File.WriteAllText(Path.Combine(real, "a.txt"), "a");
        var link = Path.Combine(_root, "link");
        Directory.CreateSymbolicLink(link, real);

        Assert.Throws<DestinationInsideSourceException>(() =>
            new CopyEngine().Run(new CopyConfiguration(real, Path.Combine(link, "out"), workers: 1, bufferMB: 1)));
        Assert.False(Directory.Exists(Path.Combine(real, "out")));
    }

    [Fact]
    public void DestinationBoundaryUsesNormalizedComponents()
    {
        var src = Path.Combine(_root, "src");
        var sibling = Path.Combine(_root, "src-dest");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.txt"), "a");
        var engine = new CopyEngine();
        var cfg = new CopyConfiguration(src, sibling, workers: 1, bufferMB: 1, resume: false, retries: 0);

        var copied = engine.Run(cfg);
        Assert.Equal(1, copied.FilesCopied);
        Assert.Equal(0, copied.FilesFailed);
        Assert.Equal("a", File.ReadAllText(Path.Combine(sibling, "a.txt")));

        var viaParent = Path.Combine(src, "..", "src-other");
        var viaDotDot = engine.Run(new CopyConfiguration(src, viaParent, workers: 1, bufferMB: 1, resume: false, retries: 0));
        Assert.Equal(1, viaDotDot.FilesCopied);
        Assert.Equal("a", File.ReadAllText(Path.GetFullPath(Path.Combine(sibling, "..", "src-other", "a.txt"))));

        var nfc = Path.Combine(_root, "caf\u00e9");
        var nfdSibling = Path.Combine(_root, "cafe\u0301-dest");
        Directory.CreateDirectory(nfc);
        File.WriteAllText(Path.Combine(nfc, "b.txt"), "b");
        var unicodeSibling = engine.Run(new CopyConfiguration(nfc, nfdSibling, workers: 1, bufferMB: 1, resume: false, retries: 0));
        Assert.Equal(1, unicodeSibling.FilesCopied);
        Assert.Equal("b", File.ReadAllText(Path.Combine(nfdSibling, "b.txt")));

        Assert.Throws<DestinationInsideSourceException>(() =>
            engine.Run(new CopyConfiguration(src, src, workers: 1, bufferMB: 1)));
        Assert.Throws<DestinationInsideSourceException>(() =>
            engine.Run(new CopyConfiguration(src, src + Path.DirectorySeparatorChar, workers: 1, bufferMB: 1)));
        Assert.Throws<DestinationInsideSourceException>(() =>
            engine.Run(new CopyConfiguration(nfc, Path.Combine(_root, "cafe\u0301"), workers: 1, bufferMB: 1)));
        Assert.Throws<DestinationInsideSourceException>(() =>
            engine.Run(new CopyConfiguration(src, Path.Combine(src, "nested"), workers: 1, bufferMB: 1)));
        Assert.False(Directory.Exists(Path.Combine(src, "nested")));

        var link = Path.Combine(_root, "src-link");
        Directory.CreateSymbolicLink(link, src);
        Assert.Throws<DestinationInsideSourceException>(() =>
            engine.Run(new CopyConfiguration(src, Path.Combine(link, "inside"), workers: 1, bufferMB: 1)));
        Assert.False(Directory.Exists(Path.Combine(src, "inside")));

        var relativeSrc = Path.GetRelativePath(Directory.GetCurrentDirectory(), src);
        var relativeSibling = Path.GetRelativePath(Directory.GetCurrentDirectory(), Path.Combine(_root, "src-rel"));
        var relative = engine.Run(new CopyConfiguration(relativeSrc, relativeSibling, workers: 1, bufferMB: 1, resume: false, retries: 0));
        Assert.Equal(1, relative.FilesCopied);
        Assert.Equal("a", File.ReadAllText(Path.Combine(_root, "src-rel", "a.txt")));

        if (OperatingSystem.IsWindows())
        {
            var differentCase = Path.Combine(_root, "SRC");
            Assert.Throws<DestinationInsideSourceException>(() =>
                engine.Run(new CopyConfiguration(src, differentCase, workers: 1, bufferMB: 1)));
            var caseSibling = engine.Run(new CopyConfiguration(src, Path.Combine(_root, "SRC-dest"), workers: 1, bufferMB: 1, resume: false, retries: 0));
            Assert.Equal(1, caseSibling.FilesCopied);

            var shortSrc = ShortPath(src);
            if (shortSrc != null)
            {
                var shortSibling = engine.Run(new CopyConfiguration(shortSrc, Path.Combine(_root, "src-short"), workers: 1, bufferMB: 1, resume: false, retries: 0));
                Assert.Equal(1, shortSibling.FilesCopied);
                Assert.Throws<DestinationInsideSourceException>(() =>
                    engine.Run(new CopyConfiguration(shortSrc, Path.Combine(shortSrc, "nested"), workers: 1, bufferMB: 1)));
            }
        }
    }

    [Fact]
    public void MissingSourceThrowsAndWritesNothing()
    {
        var dst = Path.Combine(_root, "dst");
        Assert.Throws<SourceNotFoundException>(() =>
            new CopyEngine().Run(new CopyConfiguration(Path.Combine(_root, "missing"), dst, workers: 1, bufferMB: 1)));
        Assert.False(Directory.Exists(dst));
    }

    [Fact]
    public void SymbolicLinksAreNotCopied()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        var dir = Path.Combine(src, "dir");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(src, "file.txt"), "real");
        File.WriteAllText(Path.Combine(dir, "inside.txt"), "inside");
        File.CreateSymbolicLink(Path.Combine(src, "link.txt"), "file.txt");
        Directory.CreateSymbolicLink(Path.Combine(src, "linkdir"), "dir");

        var snap = new CopyEngine().Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, resume: false));
        Assert.Equal(2, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        Assert.Equal("real", File.ReadAllText(Path.Combine(dst, "file.txt")));
        Assert.Equal("inside", File.ReadAllText(Path.Combine(dst, "dir", "inside.txt")));
        Assert.False(File.Exists(Path.Combine(dst, "link.txt")));
        Assert.False(Directory.Exists(Path.Combine(dst, "linkdir")));
    }

    [Fact]
    public void LongPathIsCopied()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        var dir = src;
        var part = new string('n', 40);
        for (var i = 0; i < 6; i++)
            dir = Path.Combine(dir, part + i);
        Directory.CreateDirectory(ExtendedPathProbe.ForIo(dir));
        var file = Path.Combine(dir, "f.txt");
        Assert.True(file.Length > 260, $"path length was {file.Length}");
        File.WriteAllText(ExtendedPathProbe.ForIo(file), "long");

        var snap = new CopyEngine().Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, resume: false));
        Assert.Equal(1, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        var copied = Path.Combine(dst, Path.GetRelativePath(src, file));
        Assert.True(copied.Length > 260);
        Assert.Equal("long", File.ReadAllText(ExtendedPathProbe.ForIo(copied)));
    }

    [Fact]
    public void IncludeJunkCopiesOtherwiseExcludedNames()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, ".DS_Store"), "store");
        File.WriteAllText(Path.Combine(src, "Thumbs.db"), "thumb");
        var snap = new CopyEngine().Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, includeJunk: true, resume: false));
        Assert.Equal(2, snap.FilesCopied);
        Assert.Equal("store", File.ReadAllText(Path.Combine(dst, ".DS_Store")));
        Assert.Equal("thumb", File.ReadAllText(Path.Combine(dst, "Thumbs.db")));
    }

    [Fact]
    public async Task FifoIsNotCopiedAndDoesNotHang()
    {
        if (!OperatingSystem.IsLinux())
            return;

        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.txt"), "hi");
        var fifo = Path.Combine(src, "pipe");
        using var mk = Process.Start(new ProcessStartInfo("mkfifo", fifo) { RedirectStandardError = true });
        Assert.NotNull(mk);
        Assert.True(mk!.WaitForExit(5000));
        Assert.Equal(0, mk.ExitCode);

        var engine = new CopyEngine();
        var task = Task.Run(() => engine.Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, resume: false)));
        var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(15))) == task;
        if (!finished)
        {
            engine.Cancel();
            throw new TimeoutException("copy hung while a fifo was in the source");
        }

        var snap = await task;
        Assert.Equal(1, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        Assert.Equal("hi", File.ReadAllText(Path.Combine(dst, "a.txt")));
        Assert.False(File.Exists(Path.Combine(dst, "pipe")));
    }

    [Fact]
    public void ConfigurationClampsWorkersBufferAndRetries()
    {
        var cfg = new CopyConfiguration(_root, _root, workers: 100, bufferMB: 0, retries: 99);
        Assert.Equal(32, cfg.Workers);
        Assert.Equal(1, cfg.BufferMB);
        Assert.Equal(10, cfg.Retries);
        Assert.Equal(1 * 1024 * 1024, cfg.BufferBytes);
        Assert.True(new CopyConfiguration(_root, _root).Verify);
    }

    [Fact]
    public void CorruptedFileAfterWriteIsNotPublished()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        Directory.CreateDirectory(dst);
        var payload = new byte[1500 * 1024];
        new Random(3).NextBytes(payload);
        File.WriteAllBytes(Path.Combine(src, "data.bin"), payload);
        var previous = "previous-contents"u8.ToArray();
        var published = Path.Combine(dst, "data.bin");
        File.WriteAllBytes(published, previous);

        var engine = new CopyEngine
        {
            BeforeVerify = FlipLastByte
        };
        var snap = engine.Run(new CopyConfiguration(src, dst, workers: 1, bufferMB: 1, retries: 0, resume: false));

        Assert.Equal(0, snap.FilesCopied);
        Assert.Equal(1, snap.FilesFailed);
        Assert.Contains("verif", snap.RecentErrors.Single().Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(previous, File.ReadAllBytes(published));
        Assert.Empty(TempFiles(dst));
    }

    [Fact]
    public void VerificationMismatchIsRetried()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        var payload = new byte[64 * 1024];
        new Random(9).NextBytes(payload);
        File.WriteAllBytes(Path.Combine(src, "data.bin"), payload);

        var attempts = 0;
        var engine = new CopyEngine
        {
            BeforeVerify = path =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                    FlipLastByte(path);
            }
        };
        var snap = engine.Run(new CopyConfiguration(src, dst, workers: 1, bufferMB: 1, retries: 1, resume: false));

        Assert.Equal(2, attempts);
        Assert.Equal(1, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        Assert.Equal(payload, File.ReadAllBytes(Path.Combine(dst, "data.bin")));
        Assert.Empty(TempFiles(dst));
    }

    [Fact]
    public void VerifyOffDoesNotReadTheDestinationBack()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        var payload = new byte[32 * 1024];
        new Random(4).NextBytes(payload);
        File.WriteAllBytes(Path.Combine(src, "data.bin"), payload);

        var hooked = 0;
        var engine = new CopyEngine
        {
            BeforeVerify = path =>
            {
                Interlocked.Increment(ref hooked);
                FlipLastByte(path);
            }
        };
        var snap = engine.Run(new CopyConfiguration(src, dst, workers: 1, bufferMB: 1, retries: 0, resume: false, verify: false));

        Assert.Equal(0, hooked);
        Assert.Equal(1, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        Assert.Equal(payload, File.ReadAllBytes(Path.Combine(dst, "data.bin")));
    }

    [Fact]
    public void ManySmallFilesMatchSource()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        const int count = 500;
        for (var i = 0; i < count; i++)
        {
            var dir = Path.Combine(src, "g" + (i % 10));
            Directory.CreateDirectory(dir);
            var size = i % 11 == 0 ? 0 : (i * 977) % (200 * 1024);
            var data = new byte[size];
            if (size > 0)
            {
                data[0] = (byte)i;
                data[size - 1] = (byte)(i >> 8);
                if (size > 2)
                    data[size / 2] = (byte)(i * 3);
            }
            File.WriteAllBytes(Path.Combine(dir, "f" + i + ".bin"), data);
        }

        var snap = new CopyEngine().Run(new CopyConfiguration(src, dst, workers: 8, bufferMB: 8, retries: 0, resume: false));
        Assert.Equal(0, snap.FilesFailed);
        Assert.Equal(count, snap.FilesCopied);
        Assert.Equal(0, snap.FilesSkipped);
        Assert.Equal(FileHashes(src), FileHashes(dst));
        Assert.Empty(TempFiles(dst));
    }

    [Fact]
    public void FinalProgressCallbackIsFinished()
    {
        var src = Path.Combine(_root, "src");
        var dst = Path.Combine(_root, "dst");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.txt"), "a");
        CopyProgressSnapshot? last = null;
        var snap = new CopyEngine().Run(
            new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, resume: false),
            s => last = s);
        Assert.NotNull(last);
        Assert.True(last!.IsFinished);
        Assert.Equal(snap.FilesCopied, last.FilesCopied);
        Assert.Equal(1, snap.FilesCopied);
    }

    [Fact]
    public void TreeHashesMatchSourceIncludingUnicodeSpacesAndEmptyFiles()
    {
        var src = Path.Combine(_root, "src");
        var nested = Path.Combine(src, "sotto cartella", "名前");
        var emptyDir = Path.Combine(nested, "vuoti");
        Directory.CreateDirectory(emptyDir);

        var large = new byte[4 * 1024 * 1024];
        Array.Fill(large, (byte)0xA5);
        File.WriteAllBytes(Path.Combine(src, "large.bin"), large);
        File.WriteAllBytes(Path.Combine(src, "piccolo.dat"), new byte[] { 0x01 });
        File.WriteAllBytes(Path.Combine(src, "vuoto"), Array.Empty<byte>());
        File.WriteAllBytes(Path.Combine(src, "nome con spazi.bin"), "spazi nel nome"u8.ToArray());
        File.WriteAllBytes(Path.Combine(nested, "file èà ß.txt"), "ユニコード èà"u8.ToArray());
        File.WriteAllBytes(Path.Combine(emptyDir, "empty.txt"), Array.Empty<byte>());

        var sourceBefore = FileHashes(src);
        Assert.Equal(6, sourceBefore.Count);

        var dst = Path.Combine(_root, "dst");
        var cfg = new CopyConfiguration(src, dst, workers: 4, bufferMB: 1, retries: 0, resume: true);
        var snap = new CopyEngine().Run(cfg);
        Assert.Equal(6, snap.FilesCopied);
        Assert.Equal(0, snap.FilesFailed);
        Assert.Equal(sourceBefore, FileHashes(dst));
        Assert.Equal(sourceBefore, FileHashes(src));

        var replacement = new byte[48 * 1024];
        Array.Fill(replacement, (byte)0x5A);
        File.WriteAllBytes(Path.Combine(src, "large.bin"), replacement);
        var overwrittenSource = FileHashes(src);
        Assert.NotEqual(sourceBefore["large.bin"], overwrittenSource["large.bin"]);

        var snapOverwrite = new CopyEngine().Run(cfg);
        Assert.Equal(1, snapOverwrite.FilesCopied);
        Assert.Equal(5, snapOverwrite.FilesSkipped);
        Assert.Equal(0, snapOverwrite.FilesFailed);
        Assert.Equal(overwrittenSource, FileHashes(dst));

        File.WriteAllBytes(Path.Combine(dst, "nome con spazi.bin"), "diverso"u8.ToArray());
        var force = new CopyConfiguration(src, dst, workers: 4, bufferMB: 1, retries: 0, resume: false);
        var snapForce = new CopyEngine().Run(force);
        Assert.Equal(6, snapForce.FilesCopied);
        Assert.Equal(0, snapForce.FilesFailed);
        Assert.Equal(overwrittenSource, FileHashes(dst));
        Assert.Equal(overwrittenSource, FileHashes(src));
    }

    [Fact]
    public void UnwritableDestinationRecordsFailureAndWritesNoFile()
    {
        var src = Path.Combine(_root, "src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.txt"), "data");

        var locked = Path.Combine(_root, "locked");
        Directory.CreateDirectory(locked);
        var dst = Path.Combine(locked, "out");
        try
        {
            MakeUnwritable(locked);
            var snap = new CopyEngine().Run(new CopyConfiguration(src, dst, workers: 2, bufferMB: 1, retries: 0));
            Assert.Equal(0, snap.FilesCopied);
            Assert.True(snap.FilesFailed > 0);
            Assert.False(File.Exists(Path.Combine(dst, "a.txt")));
        }
        finally
        {
            RestoreWritable(locked);
        }
    }

    private static void MakeUnwritable(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            RunIcacls(directory, $"/deny \"{user}:(OI)(CI)(W,WD,AD)\"");
            return;
        }

        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    private static void RestoreWritable(string directory)
    {
        if (!Directory.Exists(directory))
            return;
        if (OperatingSystem.IsWindows())
        {
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            RunIcacls(directory, $"/remove:d \"{user}\"");
            return;
        }

        File.SetUnixFileMode(
            directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static void RunIcacls(string directory, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "icacls",
            Arguments = $"\"{directory}\" {arguments}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        });
        Assert.NotNull(process);
        Assert.True(process!.WaitForExit(15000));
        Assert.Equal(0, process.ExitCode);
    }

    private static Dictionary<string, string> FileHashes(string root)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, file);
            using var sha = SHA256.Create();
            using var stream = File.OpenRead(file);
            map[rel] = Convert.ToHexString(sha.ComputeHash(stream));
        }
        return map;
    }

    private static string? ShortPath(string path)
    {
        var buffer = new char[1024];
        var length = GetShortPathName(path, buffer, (uint)buffer.Length);
        if (length == 0 || length > buffer.Length)
            return null;
        var shortPath = new string(buffer, 0, (int)length);
        if (string.Equals(shortPath, path, StringComparison.OrdinalIgnoreCase))
            return null;
        return shortPath;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetShortPathNameW")]
    private static extern uint GetShortPathName(string longPath, char[] shortPath, uint cchBuffer);

    private static void FlipLastByte(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        stream.Position = stream.Length - 1;
        var value = stream.ReadByte();
        stream.Position = stream.Length - 1;
        stream.WriteByte((byte)(value ^ 0xFF));
        stream.Flush(flushToDisk: true);
    }

    private static long Unix(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds();

    private static List<string> TempFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(p => p.EndsWith(".turbocopy.tmp", StringComparison.OrdinalIgnoreCase))
            .ToList();
}

/// <summary>
/// Reaches the same extended-path helper the engine uses, so the test can create a source the process can open.
/// </summary>
file static class ExtendedPathProbe
{
    public static string ForIo(string path) => ExtendedPath.ForIo(path);
}
