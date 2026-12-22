import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/donor.dart';
import '../models/donor_home.dart';
import '../models/health_question.dart';
import '../models/pre_screening.dart';
import 'auth_provider.dart';

// =====================================================================
// DU LIEU PHIA NGUOI HIEN
//
// Ba provider ben duoi deu theo doi ma nguoi dung dang dang nhap: doi
// tai khoan la tu tai lai, khong bi sot du lieu cua tai khoan truoc.
// =====================================================================

class DonorRepository {
  Dio get _dio => ApiClient.instance.dio;

  Future<DonorProfile> fetchProfile() async {
    final res = await _dio.get('/donors/me');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được hồ sơ người hiến'));
    }
    return DonorProfile.fromJson(res.data as Map<String, dynamic>);
  }

  /// Trang chu: the QR, benh vien dang thieu mau, thanh tich, tuong thich.
  Future<DonorHome> fetchHome() async {
    final res = await _dio.get('/donors/me/home');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được trang chủ'));
    }
    return DonorHome.fromJson(res.data as Map<String, dynamic>);
  }

  /// Tinh nang D: ma QR moi (ky so, het han sau vai phut).
  Future<DonorQr> fetchQr() async {
    final res = await _dio.get('/donors/me/qr');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không làm mới được mã QR'));
    }
    return DonorQr.fromJson(res.data as Map<String, dynamic>);
  }

  Future<void> setAvailability(bool isAvailable) async {
    final res = await _dio.put('/donors/me/availability', data: {
      'isAvailable': isAvailable,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không cập nhật được trạng thái'));
    }
  }

  /// Bat / tat dong y cho benh vien lien he truc tiep (goi / SMS / Zalo).
  Future<void> setDirectContact(bool allow) async {
    final res = await _dio.put('/donors/me/direct-contact', data: {
      'allow': allow,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không cập nhật được lựa chọn'));
    }
  }

  /// Doi vi tri nha va dia chi. Vi tri anh huong truc tiep den viec
  /// thuat toan co chon minh hay khong (khoang cach, thoi gian di chuyen).
  Future<void> updateLocation({
    required double latitude,
    required double longitude,
    required String addressText,
  }) async {
    final res = await _dio.put('/donors/me/location', data: {
      'latitude': latitude,
      'longitude': longitude,
      'addressText': addressText,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không cập nhật được địa chỉ'));
    }
  }

  Future<List<PendingCall>> fetchPending() async {
    final res = await _dio.get('/calls/pending');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được lời gọi'));
    }
    return (res.data as List)
        .map((e) => PendingCall.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  /// Loi goi da nhan, dang tren duong den. Cung dang du lieu voi
  /// /calls/pending nen dung lai lop PendingCall va man chi duong.
  Future<List<PendingCall>> fetchActive() async {
    final res = await _dio.get('/calls/active');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được lời gọi đã nhận'));
    }
    return (res.data as List)
        .map((e) => PendingCall.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  /// Danh sach ly do huy (may chu quyet dinh).
  Future<List<CancelReason>> fetchCancelReasons() async {
    final res = await _dio.get('/calls/cancel-reasons');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được lý do hủy'));
    }
    return (res.data as List)
        .map((e) => CancelReason.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  /// Bao khong den duoc nua sau khi da nhan loi. May chu tra 409 neu loi
  /// goi khong con o trang thai Da nhan loi (vd. vua duoc xac nhan Da hien).
  Future<void> cancelCall(String callId, String reasonCode) async {
    final res = await _dio.post('/calls/$callId/cancel', data: {
      'reason': reasonCode,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không gửi được yêu cầu hủy'));
    }
  }

  // -------------------------------------------------------------------
  // Muc 6.9 - chuan bi den benh vien
  // -------------------------------------------------------------------

  Future<PreScreeningFormDef> fetchPreScreeningForm() async {
    final res = await _dio.get('/calls/prescreening-form');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được phiếu khai'));
    }
    return PreScreeningFormDef.fromJson(res.data as Map<String, dynamic>);
  }

  /// Phieu da khai cho loi goi nay. Null = chua khai (may chu tra 204).
  Future<MyPreScreening?> fetchMyPreScreening(String callId) async {
    final res = await _dio.get('/calls/$callId/prescreening');
    if (res.statusCode == 204) return null;
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được phiếu đã khai'));
    }
    return MyPreScreening.fromJson(res.data as Map<String, dynamic>);
  }

  /// Gui hoac sua phieu. [consent] phai do nguoi hien tu tich.
  Future<PreScreeningResult> submitPreScreening(
    String callId,
    Map<String, List<String>> answers, {
    required bool consent,
  }) async {
    final res = await _dio.put('/calls/$callId/prescreening', data: {
      'answers': answers,
      'consent': consent,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không gửi được phiếu'));
    }
    return PreScreeningResult.fromJson(res.data as Map<String, dynamic>);
  }

  /// Bao "con khoang [minutes] phut nua toi".
  Future<EtaResult> setEta(String callId, int minutes) async {
    final res = await _dio.post('/calls/$callId/eta', data: {
      'minutes': minutes,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không gửi được giờ đến'));
    }
    return EtaResult.fromJson(res.data as Map<String, dynamic>);
  }

  Future<List<CallHistoryEntry>> fetchHistory() async {
    final res = await _dio.get('/calls/history');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được lịch sử'));
    }
    return (res.data as List)
        .map((e) => CallHistoryEntry.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  /// Cau hoi tu khai suc khoe hien truoc khi nhan loi.
  Future<List<HealthQuestion>> fetchHealthQuestions() async {
    final res = await _dio.get('/calls/health-questions');
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tải được câu hỏi sức khỏe'));
    }
    return (res.data as List)
        .map((e) => HealthQuestion.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  /// Dong y hoac tu choi. May chu tra 409 kem thong bao neu loi goi da
  /// het han, da tra loi roi, hoac yeu cau mau da du.
  ///
  /// [healthYes]: ma cac cau tu khai tra loi "Co" - BAT BUOC khi dong y
  /// (danh sach rong neu "Khong" het). Co cau "Co" thi may chu ghi la tam
  /// hoan vi suc khoe, nguoi hien khong can den.
  Future<void> respond(String callId, bool accept,
      {List<String>? healthYes}) async {
    final res = await _dio.post('/calls/$callId/respond', data: {
      'accept': accept,
      if (accept) 'healthYes': healthYes ?? <String>[],
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không gửi được phản hồi'));
    }
  }

  /// Lay tuyen duong that tu nha den benh vien (OSRM qua may chu).
  /// CHI dung de ve len ban do. May chu tra 503 neu OSRM loi hoac mat mang.
  Future<RouteInfo> fetchRoute({
    required double fromLat,
    required double fromLng,
    required double toLat,
    required double toLng,
  }) async {
    final res = await _dio.get('/routes', queryParameters: {
      'fromLat': fromLat,
      'fromLng': fromLng,
      'toLat': toLat,
      'toLng': toLng,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không lấy được tuyến đường'));
    }
    return RouteInfo.fromJson(res.data as Map<String, dynamic>);
  }
}

final donorRepositoryProvider = Provider((ref) => DonorRepository());

final donorProfileProvider = FutureProvider<DonorProfile>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(donorRepositoryProvider).fetchProfile();
});

final pendingCallsProvider = FutureProvider<List<PendingCall>>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(donorRepositoryProvider).fetchPending();
});

/// Loi goi da nhan, dang tren duong den.
final activeCallsProvider = FutureProvider<List<PendingCall>>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(donorRepositoryProvider).fetchActive();
});

/// Ly do huy it thay doi - tai mot lan, giu trong suot phien.
final cancelReasonsProvider = FutureProvider<List<CancelReason>>((ref) {
  return ref.watch(donorRepositoryProvider).fetchCancelReasons();
});

/// Bo cau hoi phieu khai truoc - it thay doi, tai mot lan trong phien.
final preScreeningFormProvider = FutureProvider<PreScreeningFormDef>((ref) {
  return ref.watch(donorRepositoryProvider).fetchPreScreeningForm();
});

final callHistoryProvider = FutureProvider<List<CallHistoryEntry>>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(donorRepositoryProvider).fetchHistory();
});

final donorHomeProvider = FutureProvider<DonorHome>((ref) {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));
  return ref.watch(donorRepositoryProvider).fetchHome();
});

/// Bo cau hoi it thay doi - tai mot lan, giu trong suot phien.
final healthQuestionsProvider = FutureProvider<List<HealthQuestion>>((ref) {
  return ref.watch(donorRepositoryProvider).fetchHealthQuestions();
});