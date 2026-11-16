import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/inventory.dart';

// =====================================================================
// KHO MAU
//   Xem : GET /inventory
//   Sua : PUT /inventory   (chi gui nhung nhom co thay doi)
// =====================================================================

/// Kho vua bi he thong lay mau trong luc dieu phoi vien dang sua.
class InventoryConflictException implements Exception {
  final String message;
  const InventoryConflictException(this.message);

  @override
  String toString() => message;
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

  Future<Inventory> save(List<InventoryChange> changes) async {
    final res = await _dio.put('/inventory', data: {
      'items': changes.map((c) => c.toJson()).toList(),
    });

    if (res.statusCode == 409) {
      throw InventoryConflictException(
          readErrorMessage(res, 'Kho vừa thay đổi. Hãy tải lại.'));
    }
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không lưu được kho máu'));
    }

    return Inventory.fromJson(res.data as Map<String, dynamic>);
  }
}

final inventoryRepositoryProvider = Provider((ref) => InventoryRepository());