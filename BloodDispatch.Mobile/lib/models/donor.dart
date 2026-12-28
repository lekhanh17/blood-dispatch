// =====================================================================
// Du lieu phia NGUOI HIEN.
// Backend bat JsonStringEnumConverter nen enum ve duoi dang chuoi:
// bloodGroup "A", rhFactor "Positive", priority "Urgent".
// =====================================================================

import 'blood_component.dart';

String bloodText(String group, String rh) =>
    '$group${rh == 'Positive' ? '+' : '-'}';

DateTime? _date(Object? v) =>
    v is String && v.isNotEmpty ? DateTime.tryParse(v) : null;

// ---------------------------------------------------------------------
class DonorProfile {
  final String donorId;
  final String fullName;
  final String bloodGroupText;
  final int age;
  final double weightKg;
  final String addressText;
  final bool isAvailable;
  final bool healthEligible;
  final DateTime? lastDonationDate;
  final int totalDonations;
  final DateTime? nextEligibleDate;
  final bool eligibleNow;
  final int callsReceivedLast30Days;

  /// Toa do nha. Co the null neu backend chua tra ve hai truong nay.
  final double? latitude;
  final double? longitude;

  /// Da dong y cho benh vien goi / SMS / Zalo truc tiep.
  final bool allowDirectContact;

  // ---- Tinh nang B ----

  /// Nhom mau da duoc benh vien xet nghiem xac minh; false = tu khai.
  final bool bloodGroupVerified;
  final DateTime? bloodGroupVerifiedAt;
  final String? bloodGroupVerifiedHospitalName;

  /// Nhom mau da khai truoc khi xet nghiem cho ket qua khac (null = khop).
  final String? declaredBloodGroupText;

  const DonorProfile({
    required this.donorId,
    required this.fullName,
    required this.bloodGroupText,
    required this.age,
    required this.weightKg,
    required this.addressText,
    required this.isAvailable,
    required this.healthEligible,
    required this.lastDonationDate,
    required this.totalDonations,
    required this.nextEligibleDate,
    required this.eligibleNow,
    required this.callsReceivedLast30Days,
    this.latitude,
    this.longitude,
    this.allowDirectContact = false,
    this.bloodGroupVerified = false,
    this.bloodGroupVerifiedAt,
    this.bloodGroupVerifiedHospitalName,
    this.declaredBloodGroupText,
  });

  factory DonorProfile.fromJson(Map<String, dynamic> j) => DonorProfile(
        donorId: j['donorId'] as String,
        fullName: (j['fullName'] ?? '') as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        age: ((j['age'] ?? 0) as num).toInt(),
        weightKg: (j['weightKg'] as num?)?.toDouble() ?? 0,
        addressText: (j['addressText'] ?? '') as String,
        isAvailable: (j['isAvailable'] ?? true) as bool,
        healthEligible: (j['healthEligible'] ?? true) as bool,
        lastDonationDate: _date(j['lastDonationDate']),
        totalDonations: (j['totalDonations'] ?? 0) as int,
        nextEligibleDate: _date(j['nextEligibleDate']),
        eligibleNow: (j['eligibleNow'] ?? true) as bool,
        callsReceivedLast30Days: (j['callsReceivedLast30Days'] ?? 0) as int,
        latitude: (j['latitude'] as num?)?.toDouble(),
        longitude: (j['longitude'] as num?)?.toDouble(),
        allowDirectContact: (j['allowDirectContact'] ?? false) as bool,
        bloodGroupVerified: (j['bloodGroupVerified'] ?? false) as bool,
        bloodGroupVerifiedAt: _date(j['bloodGroupVerifiedAt']),
        bloodGroupVerifiedHospitalName:
            j['bloodGroupVerifiedHospitalName'] as String?,
        declaredBloodGroupText: j['declaredBloodGroupText'] as String?,
      );
}

// ---------------------------------------------------------------------
/// Mot loi goi dang cho nguoi hien tra loi.
class PendingCall {
  final String id;
  final String requestId;
  final String hospitalName;
  final String hospitalAddress;
  final String? hospitalPhone;
  final String bloodGroupText;

  /// Ma che pham (muc 6.4): nguoi hien can biet la hien mau hay gan tach.
  final String component;

  final String priority;
  final DateTime deadline;
  final int unitsStillNeeded;
  final double distanceKm;
  final int travelTimeMinutes;
  final DateTime sentAt;
  final DateTime expiresAt;

  /// Toa do benh vien, chi dung de ve duong di tren ban do.
  /// Co the null neu backend chua tra ve hai truong nay.
  final double? hospitalLatitude;
  final double? hospitalLongitude;

  /// Muc 6.9 - chi co o danh sach "dang den" (/calls/active).
  /// Gio den nguoi hien da bao; null = chua bao.
  final DateTime? etaAt;

  /// Luc gui phieu khai truoc gan nhat; null = chua khai.
  final DateTime? preScreeningSubmittedAt;

  const PendingCall({
    required this.id,
    required this.requestId,
    required this.hospitalName,
    required this.hospitalAddress,
    required this.hospitalPhone,
    required this.bloodGroupText,
    this.component = BloodComponents.wholeBlood,
    required this.priority,
    required this.deadline,
    required this.unitsStillNeeded,
    required this.distanceKm,
    required this.travelTimeMinutes,
    required this.sentAt,
    required this.expiresAt,
    this.hospitalLatitude,
    this.hospitalLongitude,
    this.etaAt,
    this.preScreeningSubmittedAt,
  });

  bool get hasPreScreening => preScreeningSubmittedAt != null;

  bool get isApheresis => BloodComponents.isApheresis(component);

