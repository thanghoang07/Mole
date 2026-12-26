# Thiết kế: thanh ổ đĩa làm trung tâm

Trạng thái: đã duyệt 2026-12-26. Phạm vi: chỉ `desktop/`, không đổi CLI (`bin/`, `lib/`, `cmd/`).

## Mục đích

Mở app là trả lời được ngay: dọn xong lấy lại bao nhiêu, và chỗ đó gồm những gì. GUI có nét riêng thay cho kiểu thẻ trắng bo góc chung chung.

**Mục tiêu**

- Số có thể lấy lại là thông tin nổi bật nhất trên trang Dọn tệp, đổi ngay khi tick hoặc bỏ tick.
- Hành động chính luôn ở góc phải dưới.
- Mỗi màu có một nghĩa trong toàn app.
- Vẫn dùng tốt ở cửa sổ nhỏ nhất, 900 x 560.

**Không làm**

- Không thêm tính năng dọn mới, không đổi CLI hay định dạng JSON.
- Không làm giao diện tối trong đợt này.
- Không bỏ hay nới bước xem trước, hộp xác nhận và các điều kiện khóa nút hiện có.

**Coi như hỏng nếu** người dùng xóa nhầm dễ hơn trước, hoặc con số trên thanh hứa nhiều hơn mức CLI dự kiến.

## Hướng đã cân nhắc

| Hướng | Được | Mất |
|---|---|---|
| **A. Thanh ổ đĩa (đã chọn)** | Trả lời thẳng câu hỏi chính, có nét riêng | Sửa cả 6 trang |
| B. Bàn làm việc dạng bảng | Nhanh cho lập trình viên | Khô, khó cho người mới |
| C. Chỉ chỉnh nhẹ | Ít rủi ro | Vẫn giống mẫu chung |

## Điểm nhấn: thanh hai tầng

Bản phác đầu dùng một thanh. Cách đó hỏng với số liệu thật: 3,89 GB trên ổ vài trăm GB chỉ rộng vài pixel. Vì vậy thanh có hai tầng:

```
Ổ C:                                             37 GB trống / 238 GB
[████████████████ đang dùng ███████████████▌▒▐░░░░ còn trống ░░░░░░░]
                                          ／  ＼
[▒▒▒ Trình duyệt ▒▒▒▒|▒▒ Lập trình ▒▒|▒ Hệ thống ▒|┄┄ bỏ chọn ┄┄]
```

1. **Tầng trên** là cả ổ, đúng tỷ lệ. Đoạn dọn được rộng tối thiểu 4 px để còn nhìn thấy.
2. **Tầng dưới** phóng to đoạn đó, chia theo mục (section) của CLI, đúng tỷ lệ với nhau. Hai đường chéo nối đoạn nhỏ với tầng dưới.
3. Phần của nhóm bị bỏ tick thành ô rỗng viền nét đứt, không biến mất, để người dùng thấy mình đang giữ lại gì.
4. Nhóm do công cụ tự dọn (`Owner`) không có dung lượng ước tính. Không vẽ chúng; ghi thành chữ: "và 2 nhóm chưa ước tính được".
5. Số lớn ở đầu trang là tổng các nhóm **đang được tick**, luôn bằng số trên nút Dọn và tổng phần tô đặc của tầng dưới. Đây là ước tính từ lần quét; số cuối lấy từ kết quả thật.
6. Chưa quét thì chỉ có tầng trên, không có đoạn dọn được.
7. Dọn xong, đoạn dọn được đổi sang màu còn trống trong 400 ms, một lần. Kích thước cuối lấy từ dung lượng ổ đọc lại, không lấy từ dự kiến. Bỏ hiệu ứng nếu `SystemParameters.ClientAreaAnimation` tắt.

Thanh là một control mới, `Ui/DiskBar.cs`, tự vẽ trong `OnRender` như `Ui/Sparkline.cs`. Tên truy cập (`AutomationProperties.Name`) đọc thành câu, ví dụ "Ổ C: đang dùng 201 GB, có thể lấy lại 2,10 GB, còn trống 37 GB". Mọi con số trên thanh đều có bằng chữ ở gần đó.

**Trang có thanh:** Dọn tệp (cả hai tầng, ổ hệ thống) và Dọn dự án (nằm dưới danh sách và khung chi tiết, cho ổ chứa dự án đang chọn; đoạn dọn được là dự án đó, tầng dưới chia theo thư mục build). Gỡ ứng dụng không có thanh, vì CLI không cho biết ứng dụng nằm ở ổ nào.

## Màu

