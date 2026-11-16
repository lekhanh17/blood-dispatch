// =====================================================================
// Kho mau cua benh vien - 8 nhom, may chu luon tra du ca 8 dong.
// =====================================================================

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

class Inventory {
  final String hospitalId;
  final String hospitalName;
  final List<InventoryItem> items;

  const Inventory({
    required this.hospitalId,
    required this.hospitalName,
    required this.items,
  });

  factory Inventory.fromJson(Map<String, dynamic> j) => Inventory(
        hospitalId: j['hospitalId'] as String,
        hospitalName: (j['hospitalName'] ?? '') as String,
        items: ((j['items'] ?? []) as List)
            .map((e) => InventoryItem.fromJson(e as Map<String, dynamic>))
            .toList(),
      );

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

/// Mot dong thay doi gui len may chu.
class InventoryChange {
  final InventoryItem original;
  final int newUnits;

  const InventoryChange(this.original, this.newUnits);

  Map<String, dynamic> toJson() => {
        'bloodGroup': original.bloodGroup,
        'rhFactor': original.rhFactor,
        'unitsAvailable': newUnits,
        // So luc mo man hinh - may chu dung de phat hien kho vua bi
        // he thong lay mau trong luc dang sua.
        'expectedUnits': original.unitsAvailable,
      };
}