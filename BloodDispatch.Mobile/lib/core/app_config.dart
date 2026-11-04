// =====================================================================
// Cau hinh ung dung.
//
// DIA CHI BACKEND - dang dung: MAY AO ANDROID
//
// 10.0.2.2 la dia chi dac biet cua may ao Android, tro ve localhost cua
// MAY THAT. Dung "localhost" trong may ao se tro ve chinh no, va loi goi
// khong bao gio toi duoc backend.
//
// HAI CACH KHAC, khi can chay tren dien thoai that:
//
//   Qua cap USB (goi y - khong can IP, khong can Wi-Fi, khong mo tuong lua):
//     static const String baseUrl = 'http://localhost:5057/api';
//     Truoc khi mo app phai chay:  adb reverse tcp:5057 tcp:5057
//
//   Qua Wi-Fi:
//     static const String baseUrl = 'http://192.168.1.12:5057/api';
//     Thay bang IPv4 Address cua card Wi-Fi, xem bang lenh ipconfig.
//     Backend phai chay voi --urls "http://0.0.0.0:5057".
// =====================================================================

class AppConfig {
  static const String baseUrl = 'http://10.0.2.2:5057/api';

  /// Khoang gian cach toi thieu giua hai lan hien mau, tinh bang ngay.
  static const int minGapDays = 84;

  /// Dia chi goc cua may chu, bo phan "/api" o cuoi.
  /// Anh dai dien duoc tra ve duoi dang duong dan tuong doi ("/avatars/x.jpg")
  /// nen phai ghep voi dia chi goc nay moi tai duoc.
  static String get serverOrigin =>
      baseUrl.endsWith('/api')
          ? baseUrl.substring(0, baseUrl.length - 4)
          : baseUrl;

  /// Ghep duong dan tuong doi thanh dia chi day du. Tra ve null neu chua
  /// co anh, de man hinh biet ma hien chu cai dau ten thay the.
  static String? absoluteUrl(String? relative) {
    if (relative == null || relative.isEmpty) return null;
    if (relative.startsWith('http')) return relative;
    return '$serverOrigin$relative';
  }
}