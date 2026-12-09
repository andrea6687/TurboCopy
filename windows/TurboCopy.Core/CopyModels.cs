using System.Globalization;

namespace TurboCopy.Core;

public sealed class CopyConfiguration
{
    public CopyConfiguration(
        string sourcePath,
        string destinationPath,
        int workers = 16,
        int bufferMB = 8,
        int retries = 3,
        bool resume = true,
        bool includeJunk = false,
        bool excludeSparsebundle = false,
        bool dryRun = false,
        bool verify = true)
    {
        SourcePath = sourcePath ?? throw new ArgumentNullException(nameof(sourcePath));
        DestinationPath = destinationPath ?? throw new ArgumentNullException(nameof(destinationPath));
        Workers = Math.Clamp(workers, 1, 32);
        BufferMB = Math.Clamp(bufferMB, 1, 32);
        Retries = Math.Clamp(retries, 0, 10);
        Resume = resume;
        IncludeJunk = includeJunk;
        ExcludeSparsebundle = excludeSparsebundle;
        DryRun = dryRun;
        Verify = verify;
    }

    public string SourcePath { get; }
    public string DestinationPath { get; }
    public int Workers { get; }
    public int BufferMB { get; }
    public int Retries { get; }
    public bool Resume { get; }
    public bool IncludeJunk { get; }
    public bool ExcludeSparsebundle { get; }
    public bool DryRun { get; }
    public bool Verify { get; }

    public int BufferBytes => BufferMB * 1024 * 1024;
}

public sealed class CopyErrorItem
{
    public CopyErrorItem(string path, string message)
    {
        Path = path;
        Message = message;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public string Path { get; }
    public string Message { get; }
}

public sealed class CopyProgressSnapshot
{
    public CopyProgressSnapshot(
        int filesCopied,
        int filesSkipped,
        int filesFailed,
        long bytesCopied,
        long bytesSkipped,
        int discoveredFiles,
        double elapsedSeconds,
        double currentBytesPerSecond,
        double averageBytesPerSecond,
        IReadOnlyList<string> activeFiles,
        IReadOnlyList<CopyErrorItem> recentErrors,
        bool isFinished,
        bool wasCancelled)
    {
        FilesCopied = filesCopied;
        FilesSkipped = filesSkipped;
        FilesFailed = filesFailed;
        BytesCopied = bytesCopied;
        BytesSkipped = bytesSkipped;
        DiscoveredFiles = discoveredFiles;
        ElapsedSeconds = elapsedSeconds;
        CurrentBytesPerSecond = currentBytesPerSecond;
        AverageBytesPerSecond = averageBytesPerSecond;
        ActiveFiles = activeFiles;
        RecentErrors = recentErrors;
        IsFinished = isFinished;
        WasCancelled = wasCancelled;
    }

    public int FilesCopied { get; }
    public int FilesSkipped { get; }
    public int FilesFailed { get; }
    public long BytesCopied { get; }
    public long BytesSkipped { get; }
    public int DiscoveredFiles { get; }
    public double ElapsedSeconds { get; }
    public double CurrentBytesPerSecond { get; }
    public double AverageBytesPerSecond { get; }
    public IReadOnlyList<string> ActiveFiles { get; }
    public IReadOnlyList<CopyErrorItem> RecentErrors { get; }
    public bool IsFinished { get; }
    public bool WasCancelled { get; }
}

public sealed class SourceNotFoundException : Exception
{
    public SourceNotFoundException(string folderPath)
        : base(Format(folderPath))
    {
        FolderPath = folderPath;
    }

    public string FolderPath { get; }

    private static string Format(string path) =>
        IsItalian
            ? $"Cartella sorgente non trovata: {path}"
            : $"Source folder not found: {path}";

    private static bool IsItalian =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("it", StringComparison.OrdinalIgnoreCase);
}

public sealed class DestinationInsideSourceException : Exception
{
    public DestinationInsideSourceException()
        : base(IsItalian
            ? "La destinazione non può trovarsi dentro la cartella sorgente."
            : "The destination cannot be inside the source folder.")
    {
    }

    private static bool IsItalian =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("it", StringComparison.OrdinalIgnoreCase);
}
