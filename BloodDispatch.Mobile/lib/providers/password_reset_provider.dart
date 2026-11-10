import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';

// =====================================================================
// QUEN MAT KHAU
//   POST /api/auth/forgot-password  {email}
//   POST /api/auth/reset-password   {email, code, newPassword}
// =====================================================================

class PasswordResetRepository {
  Dio get _dio => ApiClient.instance.dio;

  /// May chu luon tra 200 du email co ton tai hay khong (chong do email).
  Future<void> requestCode(String email) async {
    final res = await _dio.post(
      '/auth/forgot-password',
      data: {'email': email},
    );
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không gửi được mã xác nhận'));
    }
  }

  Future<void> resetPassword({
    required String email,
    required String code,
    required String newPassword,
  }) async {
    final res = await _dio.post('/auth/reset-password', data: {
      'email': email,
      'code': code,
      'newPassword': newPassword,
    });

    if (res.statusCode == 200) return;

    // Identity tra danh sach loi chi tiet (vd. mat khau thieu chu so)
    final data = res.data;
    if (data is Map && data['errors'] is List && (data['errors'] as List).isNotEmpty) {
      throw Exception((data['errors'] as List).join('\n'));
    }

    throw Exception(readErrorMessage(res, 'Không đặt lại được mật khẩu'));
  }
}

final passwordResetRepositoryProvider =
    Provider((ref) => PasswordResetRepository());