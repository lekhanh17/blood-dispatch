// =====================================================================
// Kho mau cua benh vien.
//
// Muc 6.4: kho theo CHE PHAM va LO (han dung). May chu luon tra du 4 che
// pham x 8 nhom. "items" van giu - tong hong cau con dung duoc theo 8 nhom,
// dung cho the kho o trang chu dieu phoi vien.
// =====================================================================

import 'blood_component.dart';

/// Trang thai du bao so ngay cung ung (muc 6.8) - trung chuoi may chu.
class SupplyStatus {
  SupplyStatus._();

  static const String noData = 'NoData';
  static const String noUsage = 'NoUsage';
  static const String ok = 'Ok';
  static const String watch = 'Watch';
  static const String shortage = 'Shortage';
}

/// "~2,5 ngày" (dau phay thap phan kieu Viet), ">60" thi "trên 60 ngày".
String formatSupplyDays(double days) {
  if (days >= 60) return 'trên 60 ngày';
  if (days <= 0) return 'đã hết';
  final String n = days == days.roundToDouble()
      ? days.toStringAsFixed(0)
      : days.toStringAsFixed(1).replaceAll('.', ',');
  return '~$n ngày';
}

class InventoryItem {
  /// "A", "B", "AB", "O" - giu nguyen chuoi may chu gui de gui lai.
  final String bloodGroup;

  /// "Positive" / "Negative".
  final String rhFactor;

  /// "A+", "O-"... de hien thi.
  final String bloodGroupText;

  final int unitsAvailable;
  final DateTime? updatedAt;

  const InventoryItem({
    required this.bloodGroup,
    required this.rhFactor,
    required this.bloodGroupText,
    required this.unitsAvailable,
    required this.updatedAt,
  });

  factory InventoryItem.fromJson(Map<String, dynamic> j) => InventoryItem(
        bloodGroup: j['bloodGroup'] as String,
        rhFactor: j['rhFactor'] as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        unitsAvailable: (j['unitsAvailable'] ?? 0) as int,
        updatedAt: j['updatedAt'] == null
            ? null
            : DateTime.parse(j['updatedAt'] as String),
      );
}

/// DateOnly cua may chu ("2026-12-24"): ngay thuan, khong mui gio.
DateTime? _dateOnly(Object? v) {
  if (v is! String || v.isEmpty) return null;
  final DateTime? d = DateTime.tryParse(v);
  return d == null ? null : DateTime(d.year, d.month, d.day);
}

/// Mot lo: cung nhom, che pham, han dung.
class InventoryLot {
  final String id;
  final int units;

  /// Null = so lieu cu, chua nhap han dung.
  final DateTime? expiryDate;
  final bool expired;

  /// So ngay con lai (0 = het han cuoi ngay hom nay). Null khi khong ro han.
  final int? daysLeft;

  const InventoryLot({
    required this.id,
    required this.units,
    required this.expiryDate,
    required this.expired,
    required this.daysLeft,
  });

  factory InventoryLot.fromJson(Map<String, dynamic> j) => InventoryLot(
        id: j['id'] as String,
        units: (j['units'] ?? 0) as int,
        expiryDate: _dateOnly(j['expiryDate']),
        expired: (j['expired'] ?? false) as bool,
        daysLeft: j['daysLeft'] as int?,
      );
}

/// Mot nhom mau trong mot che pham.
class InventoryGroup {
  final String bloodGroup;
  final String rhFactor;
  final String bloodGroupText;
  final int unitsAvailable;
  final int expiringSoonUnits;
  final int expiredUnits;
  final DateTime? nearestExpiry;

  /// Cac lo con don vi, theo thu tu FEFO (het han som truoc).
  final List<InventoryLot> lots;

  // ---- Muc 6.8 ----
  final double avgDailyUse;

  /// Null = khong tieu thu hoac chua du du lieu.
  final double? daysOfSupply;

  /// Xem SupplyStatus.
  final String supplyStatus;

  const InventoryGroup({
    required this.bloodGroup,
    required this.rhFactor,
    required this.bloodGroupText,
    required this.unitsAvailable,
    required this.expiringSoonUnits,
    required this.expiredUnits,
    required this.nearestExpiry,
    required this.lots,
    this.avgDailyUse = 0,
    this.daysOfSupply,
    this.supplyStatus = SupplyStatus.noData,
  });

