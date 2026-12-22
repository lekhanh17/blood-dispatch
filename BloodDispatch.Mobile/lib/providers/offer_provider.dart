import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/offer.dart';
import 'auth_provider.dart';

// =====================================================================
// Tinh nang C - dang ky hien chu dong.
// =====================================================================

class OfferRepository {
  Dio get _dio => ApiClient.instance.dio;

  Future<T> _call<T>(Future<Response<dynamic>> req, String fallback,
      T Function(dynamic data) parse) async {
    final Response<dynamic> res = await req;
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, fallback));
    }
    return parse(res.data);
  }

  // ---- Nguoi hien ----

  Future<OfferEligibility> eligibility() => _call(
        _dio.get('/offers/eligibility'),
        'Không kiểm tra được điều kiện đăng ký',
        (d) => OfferEligibility.fromJson(d as Map<String, dynamic>),
      );

  Future<List<MyOffer>> mine() => _call(
        _dio.get('/offers/mine'),
        'Không tải được đăng ký của bạn',
        (d) => (d as List)
            .map((e) => MyOffer.fromJson(e as Map<String, dynamic>))
            .toList(),
      );

  /// [slot]: 'Morning' | 'Afternoon'.
  Future<MyOffer> create(String hospitalId, DateTime date, String slot) =>
      _call(
        _dio.post('/offers', data: {
          'hospitalId': hospitalId,
          'preferredDate': isoDate(date),
          'slot': slot,
        }),
        'Không gửi được đăng ký',
        (d) => MyOffer.fromJson(d as Map<String, dynamic>),
      );

  Future<MyOffer> cancel(String offerId) => _call(
        _dio.post('/offers/$offerId/cancel'),
        'Không hủy được đăng ký',
        (d) => MyOffer.fromJson(d as Map<String, dynamic>),
      );

  // ---- Benh vien ----

  Future<List<InboxOffer>> inbox() => _call(
        _dio.get('/offers/inbox'),
        'Không tải được danh sách đăng ký',
        (d) => (d as List)
            .map((e) => InboxOffer.fromJson(e as Map<String, dynamic>))
            .toList(),
      );

  Future<List<OfferDeclineReason>> declineReasons() => _call(
        _dio.get('/offers/decline-reasons'),
        'Không tải được lý do',
        (d) => (d as List)
            .map((e) => OfferDeclineReason.fromJson(e as Map<String, dynamic>))
            .toList(),
      );

  /// [scheduledAt] null = may chu tu chon dau khung gio.
  Future<OfferActionResult> accept(String offerId, DateTime? scheduledAt) =>
      _call(
        _dio.post('/offers/$offerId/accept', data: {
          'scheduledAt': scheduledAt?.toUtc().toIso8601String(),
        }),
        'Không nhận được lịch',
        (d) => OfferActionResult.fromJson(d as Map<String, dynamic>),
      );

  Future<OfferActionResult> decline(String offerId, String reasonCode) =>
      _call(
        _dio.post('/offers/$offerId/decline',
            data: {'reasonCode': reasonCode}),
        'Không từ chối được',
        (d) => OfferActionResult.fromJson(d as Map<String, dynamic>),
      );

  /// [bloodRequestId] null = khong tinh vao yeu cau nao.
  Future<OfferActionResult> complete(String offerId, String? bloodRequestId) =>
      _call(
        _dio.post('/offers/$offerId/complete',
            data: {'bloodRequestId': bloodRequestId}),
        'Không ghi nhận được lần hiến',
        (d) => OfferActionResult.fromJson(d as Map<String, dynamic>),
      );

  Future<OfferActionResult> noShow(String offerId) => _call(
        _dio.post('/offers/$offerId/no-show'),
        'Không đánh dấu được',
        (d) => OfferActionResult.fromJson(d as Map<String, dynamic>),
      );
}

final offerRepositoryProvider = Provider((ref) => OfferRepository());

// Theo doi tai khoan dang dang nhap: doi tai khoan la tai lai.

final offerEligibilityProvider =
    FutureProvider.autoDispose<OfferEligibility>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(offerRepositoryProvider).eligibility();
});

final myOffersProvider = FutureProvider.autoDispose<List<MyOffer>>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(offerRepositoryProvider).mine();
});

final offersInboxProvider =
    FutureProvider.autoDispose<List<InboxOffer>>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(offerRepositoryProvider).inbox();
});

/// Danh sach ly do it doi: giu suot phien.
final offerDeclineReasonsProvider =
    FutureProvider<List<OfferDeclineReason>>((ref) {
  return ref.watch(offerRepositoryProvider).declineReasons();
});
