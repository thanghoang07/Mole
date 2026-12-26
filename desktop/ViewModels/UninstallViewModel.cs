using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DonDia;

public sealed class UninstallViewModel : PageViewModel
{
    private readonly ScanSlot scan = new();
    private readonly PageAction previewAction;
    private readonly PageAction[] repreviewSecondary;
    private bool loaded;
    private bool loading;
    private bool listEnabled = true;
    private List<AppItem> all = new();
    private IReadOnlyList<AppItem> apps = Array.Empty<AppItem>();
    private AppItem? selected;
    private string? previewedId;
    private string searchText = "";
    private int sourceIndex = UninstallCatalog.SourceAll;
    private int sortIndex = UninstallCatalog.SortBySize;
    private string summaryCount = "Đang tải danh sách ứng dụng…";
    private string summarySize = "";
    private string previewLog = "Chọn ứng dụng rồi nhấn 'Xem trước' để kiểm tra lệnh gỡ và các thư mục còn sót.";

    public UninstallViewModel(IAppHost host) : base(host)
    {
        RefreshCommand = Command(() => _ = LoadAsync(forceRefresh: true), () => !loading && !Gate.IsBusy);
        PreviewCommand = Command(() => _ = RunAsync(ToolCommand.UninstallPreview), () => selected != null && !Gate.IsBusy);
        ApplyCommand = Command(Apply, () => selected != null && !Gate.IsBusy && previewedId == selected.Id);

        previewAction = new PageAction("Xem trước", PreviewCommand, ActionKind.Safe);
        repreviewSecondary = new[] { new PageAction("Xem trước lại", PreviewCommand, ActionKind.Safe) };
    }

    public RelayCommand RefreshCommand { get; }
    public override System.Windows.Input.ICommand RefreshShortcut => RefreshCommand;
    public RelayCommand PreviewCommand { get; }
    public RelayCommand ApplyCommand { get; }

    public IReadOnlyList<AppItem> Apps { get => apps; private set => Set(ref apps, value); }
    public int TotalCount => all.Count;
    public bool IsLoading
    {
        get => loading;
        private set
        {
            if (!Set(ref loading, value)) return;
            RefreshCommands();
            ActionsChanged();
        }
    }
    public bool IsListEnabled { get => listEnabled; private set => Set(ref listEnabled, value); }
    public string SummaryCount { get => summaryCount; private set => Set(ref summaryCount, value); }
    public string SummarySize { get => summarySize; private set => Set(ref summarySize, value); }
    public string PreviewLog { get => previewLog; private set => Set(ref previewLog, value); }

    public string SearchText { get => searchText; set { if (Set(ref searchText, value ?? "")) ApplyFilter(); } }
    public int SourceIndex { get => sourceIndex; set { if (Set(ref sourceIndex, value)) ApplyFilter(); } }
    public int SortIndex { get => sortIndex; set { if (Set(ref sortIndex, value)) ApplyFilter(); } }

    private bool IsSelectedPreviewed => selected != null && previewedId == selected.Id;

    public override PageAction? PrimaryAction
    {
        get
        {
            if (selected == null) return null;
            if (!IsSelectedPreviewed) return previewAction;
            var name = string.IsNullOrWhiteSpace(selected.Name) ? "ứng dụng" : selected.Name;
            return new PageAction($"Gỡ {name}…", ApplyCommand, ActionKind.Danger);
        }
    }

    public override IReadOnlyList<PageAction> SecondaryActions =>
        IsSelectedPreviewed ? repreviewSecondary : Array.Empty<PageAction>();

    public override string? ActionHint => selected switch
    {
        null when loading => "Đang quét…",
        null => "Chọn một ứng dụng ở danh sách",
        _ when IsSelectedPreviewed => $"Đã xem trước {selected.Name}",
        _ => "Xem trước không thay đổi gì trên máy"
    };

    public AppItem? SelectedApp
    {
        get => selected;
        set
        {
            if (!Set(ref selected, value)) return;
            RaiseDetails();
            RefreshCommands();
            ActionsChanged();
            if (value != null && previewedId != value.Id && !Gate.IsBusy)
                PreviewLog = $"Nhấn 'Xem trước' để kiểm tra trình gỡ và các thư mục còn sót của {value.Name}.";
        }
    }

