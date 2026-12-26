# Kế hoạch triển khai: thanh ổ đĩa làm trung tâm

> **For agentic workers:** Thực hiện từng task theo thứ tự. Vai trò theo `CLAUDE.local.md`: Antigravity viết code và test, Codex review, Claude chạy test, đọc diff và commit. Không dùng subagent-driven-development hay executing-plans.

**Goal:** GUI trả lời ngay "dọn xong lấy lại bao nhiêu", với một thanh ổ đĩa hai tầng và một chỗ duy nhất cho hành động chính.

**Architecture:** Mỗi trang khai báo hành động của mình (`PageAction`); một `ActionBarViewModel` chung chọn nút nào hiện và khóa nút đỏ 600 ms. Phép tính của thanh ổ đĩa nằm trong `Core/DiskBarLayout.cs` (thuần, test được), control `Ui/DiskBar.cs` chỉ vẽ. Trang chưa chuyển sang cách mới vẫn giữ nút cũ, nên app chạy được sau mỗi task.

**Tech Stack:** WPF, net10.0-windows, xUnit. Không thêm thư viện.

**Spec:** [2026-12-26-ui-disk-bar-design.md](2026-12-26-ui-disk-bar-design.md)

## Ràng buộc chung

- Chỉ sửa trong `desktop/`. Không sửa `tools.ps1`, `bin/`, `lib/`, `cmd/`.
- Không nới điều kiện khóa: rời trang rồi quay lại phải quét lại; lần chạy mới khóa bước xóa; Gỡ ứng dụng và Dọn dự án phải xem trước đúng mục đang chọn. Hộp xác nhận mặc định "Không".
- Màu khai báo ở cả `Ui/Styles.xaml` và `Ui/Palette.cs`, cùng tên, cùng mã.
- Nút có biểu tượng kèm chữ: `FontFamily="Segoe UI, Segoe Fluent Icons, Segoe MDL2 Assets"`, đúng thứ tự.
- Chữ tối thiểu 12. Bahnschrift chỉ cho dung lượng và phần trăm: `Bahnschrift, Segoe UI`.
- Đơn vị hiển thị KB, MB, GB, chia theo 1024. Không nối thông tin bằng " · ".
- F5, Ctrl+F và Esc giữ nguyên tác dụng. Dùng được ở 900 x 560.
- Giữ BOM và kiểu xuống dòng hiện có của từng tệp.

**Lệnh kiểm tra dùng cho mọi task** (Claude chạy, vì `agy` không được chạy lệnh):

```powershell
dotnet test desktop/tests/DonDia.Tests.csproj --nologo
```

Mỗi task: `agy` viết test và code, Claude chạy lệnh trên và chụp ảnh trang bằng `DONDIA_SNAPSHOT_DIR`, Codex review, `agy` sửa các lỗi có thật, Claude chạy lại. Để chắc test mới có tác dụng, Claude tạm bỏ đoạn logic tương ứng và xem test đó đỏ.

**Commit:** một commit cho mỗi giai đoạn, trên `my-gui`, không push. Dòng cuối: `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`.

## Review Focus

1. **Bấm đúp "Quét"**: nút "Hủy" hiện đúng chỗ đó và cú bấm thứ hai hủy luôn lần quét. Nút Hủy cũng phải bị khóa 600 ms (Task 2).
2. **Nhấn Enter hai lần**: focus còn ở chỗ nút "Quét" khi nút đỏ xuất hiện. Nút đỏ là control riêng, không nhận focus thay (Task 2).
3. **Tick và bỏ tick liên tục**: nhãn nút đỏ đổi số nhưng không được khóa lại 600 ms mỗi lần (Task 2).
4. **Ước tính lớn hơn dung lượng đang dùng, ổ có tổng bằng 0, hoặc dự án ở ổ mạng**: thanh không vẽ số âm, không làm app dừng (Task 3, Task 6).
5. **Sửa thư mục bảo vệ sau khi quét**: kết quả quét cũ không còn đúng, phải quét lại mới dọn được (Task 4).

