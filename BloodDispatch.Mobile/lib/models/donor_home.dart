// =====================================================================
// Du lieu the "Trang chu" cua nguoi hien - GET /donors/me/home
// =====================================================================

DateTime? _date(Object? v) =>
    v is String && v.isNotEmpty ? DateTime.tryParse(v) : null;

/// Luc ma QR het han THEO DONG HO DIEN THOAI: dem so giay con lai may chu gui,
/// khong so gio may chu voi gio dien thoai - may ao / may cai gio tay lech hon
/// 10 phut thi the se bao het han mai. May chu cu khong gui so giay: dung gio cu.
DateTime? _qrExpiry(Object? seconds, Object? at) => seconds is num
    ? DateTime.now().add(Duration(seconds: seconds.toInt()))
    : _date(at);

List<String> _strings(Object? v) =>
    ((v ?? const <Object>[]) as List).map((e) => e as String).toList();

/// Ma QR the nguoi hien (tinh nang D) - GET /donors/me/qr.
class DonorQr {
  final String payload;
  final DateTime expiresAt;

  const DonorQr({required this.payload, required this.expiresAt});

  factory DonorQr.fromJson(Map<String, dynamic> j) => DonorQr(
        payload: (j['payload'] ?? '') as String,
        expiresAt:
            _qrExpiry(j['expiresInSeconds'], j['expiresAt']) ?? DateTime.now(),
      );
}

class DonorHome {
  final String donorId;

  /// Noi dung ma QR, dieu phoi vien quet de xac nhan "Da hien".
  /// Tinh nang D: ma ky so "BD1...." co han - het han thi lay ma moi.
  final String qrPayload;
  final DateTime? qrExpiresAt;

  final DonorAchievement achievements;
  final BloodCompatibilityInfo compatibility;
  final List<HospitalShortage> shortages;
  final double shortageRadiusKm;

  /// Tam hoan hien mau theo tu khai suc khoe. Null = khong bi hoan.
  final DateTime? deferredUntil;

  const DonorHome({
    required this.donorId,
    required this.qrPayload,
    this.qrExpiresAt,
    required this.achievements,
    required this.compatibility,
    required this.shortages,
    required this.shortageRadiusKm,
    this.deferredUntil,
  });

  factory DonorHome.fromJson(Map<String, dynamic> j) => DonorHome(
        donorId: j['donorId'] as String,
        qrPayload: (j['qrPayload'] ?? '') as String,
        qrExpiresAt: _qrExpiry(j['qrExpiresInSeconds'], j['qrExpiresAt']),
        achievements: DonorAchievement.fromJson(
            (j['achievements'] ?? <String, dynamic>{}) as Map<String, dynamic>),
        compatibility: BloodCompatibilityInfo.fromJson(
            (j['compatibility'] ?? <String, dynamic>{}) as Map<String, dynamic>),
        shortages: ((j['shortages'] ?? []) as List)
            .map((e) => HospitalShortage.fromJson(e as Map<String, dynamic>))
            .toList(),
        shortageRadiusKm: (j['shortageRadiusKm'] as num?)?.toDouble() ?? 30,
        deferredUntil: _date(j['deferredUntil']),
      );
}

// ---------------------------------------------------------------------
class DonorAchievement {
  final int totalDonations;
  final int totalVolumeMl;
  final int requestsHelped;
  final DateTime? firstDonationAt;
  final DateTime? lastDonationAt;
  final String? lastHospitalName;

  const DonorAchievement({
    required this.totalDonations,
    required this.totalVolumeMl,
    required this.requestsHelped,
    required this.firstDonationAt,
    required this.lastDonationAt,
    required this.lastHospitalName,
  });

  factory DonorAchievement.fromJson(Map<String, dynamic> j) => DonorAchievement(
        totalDonations: (j['totalDonations'] ?? 0) as int,
        totalVolumeMl: (j['totalVolumeMl'] ?? 0) as int,
        requestsHelped: (j['requestsHelped'] ?? 0) as int,
        firstDonationAt: _date(j['firstDonationAt']),
        lastDonationAt: _date(j['lastDonationAt']),
        lastHospitalName: j['lastHospitalName'] as String?,
      );
}

/// Cac moc huy hieu theo so lan hien.
class DonationMilestone {
  final int times;
  final String title;

  const DonationMilestone(this.times, this.title);

  static const List<DonationMilestone> all = [
    DonationMilestone(1, 'Lần đầu hiến máu'),
    DonationMilestone(3, 'Hiến 3 lần'),
    DonationMilestone(5, 'Hiến 5 lần'),
    DonationMilestone(10, 'Hiến 10 lần'),
  ];
}

// ---------------------------------------------------------------------
class BloodCompatibilityInfo {
  final String bloodGroupText;
  final List<String> canDonateTo;
  final List<String> canReceiveFrom;

  const BloodCompatibilityInfo({
    required this.bloodGroupText,
    required this.canDonateTo,
    required this.canReceiveFrom,
  });

  factory BloodCompatibilityInfo.fromJson(Map<String, dynamic> j) =>
      BloodCompatibilityInfo(
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        canDonateTo: _strings(j['canDonateTo']),
        canReceiveFrom: _strings(j['canReceiveFrom']),
      );
}

// ---------------------------------------------------------------------
class HospitalShortage {
  final String hospitalId;
  final String hospitalName;
  final double distanceKm;
  final double latitude;
  final double longitude;
  final String bloodGroupText;

  /// Null = benh vien chua nhap ton kho nhom nay.
  final int? unitsAvailable;

  final int openRequests;
  final bool urgent;

  const HospitalShortage({
    required this.hospitalId,
    required this.hospitalName,
    required this.distanceKm,
    required this.latitude,
    required this.longitude,
    required this.bloodGroupText,
    required this.unitsAvailable,
    required this.openRequests,
    required this.urgent,
  });

  factory HospitalShortage.fromJson(Map<String, dynamic> j) => HospitalShortage(
        hospitalId: j['hospitalId'] as String,
        hospitalName: (j['hospitalName'] ?? '') as String,
        distanceKm: (j['distanceKm'] as num?)?.toDouble() ?? 0,
        latitude: (j['latitude'] as num?)?.toDouble() ?? 0,
        longitude: (j['longitude'] as num?)?.toDouble() ?? 0,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        unitsAvailable: j['unitsAvailable'] as int?,
        openRequests: (j['openRequests'] ?? 0) as int,
        urgent: (j['urgent'] ?? false) as bool,
      );

  /// Mo ta ngan: "Đang cần gấp · 2 yêu cầu · kho còn 1"
  String get summary {
    final List<String> parts = [
      if (urgent) 'Đang cần gấp',
      if (openRequests > 0) '$openRequests yêu cầu đang mở',
      if (unitsAvailable != null) 'kho còn $unitsAvailable đơn vị',
    ];
    return parts.join(' · ');
  }
}