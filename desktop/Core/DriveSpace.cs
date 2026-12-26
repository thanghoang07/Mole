using System;
using System.IO;
using System.Security;

namespace DonDia;

/// <summary>Capacity snapshot for a single local drive.</summary>
public sealed record DriveSpace(string Name, long Total, long Free)
{
    public long Used => Total > 0 ? Math.Max(0L, Total - Math.Max(0L, Free)) : 0L;

    public bool NearlyFull => Total > 0 && (decimal)Free * 10m < (decimal)Total;

    public static DriveSpace? TryRead(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrWhiteSpace(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
                return null;

            var drive = new DriveInfo(root);
            if (!drive.IsReady) return null;

            return new DriveSpace(drive.Name.TrimEnd('\\'), drive.TotalSize, drive.AvailableFreeSpace);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException
            or NotSupportedException or PathTooLongException or SecurityException)
        {
            return null;
        }
    }
}
