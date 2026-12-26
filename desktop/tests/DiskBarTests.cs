using System;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using Xunit;

namespace DonDia.Tests;

public class DiskBarTests
{
    private const double Width = 1000d;
    private const long GB = 1024L * 1024 * 1024;

    [Fact]
    public void ComputesProportionalWidths()
    {
        var drive = new DriveSpace("C:", Total: 1000, Free: 200);
        var segments = new[] { new DiskSegment("Trình duyệt", 100, Selected: true) };

        var layout = DiskBarLayout.Compute(drive, segments, Width);

        Assert.Equal(700d, layout.UsedWidth, precision: 6);
        Assert.Equal(100d, layout.ReclaimWidth, precision: 6);
        Assert.Equal(200d, layout.FreeWidth, precision: 6);
    }

    [Fact]
    public void TinySelectedSegmentRaisesReclaimWidthToFourPixelsFromUsed()
    {
        var drive = new DriveSpace("C:", Total: 1_000_000, Free: 200_000);
        var segments = new[] { new DiskSegment("Tệp nhỏ", 1, Selected: true) };

        var layout = DiskBarLayout.Compute(drive, segments, Width);

        Assert.Equal(4d, layout.ReclaimWidth, precision: 6);
        Assert.Equal(796d, layout.UsedWidth, precision: 6);
        Assert.Equal(200d, layout.FreeWidth, precision: 6);
        Assert.Equal(Width, layout.UsedWidth + layout.ReclaimWidth + layout.FreeWidth, precision: 6);
    }

    [Fact]
    public void EmptyOrAllUnselectedSegmentsProduceZeroReclaimWidth()
    {
        var drive = new DriveSpace("C:", Total: 1000, Free: 200);

        var empty = DiskBarLayout.Compute(drive, Array.Empty<DiskSegment>(), Width);
        Assert.Equal(800d, empty.UsedWidth, precision: 6);
        Assert.Equal(0d, empty.ReclaimWidth, precision: 6);
        Assert.Equal(200d, empty.FreeWidth, precision: 6);
        Assert.Empty(empty.Parts);

        var unselected = new[]
        {
            new DiskSegment("Trình duyệt", 300, Selected: false),
            new DiskSegment("Lập trình", 100, Selected: false),
        };
        var allOff = DiskBarLayout.Compute(drive, unselected, Width);
        Assert.Equal(800d, allOff.UsedWidth, precision: 6);
        Assert.Equal(0d, allOff.ReclaimWidth, precision: 6);
        Assert.Equal(200d, allOff.FreeWidth, precision: 6);
        Assert.Equal(2, allOff.Parts.Count);
        Assert.Equal(750d, allOff.Parts[0].Width, precision: 6);
        Assert.Equal(250d, allOff.Parts[1].Width, precision: 6);
    }

    [Fact]
    public void SelectedEstimateLargerThanUsedClampsToUsed()
    {
        var drive = new DriveSpace("C:", Total: 1000, Free: 200);
        var segments = new[] { new DiskSegment("Lớn hơn đang dùng", 5000, Selected: true) };

        var layout = DiskBarLayout.Compute(drive, segments, Width);

        Assert.Equal(0d, layout.UsedWidth, precision: 6);
        Assert.Equal(800d, layout.ReclaimWidth, precision: 6);
        Assert.Equal(200d, layout.FreeWidth, precision: 6);
    }

    [Fact]
    public void ZeroTotalOrZeroWidthReturnsZeroWidthsWithoutThrowing()
    {
        var segments = new[] { new DiskSegment("Trình duyệt", 100, Selected: true) };

        var zeroTotal = DiskBarLayout.Compute(new DriveSpace("C:", Total: 0, Free: 0), segments, Width);
        Assert.Equal(0d, zeroTotal.UsedWidth);
        Assert.Equal(0d, zeroTotal.ReclaimWidth);
        Assert.Equal(0d, zeroTotal.FreeWidth);
        Assert.Empty(zeroTotal.Parts);

        var zeroWidth = DiskBarLayout.Compute(new DriveSpace("C:", Total: 1000, Free: 200), segments, 0d);
        Assert.Equal(0d, zeroWidth.UsedWidth);
        Assert.Equal(0d, zeroWidth.ReclaimWidth);
        Assert.Equal(0d, zeroWidth.FreeWidth);
        Assert.Empty(zeroWidth.Parts);
    }

