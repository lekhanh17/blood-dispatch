import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/account.dart';
import 'auth_provider.dart';

// =====================================================================
// HO SO TAI KHOAN
// =====================================================================

class AccountRepository {
  final Dio _dio = ApiClient.instance.dio;

  Future<Account> fetchMe() async {
    final res = await _dio.get('/account/me');

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được hồ sơ'));
    }

    return Account.fromJson(res.data as Map<String, dynamic>);
  }

  Future<Account> update({
    required String fullName,
    String? phoneNumber,
  }) async {
    final res = await _dio.put('/account/me', data: {
      'fullName': fullName,
      'phoneNumber': phoneNumber,
    });

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không cập nhật được hồ sơ'));
    }

    return Account.fromJson(res.data as Map<String, dynamic>);
  }

  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  }) async {
    final res = await _dio.post('/account/change-password', data: {
      'currentPassword': currentPassword,
      'newPassword': newPassword,
    });

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không đổi được mật khẩu'));
    }
  }

  /// Tai anh dai dien len. Tra ve duong dan tuong doi do may chu sinh ra.
  Future<String> uploadAvatar(String filePath) async {
    final formData = FormData.fromMap({
      'file': await MultipartFile.fromFile(filePath),
    });

    // Phai chi ro kieu noi dung multipart o day. Dio duoc cau hinh mac dinh
    // la application/json cho moi loi goi, neu khong ghi de thi may chu
    // khong doc duoc tep dinh kem.
    final res = await _dio.post(
      '/account/avatar',
      data: formData,
      options: Options(contentType: 'multipart/form-data'),
    );

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được ảnh lên'));
    }

    return (res.data as Map<String, dynamic>)['avatarUrl'] as String;
  }

  Future<void> deleteAvatar() async {
    final res = await _dio.delete('/account/avatar');

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không xoá được ảnh'));
    }
  }
}

final accountRepositoryProvider = Provider((ref) => AccountRepository());

// Theo doi ma nguoi dung: doi tai khoan la tai lai, khong hien ho so cu.
final accountProvider = FutureProvider<Account>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(accountRepositoryProvider).fetchMe();
});