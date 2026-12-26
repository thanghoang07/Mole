# Dọn đĩa

Ứng dụng WPF tiếng Việt của bản fork, dùng các công cụ của Mole CLI (Windows).

| Mục | Thao tác |
| --- | --- |
| Dọn tệp | Quét để xem dung lượng có thể lấy lại, chọn nhóm rồi dọn, hoặc sửa danh sách thư mục bảo vệ. |
| Gỡ ứng dụng | Chọn một ứng dụng, xem trước lệnh gỡ cùng thư mục còn sót rồi xác nhận. |
| Dọn dự án | Chọn dự án, xem thanh ổ đĩa và các thư mục build có thể dọn rồi xác nhận. Có thể sửa thư mục quét. |
| Phân tích dung lượng | Chọn thư mục hoặc ổ đĩa để xem dung lượng từng mục và các tệp lớn. |
| Theo dõi hệ thống | Xem CPU, RAM, sức khỏe hệ thống, ổ đĩa, mạng và tiến trình; tạm dừng hoặc tiếp tục từ thanh hành động. |
| Tối ưu Windows | Kiểm tra rồi chạy các bước bảo trì với quyền hiện tại. |
| Lịch sử | Đọc các thao tác gần đây từ nhật ký CLI. |
| Quản lý CLI | Xem phiên bản, trợ giúp, cập nhật hoặc gỡ bản cài riêng tại `%LOCALAPPDATA%\Programs\mole-cli`. |

Phân tích dung lượng và theo dõi hệ thống dùng hai công cụ Go của dự án. Để tự build chúng trong bản clone, chạy `go build -o bin/analyze.exe ./cmd/analyze` và `go build -o bin/status.exe ./cmd/status` từ thư mục gốc.

## Chạy trên Windows

Cài .NET 10 SDK để build. Từ thư mục gốc của bản fork, chạy:

```powershell
dotnet run --project desktop/DonDia.csproj -c Release
```

Sau lần build đầu tiên, bạn có thể mở trực tiếp `desktop/bin/Release/net10.0-windows/DonDia.exe`. Giữ thư mục build bên trong bản clone để ứng dụng tìm thấy `mole.ps1`.

Chọn **Quét** để chạy `clean --dry-run` và xem dung lượng ước tính trên thanh ổ đĩa. Tick hoặc bỏ chọn từng nhóm muốn giữ lại, rồi chọn **Dọn …** ở thanh hành động dưới cùng nếu muốn thực hiện. Khi bạn xác nhận, CLI quét lại và chỉ dọn các nhóm đã chọn. Ứng dụng dùng quyền của tài khoản đang chạy.

## Cấu trúc mã

| Thư mục / tệp | Vai trò |
| --- | --- |
| `MainWindow.xaml.cs` | Khung cửa sổ (`IAppHost`): điều hướng, thanh hành động và nhật ký chung, thanh trạng thái, chạy các tác vụ ghi nhật ký (Dọn tệp, Lịch sử, Quản lý CLI). |
| `Views/` + `ViewModels/` | Mỗi trang có giao diện riêng là một UserControl gắn với một ViewModel: `Overview` (Dọn tệp), `Uninstall`, `Purge`, `Analyze`, `Status`, `Optimize`, cùng `ActionBarViewModel` (thanh hành động dùng chung ở đáy cửa sổ, tự khóa 600 ms khi nút nguy hiểm hoặc nút Hủy vừa hiện). ViewModel không chạm vào control nên test được. |
| `Core/` | Logic không chạm vào control: khởi chạy tiến trình (`MoleProcess`, `ScanSlot`, `TaskGate` cho tác vụ chạy một lúc một cái), tên tác vụ (`ToolCommand`), tính bố cục thanh ổ đĩa (`DiskBarLayout`, `DriveSpace`), các bộ đọc JSON và nhật ký CLI. |
| `Ui/` | `Styles.xaml` (style dùng chung, nạp trong `App.xaml`), `Palette.cs` (brush đã Freeze), `Mvvm.cs` (`ObservableObject`, `RelayCommand`), `DiskBar.cs` (thanh ổ đĩa hai tầng), `Sparkline.cs`, `LogView.cs`. |
| `docs/` | Tài liệu thiết kế giao diện của ứng dụng desktop (`docs/2026-12-26-ui-disk-bar-design.md`). |
| `tools.ps1` | Cầu nối PowerShell giữa ứng dụng và Mole CLI. |
| `tests/` | Test xUnit cho `Core/`, ViewModel, smoke test giao diện và hợp đồng với `tools.ps1`, `bin/*.ps1`. |

