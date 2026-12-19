import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/inventory.dart';

// =====================================================================
// KHO MAU (muc 6.4 - theo che pham va lo)
//   Xem          : GET  /inventory
//   Nhap lo      : POST /inventory/lots
//   Sua mot lo   : PUT  /inventory/lots/{id}
//   Huy lo het han: POST /inventory/discard-expired
// Moi lenh tra ve toan bo kho moi de man hinh ve lai mot lan.
// =====================================================================

/// Kho vua bi he thong lay mau (hoac nguoi khac sua) trong luc dang thao tac.
class InventoryConflictException implements Exception {
  final String message;
  const InventoryConflictException(this.message);

  @override
  String toString() => message;
}

/// Ly do sua mot lo - trung voi InventoryMovementReason cua may chu.
class LotAdjustReason {
  LotAdjustReason._();

  /// Kiem ke: tang hoac giam.
  static const String adjusted = 'Adjusted';

  /// Da phat cho benh nhan ngoai he thong: chi giam.
  static const String issued = 'Issued';

  /// Huy (hong, het han): chi giam.
  static const String expired = 'Expired';
}

class InventoryRepository {
  Dio get _dio => ApiClient.instance.dio;

  Future<Inventory> fetch() async {
    final res = await _dio.get('/inventory');

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được kho máu'));
    }

    return Inventory.fromJson(res.data as Map<String, dynamic>);
  }

  /// Nhap mot lo. [expiryDate] null = may chu dung han goi y theo che pham.
  Future<Inventory> addLot({
    required String bloodGroup,
    required String rhFactor,
    required String component,
    required int units,
    DateTime? expiryDate,
  }) async {
    final res = await _dio.post('/inventory/lots', data: {
      'bloodGroup': bloodGroup,
      'rhFactor': rhFactor,
      'component': component,
      'units': units,
      if (expiryDate != null) 'expiryDate': _dateOnly(expiryDate),
    });
    return _read(res, 'Không nhập được lô máu');
  }

  /// Sua so don vi mot lo. [expectedUnits] la so luc mo man hinh.
  Future<Inventory> adjustLot(
    String lotId, {
    required int units,
    required int expectedUnits,
    required String reason,
  }) async {
    final res = await _dio.put('/inventory/lots/$lotId', data: {
      'units': units,
      'expectedUnits': expectedUnits,
      'reason': reason,
    });
    return _read(res, 'Không sửa được lô máu');
  }

  /// Dua moi lo da qua han ve 0.
  Future<Inventory> discardExpired() async {
    final res = await _dio.post('/inventory/discard-expired', data: <String, dynamic>{});
    return _read(res, 'Không hủy được các lô hết hạn');
  }

  Inventory _read(Response<dynamic> res, String fallback) {
    if (res.statusCode == 409) {
      throw InventoryConflictException(
          readErrorMessage(res, 'Kho vừa thay đổi. Hãy tải lại.'));
    }
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, fallback));
    }
    return Inventory.fromJson(res.data as Map<String, dynamic>);
  }

  /// "2026-12-24" - may chu doc DateOnly, khong gui gio / mui gio.
  static String _dateOnly(DateTime d) =>
      '${d.year.toString().padLeft(4, '0')}-'
      '${d.month.toString().padLeft(2, '0')}-'
      '${d.day.toString().padLeft(2, '0')}';
}

final inventoryRepositoryProvider = Provider((ref) => InventoryRepository());