---

## Giai đoạn 1: Nền

### Task 1: Màu, chữ, nút và đơn vị

**Files:** Modify `Ui/Styles.xaml`, `Ui/Palette.cs`, `Core/Json.cs`, `ViewModels/OverviewViewModel.cs` (chữ GiB), `tests/LogicTests.cs`, `tests/ViewModelTests.cs`, `tests/ViewSmokeTests.cs`.

**Produces:** brush ở cả hai nơi:

| Tên | Mã | Tên | Mã |
|---|---|---|---|
| `Canvas` | `#F3F6F5` | `Action` | `#1D5B4F` |
| `Ink` | `#18302B` | `ActionHover` | `#174A40` |
| `InkSoft` | `#52665F` | `Danger` | `#B3261E` |
| `Used` | `#5B7A8C` | `DangerHover` | `#8F1E18` |
| `Reclaimable` | `#D9A21B` | `Line` | `#D3DDDA` |
| `Free` | `#DCE5E2` | | |

- [ ] **Test** `PaletteTests.TextPairsAreReadable` (`[Theory]`, tính tương phản WCAG từ `Palette`): `Ink`/`Canvas`, `InkSoft`/`Canvas`, `InkSoft`/trắng, `Ink`/`Reclaimable`, trắng/`Action`, trắng/`ActionHover`, trắng/`Danger`, trắng/`DangerHover`, `Danger`/`Canvas` đều `>= 4.5`.
- [ ] **Test** sửa `FormatsBytes`: `1536` là `"2 KB"`, `1048576` là `"1.0 MB"`, thêm `3221225472` là `"3.00 GB"`. Sửa các mong đợi khác có `KiB`.
- [ ] **Code** `Format.Bytes` ghi `GB`, `MB`, `KB`. Các chuỗi `GiB` trong `OverviewViewModel` đổi thành `GB`.
- [ ] **Code** `Styles.xaml`: `WindowBackground` dùng mã của `Canvas`; `PrimaryBtn` nền `Action`; `DangerBtn` nền `Danger`; xóa `AccentBtn`, nơi dùng chuyển sang `PrimaryBtn`; `CornerRadius` của mọi nút và ô nhập là 4, nút cao 34. Nút tắt dùng nền `Free`, chữ `InkSoft`.
- [ ] **Code** `FocusVisualStyle` chung cho nút, `ComboBox`, `CheckBox`, dòng danh sách và mục menu: khung 2 px `Action`, cách 2 px.
- [ ] **Code** style mặc định cho `ComboBox` và `ComboBoxItem`: nền trắng, viền 1 px `Line`, bo góc 4, mũi tên `&#xE70D;`, mục đang chọn nền `Free`. Giữ `PART_Popup` để phím mũi tên, Alt+Down và Esc vẫn hoạt động.
- [ ] **Code** style chữ dùng chung: `PageTitle` 22, `BodyText` 13, `Caption` 12 `InkSoft`, `SizeText` Bahnschrift 13, `SizeHero` Bahnschrift 34.

### Task 2: Thanh hành động và menu trái

**Files:** Create `ViewModels/PageAction.cs`, `ViewModels/ActionBarViewModel.cs`, `ViewModels/LogPageViewModel.cs`. Modify `ViewModels/PageViewModel.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `Models.cs`. Test: create `tests/ActionBarTests.cs`.

**Produces:**

```csharp
public enum ActionKind { Safe, Danger }
public sealed record PageAction(string Label, RelayCommand Command, ActionKind Kind = ActionKind.Safe);

// PageViewModel
public virtual PageAction? PrimaryAction => null;
public virtual IReadOnlyList<PageAction> SecondaryActions => Array.Empty<PageAction>();
public virtual string? ActionHint => null;
protected void ActionsChanged();   // Raise cho cả ba thuộc tính trên