    public string DetailName => selected?.Name ?? "Chọn một ứng dụng";
    public string DetailPublisher => selected?.PublisherLine ?? "Nhấp vào ứng dụng bên trái để xem chi tiết và xem trước quá trình gỡ.";
    public string DetailSize => selected?.SizeText ?? "—";
    public string DetailSource => selected == null ? "—" : selected.IsStore ? "Microsoft Store (AppX)" : "Windows Desktop (Win32)";
    public string DetailMethod => selected?.Method ?? "—";

    protected override void OnActivated()
    {
        if (!loaded && !loading) _ = LoadAsync(forceRefresh: false);
        else if (loading) Host.Report("Đang tải danh sách ứng dụng đã cài… (có thể chuyển tab tự do)", StatusKind.Busy);
        else Host.Report($"Đã sẵn sàng ({all.Count} ứng dụng).", StatusKind.Ready);
    }

    public override void Shutdown()
    {
        scan.Stop();
        IsLoading = false;
    }

    internal void MarkPreviewed(string id)
    {
        previewedId = id;
        RefreshCommands();
        ActionsChanged();
    }

    private async Task LoadAsync(bool forceRefresh)
    {
        int loadId = scan.Begin();
        previewedId = null;
        IsLoading = true;
        RefreshCommands();
        ActionsChanged();
        if (forceRefresh || !loaded)
        {
            SummaryCount = "Đang quét danh sách ứng dụng Windows…";
            SummarySize = "";
            _ = ShowElapsedAsync(() => loading && scan.IsCurrent(loadId),
                elapsed => SummaryCount = $"Đang quét danh sách ứng dụng Windows… {elapsed}");
        }
        ReportIfActive("Đang quét danh sách ứng dụng… (có thể chuyển tab tự do)", StatusKind.Busy);

        try
        {
            var process = MoleProcess.Start(MoleProcess.Bridge(ToolCommand.UninstallList, forceRefresh ? "rescan" : null));
            if (!scan.Attach(loadId, process)) return;

            string? json = null;
            var errors = await MoleProcess.PumpAsync(process, line =>
            {
                if (line.StartsWith(MoleProcess.JsonMarker, StringComparison.Ordinal))
                    json = line.Substring(MoleProcess.JsonMarker.Length);
            }, () => scan.IsCurrent(loadId));
            if (!scan.IsCurrent(loadId)) return;

            if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(json))
            {
                IsLoading = false; // the filter waits for the finished list
                LoadJson(json);
                loaded = true;
                ReportIfActive($"Đã tải {all.Count} ứng dụng.", StatusKind.Ready);
            }
            else
            {
                SummaryCount = "Không tải được danh sách ứng dụng.";
                SummarySize = string.IsNullOrWhiteSpace(errors) ? "" : errors.Trim();
                ReportIfActive("Không thể tải danh sách ứng dụng.", StatusKind.Error);
            }
        }
        catch (Exception ex)
        {
            if (scan.IsCurrent(loadId))
            {
                SummaryCount = "Lỗi khi quét ứng dụng.";
                SummarySize = ex.Message;
                ReportIfActive("Lỗi khi quét danh sách ứng dụng.", StatusKind.Error);
            }
        }
        finally
        {
            if (scan.IsCurrent(loadId))
            {
                scan.Complete(loadId);
                IsLoading = false;
            }
        }
    }

    internal void LoadJson(string json)
    {
        all = UninstallCatalog.Parse(json);
        previewedId = null;
        ApplyFilter();
        RefreshCommands();
        ActionsChanged();
    }

    private void ApplyFilter()
    {
        // While scanning, keep the scan message; LoadJson applies the typed filter to the finished list.
        if (loading) return;
        var list = UninstallCatalog.Filter(all, searchText, sourceIndex, sortIndex);
        Apps = list;
        if (selected != null && !list.Contains(selected))
            SelectedApp = null;
        long totalBytes = list.Sum(a => a.SizeKb) * 1024L;
        SummaryCount = list.Count == all.Count
            ? $"{list.Count} ứng dụng đã cài"
            : $"Hiển thị {list.Count} / {all.Count} ứng dụng";
        SummarySize = totalBytes > 0 ? $"Tổng dung lượng ước tính: {Format.Bytes(totalBytes)}" : "";
        Raise(nameof(TotalCount));
        RefreshCommands();
        ActionsChanged();
    }

    private void Apply()
    {
        if (selected is not { } app || previewedId != app.Id || Gate.IsBusy) return;
        if (!Host.Confirm($"Gỡ ứng dụng '{app.Name}' ({app.Method}) và xử lý thư mục còn sót?")) return;
        _ = RunAsync(ToolCommand.UninstallApply, app);
    }

    private async Task RunAsync(string command, AppItem? target = null)
    {
        var app = target ?? selected;
        if (app == null) return;
        bool isApply = command == ToolCommand.UninstallApply;
        // Only a real uninstall locks the sidebar; a read-only preview lets the user browse.
        if (!Gate.TryEnter(cancellable: !isApply, lockNavigation: isApply)) return;
        IsListEnabled = !isApply;
        previewedId = null;
        RefreshCommands();
        ActionsChanged();

        PreviewLog = (isApply ? $"Đang gỡ ứng dụng {app.Name}…" : $"Đang xem trước quá trình gỡ {app.Name}…") + Environment.NewLine;
        Host.Report(isApply ? $"Đang gỡ {app.Name}…" : $"Đang xem trước {app.Name}…", StatusKind.Busy);

        try
        {
            using var process = MoleProcess.Start(MoleProcess.Bridge(command, app.Id));
            Gate.Attach(process);

            string resultLine = "";
            var errors = await MoleProcess.PumpAsync(process,
                line => {
                    if (line.StartsWith("===RESULT===", StringComparison.Ordinal)) resultLine = line;
                    else PreviewLog += MoleProcess.StripAnsi(line) + Environment.NewLine;
                });
            if (!string.IsNullOrWhiteSpace(errors)) PreviewLog += errors + Environment.NewLine;

            bool ok = !Gate.Stopped && process.ExitCode == 0 && string.IsNullOrWhiteSpace(errors);
            ok &= CliOutcome.OperationSucceeded(resultLine, preview: !isApply);
            FinishRun(app, isApply, Gate.Stopped, ok);
        }
        catch (Exception ex)
        {
            FinishRun(app, isApply, Gate.Stopped, ok: false, error: ex.Message);
        }
        finally
        {
            IsListEnabled = true;
            Gate.Exit();
        }
    }

    internal void FinishRun(AppItem app, bool isApply, bool stopped, bool ok, string? error = null)
    {
        if (!isApply && stopped)
        {
            previewedId = null;
            RefreshCommands();
            ActionsChanged();
            PreviewLog += "Đã hủy xem trước." + Environment.NewLine;
            Host.Report("Đã hủy xem trước.", StatusKind.Info);
            return;
        }
        if (error != null)
        {
            PreviewLog += error + Environment.NewLine;
            Host.Report("Không thể hoàn tất thao tác.", StatusKind.Error);
            return;
        }
        if (!isApply && ok)
        {
            MarkPreviewed(app.Id);
            Host.Report($"Đã xem trước {app.Name}.", StatusKind.Success);
        }
        else if (isApply && ok)
        {
            previewedId = null;
            all.RemoveAll(a => a.Id == app.Id);
            ApplyFilter();
            Host.DiskChanged();
            PreviewLog += Environment.NewLine + $"✓ Đã gỡ '{app.Name}' thành công.";
            Host.Report($"Đã gỡ '{app.Name}' thành công.", StatusKind.Success);
        }
        else
        {
            Host.Report("Thao tác chưa hoàn tất. Xem chi tiết trong khung nhật ký bên phải.", StatusKind.Error);
        }
    }

    private void RaiseDetails()
    {
        Raise(nameof(DetailName));
        Raise(nameof(DetailPublisher));
        Raise(nameof(DetailSize));
        Raise(nameof(DetailSource));
        Raise(nameof(DetailMethod));
    }
}
