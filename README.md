# BloodDispatch – Hệ thống hỗ trợ điều phối người hiến máu trong tình huống khẩn cấp

**Đồ án chuyên ngành – Ngành Công nghệ thông tin – Trường Đại học Công nghệ TP.HCM (HUTECH)**

| | |
|---|---|
| Sinh viên | Lê Mai Quốc Khánh – MSSV 2380601023 – Lớp 23DTHJA1 |
| Giảng viên hướng dẫn | ThS. Trịnh Đồng Thạch Trúc |

---

## 1. Giới thiệu đề tài

Khi bệnh viện cần máu gấp mà kho không đủ, điều phối viên phải quyết định **nên gọi những người hiến nào**. Cách làm phổ biến hiện nay là nhắn tin hàng loạt hoặc gọi người ở gần nhất. Cả hai cách đều dễ làm người hiến mệt mỏi và bỏ cuộc, đồng thời tiêu tốn nhóm máu quý như nhóm O.

Hệ thống giải quyết bài toán này bằng hai thuật toán:

- **AI dự đoán (ML.NET FastTree):** ước lượng xác suất mỗi người hiến sẽ đồng ý khi được gọi.
- **Bộ giải tối ưu (Google OR-Tools CP-SAT):** chọn tập người cần gọi sao cho tổng chi phí gọi nhỏ nhất, mà tổng xác suất đồng ý vẫn vượt ngưỡng an toàn.

> **AI dự đoán ai có khả năng đến – CP-SAT quyết định gọi ai.**

Các ràng buộc y tế theo **Thông tư 26/2013/TT-BYT** được lọc cứng và không bao giờ nới lỏng:

- tương thích nhóm máu;
- giãn cách 12 tuần sau lần hiến máu toàn phần, 2 tuần sau lần hiến tiểu cầu hoặc huyết tương;
- tuổi 18–60;
- cân nặng tối thiểu nữ 42 kg, nam 45 kg;
- tạm hoãn theo tự khai sức khỏe.

---

## 2. Công nghệ sử dụng

| Thành phần | Công nghệ |
|---|---|
| Ứng dụng di động | Flutter (Dart), Android; Riverpod, Dio, flutter_map (OpenStreetMap), qr_flutter, mobile_scanner |
| Máy chủ ứng dụng | ASP.NET Core 8 Web API, C# |
| Truy cập dữ liệu | Entity Framework Core 8 (Code First + Migrations), NetTopologySuite |
| Xác thực | ASP.NET Core Identity + JWT, phân quyền theo vai trò |
| Cơ sở dữ liệu | SQL Server 2022, kiểu dữ liệu không gian `geography` |
| Tối ưu hóa | Google OR-Tools 9.15 – bộ giải CP-SAT |
| Học máy | ML.NET – FastTree (gradient boosting), hồi quy logistic làm mô hình mốc |
| Thông báo đẩy | Firebase Cloud Messaging (FirebaseAdmin SDK) |
| Email | SMTP (Gmail + App Password) – mã xác nhận quên mật khẩu |
| Tài liệu API | Swagger / OpenAPI |

---

## 3. Chức năng chính

### Người hiến máu

- Đăng ký tài khoản kèm nhóm máu, ngày sinh, giới tính, cân nặng và vị trí nhà trên bản đồ. Đăng nhập, quên mật khẩu qua email.
- Nhận lời gọi hiến máu qua **thông báo đẩy**; nhận lời hoặc từ chối.
- **Tự khai sức khỏe** trước khi nhận lời. Hệ thống tự tạm hoãn theo đúng thời hạn quy định nếu có yếu tố nguy cơ.
- Sau khi nhận lời: **khai phiếu trước, báo giờ đến**, xem chỉ đường tới bệnh viện, hoặc **hủy lời gọi** kèm lý do.
- **Chủ động đăng ký hiến máu** tại bệnh viện đang thiếu nhóm máu của mình: chọn ngày và khung giờ, theo dõi lịch hẹn, hủy được trước giờ hẹn.
- Tự chọn có **cho phép bệnh viện gọi, nhắn SMS hoặc Zalo trực tiếp** hay không (mặc định tắt).
- **Thẻ hiến máu mã QR có chữ ký**, tự đổi sau vài phút nên ảnh chụp màn hình không dùng lại được; lịch sử lời gọi, hồ sơ hiến máu, thành tích, bảng tương thích nhóm máu.
- Xem bệnh viện đang thiếu máu trong bán kính 30 km, ngày được hiến lại, thông tin điều kiện hiến máu.

