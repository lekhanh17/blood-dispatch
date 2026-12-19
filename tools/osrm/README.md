# Thời gian di chuyển theo đường thật (OSRM) – mục 6.6

Mặc định, bộ giải ước tính thời gian di chuyển theo **đường chim bay / 22 km/h**. Khi bật mục này, máy chủ BloodDispatch hỏi một máy chủ **OSRM tự host**: mỗi lần điều phối chỉ gọi **một** lệnh Table API, lấy thời gian từ bệnh viện tới hàng trăm ứng viên. Sau đó máy chủ nhân thêm hệ số giờ cao điểm.

- Bước lọc bán kính bằng `geography` của SQL Server vẫn giữ nguyên. OSRM chỉ thay con số "mất bao nhiêu phút".
- OSRM lỗi, mất mạng hoặc quá 4 giây không trả lời thì hệ thống tự lùi về đường chim bay và vẫn điều phối bình thường. Sau một lần lỗi, máy chủ tạm không gọi OSRM trong 2 phút để các lần điều phối sau không phải chờ.
- **Không** dùng máy chủ công khai `router.project-osrm.org` cho việc này. Máy chủ đó giới hạn lượt gọi, chỉ dùng cho nút "Chỉ đường" (`/api/routes`).

## Thư mục này có gì

| File | Dùng để |
|---|---|
| `xe_may.lua` | Hồ sơ **xe máy** cho OSRM 6.0. Mượn toàn bộ `car.lua`, chỉ đổi phần khác nhau: không vào cao tốc, đọc thẻ `motorcycle=*`, xe nhỏ đi được hẻm, tốc độ đô thị thấp hơn ô tô. |
| `CHAY-OSRM.cmd` | Windows + Docker Desktop: tải bản đồ Việt Nam, xử lý bằng `xe_may.lua` rồi chạy OSRM ở cổng **5050**. |
| `data/` | Tạo ra khi chạy (bản đồ và kết quả xử lý, hàng trăm MB). **Không** đưa lên git (đã có trong `.gitignore`). |

## Chạy trên Windows

1. Cài và mở **Docker Desktop**. Nên cấp cho Docker từ 4 GB RAM trở lên (Settings → Resources).
2. Bấm đúp `tools\osrm\CHAY-OSRM.cmd`.
   - Lần đầu, script tải `vietnam-latest.osm.pbf` từ Geofabrik rồi chạy `osrm-extract` → `osrm-partition` → `osrm-customize`, mất một lúc.
   - Các lần sau, script chạy ngay.
3. Khi thấy dòng `running and waiting for requests`, mở thử địa chỉ sau trên trình duyệt:
   `http://localhost:5050/table/v1/driving/106.66,10.757;106.70,10.78?sources=0`
   Kết quả đúng có `"code":"Ok"` và một hàng `durations` (tính bằng giây).
4. Giữ cửa sổ đó mở trong lúc chạy API.

Nếu đã sửa `xe_may.lua`, hãy xóa thư mục `data\` rồi chạy lại script để xử lý lại bản đồ.

## Chạy trên Linux (máy chủ thật)

```bash
cd tools/osrm && mkdir -p data
curl -L -o data/vietnam-latest.osm.pbf https://download.geofabrik.de/asia/vietnam-latest.osm.pbf
IMG=ghcr.io/project-osrm/osrm-backend:v6.0.0
docker run --rm -t -v "$PWD/data:/data" -v "$PWD/xe_may.lua:/opt/xe_may.lua" $IMG \
  osrm-extract -p /opt/xe_may.lua /data/vietnam-latest.osm.pbf
docker run --rm -t -v "$PWD/data:/data" $IMG osrm-partition /data/vietnam-latest.osrm
docker run --rm -t -v "$PWD/data:/data" $IMG osrm-customize /data/vietnam-latest.osrm
docker run -d --restart unless-stopped --name osrm -p 5050:5000 -v "$PWD/data:/data" $IMG \
  osrm-routed --algorithm mld --max-table-size 1000 /data/vietnam-latest.osrm
