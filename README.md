# Hệ thống hỗ trợ ra quyết định điều phối người hiến máu khẩn cấp

Đồ án chuyên ngành — Lê Mai Quốc Khánh

## Mô tả

Hệ thống hỗ trợ ngân hàng máu quyết định gọi ai, gọi bao nhiêu người, theo thứ tự
nào khi cần huy động người hiến máu trong tình huống khẩn cấp. Bài toán được mô
hình hóa dưới dạng tối ưu tổ hợp có ràng buộc và giải bằng CP-SAT.

## Công nghệ

- Ứng dụng di động: Flutter (Android)
- Máy chủ ứng dụng: ASP.NET Core 8, C#
- Cơ sở dữ liệu: SQL Server
- Tối ưu hóa: Google OR-Tools (CP-SAT)

## Cấu trúc dự án

| Dự án | Vai trò |
|---|---|
| BloodDispatch.Api | Controllers, DTO, xác thực, Swagger |
| BloodDispatch.Domain | Entities và quy tắc nghiệp vụ |
| BloodDispatch.Infrastructure | EF Core, repositories, kênh thông báo |
| BloodDispatch.Optimization | Mô hình bài toán và bộ giải OR-Tools |
| BloodDispatch.Simulation | Console: sinh dữ liệu, chạy kịch bản, xuất CSV |
| BloodDispatch.Tests | Kiểm thử |

Quy tắc phụ thuộc: Api → Infrastructure → Domain; Optimization → Domain;
Simulation → Optimization. Domain không tham chiếu tới dự án nào.

## Dựng lại hệ thống từ số không

1. Cài .NET 8 SDK và SQL Server Developer Edition
2. Tạo cơ sở dữ liệu trống tên `BloodDispatch`
3. Sửa chuỗi kết nối trong `BloodDispatch.Api/appsettings.Development.json`
4. Chạy `dotnet build` tại thư mục gốc

## Nhật ký tiến độ

- Tuần 1: khởi tạo solution 6 dự án, xác nhận OR-Tools chạy được

## Tác dụng của Google OR-Tools

- Google OR-Tools là một bộ công cụ mã nguồn mở do Google phát triển nhằm giải quyết
các bài toán tối ưu hóa tổ hợp phức tạp. Nó giúp tìm ra phương án tối ưu hoặc tốt nhất
từ một tập hợp vô số các lựa chọn khác nhau cho các bài toán về vận tải, lập lịch và 
phân bổ nguồn lực.