### Điều phối viên

- Trang chủ tổng quan, danh sách việc cần xử lý ngay.
- **Quản lý kho** theo bốn chế phẩm (máu toàn phần, hồng cầu, tiểu cầu, huyết tương) và theo lô có hạn dùng; **cảnh báo sắp thiếu máu**.
- Tạo yêu cầu máu.
  - Hệ thống **lấy máu từ kho trước** (lô sắp hết hạn dùng trước), sau đó chạy **CP-SAT + AI** để chọn người cần gọi.
  - Kết quả **có giải thích**: trạng thái bộ giải, kỳ vọng so với ngưỡng, bốn thành phần chi phí của từng người.
  - **Bốn bậc tìm kiếm** khi thiếu người: cùng nhóm máu 10 km → nhóm tương thích 10 km → 25 km → 50 km. Không khả thi thì báo rõ số người bị loại theo từng lý do.
  - **Không gọi trùng:** mỗi người hiến chỉ có một lời gọi đang chờ hoặc đang đến, kể cả khi hai bệnh viện điều phối cùng lúc.
- Theo dõi người đang đến kèm phiếu khai và giờ đến (màn hình tự cập nhật mỗi 10 giây); gọi đợt tiếp theo khi còn thiếu.
- **Liên hệ trực tiếp** (Gọi / SMS / Zalo) người chưa trả lời lời gọi, chỉ khi họ đã đồng ý; hệ thống ghi lại lần liên hệ.
- **Hộp thư người hiến đăng ký**: nhận lịch, từ chối kèm lý do, xác nhận đã hiến.
- **Quét QR** để tiếp nhận cả ba trường hợp: đang tới theo lời gọi, có lịch hẹn, hoặc **người tự đến**; xác nhận “Đã hiến” hoặc “Không đến”.
- **Ghi nhóm máu xét nghiệm** sau khi hiến: nhóm máu đã xác minh được tin cậy hơn nhóm tự khai khi chọn người. Xét nghiệm ra nhóm không truyền được thì đơn vị bị trừ và yêu cầu mở lại.
- Màn hình **Hiệu quả AI**: so sánh xác suất dự đoán với tỉ lệ đồng ý thực tế.

### Bộ mô phỏng

- Mô phỏng 12 tháng, so sánh các chiến lược điều phối: nhắn tin hàng loạt, gọi người gần nhất, CP-SAT với công thức thủ công, CP-SAT với AI.
- Lặp lại 10 lần với 10 hạt ngẫu nhiên; huấn luyện lại mô hình học máy từ dữ liệu mô phỏng.

---

## 4. Cấu trúc dự án

| Dự án | Vai trò |
|---|---|
| `BloodDispatch.Api` | Controllers, DTO, dịch vụ điều phối, thông báo đẩy, xác thực, Swagger |
| `BloodDispatch.Domain` | Entities, enums |
| `BloodDispatch.Infrastructure` | EF Core (DbContext, migrations) |
| `BloodDispatch.Optimization` | Ràng buộc cứng, hàm chi phí, bộ giải CP-SAT, ước lượng xác suất |
| `BloodDispatch.Simulation` | Console: mô phỏng 12 tháng, xuất CSV, huấn luyện mô hình học máy |
| `BloodDispatch.Tests` | 445 ca kiểm thử tự động (xUnit) |
| `BloodDispatch.Mobile` | Ứng dụng Flutter |
| `database/` | Script tạo bảng, dữ liệu mẫu và cập nhật cấu trúc |

**Quy tắc phụ thuộc:**

- Api → Infrastructure + Optimization
- Infrastructure → Domain
- Optimization → Domain
- Simulation → Optimization + Infrastructure
- Domain không tham chiếu tới dự án nào.

