import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';

import 'api_client.dart';

// =====================================================================
// THONG BAO DAY (Firebase Cloud Messaging)
//
// Viec cua lop nay:
//   - Khoi tao Firebase luc mo app
//   - Xin quyen thong bao (Android 13+ bat buoc hoi nguoi dung)
//   - Lay FCM token va gui len backend (POST /api/devices)
//   - Token doi thi gui lai; dang xuat thi huy dang ky
//   - Cung cap luong thong bao cho man hinh nguoi hien
//
// Moi loi o day deu nuot lai va ghi debugPrint: thong bao day chi la
// kenh phu. Firebase hong thi app van chay, nguoi hien van thay loi goi
// nho co che tu tai lai 30 giay.
// =====================================================================

class PushService {
  PushService._();

  static final PushService instance = PushService._();

  /// false neu Firebase khoi tao that bai (vd. thieu google-services.json)
  bool _available = false;
  bool get available => _available;

  String? _token;
  StreamSubscription<String>? _refreshSub;

  /// Goi mot lan trong main(), truoc runApp.
  Future<void> init() async {
    try {
      await Firebase.initializeApp();
      _available = true;
    } catch (e) {
      debugPrint('[Push] Khong khoi tao duoc Firebase: $e');
    }
  }

  /// Dang ky may nay nhan thong bao cho tai khoan dang dang nhap.
  Future<void> registerDevice() async {
    if (!_available) return;

    try {
      final FirebaseMessaging fm = FirebaseMessaging.instance;

      final NotificationSettings settings = await fm.requestPermission();
      if (settings.authorizationStatus == AuthorizationStatus.denied) {
        debugPrint('[Push] Nguoi dung tu choi quyen thong bao');
        return;
      }

      final String? token = await fm.getToken();
      if (token == null) return;

      _token = token;
      await _send(token);

      // Token co the doi (cai lai app, Google xoay token). Doi la gui lai.
      _refreshSub ??= fm.onTokenRefresh.listen((String t) {
        _token = t;
        _send(t);
      });
    } catch (e) {
      debugPrint('[Push] Khong dang ky duoc thiet bi: $e');
    }
  }

  /// Goi TRUOC khi dang xuat, luc access token con hieu luc.
  Future<void> unregisterDevice() async {
    if (!_available) return;

    try {
      final String? token = _token ?? await FirebaseMessaging.instance.getToken();
      if (token != null) {
        await ApiClient.instance.dio.post(
          '/devices/unregister',
          data: {'fcmToken': token},
        );
      }
    } catch (e) {
      debugPrint('[Push] Khong huy dang ky duoc: $e');
    }

    await _refreshSub?.cancel();
    _refreshSub = null;
    _token = null;
  }

  Future<void> _send(String token) async {
    try {
      final res = await ApiClient.instance.dio.post(
        '/devices',
        data: {'fcmToken': token, 'platform': 'android'},
      );
      if (res.statusCode != 200) {
        debugPrint('[Push] Backend tu choi token: ${res.statusCode}');
      }
    } catch (e) {
      debugPrint('[Push] Khong gui duoc token: $e');
    }
  }

  // ---------------------------------------------------------------
  // Luong thong bao cho giao dien

  /// Thong bao den khi app DANG MO. Android khong tu hien len khay trong
  /// truong hop nay, app phai tu bao cho nguoi dung.
  Stream<RemoteMessage> get onForeground =>
      _available ? FirebaseMessaging.onMessage : const Stream.empty();

  /// Nguoi dung bam vao thong bao khi app dang chay nen.
  Stream<RemoteMessage> get onOpened =>
      _available ? FirebaseMessaging.onMessageOpenedApp : const Stream.empty();

  /// Thong bao da mo app tu trang thai TAT HAN (neu co).
  Future<RemoteMessage?> initialMessage() async {
    if (!_available) return null;
    try {
      return await FirebaseMessaging.instance.getInitialMessage();
    } catch (_) {
      return null;
    }
  }
}