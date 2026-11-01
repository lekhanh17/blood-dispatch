import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/models.dart';

// =====================================================================
// TRANG THAI DANG NHAP
//
// Dung Notifier cua Riverpod 3. Phien ban 2 dung StateNotifier nhung lop
// do da bi go bo o phien ban 3. Diem khac biet:
//   - extends Notifier<T> thay vi StateNotifier<T>
//   - trang thai ban dau tra ve tu ham build() thay vi truyen qua super()
//   - NotifierProvider thay vi StateNotifierProvider
// Bien 'state' van dung y het nhu cu.
// =====================================================================

enum AuthStatus { unknown, signedOut, signedIn }

class AuthState {
  final AuthStatus status;
  final AuthResult? user;
  final bool busy;
  final String? error;

  const AuthState({
    this.status = AuthStatus.unknown,
    this.user,
    this.busy = false,
    this.error,
  });

  AuthState copyWith({
    AuthStatus? status,
    AuthResult? user,
    bool? busy,
    String? error,
  }) =>
      AuthState(
        status: status ?? this.status,
        user: user ?? this.user,
        busy: busy ?? this.busy,
        error: error,
      );
}

class AuthNotifier extends Notifier<AuthState> {
  Dio get _dio => ApiClient.instance.dio;

  @override
  AuthState build() {
    // Khong await duoc trong build(). Day viec khoi phuc phien sang
    // vong lap su kien ke tiep; khi xong no se gan lai state.
    Future.microtask(_restore);
    return const AuthState();
  }

  /// Khi mo lai ung dung: con token thi vao thang, khong thi ra man dang nhap.
  Future<void> _restore() async {
    final token = await TokenStore.access;

    if (token == null || token.isEmpty) {
      state = const AuthState(status: AuthStatus.signedOut);
      return;
    }

    // Goi thu mot endpoint can xac thuc. Neu token het han, interceptor
    // tu doi refresh token; that bai thi moi coi nhu da dang xuat.
    // Ma 403 cung tinh la con phien - chi la tai khoan khong du quyen.
    try {
      final res = await _dio.get('/requests');
      if (res.statusCode == 200 || res.statusCode == 403) {
        state = AuthState(
          status: AuthStatus.signedIn,
          user: await _loadProfile(),
        );
        return;
      }
    } catch (_) {}

    await TokenStore.clear();
    state = const AuthState(status: AuthStatus.signedOut);
  }

  Future<AuthResult?> _loadProfile() async {
    final raw = await TokenStore.profile;
    if (raw == null) return null;

    try {
      return AuthResult.fromJson(jsonDecode(raw) as Map<String, dynamic>);
    } catch (_) {
      return null;
    }
  }

  // -------------------------------------------------------------------
  Future<bool> login(String email, String password) async {
    state = state.copyWith(busy: true);

    try {
      final res = await _dio.post('/auth/login', data: {
        'email': email.trim(),
        'password': password,
      });

      if (res.statusCode != 200) {
        state = state.copyWith(
          busy: false,
          error: readErrorMessage(res, 'Đăng nhập thất bại'),
        );
        return false;
      }

      final Map<String, dynamic> data =
          Map<String, dynamic>.from(res.data as Map);
      final user = AuthResult.fromJson(data);

      await TokenStore.save(
        access: user.accessToken,
        refresh: user.refreshToken,
        userId: user.userId,
      );

      // Luu ho so (bo token ra) de lan mo app sau van co hospitalId.
      await TokenStore.saveProfile(jsonEncode({
        ...data,
        'accessToken': '',
        'refreshToken': '',
      }));

      state = AuthState(status: AuthStatus.signedIn, user: user);
      return true;
    } on DioException catch (e) {
      final offline = e.type == DioExceptionType.connectionTimeout ||
          e.type == DioExceptionType.connectionError;

      state = state.copyWith(
        busy: false,
        error: offline
            ? 'Không kết nối được máy chủ. Kiểm tra backend đã chạy chưa.'
            : 'Lỗi kết nối: ${e.message}',
      );
      return false;
    }
  }

  // -------------------------------------------------------------------
  Future<void> logout() async {
    try {
      await _dio.post('/auth/logout');
    } catch (_) {
      // Mat mang van phai dang xuat duoc o phia may
    }

    await TokenStore.clear();
    state = const AuthState(status: AuthStatus.signedOut);
  }
}

final authProvider =
    NotifierProvider<AuthNotifier, AuthState>(AuthNotifier.new);