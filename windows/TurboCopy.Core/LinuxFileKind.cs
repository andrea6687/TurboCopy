using System.Runtime.InteropServices;
using System.Text;

namespace TurboCopy.Core;

internal enum LinuxFileKind
{
    Unknown,
    Regular,
    Directory,
    Other
}

internal static class LinuxFiles
{
    private const int AtFdcwd = -100;
    private const int AtSymlinkNofollow = 0x100;
    private const uint StatxType = 0x0001;
    private const ushort SIfmt = 0xF000;
    private const ushort SIfreg = 0x8000;
    private const ushort SIfdir = 0x4000;

    private static int _statxState;

    public static LinuxFileKind Kind(string path)
    {
        if (_statxState == 2)
            return LinuxFileKind.Unknown;
        try
        {
            var kind = Stat(path);
            _statxState = 1;
            return kind;
        }
        catch (DllNotFoundException)
        {
            _statxState = 2;
            return LinuxFileKind.Unknown;
        }
        catch (EntryPointNotFoundException)
        {
            _statxState = 2;
            return LinuxFileKind.Unknown;
        }
    }

    private static LinuxFileKind Stat(string path)
    {
        var buf = new byte[256];
        var pathBytes = Encoding.UTF8.GetBytes(path + "\0");
        var rc = statx(AtFdcwd, pathBytes, AtSymlinkNofollow, StatxType, buf);
        if (rc != 0)
            throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));

        // Linux UAPI struct statx: stx_mode is a little-endian u16 at offset 28.
        var mode = BitConverter.ToUInt16(buf, 28);
        var type = (ushort)(mode & SIfmt);
        if (type == SIfreg)
            return LinuxFileKind.Regular;
        if (type == SIfdir)
            return LinuxFileKind.Directory;
        return LinuxFileKind.Other;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int statx(int dirfd, byte[] pathname, int flags, uint mask, byte[] statxbuf);
}