  factory InventoryGroup.fromJson(Map<String, dynamic> j) => InventoryGroup(
        bloodGroup: j['bloodGroup'] as String,
        rhFactor: j['rhFactor'] as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        unitsAvailable: (j['unitsAvailable'] ?? 0) as int,
        expiringSoonUnits: (j['expiringSoonUnits'] ?? 0) as int,
        expiredUnits: (j['expiredUnits'] ?? 0) as int,
        nearestExpiry: _dateOnly(j['nearestExpiry']),
        lots: ((j['lots'] ?? const <dynamic>[]) as List)
            .map((e) => InventoryLot.fromJson(e as Map<String, dynamic>))
            .toList(),
        avgDailyUse: (j['avgDailyUse'] as num?)?.toDouble() ?? 0,
        daysOfSupply: (j['daysOfSupply'] as num?)?.toDouble(),
        supplyStatus: (j['supplyStatus'] ?? SupplyStatus.noData) as String,
      );
}

/// Mot che pham, du 8 nhom.
class InventoryComponent {
  final String component;
  final String componentText;
  final int shelfLifeDays;
  final int expiringSoonDays;
  final int unitsAvailable;
  final int expiringSoonUnits;
  final int expiredUnits;
  final List<InventoryGroup> groups;

  /// Nguong so ngay cung ung (muc 6.8).
  final int shortageDays;
  final int watchDays;

  const InventoryComponent({
    required this.component,
    required this.componentText,
    required this.shelfLifeDays,
    required this.expiringSoonDays,
    this.shortageDays = 0,
    this.watchDays = 0,
    required this.unitsAvailable,
    required this.expiringSoonUnits,
    required this.expiredUnits,
    required this.groups,
  });

  String get label =>
      componentText.isNotEmpty ? componentText : BloodComponents.label(component);

  factory InventoryComponent.fromJson(Map<String, dynamic> j) =>
      InventoryComponent(
        component: BloodComponents.parse(j['component']),
        componentText: (j['componentText'] ?? '') as String,
        shelfLifeDays: (j['shelfLifeDays'] ?? 0) as int,
        expiringSoonDays: (j['expiringSoonDays'] ?? 0) as int,
        shortageDays: (j['shortageDays'] ?? 0) as int,
        watchDays: (j['watchDays'] ?? 0) as int,
        unitsAvailable: (j['unitsAvailable'] ?? 0) as int,
        expiringSoonUnits: (j['expiringSoonUnits'] ?? 0) as int,
        expiredUnits: (j['expiredUnits'] ?? 0) as int,
        groups: ((j['groups'] ?? const <dynamic>[]) as List)
            .map((e) => InventoryGroup.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class Inventory {
  final String hospitalId;
  final String hospitalName;

  /// Tong hong cau con dung duoc theo 8 nhom (the trang chu).
  final List<InventoryItem> items;

  final List<InventoryComponent> components;

  /// Don vi da qua han con nam trong kho (chua huy).
  final int expiredUnits;

  // ---- Muc 6.8 ----
  final bool enoughHistory;
  final int historyDays;
  final int forecastWindowDays;

  const Inventory({
    required this.hospitalId,
    required this.hospitalName,
    required this.items,
    this.components = const <InventoryComponent>[],
    this.expiredUnits = 0,
    this.enoughHistory = false,
    this.historyDays = 0,
    this.forecastWindowDays = 0,
  });

  factory Inventory.fromJson(Map<String, dynamic> j) => Inventory(
        hospitalId: j['hospitalId'] as String,
        hospitalName: (j['hospitalName'] ?? '') as String,
        items: ((j['items'] ?? []) as List)
            .map((e) => InventoryItem.fromJson(e as Map<String, dynamic>))
            .toList(),
        components: ((j['components'] ?? const <dynamic>[]) as List)
            .map((e) => InventoryComponent.fromJson(e as Map<String, dynamic>))
            .toList(),
        expiredUnits: (j['expiredUnits'] ?? 0) as int,
        enoughHistory: (j['enoughHistory'] ?? false) as bool,
        historyDays: (j['historyDays'] ?? 0) as int,
        forecastWindowDays: (j['forecastWindowDays'] ?? 0) as int,
      );

  /// Che pham theo ma; null neu may chu khong tra.
  InventoryComponent? component(String code) {
    for (final InventoryComponent c in components) {
      if (c.component == code) return c;
    }
    return null;
  }

  /// Lan cap nhat gan nhat trong 8 nhom.
  DateTime? get lastUpdated {
    DateTime? latest;
    for (final InventoryItem i in items) {
      final DateTime? t = i.updatedAt;
      if (t != null && (latest == null || t.isAfter(latest))) latest = t;
    }
    return latest;
  }
}
