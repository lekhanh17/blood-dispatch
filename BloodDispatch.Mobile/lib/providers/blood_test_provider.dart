import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';

// =====================================================================
// TINH NANG B - ghi ket qua xet nghiem nhom mau cua mot lan hien.
// =====================================================================

/// Ket qua tra ve tu POST /donations/{id}/blood-test.
class BloodTestResult {
  final String donationId;
  final String declaredBloodGroupText;
  final String testedBloodGroupText;

  /// Xet nghiem trung voi nhom mau nguoi hien da khai.
  final bool matched;

  /// Don vi khong dung duoc cho yeu cau, da tru khoi so da du.
  final bool excludedFromRequest;

  /// Yeu cau da dong vi du mau duoc mo lai de goi them nguoi.
  final bool requestReopened;

  final String? requestStatus;

  const BloodTestResult({
    required this.donationId,
    required this.declaredBloodGroupText,
    required this.testedBloodGroupText,
    required this.matched,
    required this.excludedFromRequest,
    required this.requestReopened,
    this.requestStatus,
  });

  factory BloodTestResult.fromJson(Map<String, dynamic> j) => BloodTestResult(
        donationId: (j['donationId'] ?? '') as String,
        declaredBloodGroupText: (j['declaredBloodGroupText'] ?? '') as String,
        testedBloodGroupText: (j['testedBloodGroupText'] ?? '') as String,
        matched: (j['matched'] ?? false) as bool,
        excludedFromRequest: (j['excludedFromRequest'] ?? false) as bool,
        requestReopened: (j['requestReopened'] ?? false) as bool,
        requestStatus: j['requestStatus'] as String?,
      );
}

class BloodTestRepository {
  Dio get _dio => ApiClient.instance.dio;

  /// [bloodGroup]: 'A' | 'B' | 'AB' | 'O'; [rhFactor]: 'Positive' | 'Negative'.
  Future<BloodTestResult> record(
      String donationId, String bloodGroup, String rhFactor) async {
    final res = await _dio.post('/donations/$donationId/blood-test', data: {
      'bloodGroup': bloodGroup,
      'rhFactor': rhFactor,
    });
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không ghi được kết quả xét nghiệm'));
    }
    return BloodTestResult.fromJson(res.data as Map<String, dynamic>);
  }
}

final bloodTestRepositoryProvider = Provider((ref) => BloodTestRepository());
