import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/dispatcher_home.dart';
import 'auth_provider.dart';

// =====================================================================
// TRANG CHU DIEU PHOI VIEN
//   Tong quan    : GET /dispatcher/home
//   Quet QR      : GET /dispatcher/arrivals/by-donor/{donorId}
//                  roi xac nhan qua ArrivalRepository (detail_provider)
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