| Tên | Mã | Nghĩa |
|---|---|---|
| Nền | `#EAF1EE` | Menu trái, tiêu đề nhóm, dòng xen kẽ. Trang và danh sách dùng trắng |
| Mực | `#10261F` | Chữ chính. Chữ phụ `#3B5149` |
| Đang dùng | `#2C6E95` | Dung lượng đang chiếm, mọi thanh dung lượng, CPU, RAM |
| Dọn được | `#F2A900` | Chỉ dùng cho thứ có thể lấy lại. Chữ trên nền này dùng Mực |
| Còn trống | `#C8D8D2` | Chỗ trống, rãnh của thanh |
| Đang chọn | `#BFE0D6` | Mục đang chọn, nhãn trạng thái tốt |
| Hành động | `#0B6B57` | Nút chính an toàn, viền focus, mục đang chọn |
| Nguy hiểm | `#C62019` | Nút xóa và lỗi, không dùng cho gì khác |

- Phân tích: thư mục lớn không còn màu đỏ hay cam. Thanh dùng màu Đang dùng; dòng có cờ `cleanable` dùng màu Dọn được. `Palette.ForShare` bị bỏ.
- Ổ còn dưới 10% trống: giữ màu thanh, thêm chữ "Sắp đầy" màu Nguy hiểm cạnh số trống.
- CPU và RAM cùng một màu; ngưỡng cảnh báo thể hiện bằng chữ.
- Cảnh báo (thiếu quyền, quét chưa đủ) giữ nền vàng nhạt và biểu tượng tam giác hiện có, để không lẫn với màu Dọn được.
- Màu Dọn được chỉ tương phản khoảng 2,8:1 với Đang dùng và 1,4:1 với Còn trống, nên `DiskBar` kẻ vạch Mực 1 px ở hai mép đoạn dọn được. Không dựa vào màu để phân biệt.
- Tương phản chữ tối thiểu 4,5:1. Có test tính tỷ lệ cho các cặp chữ và nền ở bảng trên.

## Chữ

- **Segoe UI** cho nội dung: tiêu đề trang 22, tên mục 14, nội dung 13, chú thích 12. Không có chữ nào dưới 12.
- **Bahnschrift** chỉ cho con số dung lượng và phần trăm; số chính 34. Font có sẵn trên Windows 10 và 11, dự phòng là Segoe UI.
- Đơn vị ghi KB, MB, GB, tính theo 1024 như Explorer và CLI. Hiện GUI ghi "GiB" còn CLI ghi "GB" cho cùng một số.
- Không viết hoa toàn bộ, không nối thông tin bằng dấu chấm giữa.

## Bố cục

Tất cả canh trái. Danh sách là dòng phẳng có đường kẻ mảnh, không bọc từng khối trong thẻ. Bo góc 4 px cho nút, ô nhập và các thanh nhỏ; 6 px cho thanh ổ đĩa; 0 cho danh sách.

```
┌────────────────┬──────────────────────────────────────────────┐
│ Dọn tệp        │ Dọn tệp                                      │
│ Gỡ ứng dụng    │ Có thể lấy lại 2,10 GB                       │
│ Dọn dự án      │ [thanh hai tầng]                             │
│                │                                              │
│ Phân tích      │ ☑ Bộ nhớ đệm Chrome              1,20 GB     │
│ Hệ thống       │ ☑ pip                            0,90 GB     │
│                │ ☐ Tệp tạm Windows                0,60 GB     │
│ Tối ưu         │                                              │
│ Lịch sử        ├──────────────────────────────────────────────┤
│ Quản lý CLI    │ Đã chọn 2/3 nhóm    [Quét lại] [Dọn 2,10 GB…]│
│ Quyền: Chuẩn   │                                              │
└────────────────┴──────────────────────────────────────────────┘
```

- **Menu trái** rộng 168 px, biểu tượng và tên đầy đủ trên một dòng. Chia ba cụm bằng khoảng trống: lấy lại chỗ, xem, bảo trì. Đổi thứ tự `tools` trong `MainWindow`.
- **Thanh hành động** nằm dưới cùng của vùng nội dung, không cuộn. Trái là trạng thái, phải là nút phụ rồi nút chính. Dòng trạng thái chung ở đáy hiện nay nhập vào đây.
- Phân tích và Hệ thống không có hành động thay đổi dữ liệu, nên thanh này chỉ có trạng thái và nút xem.

## Hành vi

### Một chỗ cho hành động chính

| Trạng thái | Nút chính | Nút phụ |
|---|---|---|
| Dọn tệp, chưa quét | Quét | Thư mục bảo vệ |
| Đang quét | Hủy | |
| Đã quét, có nhóm được tick | Dọn 2,10 GB… (đỏ) | Quét lại |
| Đã quét, không có gì để dọn | ẩn; trạng thái ghi "Không có mục nào cần dọn" | Quét lại |
| Đã hủy quét | Quét | Xem nhật ký |
| Đã quét, không tick nhóm nào | ẩn; trạng thái ghi "Chọn ít nhất một nhóm để dọn" | Quét lại |
| Quét lỗi | Quét lại | Xem nhật ký |
| Gỡ app, dự án: chưa chọn mục | ẩn; trạng thái ghi "Chọn một ứng dụng ở danh sách" | |
| Đã chọn, chưa xem trước | Xem trước | |
| Đã xem trước | Gỡ Alpha… / Xóa 187 MB… (đỏ) | Xem trước lại |
| Tối ưu, đã kiểm tra | Chạy tối ưu… | Kiểm tra lại |

