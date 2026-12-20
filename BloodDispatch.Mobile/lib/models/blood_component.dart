// =====================================================================
// CHE PHAM MAU (muc 6.4)
//
// Ma che pham trung voi enum BloodComponent cua may chu (JSON dang chuoi).
// Nhan hien thi de o ung dung vi can dung ca o nhung cho may chu khong gui
// chu (vd. nut chon khi tao yeu cau). Nhan cua may chu (componentText) van
// duoc uu tien khi co.
// =====================================================================

class BloodComponents {
  BloodComponents._();

  static const String wholeBlood = 'WholeBlood';
  static const String redCells = 'RedCells';
  static const String platelets = 'Platelets';
  static const String plasma = 'Plasma';

  /// Thu tu hien thi co dinh - trung voi may chu.
  static const List<String> all = <String>[wholeBlood, redCells, platelets, plasma];

  static String label(String code) => switch (code) {
        wholeBlood => 'Máu toàn phần',
        redCells => 'Khối hồng cầu',
        platelets => 'Khối tiểu cầu',
        plasma => 'Huyết tương tươi đông lạnh',
        _ => code,
      };

  /// Nhan ngan cho nut chon va the nho.
  static String shortLabel(String code) => switch (code) {
        wholeBlood => 'Toàn phần',
        redCells => 'Hồng cầu',
        platelets => 'Tiểu cầu',
        plasma => 'Huyết tương',
        _ => code,
      };

  /// Nguoi hien hien bang gan tach (mat lau hon hien mau thuong).
  static bool isApheresis(String code) => code == platelets || code == plasma;

  /// Cach nguoi hien se hien - de nguoi hien biet truoc khi nhan loi.
  static String donorAction(String code) => switch (code) {
        platelets => 'Hiến tiểu cầu (gạn tách)',
        plasma => 'Hiến huyết tương (gạn tách)',
        _ => 'Hiến máu toàn phần',
      };

  /// Doc ma tu JSON; thieu hoac la thi coi la mau toan phan nhu truoc.
  static String parse(Object? raw) =>
      raw is String && all.contains(raw) ? raw : wholeBlood;
}