public sealed class ActionBarViewModel : ObservableObject
{
    public ActionBarViewModel(TaskGate gate, Func<TimeSpan, Task>? delay = null); // mặc định Task.Delay
    public PageViewModel? Page { get; set; }
    public PageAction? SafeAction { get; }
    public PageAction? DangerAction { get; }
    public bool ShowCancel { get; }              // gate.IsBusy && gate.Cancellable
    public IReadOnlyList<PageAction> Secondary { get; }
    public string? Hint { get; }
    public RelayCommand RunSafe { get; }
    public RelayCommand RunDanger { get; }
    public RelayCommand Cancel { get; }
}

public sealed class LogPageViewModel : PageViewModel  // Lịch sử, Quản lý CLI
{
    public LogPageViewModel(IAppHost host, Tool tool);
}
```

- [ ] **Test** `ActionBarTests` (truyền `delay` trả về một `TaskCompletionSource` điều khiển được):
  - `DangerStaysLockedUntilTheDelayEnds`: trang đổi từ Safe sang Danger thì `RunDanger.CanExecute(null)` là `false`; hoàn tất delay thì `true`. Delay được gọi với `TimeSpan.FromMilliseconds(600)`.
  - `CancelIsLockedTheSameWay`: gate vừa bận thì `Cancel` bị khóa cho tới khi hết delay.
  - `ANewDangerLabelDoesNotLockAgain`: nhãn đổi từ `"Dọn 2,10 GB…"` sang `"Dọn 1,20 GB…"` không gọi delay lần nữa.
  - `AnOldDelayDoesNotUnlockANewDangerAction`: Danger, Safe, Danger; delay thứ nhất xong nhưng thứ hai chưa thì vẫn khóa.
  - `BusyHidesPageActions`: gate bận thì `SafeAction`, `DangerAction` là `null`.
  - `SwitchingPagesUsesTheNewPagesActions`: trang cũ báo thay đổi sau khi đổi trang không ảnh hưởng thanh.
- [ ] **Test** `LogPageOffersItsToolActions`: với CLI, nút chính là `"Phiên bản và trợ giúp"` (Safe); nút phụ là `"Cập nhật CLI cài riêng…"` (Safe) và `"Gỡ CLI cài riêng…"` (Danger). Với Lịch sử, nút chính là `"Đọc lịch sử"`. `ConfirmAnswer = false` thì cập nhật không chạy gì.
- [ ] **Code** ba lớp trên. `ActionBarViewModel` tăng một số thứ tự mỗi lần khóa để bỏ qua delay cũ. Câu hỏi xác nhận cập nhật CLI chuyển từ `RunExtra` sang `LogPageViewModel`.
- [ ] **Code** `MainWindow.xaml`: cột menu rộng 168, mỗi mục là biểu tượng và `ShortTitle` trên một dòng; bỏ logo gradient; dòng cuối "Quyền: Chuẩn" hoặc "Quyền: Quản trị". Hàng cuối của vùng nội dung là thanh hành động, đường kẻ `Line` phía trên, không cuộn. Bên trái: `Hint` 13 `Ink`, dưới là dòng `Status` 12 `InkSoft`. Bên phải theo thứ tự: `ToggleLogBtn`, các nút phụ, rồi một ô chứa ba nút riêng `Hủy`, Safe, Danger, mỗi lúc hiện tối đa một. Nút phụ loại Danger có chữ màu `Danger`. Nhãn dài hơn 220 px thì cắt bằng dấu ba chấm, `ToolTip` giữ đủ chữ.
- [ ] **Code** Khi nút đang giữ focus bị ẩn, chuyển focus về vùng nội dung trang, không sang nút vừa hiện. Không đặt `IsDefault` cho nút nào.
- [ ] **Code** `MainWindow.xaml.cs`: bỏ `Scan`, `Clean`, `Extra`, `StepHint`, `CancelBtn` cùng phần bật tắt chúng. `pages` có thêm hai `LogPageViewModel` dùng chung khung nhật ký. Thứ tự `tools` mới, trong ngoặc là `ShortTitle`: Dọn tệp, Gỡ ứng dụng, Dọn dự án (nhóm 1); Phân tích dung lượng (Phân tích), Theo dõi hệ thống (Hệ thống) (nhóm 2); Tối ưu Windows (Tối ưu), Lịch sử, Quản lý CLI (nhóm 3). `Tool` thêm `int Section`, mục đầu mỗi nhóm cách trên 14 px.
- [ ] **Code** `ToggleLogBtn` hiện khi trang có nhật ký; nhãn "Xem nhật ký", khi đang mở là "Quay lại trang".
- [ ] **Kiểm tra** Mở app thật: đi qua 8 mục bằng chuột và phím mũi tên, F5, Ctrl+F, Esc; Đọc lịch sử; kích thước 900 x 560. Commit giai đoạn 1: `feat(desktop): one action bar, labelled menu and new palette`.

---

## Giai đoạn 2: Dọn tệp

### Task 3: Phép tính và control `DiskBar`

**Files:** Create `Core/DiskBarLayout.cs`, `Core/DriveSpace.cs`, `Ui/DiskBar.cs`. Test: create `tests/DiskBarTests.cs`; modify `tests/ViewSmokeTests.cs`.

**Produces:**

```csharp
public sealed record DriveSpace(string Name, long Total, long Free)
{
    public long Used { get; }
    public bool NearlyFull { get; }                   // Total > 0 && Free < 10 % của Total
    public static DriveSpace? TryRead(string path);   // null khi không đọc được
}
public sealed record DiskSegment(string Label, long Bytes, bool Selected);
internal sealed record DiskBarPart(DiskSegment Segment, double X, double Width);
internal sealed record DiskBarLayout(double UsedWidth, double ReclaimWidth, double FreeWidth, IReadOnlyList<DiskBarPart> Parts)
{
    public static DiskBarLayout Compute(DriveSpace drive, IReadOnlyList<DiskSegment> segments, double width);
    public static string Describe(DriveSpace drive, IReadOnlyList<DiskSegment> segments);
}
// DiskBar : FrameworkElement, DependencyProperty: Drive, Segments, IsReleased (bool)
```

`UsedWidth` là phần đang dùng **trừ** phần dọn được. `ReclaimWidth` chỉ tính đoạn đang chọn, không vượt quá phần đang dùng; khi phải nâng lên 4 px thì lấy phần thiếu từ `UsedWidth`.

- [ ] **Test** `DiskBarTests`, `width = 1000`:
  - Tổng 1000, trống 200, đoạn chọn 100: `700, 100, 200`.
  - Đoạn chọn quá nhỏ (1 byte trên ổ 1 000 000, trống 200 000): `ReclaimWidth == 4`; tổng ba bề rộng vẫn là 1000.
  - Không có đoạn nào, hoặc mọi đoạn đều bỏ chọn: `ReclaimWidth == 0`; trường hợp sau `Parts` vẫn đủ đoạn.
  - Đoạn chọn 5000 trên ổ đang dùng 800: `ReclaimWidth == 800`, `UsedWidth == 0`.
  - `Total == 0`, hoặc `width == 0`: mọi bề rộng bằng 0, không ném lỗi.
  - Tầng dưới: đoạn 300 và 100 rộng `750` và `250`, đoạn thứ hai có `X == 750`; đoạn 0 byte bị bỏ.
  - `Describe` với văn hóa `vi-VN`: `"Ổ C: đang dùng 201,00 GB, có thể lấy lại 2,10 GB, còn trống 37,00 GB"`; chưa có đoạn nào thì không có vế giữa.
  - `DriveSpace.TryRead(@"\\server\share\x")` và `TryRead("")` là `null`.
- [ ] **Code** `DiskBar.OnRender`: tầng trên cao 18; khoảng 16 có hai đường chéo 1 px `InkSoft`; tầng dưới cao 38. Màu `Used`, `Reclaimable`, `Free`. Vạch `Ink` 1 px ở hai mép đoạn dọn được. Đoạn bỏ chọn: nền trong, viền nét đứt `InkSoft`. Nhãn hai dòng (tên 12, dung lượng Bahnschrift 12), ẩn khi đoạn hẹp hơn 64 px, cắt chữ bằng `MaxTextWidth`. Không có đoạn thì cao 18, ngược lại cao 72.
- [ ] **Code** `IsReleased` từ `false` sang `true`: đổi màu đoạn dọn được sang `Free` trong 400 ms; đổi ngay nếu `SystemParameters.ClientAreaAnimation` tắt. `AutomationPeer` trả `Describe(...)` làm tên.
- [ ] **Test** smoke: vẽ `DiskBar` với 5 đoạn, 1 đoạn bỏ chọn, ở bề rộng 640 và 880; lưu ảnh khi có `DONDIA_SNAPSHOT_DIR`.

### Task 4: Trang Dọn tệp

**Files:** Modify `ViewModels/OverviewViewModel.cs`, `Views/OverviewPage.xaml`, `MainWindow.xaml.cs`, `Core/CliOutcome.cs`, `Models.cs`, `tests/ViewModelTests.cs`, `tests/LogicTests.cs`, `tests/ViewSmokeTests.cs`.

**Consumes:** `PageAction`, `ActionsChanged()`, `DriveSpace`, `DiskSegment`, `DiskBar`.

**Produces:**

```csharp
internal enum CleanPhase { NotScanned, Scanning, Ready, Empty, Failed, Cancelled, Cleaning, Cleaned, CleanFailed }