    [Fact]
    public void LowerTierLaysOutPositiveSegmentsProportionallyAndSkipsZeroByteSegments()
    {
        var drive = new DriveSpace("C:", Total: 1000, Free: 200);
        var segments = new[]
        {
            new DiskSegment("Trình duyệt", 300, Selected: true),
            new DiskSegment("Không ước tính", 0, Selected: true),
            new DiskSegment("Lập trình", 100, Selected: false),
        };

        var layout = DiskBarLayout.Compute(drive, segments, Width);

        Assert.Equal(2, layout.Parts.Count);
        Assert.Equal("Trình duyệt", layout.Parts[0].Segment.Label);
        Assert.Equal(0d, layout.Parts[0].X, precision: 6);
        Assert.Equal(750d, layout.Parts[0].Width, precision: 6);

        Assert.Equal("Lập trình", layout.Parts[1].Segment.Label);
        Assert.Equal(750d, layout.Parts[1].X, precision: 6);
        Assert.Equal(250d, layout.Parts[1].Width, precision: 6);
    }

    [Fact]
    public void DescribeFormatsVietnameseSentenceWithAndWithoutSegments()
    {
        using var _ = new CultureScope("vi-VN");
        var drive = new DriveSpace("C:", Total: 238L * GB, Free: 37L * GB);
        var segments = new[]
        {
            new DiskSegment("Trình duyệt", (long)Math.Round(1.20 * GB), Selected: true),
            new DiskSegment("Lập trình", (long)Math.Round(0.90 * GB), Selected: true),
            new DiskSegment("Bỏ chọn", (long)Math.Round(0.50 * GB), Selected: false),
        };

        Assert.Equal(
            "Ổ C: đang dùng 201,00 GB, có thể lấy lại 2,10 GB, còn trống 37,00 GB",
            DiskBarLayout.Describe(drive, segments));

        Assert.Equal(
            "Ổ C: đang dùng 201,00 GB, còn trống 37,00 GB",
            DiskBarLayout.Describe(drive, Array.Empty<DiskSegment>()));
    }

    [Fact]
    public void DriveSpaceTryReadReturnsNullForUncAndEmptyPaths()
    {
        Assert.Null(DriveSpace.TryRead(@"\\server\share\x"));
        Assert.Null(DriveSpace.TryRead(""));
    }

    [Fact]
    public void DriveSpaceComputesUsedAndNearlyFullThreshold()
    {
        var full = new DriveSpace("C:", Total: 1000, Free: 99);
        Assert.Equal(901L, full.Used);
        Assert.True(full.NearlyFull);

        var boundary = new DriveSpace("C:", Total: 1000, Free: 100);
        Assert.Equal(900L, boundary.Used);
        Assert.False(boundary.NearlyFull);

        var empty = new DriveSpace("C:", Total: 0, Free: 0);
        Assert.Equal(0L, empty.Used);
        Assert.False(empty.NearlyFull);
    }

    [Fact]
    public void ControlMeasuresFinitelyAndExposesDescriptionThroughAutomationPeer()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var _ = new CultureScope("vi-VN");
                var drive = new DriveSpace("C:", Total: 238L * GB, Free: 37L * GB);
                var bar = new DiskBar { Drive = drive };

                bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(double.IsFinite(bar.DesiredSize.Width) && bar.DesiredSize.Width > 0d);
                Assert.Equal(18d, bar.DesiredSize.Height);

                var peer = UIElementAutomationPeer.CreatePeerForElement(bar);
                Assert.NotNull(peer);
                Assert.Equal("Ổ C: đang dùng 201,00 GB, còn trống 37,00 GB", peer!.GetName());

                bar.Segments = new[] { new DiskSegment("Trình duyệt", (long)Math.Round(2.10 * GB), Selected: true) };
                bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.Equal(72d, bar.DesiredSize.Height);
                Assert.Equal("Ổ C: đang dùng 201,00 GB, có thể lấy lại 2,10 GB, còn trống 37,00 GB", peer.GetName());

                bar.IsReleased = true;
                bar.IsReleased = false;
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
