using System;
using System.Collections.Generic;

namespace DonDia;

public sealed record DiskSegment(string Label, long Bytes, bool Selected);

internal sealed record DiskBarPart(DiskSegment Segment, double X, double Width);

internal sealed record DiskBarLayout(
    double UsedWidth,
    double ReclaimWidth,
    double FreeWidth,
    IReadOnlyList<DiskBarPart> Parts)
{
    private const double MinReclaimWidth = 4d;

    public static DiskBarLayout Compute(DriveSpace drive, IReadOnlyList<DiskSegment> segments, double width)
    {
        if (drive == null || drive.Total <= 0 || width <= 0d || double.IsNaN(width) || double.IsInfinity(width))
            return new DiskBarLayout(0d, 0d, 0d, Array.Empty<DiskBarPart>());

        long total = drive.Total;
        long free = Math.Clamp(drive.Free, 0L, total);
        long used = total - free;

        double selectedBytes = 0d;
        double lowerTotalBytes = 0d;
        List<DiskSegment>? visible = null;

        if (segments != null)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                var segment = segments[i];
                if (segment.Bytes <= 0) continue;
                visible ??= new List<DiskSegment>(segments.Count);
                visible.Add(segment);
                lowerTotalBytes += segment.Bytes;
                if (segment.Selected) selectedBytes += segment.Bytes;
            }
        }

        double freeWidth = width * ((double)free / total);
        double usedTotalWidth = Math.Max(0d, width - freeWidth);

        double reclaimBytes = Math.Min(selectedBytes, used);
        double reclaimWidth = reclaimBytes > 0d
            ? Math.Min(width * (reclaimBytes / total), usedTotalWidth)
            : 0d;

        if (reclaimBytes > 0d && reclaimWidth < MinReclaimWidth)
            reclaimWidth = Math.Min(MinReclaimWidth, usedTotalWidth);

        double usedWidth = Math.Max(0d, usedTotalWidth - reclaimWidth);

        IReadOnlyList<DiskBarPart> parts;
        if (visible == null || lowerTotalBytes <= 0d)
        {
            parts = Array.Empty<DiskBarPart>();
        }
        else
        {
            var list = new DiskBarPart[visible.Count];
            double x = 0d;
            for (int i = 0; i < visible.Count; i++)
            {
                var segment = visible[i];
                double partWidth = i == visible.Count - 1
                    ? Math.Max(0d, width - x)
                    : width * (segment.Bytes / lowerTotalBytes);
                list[i] = new DiskBarPart(segment, x, partWidth);
                x += partWidth;
            }
            parts = list;
        }

        return new DiskBarLayout(usedWidth, reclaimWidth, freeWidth, parts);
    }

    public static string Describe(DriveSpace drive, IReadOnlyList<DiskSegment> segments)
    {
        if (drive == null) return "";

        string name = (drive.Name ?? "").TrimEnd('\\');
        long free = drive.Total > 0 ? Math.Clamp(drive.Free, 0L, drive.Total) : Math.Max(0L, drive.Free);
        long used = drive.Used;

        bool hasSegments = false;
        long selected = 0L;
        if (segments != null)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                var segment = segments[i];
                if (segment.Bytes <= 0) continue;
                hasSegments = true;
                if (!segment.Selected) continue;
                selected = segment.Bytes >= long.MaxValue - selected ? long.MaxValue : selected + segment.Bytes;
            }
        }

        if (!hasSegments)
            return $"Ổ {name} đang dùng {Format.Bytes(used)}, còn trống {Format.Bytes(free)}";

        long reclaim = Math.Min(selected, used);
        return $"Ổ {name} đang dùng {Format.Bytes(used)}, có thể lấy lại {Format.Bytes(reclaim)}, còn trống {Format.Bytes(free)}";
    }
}