Bộ mô phỏng và máy chủ API dùng **chung một thư viện thuật toán** (`BloodDispatch.Optimization`), nên kết quả mô phỏng phản ánh đúng hành vi của sản phẩm.

### Vị trí các thuật toán trong mã nguồn

| Nội dung | File |
|---|---|
| Bộ giải CP-SAT (biến, ràng buộc, hàm mục tiêu, `solver.Solve`) | `BloodDispatch.Optimization/Dispatchsolver.cs` |
| Hàm chi phí | `BloodDispatch.Optimization/Candidatescorer.cs` |
| Dự đoán xác suất bằng mô hình học máy | `BloodDispatch.Optimization/ProbabilityEstimators.cs` |
| 24 đặc trưng đầu vào của mô hình | `BloodDispatch.Optimization/ResponseFeatures.cs` |
| Huấn luyện FastTree | `BloodDispatch.Simulation/Training/ResponseModelTrainer.cs` |
| Bốn bậc tìm kiếm, luồng điều phối | `BloodDispatch.Api/Services/DispatchService.cs` |
| Lấy máu từ kho, lô sắp hết hạn trước | `BloodDispatch.Api/Services/InventoryStore.cs` |

---

## 5. Hướng dẫn cài đặt và chạy

### 5.1. Yêu cầu

- .NET 8 SDK, Visual Studio 2022
- SQL Server 2022, SQL Server Management Studio (SSMS)
- Flutter SDK, Android SDK, máy ảo Android có Google Play (để nhận thông báo đẩy)

### 5.2. Tạo cơ sở dữ liệu

Chọn một trong hai cách:

**Cách 1 – Dùng script** (khuyên dùng, có sẵn dữ liệu mẫu và tài khoản demo)

1. Trong SSMS, tạo cơ sở dữ liệu trống tên `BloodDispatch`.
2. Chọn cơ sở dữ liệu `BloodDispatch`, chạy lần lượt bốn tệp trong thư mục `database/`: `01_schema.sql`, `02_data.sql`, `03_cap_nhat.sql`, `04_tinh_nang_moi.sql`. Đã có cơ sở dữ liệu từ trước thì chỉ cần chạy tệp 03 và 04 (chạy lại nhiều lần không sao).

**Cách 2 – Dùng EF Core migrations** (chỉ tạo bảng, không có dữ liệu mẫu và tài khoản demo)

1. Sửa chuỗi kết nối (mục 5.3).
2. Trong Visual Studio mở *Tools → NuGet Package Manager → Package Manager Console*, chọn **Default project** là `BloodDispatch.Infrastructure`, rồi chạy:

```powershell
Update-Database
```

### 5.3. Cấu hình máy chủ

Trong `BloodDispatch.Api/appsettings.json`, chỉ sửa các mục dưới đây và **giữ nguyên các mục còn lại** (`Jwt`, `Dispatch`…):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost;Database=BloodDispatch;Trusted_Connection=True;TrustServerCertificate=True"
  },
  "Prediction": {
    "ModelPath": "mo-hinh/response-model.zip",
    "AlphaScale": 0.5,
    "RarityWeight": 3
  },
  "Firebase": {
    "CredentialPath": "<duong-dan-toi-file-khoa-firebase-nam-ngoai-repo>.json"
  }
}
```

| Mục | Bắt buộc | Khi không cấu hình |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | Có | API không chạy được |
| `Prediction:ModelPath` | Không | Dùng công thức thủ công thay cho mô hình học máy |
| `Firebase:CredentialPath` | Không | Không gửi thông báo đẩy, chỉ ghi log |
| `Smtp:User`, `Smtp:Password` | Không | Mã xác nhận quên mật khẩu in ra log thay vì gửi email |

**Bảo mật:**

- File khóa Firebase **không được commit** lên repo.
- Mật khẩu SMTP đặt trong **User Secrets**, không ghi vào `appsettings.json`. Trong Visual Studio: chuột phải `BloodDispatch.Api` → *Manage User Secrets*.

```json
{
  "Smtp": { "User": "email@gmail.com", "Password": "<app-password>" }
}
```

### 5.4. Chạy máy chủ API

1. Mở `BloodDispatch.sln` bằng Visual Studio.
2. Chọn `BloodDispatch.Api` làm Startup Project, chọn profile **http**, nhấn **F5**.
3. API chạy ở `http://localhost:5057`; tài liệu API tại `http://localhost:5057/swagger`.

