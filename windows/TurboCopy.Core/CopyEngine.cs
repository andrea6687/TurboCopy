using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;

namespace TurboCopy.Core;

public sealed class CopyEngine
{
    private const string TmpSuffix = ".turbocopy.tmp";
    private const int MtimeToleranceSec = 2;

    private static readonly HashSet<string> JunkNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".DS_Store",
        ".Spotlight-V100",
        ".Trashes",
        ".TemporaryItems",
        ".fseventsd",
        ".AppleDouble",
        ".AppleDB",
        ".VolumeIcon.icns",
        "Thumbs.db",
        "desktop.ini",
        "$RECYCLE.BIN",
        "System Volume Information"
    };

    private readonly ArrayPool<byte> _copyBuffers = ArrayPool<byte>.Create(32 * 1024 * 1024, 32);
    private EngineState? _active;

    /// <summary>
    /// Test seam. Invoked on the worker after the temporary file is created and before the first read.
    /// </summary>
    internal Action<string>? OnTempFileCreated { get; set; }

    /// <summary>
    /// Test seam. Invoked after the temporary file has been written and closed, before it is read back.
    /// </summary>
    internal Action<string>? BeforeVerify { get; set; }

    public void Cancel() => _active?.SetCancelled();

    public CopyProgressSnapshot Run(CopyConfiguration config, Action<CopyProgressSnapshot>? onProgress = null)
    {
        ArgumentNullException.ThrowIfNull(config);

        var srcLogical = ExtendedPath.Canonical(config.SourcePath);
        var dstLogical = ExtendedPath.Canonical(config.DestinationPath);
        if (ExtendedPath.IsSameOrInside(dstLogical, srcLogical))
            throw new DestinationInsideSourceException();

        var srcIo = ExtendedPath.ForIo(srcLogical);
        var dstIo = ExtendedPath.ForIo(dstLogical);
        if (!Directory.Exists(srcIo))
            throw new SourceNotFoundException(srcLogical);

        var state = new EngineState();
        _active = state;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        using var concurrency = new SemaphoreSlim(config.Workers, config.Workers);
        using var backlog = new SemaphoreSlim(config.Workers * 4, config.Workers * 4);
        using var gate = new WorkGate();

        var acceptTicks = 1;
        Timer? timer = null;
        if (onProgress != null)
        {
            long lastBytes = 0;
            var lastTick = clock.Elapsed.TotalSeconds;
            timer = new Timer(_ =>
            {
                if (Volatile.Read(ref acceptTicks) == 0)
                    return;
                var now = clock.Elapsed.TotalSeconds;
                var dt = Math.Max(now - lastTick, 0.05);
                var cur = state.TotalTransferred();
                var inst = (cur - lastBytes) / dt;
                lastBytes = cur;
                lastTick = now;
                onProgress(state.Snapshot(now, inst));
            }, null, 250, 500);
        }

        Exception? walkError = null;
        try
        {
            Walk(srcIo, srcLogical, dstIo, dstLogical, "", config, state, concurrency, backlog, gate);
        }
        catch (Exception ex)
        {
            walkError = ex;
        }

        gate.Drained.Wait();
        Volatile.Write(ref acceptTicks, 0);
        if (timer != null)
        {
            using var stopped = new ManualResetEvent(false);
            timer.Dispose(stopped);
            stopped.WaitOne();
        }

        state.MarkFinished();
        var final = state.Snapshot(clock.Elapsed.TotalSeconds, 0);
        onProgress?.Invoke(final);
        if (walkError != null)
            throw walkError;
        return final;
    }

    private void Walk(
        string srcIo,
        string srcDisplay,
        string dstIo,
        string dstDisplay,
        string relPrefix,
        CopyConfiguration config,
        EngineState state,
        SemaphoreSlim concurrency,
        SemaphoreSlim backlog,
        WorkGate gate)
    {
        if (state.IsCancelled())
            return;

        if (!config.DryRun)
        {
            try
            {
                Directory.CreateDirectory(dstIo);
            }
            catch (Exception ex)
            {
                state.RecordError(dstDisplay, ex.Message);
                return;
            }
        }

        var subdirs = new List<(string SrcIo, string SrcDisplay, string DstIo, string DstDisplay, string Rel)>();
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(srcIo))
            {
                if (state.IsCancelled())
                    break;

                var name = Path.GetFileName(entry);
                if (string.IsNullOrEmpty(name) || name == "." || name == "..")
                    continue;
                if (IsJunk(name, config.IncludeJunk))
                    continue;

                var childSrcIo = Join(srcIo, name);
                var childDstIo = Join(dstIo, name);
                var childSrcDisplay = Join(srcDisplay, name);
                var childDstDisplay = Join(dstDisplay, name);
                var rel = relPrefix.Length == 0 ? name : relPrefix + Path.DirectorySeparatorChar + name;

                NodeKind kind;
                try
                {
                    kind = Classify(childSrcIo);
                }
                catch (Exception ex)
                {
                    state.RecordError(childSrcDisplay, ex.Message);
                    continue;
                }

                if (kind == NodeKind.Skip)
                    continue;

                if (kind == NodeKind.Directory)
                {
                    if (config.ExcludeSparsebundle && name.EndsWith(".sparsebundle", StringComparison.Ordinal))
                        continue;
                    subdirs.Add((childSrcIo, childSrcDisplay, childDstIo, childDstDisplay, rel));
                    continue;
                }

                FileInfo info;
                try
                {
                    info = new FileInfo(childSrcIo);
                    if (!info.Exists)
                    {
                        state.RecordError(childSrcDisplay, "File not found.");
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    state.RecordError(childSrcDisplay, ex.Message);
                    continue;
                }

                var item = new CopyTaskItem(
                    childSrcIo,
                    childDstIo,
                    childSrcDisplay,
                    rel,
                    info.Length,
                    info.LastWriteTimeUtc);
                state.AddDiscovered();
                Enqueue(item, config, state, concurrency, backlog, gate);
            }
        }
        catch (Exception ex)
        {
            state.RecordError(srcDisplay, ex.Message);
        }

        foreach (var sub in subdirs)
        {
            if (state.IsCancelled())
                break;
            Walk(sub.SrcIo, sub.SrcDisplay, sub.DstIo, sub.DstDisplay, sub.Rel,
                config, state, concurrency, backlog, gate);
        }
    }

    private void Enqueue(
        CopyTaskItem item,
        CopyConfiguration config,
        EngineState state,
        SemaphoreSlim concurrency,
        SemaphoreSlim backlog,
        WorkGate gate)
    {
        backlog.Wait();
        if (state.IsCancelled())
        {
            backlog.Release();
            return;
        }

        gate.Enter();
        try
        {
            Task.Run(() =>
            {
                concurrency.Wait();
                try
                {
                    Execute(item, config, state);
                }
                catch (Exception ex)
                {
                    state.RecordError(item.SrcDisplay, ex.Message);
                }
                finally
                {
                    concurrency.Release();
                    backlog.Release();
                    gate.Leave();
                }
            });
        }
        catch (Exception)
        {
            backlog.Release();
            gate.Leave();
            throw;
        }
    }

    private void Execute(CopyTaskItem item, CopyConfiguration config, EngineState state)
    {
        if (state.IsCancelled())
            return;

        if (config.Resume && ShouldSkip(item))
        {
            state.RecordSkipped(item.Size);
            return;
        }

        if (config.DryRun)
        {
            state.RecordCopied(item.Size);
            return;
        }

        state.BeginFile(item.RelPath);
        try
        {
            var last = UnknownError();
            for (var attempt = 0; attempt <= config.Retries; attempt++)
            {
                if (state.IsCancelled())
                    return;

                var result = CopyFile(item, config, state);
                switch (result.Outcome)
                {
                    case CopyOutcome.Success:
                        state.RecordCopied(item.Size);
                        return;
                    case CopyOutcome.Cancelled:
                        return;
                    default:
                        last = result.Message;
                        if (result.Transient && attempt < config.Retries)
                        {
                            SleepUnlessCancelled(state, attempt);
                            continue;
                        }
                        state.RecordError(item.SrcDisplay, last);
                        return;
                }
            }

            state.RecordError(item.SrcDisplay, last);
        }
        finally
        {
            state.EndFile(item.RelPath);
        }
    }

    private bool ShouldSkip(CopyTaskItem item)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(item.DstIo);
            if (!info.Exists)
                return false;
        }
        catch (Exception)
        {
            return false;
        }

        if (info.Length != item.Size)
            return false;
        return Math.Abs(UnixSeconds(info.LastWriteTimeUtc) - UnixSeconds(item.MtimeUtc)) <= MtimeToleranceSec;
    }

    private CopyAttempt CopyFile(CopyTaskItem item, CopyConfiguration config, EngineState state)
    {
        var bufSize = config.BufferBytes;
        var tmp = item.DstIo + TmpSuffix;
        var buffer = _copyBuffers.Rent(bufSize);
        FileStream? input = null;
        FileStream? output = null;
        IncrementalHash? sourceHash = null;
        long copied = 0;
        var deleteTmp = false;
        try
        {
            input = new FileStream(item.SrcIo, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
            output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.SequentialScan);
            OnTempFileCreated?.Invoke(tmp);
            if (config.Verify)
                sourceHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            while (true)
            {
                if (state.IsCancelled())
                {
                    if (copied > 0)
                        state.AddLiveBytes(-copied);
                    // Keep .turbocopy.tmp. The destination name is created only by rename.
                    return CopyAttempt.Cancelled();
                }

                var n = input.Read(buffer, 0, bufSize);
                if (n == 0)
                    break;
                output.Write(buffer, 0, n);
                sourceHash?.AppendData(buffer.AsSpan(0, n));
                copied += n;
                state.AddLiveBytes(n);
            }

            Close(ref output);
            Close(ref input);

            if (config.Verify)
            {
                if (state.IsCancelled())
                {
                    if (copied > 0)
                        state.AddLiveBytes(-copied);
                    return CopyAttempt.Cancelled();
                }

                BeforeVerify?.Invoke(tmp);
                var expected = sourceHash!.GetHashAndReset();
                var actual = HashWrittenFile(tmp, buffer, bufSize, state);
                if (actual == null)
                {
                    if (copied > 0)
                        state.AddLiveBytes(-copied);
                    return CopyAttempt.Cancelled();
                }

                if (!expected.AsSpan().SequenceEqual(actual))
                {
                    deleteTmp = true;
                    if (copied > 0)
                        state.AddLiveBytes(-copied);
                    return CopyAttempt.VerificationMismatch();
                }
            }

            try
            {
                File.SetLastWriteTimeUtc(tmp, item.MtimeUtc);
            }
            catch (Exception)
            {
                // utimes failure on the Mac engine is ignored; the bytes are already complete.
            }

            File.Move(tmp, item.DstIo, overwrite: true);
            return CopyAttempt.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            deleteTmp = true;
            if (copied > 0)
                state.AddLiveBytes(-copied);
            return CopyAttempt.Failure(ex, IsTransient(ex));
        }
        finally
        {
            sourceHash?.Dispose();
            Close(ref output);
            Close(ref input);
            if (deleteTmp)
                TryDelete(tmp);
            _copyBuffers.Return(buffer);
        }
    }

    private static byte[]? HashWrittenFile(string path, byte[] buffer, int bufSize, EngineState state)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        while (true)
        {
            if (state.IsCancelled())
                return null;
            var n = input.Read(buffer, 0, bufSize);
            if (n == 0)
                break;
            hash.AppendData(buffer.AsSpan(0, n));
        }

        return hash.GetHashAndReset();
    }

    private static void SleepUnlessCancelled(EngineState state, int attempt)
    {
        var seconds = Math.Min(Math.Pow(2, attempt), 8);
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (state.IsCancelled())
                return;
            Thread.Sleep(50);
        }
    }

    private static bool IsJunk(string name, bool includeJunk)
    {
        if (includeJunk)
            return false;
        if (name.StartsWith("._", StringComparison.Ordinal))
            return true;
        if (name.EndsWith(TmpSuffix, StringComparison.OrdinalIgnoreCase))
            return true;
        return JunkNames.Contains(name);
    }

    private static NodeKind Classify(string path)
    {
        if (IsSymlink(path))
            return NodeKind.Skip;

        if (OperatingSystem.IsLinux())
        {
            var kind = LinuxFiles.Kind(path);
            if (kind == LinuxFileKind.Regular)
                return NodeKind.File;
            if (kind == LinuxFileKind.Directory)
                return NodeKind.Directory;
            if (kind == LinuxFileKind.Other)
                return NodeKind.Skip;
        }

        var attr = File.GetAttributes(path);
        if (attr.HasFlag(FileAttributes.ReparsePoint))
            return NodeKind.Skip;
        if (attr.HasFlag(FileAttributes.Directory))
            return NodeKind.Directory;
        return NodeKind.File;
    }

    private static bool IsSymlink(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.LinkTarget != null)
                return true;
            if (OperatingSystem.IsWindows() && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return true;
        }
        catch (Exception)
        {
            return false;
        }
        return false;
    }

    private static bool IsTransient(Exception ex)
    {
        if (ex is not IOException)
            return false;
        var code = ex.HResult & 0xFFFF;
        if (OperatingSystem.IsWindows())
            return code is 32 or 59 or 64 or 121 or 1117 or 1231 or 1232 or 10054 or 10060;
        return code is 5 or 11 or 32 or 101 or 104 or 110 or 113;
    }

    private static long UnixSeconds(DateTime utc) =>
        new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds();

    private static string Join(string dir, string name)
    {
        if (dir.EndsWith('\\') || dir.EndsWith('/'))
            return dir + name;
        return dir + Path.DirectorySeparatorChar + name;
    }

    private static void Close(ref FileStream? stream)
    {
        if (stream == null)
            return;
        try
        {
            stream.Dispose();
        }
        catch (Exception)
        {
        }
        stream = null;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
        }
    }

    private static string VerificationFailedMessage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("it", StringComparison.OrdinalIgnoreCase)
            ? "Verifica del contenuto non riuscita"
            : "Content verification failed";

    private static string UnknownError() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("it", StringComparison.OrdinalIgnoreCase)
            ? "Errore sconosciuto"
            : "Unknown error";

    private sealed class WorkGate : IDisposable
    {
        private readonly object _lock = new();
        private int _pending;
        public ManualResetEventSlim Drained { get; } = new(true);

        public void Dispose() => Drained.Dispose();

        public void Enter()
        {
            lock (_lock)
            {
                _pending++;
                if (_pending == 1)
                    Drained.Reset();
            }
        }

        public void Leave()
        {
            lock (_lock)
            {
                _pending--;
                if (_pending == 0)
                    Drained.Set();
            }
        }
    }

    private enum NodeKind
    {
        Skip,
        Directory,
        File
    }

    private enum CopyOutcome
    {
        Success,
        Cancelled,
        Failure
    }

    private readonly struct CopyAttempt
    {
        public CopyOutcome Outcome { get; init; }
        public string Message { get; init; }
        public bool Transient { get; init; }

        public static CopyAttempt Success() => new() { Outcome = CopyOutcome.Success, Message = "" };
        public static CopyAttempt Cancelled() => new() { Outcome = CopyOutcome.Cancelled, Message = "" };

        public static CopyAttempt Failure(Exception ex, bool transient) => new()
        {
            Outcome = CopyOutcome.Failure,
            Message = string.IsNullOrWhiteSpace(ex.Message) ? UnknownError() : ex.Message,
            Transient = transient
        };

        public static CopyAttempt VerificationMismatch() => new()
        {
            Outcome = CopyOutcome.Failure,
            Message = VerificationFailedMessage(),
            Transient = true
        };
    }

    private sealed class CopyTaskItem
    {
        public CopyTaskItem(string srcIo, string dstIo, string srcDisplay, string relPath, long size, DateTime mtimeUtc)
        {
            SrcIo = srcIo;
            DstIo = dstIo;
            SrcDisplay = srcDisplay;
            RelPath = relPath;
            Size = size;
            MtimeUtc = mtimeUtc;
        }

        public string SrcIo { get; }
        public string DstIo { get; }
        public string SrcDisplay { get; }
        public string RelPath { get; }
        public long Size { get; }
        public DateTime MtimeUtc { get; }
    }

    private sealed class EngineState
    {
        private readonly object _lock = new();
        private int _filesCopied;
        private int _filesSkipped;
        private int _filesFailed;
        private long _bytesCopied;
        private long _bytesSkipped;
        private long _inFlight;
        private int _discovered;
        private readonly HashSet<string> _active = new(StringComparer.Ordinal);
        private readonly List<CopyErrorItem> _errors = new();
        private bool _cancelled;
        private bool _finished;

        public void SetCancelled()
        {
            lock (_lock)
                _cancelled = true;
        }

        public bool IsCancelled()
        {
            lock (_lock)
                return _cancelled;
        }

        public void AddDiscovered()
        {
            lock (_lock)
                _discovered++;
        }

        public void BeginFile(string rel)
        {
            lock (_lock)
                _active.Add(rel);
        }

        public void EndFile(string rel)
        {
            lock (_lock)
                _active.Remove(rel);
        }

        public void AddLiveBytes(long delta)
        {
            lock (_lock)
                _inFlight += delta;
        }

        public void RecordCopied(long size)
        {
            lock (_lock)
            {
                _filesCopied++;
                _bytesCopied += size;
                _inFlight = Math.Max(0, _inFlight - size);
            }
        }

        public void RecordSkipped(long size)
        {
            lock (_lock)
            {
                _filesSkipped++;
                _bytesSkipped += size;
            }
        }

        public void RecordError(string path, string message)
        {
            lock (_lock)
            {
                _filesFailed++;
                if (_errors.Count < 200)
                    _errors.Add(new CopyErrorItem(path, message));
            }
        }

        public void MarkFinished()
        {
            lock (_lock)
                _finished = true;
        }

        public long TotalTransferred()
        {
            lock (_lock)
                return _bytesCopied + _inFlight;
        }

        public CopyProgressSnapshot Snapshot(double elapsed, double instBps)
        {
            lock (_lock)
            {
                var live = _bytesCopied + _inFlight;
                var avg = elapsed > 0.01 ? live / elapsed : 0;
                var active = _active.OrderBy(s => s, StringComparer.Ordinal).Take(8).ToArray();
                return new CopyProgressSnapshot(
                    _filesCopied,
                    _filesSkipped,
                    _filesFailed,
                    live,
                    _bytesSkipped,
                    _discovered,
                    elapsed,
                    Math.Max(0, instBps),
                    Math.Max(0, avg),
                    active,
                    _errors.ToArray(),
                    _finished,
                    _cancelled);
            }
        }
    }
}
