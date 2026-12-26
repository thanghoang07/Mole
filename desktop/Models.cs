using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace DonDia;

public sealed record Tool(
    string Title,
    string ShortTitle,
    string Description,
    string Hint,
    string Action,
    string Command,
    string Icon,
    int Section = 1,
    string? Apply = null,
    string? ExtraLabel = null,
    string? ExtraCommand = null);

public sealed class AppItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Publisher { get; init; }
    public required string Version { get; init; }
    public required string PublisherLine { get; init; }
    public required bool IsStore { get; init; }
    public required string SourceLabel { get; init; }
    public required Brush BadgeBg { get; init; }
    public required Brush BadgeFg { get; init; }
    public required long SizeKb { get; init; }
    public required string SizeText { get; init; }
    public required double SizePercent { get; init; }
    public required string Method { get; init; }

    public override string ToString() => Name;
}

/// <summary>One previewed clean row the user can keep or clean; Id is the CLI's "Section > Label" key.</summary>
public sealed class CleanGroup : ObservableObject
{
    private bool isSelected = true;

    public CleanGroup(string id, string section, string label, long sizeBytes, int items, bool owner)
    {
        Id = id; Section = section; Label = label; SizeBytes = sizeBytes; Items = items; Owner = owner;
    }

    public string Id { get; }
    public string Section { get; }
    public string Label { get; }
    public long SizeBytes { get; }
    public int Items { get; }
    public bool Owner { get; }
    public string SizeText => Owner ? "" : Format.Bytes(SizeBytes);
    public string ItemsText => Owner ? "Dọn bằng lệnh của chính công cụ" : $"{Items} mục";
    public bool IsSelected { get => isSelected; set => Set(ref isSelected, value); }

    public override string ToString() => Label;
}

/// <summary>One chosen clean group after step 2: what happened to it.</summary>
public sealed record CleanResultRow(string Section, string Label, string Text, bool Kept)
{
    public override string ToString() => Label;
}

public sealed class ArtifactItem
{
    public required string FullPath { get; init; }
    public required string RelativePath { get; init; }
    public required long SizeKb { get; init; }
    public required string SizeText { get; init; }

    public override string ToString() => RelativePath;
}

public sealed class ProjectItem
{
    public required string Path { get; init; }
    public required string Name { get; init; }
    public required string DisplayPath { get; init; }
    public required long TotalSizeKb { get; init; }
    public required string TotalSizeText { get; init; }
    public required double SizePercent { get; init; }
    public required int ArtifactCount { get; init; }
    public required string CountBadge { get; init; }
    public required List<ArtifactItem> Artifacts { get; init; }

    public override string ToString() => Name;
}

public sealed class QuickTargetItem
{
    public required string Label { get; init; }
    public required string TargetPath { get; init; }

    public override string ToString() => Label;
}

public sealed class AnalyzeRow
{
    public required string TypeIcon { get; init; }
    public required Brush IconBrush { get; init; }
    public required Brush BarBrush { get; init; }
    public required Visibility CleanableVisibility { get; init; }
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required bool IsDir { get; init; }
    public required long Size { get; init; }
    public required string SizeText { get; init; }
    public required double Percent { get; init; }
    public required string PercentText { get; init; }

    public override string ToString() => Name;
}

public sealed class ProcessRow
{
    public required long PidNumber { get; init; }
    public required string Pid { get; init; }
    public required string Name { get; init; }
    public required double Cpu { get; init; }
    public required double CpuClamped { get; init; }
    public required string CpuText { get; init; }
    public required long MemoryBytes { get; init; }
    public required string MemText { get; init; }

    public override string ToString() => Name;
}

public sealed class DiskStatusItem
{
    public required string Mount { get; init; }
    public required string FsType { get; init; }
    public required Visibility ExternalVisibility { get; init; }
    public required double UsedPercent { get; init; }
    public required string PercentText { get; init; }
    public required string UsageText { get; init; }
    public required Brush BarBrush { get; init; }
    public required string WarningText { get; init; }

    public override string ToString() => Mount;
}

public sealed class NetStatusItem
{
    public required string Name { get; init; }
    public required string Ip { get; init; }
    public required string RxText { get; init; }
    public required string TxText { get; init; }

    public override string ToString() => Name;
}

public sealed class OptimizeCardItem
{
    public required string Icon { get; init; }
    public required string Title { get; init; }
    public required string Details { get; init; }
    public required string BadgeText { get; init; }
    public required Brush BadgeBg { get; init; }
    public required Brush BadgeFg { get; init; }
    /// <summary>The CLI skipped this step for lack of rights; the card offers an elevated relaunch.</summary>
    public bool NeedsAdmin { get; init; }

    public override string ToString() => Title;
}
