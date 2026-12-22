import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api_client.dart';
import '../models/round.dart';
import 'auth_provider.dart';

// =====================================================================
// Chi tiet mot yeu cau: tien do, lich su cac dot goi, ban ghi quyet dinh.
//
// autoDispose: roi man chi tiet la bo du lieu, mo lai la tai moi. Truoc
// day provider giu ket qua cu mai mai - nguoi hien dong y roi ma dieu
// phoi vien mo lai van thay 0 don vi.
// Theo doi ma nguoi dung: doi tai khoan la tai lai.
// =====================================================================

final requestDetailProvider = FutureProvider.autoDispose
    .family<RequestDetail, String>((ref, requestId) async {
  ref.watch(authProvider.select((AuthState s) => s.user?.userId));

  final res = await ApiClient.instance.dio.get('/requests/$requestId/detail');

  if (res.statusCode != 200) {
    throw Exception(readErrorMessage(res, 'Không tải được chi tiết yêu cầu'));
  }

  return RequestDetail.fromJson(res.data as Map<String, dynamic>);
});

// =====================================================================
// XAC NHAN TAI BENH VIEN
//   Da hien    -> POST /requests/{id}/calls/{callId}/confirm-donation
//   Khong den  -> POST /requests/{id}/calls/{callId}/no-show
// =====================================================================

class ArrivalRepository {
  Dio get _dio => ApiClient.instance.dio;

  Future<void> confirmDonation(String requestId, String callId) =>
      _post('/requests/$requestId/calls/$callId/confirm-donation',
          'Không xác nhận được');

  Future<void> markNoShow(String requestId, String callId) =>
      _post('/requests/$requestId/calls/$callId/no-show',
          'Không cập nhật được');

  Future<void> _post(String path, String fallback) async {
    final res = await _dio.post(path);
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, fallback));
    }
  }
}

final arrivalRepositoryProvider = Provider((ref) => ArrivalRepository());

// =====================================================================
// LIEN HE TRUC TIEP
//   POST /requests/{id}/calls/{callId}/contact  { channel }
//   -> so dien thoai de mo ung dung; may chu ghi lai lan lien he.
// =====================================================================

class ContactReveal {
  final String phone;
  final String? name;

  const ContactReveal({required this.phone, this.name});

  factory ContactReveal.fromJson(Map<String, dynamic> j) => ContactReveal(
        phone: (j['phone'] ?? '') as String,
        name: j['name'] as String?,
      );
}

class ContactRepository {
  Dio get _dio => ApiClient.instance.dio;

  Future<ContactReveal> logContact(
      String requestId, String callId, String channel) async {
    final res = await _dio.post(
      '/requests/$requestId/calls/$callId/contact',
      data: {'channel': channel},
    );
    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không lấy được số liên hệ'));
    }
    return ContactReveal.fromJson(res.data as Map<String, dynamic>);
  }
}

final contactRepositoryProvider = Provider((ref) => ContactRepository());