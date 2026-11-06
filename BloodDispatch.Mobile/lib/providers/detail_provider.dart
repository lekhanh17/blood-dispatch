import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/round.dart';

// =====================================================================
// Chi tiet mot yeu cau: tien do, lich su cac dot goi, ban ghi quyet dinh.
// =====================================================================

final requestDetailProvider =
    FutureProvider.family<RequestDetail, String>((ref, requestId) async {
  final res = await ApiClient.instance.dio.get('/requests/$requestId/detail');

  if (res.statusCode != 200) {
    throw Exception(readErrorMessage(res, 'Không tải được chi tiết yêu cầu'));
  }

  return RequestDetail.fromJson(res.data as Map<String, dynamic>);
});