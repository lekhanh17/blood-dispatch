import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';

// =====================================================================
// DANG KY NGUOI HIEN - goi POST /api/auth/register
//
// Ten truong khop voi RegisterDto o AuthController. Enum gui dang chuoi
// vi backend bat JsonStringEnumConverter.
// =====================================================================

class RegisterRequest {
  const RegisterRequest({
    required this.fullName,
    required this.email,
    required this.phoneNumber,
    required this.password,
    required this.bloodGroup,
    required this.rhFactor,
    required this.gender,
    required this.dateOfBirth,
    required this.weightKg,
    required this.latitude,
    required this.longitude,
    required this.addressText,
    this.allowDirectContact = false,
  });

  final String fullName;
  final String email;
  final String phoneNumber;
  final String password;

  /// 'A' | 'B' | 'AB' | 'O'
  final String bloodGroup;

  /// 'Positive' | 'Negative'
  final String rhFactor;

  /// 'Male' | 'Female' | 'Other' - khop enum Gender o backend
  final String gender;

  final DateTime dateOfBirth;
  final double weightKg;
  final double latitude;
  final double longitude;
  final String addressText;

  /// Dong y cho benh vien goi / SMS / Zalo khi chua tra loi loi goi.
  final bool allowDirectContact;

  Map<String, dynamic> toJson() => {
        'fullName': fullName,
        'email': email,
        'phoneNumber': phoneNumber,
        'password': password,
        'bloodGroup': bloodGroup,
        'rhFactor': rhFactor,
        'gender': gender,
        // DateOnly cua .NET doc dinh dang yyyy-MM-dd
        'dateOfBirth': _dateOnly(dateOfBirth),
        'weightKg': weightKg,
        'latitude': latitude,
        'longitude': longitude,
        'addressText': addressText,
        'allowDirectContact': allowDirectContact,
      };

  static String _dateOnly(DateTime d) =>
      '${d.year.toString().padLeft(4, '0')}-'
      '${d.month.toString().padLeft(2, '0')}-'
      '${d.day.toString().padLeft(2, '0')}';
}

class RegisterRepository {
  Dio get _dio => ApiClient.instance.dio;

  Future<void> register(RegisterRequest req) async {
    final res = await _dio.post('/auth/register', data: req.toJson());

    if (res.statusCode == 200) return;

    // Identity tra danh sach loi chi tiet trong "errors" (vd. mat khau
    // thieu chu so). Ghep lai de nguoi dung biet phai sua gi.
    final data = res.data;
    if (data is Map && data['errors'] is List && (data['errors'] as List).isNotEmpty) {
      throw Exception((data['errors'] as List).join('\n'));
    }

    throw Exception(readErrorMessage(res, 'Không đăng ký được tài khoản'));
  }
}

final registerRepositoryProvider = Provider((ref) => RegisterRepository());