import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

// =====================================================================
// MO UNG DUNG LIEN HE CO SAN TREN MAY (goi dien / SMS / Zalo)
//
// Dung deep link chu khong dung Zalo OA / tong dai SMS: khong can dang ky,
// khong ton phi, tin nhan di tu chinh so cua benh vien nen nguoi hien
// nhan ra va goi lai duoc.
//
// Tach rieng thanh mot lop + provider de test thay duoc bang ban gia
// (widget test khong mo duoc ung dung that).
// =====================================================================

/// Ma kenh trung voi enum ContactChannel cua may chu (JSON dang chuoi).
class ContactChannels {
  ContactChannels._();

  static const String phone = 'Phone';
  static const String sms = 'Sms';
  static const String zalo = 'Zalo';

  static String label(String code) => switch (code) {
        phone => 'Gọi',
        sms => 'SMS',
        zalo => 'Zalo',
        _ => code,
      };
}

/// Chi giu chu so va dau + o dau; bo khoang trang, dau cham, gach ngang.
String normalizePhone(String raw) {
  final String t = raw.trim();
  final String digits = t.replaceAll(RegExp(r'[^0-9]'), '');
  return t.startsWith('+') ? '+$digits' : digits;
}

Uri phoneUri(String phone) => Uri(scheme: 'tel', path: normalizePhone(phone));

/// `sms:so?body=noi-dung`. Tu ma hoa query: Uri(queryParameters) doi
/// khoang trang thanh '+', mot so ung dung tin nhan hien nguyen dau '+'.
Uri smsUri(String phone, String body) => Uri.parse(
    'sms:${normalizePhone(phone)}?body=${Uri.encodeComponent(body)}');

/// `zalo.me/so`: mo khung chat Zalo voi so do (Zalo nhan dang 0xxx va 84xxx).
/// Zalo khong cho dien san noi dung qua link.
Uri zaloUri(String phone) {
  String digits = normalizePhone(phone).replaceAll('+', '');
  if (digits.startsWith('84') && digits.length > 10) {
    digits = '0${digits.substring(2)}';
  }
  return Uri.parse('https://zalo.me/$digits');
}

/// Uri cho mot kenh.
Uri contactUri(String channel, String phone, {String smsBody = ''}) =>
    switch (channel) {
      ContactChannels.sms => smsUri(phone, smsBody),
      ContactChannels.zalo => zaloUri(phone),
      _ => phoneUri(phone),
    };

/// Noi dung SMS goi y: ngan, du thong tin de nguoi hien biet ai nhan.
String directContactSms({
  required String hospitalName,
  required String bloodGroupText,
  required DateTime deadline,
}) {
  final DateTime d = deadline.toLocal();
  final String hh = d.hour.toString().padLeft(2, '0');
  final String mm = d.minute.toString().padLeft(2, '0');
  // Kem ngay: han chot co the la sang mai, "truoc 02:00" doc luc toi de hieu nham.
  final String day = '${d.day.toString().padLeft(2, '0')}/'
      '${d.month.toString().padLeft(2, '0')}';
  return 'BloodDispatch: $hospitalName cần gấp máu $bloodGroupText trước '
      '$hh:$mm ngày $day. Anh/chị mở app BloodDispatch để nhận hoặc từ chối giúp. '
      'Cảm ơn anh/chị!';
}

class ContactLauncher {
  const ContactLauncher();

  /// false = may khong co ung dung mo duoc link nay. Mot so may nem
  /// PlatformException thay vi tra false - gom ve false de man hinh hien
  /// so dien thoai cho dieu phoi vien tu bam, khong hien loi ky thuat.
  Future<bool> open(Uri uri) async {
    try {
      return await launchUrl(uri, mode: LaunchMode.externalApplication);
    } catch (_) {
      return false;
    }
  }
}

final contactLauncherProvider =
    Provider<ContactLauncher>((ref) => const ContactLauncher());
