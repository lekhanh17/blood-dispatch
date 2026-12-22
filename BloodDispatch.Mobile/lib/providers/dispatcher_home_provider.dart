import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/dispatcher_home.dart';
import 'auth_provider.dart';

// =====================================================================
// TRANG CHU DIEU PHOI VIEN
//   Tong quan    : GET /dispatcher/home
//   Quet QR      : POST /dispatcher/scan (ma ky so, tinh nang D) ->
//                  dang toi / co lich hen / tu den;
//                  nguoi tu den ghi qua POST /dispatcher/walk-ins
// =====================================================================

class DispatcherHomeRepository {
  Dio get _dio => ApiClient.instance.dio;

  Future<DispatcherHome> fetch() async {
    final res = await _dio.get('/dispatcher/home');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được trang chủ'));
    }
    return DispatcherHome.fromJson(res.data as Map<String, dynamic>);
  }

  /// Tinh nang D: gui ma QR vua quet - may chu kiem chu ky, han va cho biet
  /// nguoi nay dang toi theo loi goi, co lich hen hay tu den.
  Future<ScanResult> scan(String qr) async {
    final res = await _dio.post('/dispatcher/scan', data: {'qr': qr});
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không đọc được mã của người hiến'));
    }
    return ScanResult.fromJson(res.data as Map<String, dynamic>);
  }

  /// Ghi nhan lan hien cua nguoi tu den. Gui lai CHINH ma vua quet.
  Future<WalkInResult> walkIn(String qr, String? bloodRequestId) async {
    final res = await _dio.post('/dispatcher/walk-ins',
        data: {'qr': qr, 'bloodRequestId': bloodRequestId});
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không ghi nhận được lần hiến'));
    }
    return WalkInResult.fromJson(res.data as Map<String, dynamic>);
  }

  /// Tim loi goi dang den cua nguoi hien vua quet ma QR.
  Future<ArrivalLookup> findArrival(String donorId) async {
    final res = await _dio.get('/dispatcher/arrivals/by-donor/$donorId');
    if (res.statusCode != 200) {
      throw Exception(
          readErrorMessage(res, 'Không tìm thấy lời gọi của người hiến này'));
    }
    return ArrivalLookup.fromJson(res.data as Map<String, dynamic>);
  }
}

final dispatcherHomeRepositoryProvider =
    Provider((ref) => DispatcherHomeRepository());

final dispatcherHomeProvider =
    FutureProvider.autoDispose<DispatcherHome>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(dispatcherHomeRepositoryProvider).fetch();
});