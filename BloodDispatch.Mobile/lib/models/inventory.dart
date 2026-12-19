// =====================================================================
// Kho mau cua benh vien.
//
// Muc 6.4: kho theo CHE PHAM va LO (han dung). May chu luon tra du 4 che
// pham x 8 nhom. "items" van giu - tong hong cau con dung duoc theo 8 nhom,
// dung cho the kho o trang chu dieu phoi vien.
// =====================================================================

import 'blood_component.dart';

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

  const InventoryGroup({
    required this.bloodGroup,
    required this.rhFactor,
    required this.bloodGroupText,
    required this.unitsAvailable,
    required this.expiringSoonUnits,
    required this.expiredUnits,
    required this.nearestExpiry,
    required this.lots,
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

  const InventoryComponent({
    required this.component,
    required this.componentText,
    required this.shelfLifeDays,
    required this.expiringSoonDays,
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

  const Inventory({
    required this.hospitalId,
    required this.hospitalName,
    required this.items,
    this.components = const <InventoryComponent>[],
    this.expiredUnits = 0,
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
