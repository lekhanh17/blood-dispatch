import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/models.dart';

// =====================================================================
// DU LIEU YEU CAU MAU
// =====================================================================

class RequestRepository {
  final _dio = ApiClient.instance.dio;

  /// Thoi gian cho rieng cho lenh dieu phoi. Mac dinh cua ApiClient la 30
  /// giay, nhung dieu phoi phai nap du lieu, giai CP-SAT qua toi da 4 bac
  /// leo thang (moi bac toi da 5 giay) roi moi ghi CSDL, nen de 90 giay.
  static const Duration _dispatchTimeout = Duration(seconds: 90);

  Future<List<BloodRequestModel>> fetchOpen() async {
    final res = await _dio.get('/requests');

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được danh sách yêu cầu'));
    }

    return (res.data as List)
        .map((e) => BloodRequestModel.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  Future<BloodRequestModel> create({
    required String hospitalId,
    required String bloodGroup,
    required String rhFactor,
    String component = 'WholeBlood',
    required int unitsNeeded,
    required DateTime deadline,
    required String priority,
  }) async {
    final res = await _dio.post('/requests', data: {
      'hospitalId': hospitalId,
      'bloodGroup': bloodGroup,
      'rhFactor': rhFactor,
      // Muc 6.4: che pham can; khong gui thi may chu hieu la mau toan phan.
      'component': component,
      'unitsNeeded': unitsNeeded,
      // toIso8601String cua DateTime co mui gio cua may -> backend doc dung
      'deadline': deadline.toIso8601String(),
      'priority': priority,
    });

    if (res.statusCode != 200 && res.statusCode != 201) {
      throw Exception(readErrorMessage(res, 'Không tạo được yêu cầu'));
    }

    return BloodRequestModel.fromJson(res.data as Map<String, dynamic>);
  }

  /// Goi bo giai CP-SAT. Day la loi goi quan trong nhat cua ca ung dung.
  Future<DispatchResult> dispatch(String requestId) async {
    final res = await _dio.post(
      '/requests/$requestId/dispatch',
      options: Options(receiveTimeout: _dispatchTimeout),
    );

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không điều phối được'));
    }

    return DispatchResult.fromJson(res.data as Map<String, dynamic>);
  }
}

final requestRepositoryProvider = Provider((ref) => RequestRepository());

/// Danh sach yeu cau dang mo. Dung FutureProvider de tu co trang thai
/// dang tai va trang thai loi, khong phai viet tay.
final openRequestsProvider = FutureProvider<List<BloodRequestModel>>((ref) {
  return ref.watch(requestRepositoryProvider).fetchOpen();
});