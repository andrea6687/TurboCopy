using System.IO;

namespace TurboCopy.App;

public sealed class VolumeItem
{
    public VolumeItem(string path, string label)
    {
        Path = path;
        Label = label;
    }

    public string Path { get; }
    public string Label { get; }
}

internal static class VolumeQuery
{
    public static IReadOnlyList<VolumeItem> List()
    {
        var list = new List<VolumeItem>();
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (Exception)
        {
            return list;
        }

        foreach (var drive in drives)
        {
            try
            {
                if (drive.DriveType == DriveType.Network)
                {
                    list.Add(new VolumeItem(drive.Name, drive.Name.TrimEnd('\\')));
                    continue;
                }

                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady)
                    continue;

                var root = drive.Name.TrimEnd('\\');
                var label = drive.VolumeLabel;
                var text = string.IsNullOrWhiteSpace(label) ? root : $"{label} ({root})";
                list.Add(new VolumeItem(drive.Name, text));
            }
            catch (Exception)
            {
            }
        }

        list.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }
}
