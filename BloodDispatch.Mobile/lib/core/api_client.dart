import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'app_config.dart';

// =====================================================================
// TANG GIAO TIEP VOI BACKEND
//
// Hai viec quan trong duoc xu ly tu dong o day, khong man hinh nao phai
// biet den:
//   1. Dinh kem access token vao moi loi goi.
//   2. Khi gap 401 - token het han - thi tu doi refresh token lay token
//      moi roi GOI LAI dung loi goi do. Nguoi dung khong he thay gi.
//
// Nho vay man hinh chi viec goi api.get(...) nhu binh thuong.
// =====================================================================

/// Luu token vao vung bao mat cua he dieu hanh.
/// KHONG dung SharedPreferences: do la file XML thuong, may da root doc duoc.
/// Android dung Keystore, iOS dung Keychain.
class TokenStore {
  static const _storage = FlutterSecureStorage();

  static const _kAccess = 'access_token';
  static const _kRefresh = 'refresh_token';
  static const _kUserId = 'user_id';
  static const _kProfile = 'profile_json';

  /// Ho so nguoi dung (ten, vai tro, benh vien truc thuoc), KHONG kem token.
  /// Can luu de khi mo lai ung dung van biet dieu phoi vien thuoc benh vien nao.
  static Future<void> saveProfile(String json) =>
      _storage.write(key: _kProfile, value: json);

  static Future<String?> get profile => _storage.read(key: _kProfile);

  static Future<void> save({
    required String access,
    required String refresh,
    required String userId,
  }) async {
    await _storage.write(key: _kAccess, value: access);
    await _storage.write(key: _kRefresh, value: refresh);
    await _storage.write(key: _kUserId, value: userId);
  }

  static Future<String?> get access => _storage.read(key: _kAccess);
  static Future<String?> get refresh => _storage.read(key: _kRefresh);
  static Future<String?> get userId => _storage.read(key: _kUserId);

  static Future<void> clear() async {
    await _storage.delete(key: _kAccess);
    await _storage.delete(key: _kRefresh);
    await _storage.delete(key: _kUserId);
    await _storage.delete(key: _kProfile);
  }
}

class ApiClient {
  ApiClient._internal() {
    dio = Dio(BaseOptions(
      baseUrl: AppConfig.baseUrl,
      connectTimeout: const Duration(seconds: 10),
      receiveTimeout: const Duration(seconds: 30),
      headers: {'Content-Type': 'application/json'},
      // Khong nem ngoai le voi ma 4xx - de man hinh tu doc thong bao loi
      // tu than phan hoi. Chi 5xx moi coi la su co that su.
      validateStatus: (status) => status != null && status < 500,
    ));

    dio.interceptors.add(InterceptorsWrapper(
      onRequest: _attachToken,
      onResponse: _handleExpiredToken,
    ));
  }

  static final ApiClient instance = ApiClient._internal();
  late final Dio dio;

  // -------------------------------------------------------------------
  Future<void> _attachToken(
      RequestOptions options, RequestInterceptorHandler handler) async {
    final token = await TokenStore.access;
    if (token != null && token.isNotEmpty) {
      options.headers['Authorization'] = 'Bearer $token';
    }
    handler.next(options);
  }

  // -------------------------------------------------------------------
  Future<void> _handleExpiredToken(
      Response response, ResponseInterceptorHandler handler) async {
    final options = response.requestOptions;

    final alreadyRetried = options.extra['__retried'] == true;
    final isAuthCall = options.path.contains('/auth/');

    if (response.statusCode == 401 && !alreadyRetried && !isAuthCall) {
      final refreshed = await _refreshToken();

      if (refreshed) {
        options.extra['__retried'] = true;
        final token = await TokenStore.access;
        options.headers['Authorization'] = 'Bearer $token';

        try {
          final retry = await dio.fetch(options);
          return handler.resolve(retry);
        } catch (_) {
          // Thu lai that bai thi tra ve phan hoi 401 goc
        }
      }
    }

    handler.next(response);
  }

  // -------------------------------------------------------------------
  /// Dung Dio RIENG khong gan interceptor, neu khong se de quy vo han:
  /// refresh that bai tra ve 401, interceptor lai goi refresh...
  Future<bool> _refreshToken() async {
    final refreshToken = await TokenStore.refresh;
    final userId = await TokenStore.userId;

    if (refreshToken == null || userId == null) return false;

    try {
      final plain = Dio(BaseOptions(
        baseUrl: AppConfig.baseUrl,
        validateStatus: (s) => s != null && s < 500,
      ));

      final res = await plain.post('/auth/refresh', data: {
        'userId': userId,
        'refreshToken': refreshToken,
      });

      if (res.statusCode == 200 && res.data is Map) {
        await TokenStore.save(
          access: res.data['accessToken'] as String,
          refresh: res.data['refreshToken'] as String,
          userId: res.data['userId'] as String,
        );
        return true;
      }
    } catch (_) {
      // Mat mang hoac refresh token het han
    }

    return false;
  }
}

/// Doc thong bao loi tu than phan hoi cua backend.
/// Backend luon tra ve dang { "message": "..." } khi co loi.
String readErrorMessage(Response? response, [String fallback = 'Đã xảy ra lỗi']) {
  final data = response?.data;
  if (data is Map && data['message'] is String) return data['message'] as String;
  return fallback;
}