// =====================================================================
// Cau hinh ung dung.
//
// 10.0.2.2 la dia chi dac biet cua thiet bi gia lap Android, tro ve
// localhost cua MAY THAT. Dung "localhost" trong gia lap se tro ve chinh
// no, va loi goi khong bao gio toi duoc backend.
//
// Neu chay tren DIEN THOAI THAT cam day: thay bang dia chi IP cua may
// tinh trong mang LAN, vi du http://192.168.1.12:5043/api, va khoi dong
// backend bang lenh:
//     dotnet run --urls "http://0.0.0.0:5043"
// =====================================================================

class AppConfig {
  static const String baseUrl = 'http://10.0.2.2:5043/api';

  /// Khoang gian cach toi thieu giua hai lan hien mau, tinh bang ngay.
  static const int minGapDays = 84;
}