Thêm tác vụ mới cho cầu nối: khai báo trong `ValidateSet` và `switch` của `tools.ps1`, rồi thêm hằng vào `Core/ToolCommand.cs`. Test hợp đồng sẽ báo nếu thiếu một bên.

## Chạy test

```powershell
dotnet test desktop/tests/DonDia.Tests.csproj
```

Chạy lại sau mỗi lần merge từ `upstream/windows`: `ContractTests` kiểm tra rằng CLI vẫn in các câu mà ứng dụng dựa vào để mở khóa bước 2.

## Lấy cập nhật từ dự án gốc

Trên một bản clone mới của fork, thêm remote một lần bằng `git remote add upstream https://github.com/tw93/Mole.git`. Sau khi commit các thay đổi đang làm, chạy:

```powershell
git switch my-gui
git fetch upstream windows
git merge upstream/windows
dotnet build desktop/DonDia.csproj -c Release
dotnet test desktop/tests/DonDia.Tests.csproj
```

Nếu Git báo xung đột, giải quyết các tệp được liệt kê trước khi build. Mở ứng dụng, thử **Quét**, rồi chạy `git push origin my-gui` để cập nhật fork.

## Kết quả có cấu trúc

CLI hỗ trợ kết quả JSON phiên bản 1 qua các lệnh sau:

```powershell
.\mole.ps1 clean --dry-run --json
.\mole.ps1 clean --json
.\mole.ps1 optimize --dry-run --json
.\mole.ps1 optimize --json
.\mole.ps1 purge --dry-run --json
```

Kết quả gồm `schema_version`, `command`, `dry_run`, `status`, `summary`, `errors` và `messages`. `status` có ba giá trị `complete`, `partial`, `failed`. Hãy kiểm tra trường này ngay cả khi mã thoát là 0. JSON là kết quả cuối cùng sau khi tác vụ kết thúc.

`summary.groups` của clean liệt kê từng nhóm đã xem trước (`id` dạng `Mục > Nhóm`, dung lượng, số mục). `clean --selection <tệp.json>` nhận một mảng JSON các `id` đó và chỉ xóa những nhóm có trong mảng. Nhóm không có trong mảng, kể cả nhóm mới xuất hiện sau lần xem trước, được giữ nguyên. Tệp không đọc được hoặc sai định dạng thì không chạy gì. Tab Dọn tệp dùng cơ chế này: bước 1 hiện danh sách nhóm để chọn, bước 2 quét lại và chỉ dọn các nhóm đã chọn.

`summary.retained` của clean đếm những lần các ứng viên bị giữ lại tại các bước kiểm tra đã ghi nhận, theo lý do. Một ứng viên có thể là cả thư mục. Khi một bước clean phát sinh lỗi, `summary.failed_stage` nêu bước đó, và các bước phía sau sẽ chưa chạy.

Purge JSON yêu cầu chế độ xem trước. `summary.scan_issues` liệt kê những vị trí chưa quét đầy đủ do giới hạn thời gian, độ sâu, quyền đọc hoặc thông tin tiến trình. Bạn có thể thêm trực tiếp thư mục sâu vào danh sách đường dẫn quét. Optimize JSON chạy theo quyền hiện tại và chỉ thêm SFC khi có quyền quản trị cùng cờ `--IncludeSfc`.

GUI đọc trạng thái có cấu trúc cho clean, optimize và thao tác dự án. Danh sách ứng dụng dùng cache của CLI khi hợp lệ, nút làm mới quét lại, và bước thực thi gỡ ứng dụng luôn lấy danh sách mới.

Bridge `desktop/tools.ps1` đặt `MOLE_JSON_STREAM=1`, nên các lệnh chạy ở chế độ JSON in từng dòng nhật ký ngay khi chạy, rồi in dòng `===RESULT===` ở cuối. Gọi `--json` trực tiếp từ dòng lệnh thì stdout vẫn chỉ có JSON. Sau bước 2 của tab Dọn tệp, GUI so từng nhóm đã chọn với kết quả lần chạy thật (`summary.groups` của lần chạy thật) và liệt kê lý do các mục bị giữ lại (`summary.retained`).

Workflow `.github/workflows/fork.yml` chạy test desktop, build Release và toàn bộ test CLI trên Windows PowerShell 5.1 mỗi khi push lên `my-gui`, vì CI của upstream chỉ chạy trên nhánh `windows`.
