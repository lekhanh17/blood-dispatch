import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/ai_performance.dart';
import 'auth_provider.dart';

// =====================================================================
// HIEU QUA AI - GET /dispatcher/ai-performance?days=N
// Tham so: so ngay gan nhat (30 / 90 / 365).
// =====================================================================

final aiPerformanceProvider =
    FutureProvider.autoDispose.family<AiPerformance, int>((ref, days) async {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));

  final res = await ApiClient.instance.dio.get(
    '/dispatcher/ai-performance',
    queryParameters: {'days': days},
  );

  if (res.statusCode != 200) {
    throw Exception(readErrorMessage(res, 'Không tải được số liệu hiệu quả AI'));
  }

  return AiPerformance.fromJson(res.data as Map<String, dynamic>);
});