  /// So phut con lai de tra loi truoc khi loi goi het han.
  int get minutesToRespond => expiresAt.difference(DateTime.now()).inMinutes;

  /// Co du toa do benh vien de mo man chi duong hay khong.
  bool get hasHospitalLocation =>
      hospitalLatitude != null && hospitalLongitude != null;

  factory PendingCall.fromJson(Map<String, dynamic> j) => PendingCall(
        id: j['id'] as String,
        requestId: j['requestId'] as String,
        hospitalName: (j['hospitalName'] ?? '') as String,
        hospitalAddress: (j['hospitalAddress'] ?? '') as String,
        hospitalPhone: j['hospitalPhone'] as String?,
        bloodGroupText: bloodText(
          (j['bloodGroup'] ?? '') as String,
          (j['rhFactor'] ?? 'Positive') as String,
        ),
        component: BloodComponents.parse(j['component']),
        priority: (j['priority'] ?? 'Normal') as String,
        deadline: DateTime.parse(j['deadline'] as String),
        unitsStillNeeded: (j['unitsStillNeeded'] ?? 0) as int,
        distanceKm: (j['distanceKm'] as num?)?.toDouble() ?? 0,
        travelTimeMinutes: ((j['travelTimeMinutes'] ?? 0) as num).round(),
        sentAt: DateTime.parse(j['sentAt'] as String),
        expiresAt: DateTime.parse(j['expiresAt'] as String),
        hospitalLatitude: (j['hospitalLatitude'] as num?)?.toDouble(),
        hospitalLongitude: (j['hospitalLongitude'] as num?)?.toDouble(),
        etaAt: j['etaAt'] == null ? null : DateTime.tryParse(j['etaAt'] as String),
        preScreeningSubmittedAt: j['preScreeningSubmittedAt'] == null
            ? null
            : DateTime.tryParse(j['preScreeningSubmittedAt'] as String),
      );
}

// ---------------------------------------------------------------------
class CallHistoryEntry {
  final String id;
  final String hospitalName;
  final String bloodGroupText;
  final DateTime sentAt;
  final DateTime? respondedAt;

  /// Pending / Accepted / Declined / Expired / Snoozed / Donated / NoShow /
  /// HealthDeferred / CancelledByDonor / RequestClosed
  final String status;

  /// Trang thai cua yeu cau mau: Open / Fulfilled / Failed / Cancelled
  final String requestStatus;
  final double distanceKm;

  const CallHistoryEntry({
    required this.id,
    required this.hospitalName,
    required this.bloodGroupText,
    required this.sentAt,
    required this.respondedAt,
    required this.status,
    required this.requestStatus,
    required this.distanceKm,
  });

  String get statusLabel => switch (status) {
        'Accepted' => 'Đã đồng ý',
        'Donated' => 'Đã hiến',
        'NoShow' => 'Không đến',
        'Declined' => 'Đã từ chối',
        'Expired' => 'Hết hạn',
        'Snoozed' => 'Để sau',
        'HealthDeferred' => 'Tạm hoãn (sức khỏe)',
        'CancelledByDonor' => 'Đã báo hủy',
        'RequestClosed' => 'Ca đã đóng',
        _ => 'Đang chờ',
      };

  factory CallHistoryEntry.fromJson(Map<String, dynamic> j) => CallHistoryEntry(
        id: j['id'] as String,
        hospitalName: (j['hospitalName'] ?? '') as String,
        bloodGroupText: bloodText(
          (j['bloodGroup'] ?? '') as String,
          (j['rhFactor'] ?? 'Positive') as String,
        ),
        sentAt: DateTime.parse(j['sentAt'] as String),
        respondedAt: _date(j['respondedAt']),
        status: (j['status'] ?? 'Pending') as String,
        requestStatus: (j['requestStatus'] ?? 'Open') as String,
        distanceKm: (j['distanceKm'] as num?)?.toDouble() ?? 0,
      );
}

// ---------------------------------------------------------------------
/// Ly do huy sau khi da nhan loi - GET /calls/cancel-reasons.
/// Danh sach do may chu quyet dinh, ung dung chi hien thanh nut chon.
class CancelReason {
  final String code;
  final String text;

  const CancelReason({required this.code, required this.text});

  factory CancelReason.fromJson(Map<String, dynamic> j) => CancelReason(
        code: (j['code'] ?? '') as String,
        text: (j['text'] ?? '') as String,
      );
}

// ---------------------------------------------------------------------
/// Tuyen duong tu OSRM qua GET /api/routes. CHI dung de hien thi tren
/// ban do, khong anh huong cach bo giai tinh thoi gian di chuyen.
class RouteInfo {
  final double distanceMeters;
  final double durationSeconds;

  /// Cac diem tren tuyen, moi diem la [lat, lng].
  final List<List<double>> points;

  const RouteInfo({
    required this.distanceMeters,
    required this.durationSeconds,
    required this.points,
  });

  double get distanceKm => distanceMeters / 1000;

  /// Lam tron len it nhat 1 phut.
  int get durationMinutes {
    final m = (durationSeconds / 60).round();
    return m < 1 ? 1 : m;
  }

  factory RouteInfo.fromJson(Map<String, dynamic> j) => RouteInfo(
        distanceMeters: (j['distanceMeters'] as num?)?.toDouble() ?? 0,
        durationSeconds: (j['durationSeconds'] as num?)?.toDouble() ?? 0,
        points: ((j['points'] ?? const []) as List)
            .map((p) => (p as List)
                .map((v) => (v as num).toDouble())
                .toList(growable: false))
            .where((p) => p.length >= 2)
            .toList(growable: false),
      );
}