- Nếu mọi nhóm được tick đều chưa ước tính được, nút ghi "Dọn 2 nhóm…".
- Nút đỏ xuất hiện đúng chỗ nút "Quét" vừa đứng, nên có nguy cơ bấm đúp nhầm. Ba lớp chặn: nút đỏ không nhận focus tự động, bị khóa 600 ms sau khi hiện, và hộp xác nhận vẫn mặc định là "Không".
- Giữ nguyên điều kiện khóa: rời trang rồi quay lại phải quét lại; mọi lần chạy mới đều khóa bước xóa; Gỡ app và Dọn dự án phải xem trước đúng mục đang chọn.

### Khi đang quét

Giữ ở lại trang thay vì nhảy sang màn hình nhật ký. Thanh tiến trình mảnh nằm trên danh sách; dòng trạng thái hiện bước mới nhất. Nhật ký mở bằng nút "Xem nhật ký". Lịch sử và Quản lý CLI vẫn hiện nhật ký trực tiếp, vì đó là nội dung của trang.

### Sau khi dọn

Dòng lớn đổi thành "Đã lấy lại 3,21 GB", lấy từ kết quả CLI. Danh sách kết quả và lý do giữ lại vẫn như hiện nay. Bỏ dải thông báo xanh khi thành công; dải đỏ khi lỗi vẫn giữ.

## Câu chữ

| Hiện tại | Mới |
|---|---|
| Hệ thống sẵn sàng dọn dẹp | Quét để biết có thể lấy lại bao nhiêu |
| Quét thông minh (Xem trước) | Quét |
| Bước 2 · Dọn dẹp… | Dọn 2,10 GB… |
| Đường dẫn bảo vệ | Thư mục bảo vệ |
| Bảo vệ dữ liệu tuyệt đối | bỏ; thay bằng một dòng dưới danh sách: "Mole quét lại và kiểm tra từng mục trước khi xóa. Nhóm bỏ chọn được giữ nguyên." |
| Minh bạch từng thao tác | bỏ |
| Bước 1 · Xem trước | Xem trước |

Hành động giữ một tên suốt luồng: nút "Dọn", hộp hỏi "Dọn", kết quả "Đã dọn".

## Ràng buộc kỹ thuật

- WPF, net10.0-windows, không thêm thư viện.
- Màu nằm ở cả `Ui/Styles.xaml` và `Ui/Palette.cs`; `XamlBrushesMatchPaletteColours` giữ hai bên khớp nhau. Đặt tên theo nghĩa (`Used`, `Reclaimable`, `Free`, `Ink`, `Action`, `Danger`), xóa màu cũ khi không còn ai dùng.
- Nút có biểu tượng kèm chữ dùng thứ tự font `Segoe UI, Segoe Fluent Icons, Segoe MDL2 Assets`; đổi thứ tự làm chữ thành ô trống trên Windows 10.
- `ComboBox` cần template riêng để bỏ kiểu xám mặc định, vẫn dùng được bằng bàn phím.
- Phím tắt F5, Ctrl+F và Esc giữ nguyên. Focus bàn phím phải nhìn thấy được trên nền mới.

## Chia giai đoạn

Mỗi giai đoạn tự chạy được và là một commit riêng.

1. **Nền:** màu, chữ, nút, `ComboBox`, đơn vị GB, menu trái, thanh hành động dưới cùng.
2. **Dọn tệp:** `DiskBar`, một chỗ cho hành động chính, quét tại trang, kết quả.
3. **Gỡ ứng dụng và Dọn dự án:** nút theo trạng thái, thanh ổ đĩa cho dự án.
4. **Phân tích, Hệ thống, Tối ưu:** màu theo nghĩa, danh sách phẳng, câu chữ còn lại, `desktop/README.md`.

Antigravity viết code, Codex review, Claude kiểm tra cuối.

## Kiểm tra

- Test cho phép tính của `DiskBar`: tỷ lệ, bề rộng tối thiểu, chưa quét, bỏ tick hết, nhóm không ước tính được, dự kiến lớn hơn dung lượng đang dùng.
- Test nhãn và điều kiện của nút chính cho từng dòng trong bảng trạng thái, gồm khóa 600 ms.
- `ViewSmokeTests` chụp thêm: Dọn tệp đã quét, đã dọn, đã bỏ tick hết; chụp mọi trang ở cả 1100 x 720 và 900 x 560.
- Bấm thử app thật sau mỗi giai đoạn, chỉ dùng xem trước. Việc xóa thật do người dùng thực hiện.

## Phần do Claude tự quyết

Người dùng đã chọn hướng A và duyệt bản thiết kế này, gồm các đề xuất sau: thanh hai tầng thay cho một tầng; không có thanh ở trang Gỡ ứng dụng; đổi GiB thành GB; khóa nút đỏ 600 ms; ở lại trang khi quét; menu rộng 168 px với thứ tự mới; chưa làm giao diện tối.