### 5.5. Chạy ứng dụng di động

1. Đặt tệp `google-services.json` của project Firebase (package `vn.blooddispatch.blooddispatch_app`) vào `BloodDispatch.Mobile/android/app/`. Tệp này không có trong repo, thiếu tệp thì ứng dụng không build được.
2. Mở máy ảo Android.
3. Chạy:

```bash
cd BloodDispatch.Mobile
flutter pub get
flutter run
```

Địa chỉ máy chủ khai báo trong `lib/core/app_config.dart`:

| Thiết bị | `baseUrl` |
|---|---|
| Máy ảo Android | `http://10.0.2.2:5057/api` (mặc định) |
| Điện thoại thật qua cáp USB | `http://localhost:5057/api`, kèm lệnh `adb reverse tcp:5057 tcp:5057` |

### 5.6. Chạy bộ mô phỏng (tùy chọn)

- Chạy dự án `BloodDispatch.Simulation`: mô phỏng 12 tháng và xuất file CSV.
- Chạy với tham số `train`: huấn luyện lại mô hình học máy từ dữ liệu lời gọi do bộ mô phỏng ghi ra (`calls.csv`). Để ghi tệp này, đặt `ExportTrainingData = true` trong `DemoMoPhong.cs` rồi chạy mô phỏng trước. Mô hình tốt nhất được lưu thành `response-model.zip`; chép tệp này vào thư mục `mo-hinh` của dự án API.

---

## 6. Tài khoản demo

| Vai trò | Email | Mật khẩu |
|---|---|---|
| Điều phối viên | dieuphoi@benhvien.vn | BloodDispatch2026 |
| Người hiến máu | k02092005@gmail.com | luxxie29 |

> Đây chỉ là tài khoản thử nghiệm.

---

## 7. Kết quả mô phỏng 12 tháng (10 lần lặp)

| Chiến lược | Đáp ứng (%) | Lời gọi / đơn vị | Bỏ cuộc (%) | Nhóm O cho BN khác nhóm |
|---|---|---|---|---|
| Nhắn tin hàng loạt | 36,7 | 26,56 | 10,38 | 261 |
| Gọi người gần nhất | 75,8 | 5,55 | 14,85 | 300 |
| CP-SAT + công thức thủ công | 82,8 | 6,28 | 13,86 | 83 |
| **CP-SAT + AI (FastTree)** | **84,7** | 6,48 | 13,68 | 110 |

- CP-SAT + công thức thủ công so với gọi người gần nhất: đáp ứng cao hơn **6,97 điểm phần trăm** (thắng 10/10 lần lặp); dùng nhóm O cho bệnh nhân khác nhóm **ít hơn khoảng 3,6 lần**.
- Mô hình FastTree: AUC 0,695, tỉ số dự đoán / thực tế 1,01. Công thức thủ công ban đầu ước lượng cao gấp 2,24 lần.
- Thêm AI vào CP-SAT: đáp ứng tăng thêm **1,95 điểm phần trăm** (p = 0,0004, thắng 10/10 lần lặp).

---

## 8. Hạn chế và hướng phát triển

- Mô hình học máy được huấn luyện trên **dữ liệu mô phỏng**, chưa kiểm chứng trên người hiến thật. Khi có dữ liệu thật, huấn luyện lại từ bảng lời gọi; theo dõi độ lệch trên màn Hiệu quả AI.
- Thời gian di chuyển ước lượng từ khoảng cách đường chim bay. Phần tính theo đường đi thực tế bằng OSRM đã có trong mã nguồn nhưng mặc định tắt.
- Chỉ có ứng dụng Android; chưa có bản iOS, giao diện quản trị riêng và điều phối liên viện.
- Kiểm thử tự động (445 ca xUnit) chạy trên cơ sở dữ liệu trong bộ nhớ nên chưa kiểm được các ràng buộc riêng của SQL Server.
