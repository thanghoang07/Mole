# Dọn đĩa

Ứng dụng WPF tiếng Việt của bản fork, sử dụng lệnh dọn dẹp tiêu chuẩn của Mole CLI (Windows).

## Chạy trên Windows

Cài .NET 10 SDK để build. Từ thư mục gốc của bản fork, chạy:

```powershell
dotnet run --project desktop/DonDia.csproj -c Release
```

Sau lần build đầu tiên, bạn có thể mở trực tiếp `desktop/bin/Release/net10.0-windows/DonDia.exe`. Giữ thư mục build bên trong bản clone để ứng dụng tìm thấy `mole.ps1`.

Chọn **Quét xem trước** để chạy `clean --dry-run`. Xem nhật ký rồi chọn **Dọn dẹp…** nếu muốn thực hiện. Khi bạn xác nhận, CLI quét lại và dọn các mục đủ điều kiện khi đó. Ứng dụng dùng quyền của tài khoản đang chạy.

## Lấy cập nhật từ dự án gốc

Trên một bản clone mới của fork, thêm remote một lần bằng `git remote add upstream https://github.com/tw93/Mole.git`. Sau khi commit các thay đổi đang làm, chạy:

```powershell
git switch my-gui
git fetch upstream windows
git merge upstream/windows
dotnet build desktop/DonDia.csproj -c Release
```

Nếu Git báo xung đột, giải quyết các tệp được liệt kê trước khi build. Mở ứng dụng, thử **Quét xem trước**, rồi chạy `git push origin my-gui` để cập nhật fork.