// OverviewViewModel
public OverviewViewModel(IAppHost host, Func<TimeSpan, Task>? delay = null);
internal CleanPhase Phase { get; }
public DriveSpace? Drive { get; }
public IReadOnlyList<DiskSegment> Segments { get; }
public bool IsReleased { get; }
public string HeadlineText { get; }
public string HeadlineSize { get; }      // "" khi không có số
public string UnsizedText { get; }       // "" hoặc "và 2 nhóm chưa ước tính được"
public void BeginRun(string command);    // thay LockApply
public void SetCancelled();
public void SetCleaned(bool ok, long? freedBytes);

// CliOutcome
public static long? FreedBytes(string resultLine);   // summary.size_bytes
public static string? StepName(string line);         // "➤ Developer tools" -> "Developer tools"
```

Xóa: `Arc`, `Ring`, `RingBrush`, `PercentText`, `PercentBrush`, `DriveName`, `DiskInfo`, `FreeText`, `UsedText`, `TotalText`, `StepHint`, và test `RingArcIsEmptyOnlyNearZero`.

- [ ] **Test** bảng trạng thái, `vi-VN`, hai nhóm có dung lượng (1,20 GB và 0,90 GB) cùng một nhóm `Owner`:

| Trạng thái | Nút chính | Nút phụ | `ActionHint` | Dòng lớn |
|---|---|---|---|---|
| `NotScanned` | Quét | Thư mục bảo vệ | Quét không thay đổi gì trên máy | Quét để biết có thể lấy lại bao nhiêu |
| `Ready`, tick hết | Dọn 2,10 GB… (Danger) | Quét lại | Đã chọn 3/3 nhóm | Có thể lấy lại + `2,10 GB` |
| `Ready`, chỉ tick `Owner` | Dọn 1 nhóm… (Danger) | Quét lại | Đã chọn 1/3 nhóm | Chưa ước tính được dung lượng |
| `Ready`, không tick | không có | Quét lại | Chọn ít nhất một nhóm để dọn | Chưa chọn nhóm nào |
| `Empty` | không có | Quét lại | Không có mục nào cần dọn | Không có mục nào cần dọn |
| `Failed` | Quét lại | không có | Quét chưa hoàn tất. Mở nhật ký để xem lỗi | Chưa quét xong |
| `Cancelled` | Quét | Thư mục bảo vệ | Đã hủy quét | như `NotScanned` |
| `Cleaned` | Quét lại | không có | Đã dọn xong | Đã lấy lại + số từ CLI |
| `CleanFailed` | Quét lại | không có | Dọn chưa hoàn tất. Mở nhật ký để xem lỗi | Đã lấy lại + số, hoặc "Dọn chưa hoàn tất" khi không có số |

- [ ] **Test** thêm:
  - `SegmentsMergeBySectionAndSelection`: hai nhóm cùng `Section`, một nhóm bỏ tick, cho hai `DiskSegment` cùng nhãn, `Selected` khác nhau. Nhóm `Owner` không có mặt, `UnsizedText` là `"và 1 nhóm chưa ước tính được"`.
  - `EditingTheProtectListNeedsANewScan`: `Ready`, rồi `BeginRun(ToolCommand.Protect)`: về `NotScanned`, `HasGroups` là `false`.
  - `CleaningKeepsTheGroupsUntilItEnds`: `BeginRun(ToolCommand.CleanApply)` giữ `Groups` nhưng `CleanCommand` bị khóa.
  - `AScanStartedDuringTheReleaseKeepsItsState`: `SetCleaned(true, 1024)`, `BeginRun(ToolCommand.Clean)`, rồi delay 400 ms kết thúc: vẫn là `Scanning`.
  - `FreedBytes`: đọc `"size_bytes":3221225472` trong `summary`; thiếu trường hoặc JSON hỏng thì `null`.
  - Giữ các test mở khóa hiện có, `LockApply()` đổi thành `BeginRun(ToolCommand.Clean)`.
- [ ] **Code** ViewModel theo bảng. F5 trên trang này vẫn chạy `RefreshDiskCommand` (đọc lại dung lượng ổ, không quét); chỉ bỏ nút của nó trên trang. `SetCleaned(true, …)`: bật `IsReleased`, chờ 400 ms, nếu vẫn `Cleaned` thì xóa `Groups`, đọc lại `Drive`, tắt `IsReleased`. Khi `ok == false`: làm ngay, không chờ.
- [ ] **Code** `RunLoggedAsync`: `clean` và `clean-apply` ở lại trang, không mở nhật ký; mỗi dòng có `StepName` thì báo `"Đang quét: <tên>"` hoặc `"Đang dọn: <tên>"`. `protect`, `paths`, `history`, `about`, `update`, `remove` vẫn mở nhật ký. `SummaryBanner` chỉ hiện khi lỗi. Khi hủy quét gọi `SetCancelled()`. Nếu `catch` gặp lỗi khởi động tiến trình thì `SetPreviewResult(false)` hoặc `SetCleaned(false, null)`, để trang không kẹt ở `Scanning`.
- [ ] **Code** `OverviewPage.xaml`, canh trái, không thẻ: dòng lớn (chữ 20, số `SizeHero`), "Ổ C: đang dùng 201 GB" bên trái và "37 GB trống / 238 GB" bên phải, thêm "Sắp đầy" màu `Danger` khi `NearlyFull`, `DiskBar`, `UnsizedText`, rồi danh sách nền trắng chia theo `Section`, mỗi dòng cách nhau đường kẻ `Line`, dung lượng canh phải bằng `SizeText`. Chọn tất cả và Bỏ chọn nằm trên danh sách. Dưới danh sách: "Mole quét lại và kiểm tra từng mục trước khi xóa. Nhóm bỏ chọn được giữ nguyên." Kết quả dùng cùng kiểu dòng. Bỏ ba thẻ dung lượng, hai thẻ cam kết và các nút giữa trang.
- [ ] **Code** `CleanGroup` tách `SizeText` và `ItemsText` ("133 mục") thay cho `Detail`. `ExtractCleanTotals` ghi `"1.87GB, 133 mục"`. Sửa test theo.
- [ ] **Test** smoke: chụp `NotScanned`, `Ready` (một nhóm bỏ tick), `Ready` không tick, `Cleaned`, mỗi trạng thái ở vùng nội dung 880 x 640 và 680 x 480.
- [ ] **Kiểm tra** App thật: quét thật (chỉ xem trước), bấm đúp "Quét", tick và bỏ tick, mở hộp xác nhận rồi chọn "Không", hủy giữa chừng bằng nút và Esc. Commit: `feat(desktop): show reclaimable space on a two-tier drive bar`.

---

## Giai đoạn 3: Gỡ ứng dụng và Dọn dự án

### Task 5: Nút theo trạng thái

**Files:** Modify `ViewModels/UninstallViewModel.cs`, `ViewModels/PurgeViewModel.cs`, `Views/UninstallPage.xaml`, `Views/PurgePage.xaml`, `tests/ViewModelTests.cs`, `tests/ViewSmokeTests.cs`.

**Produces:** `internal void MarkPreviewed(string id)` trên cả hai ViewModel; `RunAsync` gọi nó khi xem trước thành công.

- [ ] **Test** cho cả hai trang:

| Trạng thái | Nút chính | Nút phụ | `ActionHint` |
|---|---|---|---|
| Đang tải danh sách, chưa chọn | không có | không có | Đang quét… |
| Chưa chọn | không có | không có | Chọn một ứng dụng ở danh sách / Chọn một dự án ở danh sách |
| Đã chọn, chưa xem trước | Xem trước | không có | Xem trước không thay đổi gì trên máy |
| Đã xem trước đúng mục | Gỡ Alpha… / Xóa 187,0 MB… (Danger) | Xem trước lại | Đã xem trước Alpha |

- [ ] **Test** `ChoosingAnotherItemGoesBackToPreview`: xem trước Alpha, chọn Bravo thì nút chính là "Xem trước"; quay lại Alpha thì là "Gỡ Alpha…".
- [ ] **Code** theo bảng. Bỏ hai nút trong khung chi tiết. Danh sách là dòng phẳng; khung chi tiết không bọc thẻ, ngăn với danh sách bằng đường kẻ `Line`. Câu chữ: "Bước 1 · Xem trước" thành "Xem trước", bỏ mọi "Bước 2". Thanh so sánh trong danh sách dùng màu `Used`.

### Task 6: Thanh ổ đĩa cho dự án

**Files:** Modify `ViewModels/PurgeViewModel.cs`, `Views/PurgePage.xaml`, `tests/ViewModelTests.cs`.

**Produces:** `PurgeViewModel(IAppHost host, Func<string, DriveSpace?>? readDrive = null)` (mặc định `DriveSpace.TryRead`), `DriveSpace? Drive`, `IReadOnlyList<DiskSegment> Segments`, `bool HasDrive`.

- [ ] **Test** `SelectedProjectFillsTheBar`: mỗi thư mục build là một đoạn, `Bytes == SizeKb * 1024`, `Selected == true`, xếp lớn trước. Hơn 8 thư mục thì giữ 7 đoạn lớn nhất và một đoạn `"Khác (n)"`.
- [ ] **Test** `NoDriveInfoHidesTheBar`: `readDrive` trả `null` thì `HasDrive` là `false`, nút xem trước vẫn dùng được. Chưa chọn dự án thì cũng `false`.
- [ ] **Code** `DiskBar` nằm dưới danh sách và khung chi tiết, chỉ hiện khi `HasDrive`. Đọc lại `Drive` sau khi xóa xong.
- [ ] **Kiểm tra** App thật: xem trước một ứng dụng và một dự án, đổi lựa chọn, mở hộp xác nhận rồi chọn "Không". Commit: `feat(desktop): preview and remove from one button on apps and projects`.

---

## Giai đoạn 4: Phân tích, Hệ thống, Tối ưu

### Task 7: Màu theo nghĩa và danh sách phẳng

**Files:** Modify `Ui/Palette.cs`, `Core/AnalyzeReport.cs`, `Core/StatusSnapshot.cs`, `Core/OptimizeReport.cs`, `Models.cs`, `ViewModels/{Analyze,Status,Optimize}ViewModel.cs`, `Views/{Analyze,Status,Optimize}Page.xaml`, `tests/LogicTests.cs`, `tests/ViewModelTests.cs`.

- [ ] **Test** sửa `ParsesEntriesWithShareColours`: dòng `cleanable` là `Palette.Reclaimable`, mọi dòng khác là `Palette.Used`, dù chiếm bao nhiêu phần trăm.
- [ ] **Test** `StatusSnapshot`: ổ 92% có `BarBrush == Palette.Used` và `WarningText == "Sắp đầy"`; ổ 50% có `WarningText == ""`; ngưỡng là trên 90%. CPU và RAM từ 90% có `CpuWarning`, `RamWarning` là `"Cao"`, dưới đó là `""`.
- [ ] **Test** `OptimizeViewModel`: đã kiểm tra thì nút chính "Chạy tối ưu…" (Safe), nút phụ "Kiểm tra lại"; đang kiểm tra hoặc kiểm tra lỗi thì không có "Chạy tối ưu…". `ActionHint` là `FooterTitle`. Sau khi chạy xong phải kiểm tra lại mới chạy tiếp được.
- [ ] **Test** Hệ thống: nút phụ duy nhất "Tạm dừng" hoặc "Tiếp tục". Phân tích: nút phụ duy nhất "Chọn thư mục…". Cả hai không có nút chính.
- [ ] **Code** xóa `Palette.ForShare` và `Palette.ForUsage`. CPU, RAM, ổ đĩa, tiến trình dùng `Used`. Bỏ thanh hành động riêng trong trang Tối ưu, nút Chọn thư mục và Tạm dừng trong trang. Danh sách dùng dòng phẳng. Các bước Tối ưu xếp một cột. Thay " · " bằng dấu phẩy hoặc dòng riêng.

### Task 8: Dọn màu cũ, câu chữ, README

**Files:** Modify `Ui/Styles.xaml`, `Ui/Palette.cs`, mọi `Views/*.xaml`, `MainWindow.xaml`, `README.md`, `tests/ViewSmokeTests.cs`.

- [ ] **Test** `UiSourceTests.OldLookIsGone`, đọc các tệp `.xaml` và `.cs` ngoài `tests`, `bin`, `obj` qua `RepoFiles`: không còn `"Bước 1"`, `"Bước 2"`, `"GiB"`, `"tuyệt đối"`, `FontSize="10`, `FontSize="11`, `LinearGradientBrush`; và mọi brush khai báo trong `Palette` đều có nơi dùng.
- [ ] **Code** chuyển nơi còn dùng xanh ngọc, xanh trời, tím và xám sang tên mới, xóa brush không còn ai dùng. Giữ `Amber50`, `Amber200`, `Amber800` cho cảnh báo.
- [ ] **Code** README: mô tả nút Quét, chọn nhóm và Dọn; thêm `DiskBar`, `ActionBarViewModel`, `docs/` vào bảng cấu trúc.
- [ ] **Kiểm tra** Chụp 6 trang ở hai kích thước và so với bản thiết kế. App thật: đi hết 8 mục, chỉ dùng xem trước. `dotnet build desktop/DonDia.csproj -c Release` không có cảnh báo. Codex review toàn bộ bốn giai đoạn bằng `--base 084af70a`. Commit: `feat(desktop): colours by meaning on every page`.

## Không kiểm tra được trong kế hoạch này

Dọn, gỡ, xóa dự án và tối ưu thật sẽ thay đổi máy, nên người dùng tự thử. Hiệu ứng 400 ms sau khi dọn chỉ thấy trọn vẹn ở lần dọn thật.