```

`xe_may.lua` phải nằm **cùng thư mục với `car.lua`** (trong ảnh Docker là `/opt`), vì file này gọi `require('car')`.

## Bật trong BloodDispatch

Không cần sửa `appsettings.json`. Bật trên máy mình bằng user-secrets:

```powershell
cd BloodDispatch.Api
dotnet user-secrets set "Dispatch:Routing:Enabled" "true"
dotnet user-secrets set "Dispatch:Routing:BaseUrl" "http://localhost:5050/"
```

Tắt lại: `dotnet user-secrets remove "Dispatch:Routing:Enabled"`.

Sau khi bật, màn **Kết quả điều phối** trên app hiện thêm dòng "Thời gian di chuyển tính theo đường thật (bản đồ OSRM)". Nếu OSRM không chạy, dòng đó báo "ước tính theo đường chim bay".

## Các tham số (`Dispatch:Routing` trong `appsettings.json`)

| Khóa | Mặc định | Ý nghĩa |
|---|---|---|
| `Enabled` | `false` | Tắt thì dùng công thức cũ, không gọi mạng. |
| `BaseUrl` | `http://localhost:5050/` | Địa chỉ `osrm-routed`. Sai định dạng thì API báo lỗi ngay khi khởi động. |
| `TimeoutSeconds` | `4` | Quá thời gian này thì lùi về đường chim bay. |
| `MaxRoutedCandidates` | `300` | Chỉ hỏi OSRM cho 300 ứng viên gần nhất **có thể được chọn** (đúng nhóm máu, đang sẵn sàng, đủ sức khỏe). Người khác dùng đường chim bay. |
| `MaxDestinationsPerCall` | `300` | Số điểm đến tối đa trong một lần gọi. `--max-table-size` của OSRM phải lớn hơn số này (script đặt 1000). |
| `CacheMinutes` | `30` | Thời gian giữ kết quả trong bộ nhớ đệm, tính theo cặp tọa độ. |
| `FailureCooldownSeconds` | `120` | Sau khi OSRM lỗi, bỏ qua OSRM trong khoảng thời gian này. |
| `TrafficFactor` | `1.0` | Hệ số nhân thêm cho mọi thời gian lấy từ OSRM. |
| `RushHours` | 06:30–08:30 ×1,4 và 16:30–19:00 ×1,5, thứ Hai–thứ Sáu | Hệ số giờ cao điểm, tính theo giờ của máy chủ. Chỉ dùng khi `Enabled` = `true`, áp dụng cho cả thời gian đường thật lẫn thời gian ước tính. Không hỗ trợ khung giờ qua nửa đêm. Hệ số bị chặn trong khoảng 1–3. |

Các hệ số trên là ước lượng ban đầu. Từ mục 6.9, người hiến tự báo giờ đến (`Call.EtaAt`). Khi đã có đủ dữ liệu thật, có thể so giờ đến thực tế với số phút dự báo để chỉnh `TrafficFactor` và `RushHours`.

## Đã kiểm tra gì

Trong môi trường phát triển, chúng tôi chạy `osrm-routed` 6.0 thật trên một bản đồ nhỏ tự dựng:

- Với `xe_may.lua`, xe máy **không** đi cao tốc (phải vòng 9,4 km thay vì 6,6 km), **không** vào đường có `motorcycle=no`, và đi trên đường chính ở 40 km/h.
- Máy chủ BloodDispatch đọc đúng kết quả của Table API, kể cả ô `null` (không có đường).
- Hệ thống lùi về đường chim bay khi OSRM tắt.
- Một lệnh gọi 300 điểm chạy dưới 0,1 giây.

Bản đồ Việt Nam đầy đủ chưa được chạy trong môi trường đó vì không tải được file; hãy chạy `CHAY-OSRM.cmd` để kiểm tra trên máy thật.
