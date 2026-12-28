// =====================================================================
// Tinh nang C - nguoi hien chu dong dang ky hien tai benh vien.
// Ngay (DateOnly) tu may chu dang "2026-12-23"; gio co mui gio.
// =====================================================================

DateTime? _date(Object? v) =>
    v is String && v.isNotEmpty ? DateTime.tryParse(v) : null;

/// "2026-12-23" - dang may chu nhan cho DateOnly.
String isoDate(DateTime d) =>
    '${d.year.toString().padLeft(4, '0')}-'
    '${d.month.toString().padLeft(2, '0')}-'
    '${d.day.toString().padLeft(2, '0')}';

/// Ma trang thai - trung enum OfferStatus cua may chu.
class OfferStatuses {
  OfferStatuses._();
  static const String pending = 'Pending';
  static const String accepted = 'Accepted';
  static const String declined = 'Declined';
  static const String cancelled = 'Cancelled';
  static const String completed = 'Completed';
  static const String noShow = 'NoShow';
  static const String expired = 'Expired';

  static String label(String s) => switch (s) {
        pending => 'Chờ bệnh viện xác nhận',
        accepted => 'Đã hẹn',
        declined => 'Bệnh viện từ chối',
        cancelled => 'Đã hủy',
        completed => 'Đã hiến',
        noShow => 'Không đến',
        expired => 'Hết hạn',
        _ => s,
      };
}

class OfferSlotInfo {
  /// 'Morning' | 'Afternoon'
  final String slot;
  final String label;
  final String start;
  final String end;

  const OfferSlotInfo({
    required this.slot,
    required this.label,
    required this.start,
    required this.end,
  });

  String get text => '$label $start–$end';

  /// Gio ket thuc cua khung nay vao ngay [day] (gio may).
  DateTime endOn(DateTime day) {
    final List<String> p = end.split(':');
    return DateTime(day.year, day.month, day.day,
        int.parse(p[0]), int.parse(p[1]));
  }

  factory OfferSlotInfo.fromJson(Map<String, dynamic> j) => OfferSlotInfo(
        slot: (j['slot'] ?? '') as String,
        label: (j['label'] ?? '') as String,
        start: (j['start'] ?? '') as String,
        end: (j['end'] ?? '') as String,
      );
}

class OfferEligibility {
  final bool canOffer;
  final String? reason;
  final DateTime? earliestDate;
  final DateTime latestDate;
  final DateTime? nextEligibleDate;
  final List<OfferSlotInfo> slots;

  const OfferEligibility({
    required this.canOffer,
    this.reason,
    this.earliestDate,
    required this.latestDate,
    this.nextEligibleDate,
    required this.slots,
  });

  factory OfferEligibility.fromJson(Map<String, dynamic> j) => OfferEligibility(
        canOffer: (j['canOffer'] ?? false) as bool,
        reason: j['reason'] as String?,
        earliestDate: _date(j['earliestDate']),
        latestDate: _date(j['latestDate']) ?? DateTime.now(),
        nextEligibleDate: _date(j['nextEligibleDate']),
        slots: ((j['slots'] ?? const []) as List)
            .map((e) => OfferSlotInfo.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class MyOffer {
  final String id;
  final String hospitalId;
  final String hospitalName;
  final DateTime preferredDate;
  final String slot;
  final String slotText;
  final String status;
  final DateTime? scheduledAt;
  final String? declineReasonText;
  final DateTime createdAt;
  final bool canCancel;

  const MyOffer({
    required this.id,
    required this.hospitalId,
    required this.hospitalName,
    required this.preferredDate,
    required this.slot,
    required this.slotText,
    required this.status,
    this.scheduledAt,
    this.declineReasonText,
    required this.createdAt,
    required this.canCancel,
  });

  /// Con dang cho / da hen (hien o dau danh sach).
  bool get active =>
      status == OfferStatuses.pending || status == OfferStatuses.accepted;

  factory MyOffer.fromJson(Map<String, dynamic> j) => MyOffer(
        id: j['id'] as String,
        hospitalId: (j['hospitalId'] ?? '') as String,
        hospitalName: (j['hospitalName'] ?? '') as String,
        preferredDate: _date(j['preferredDate']) ?? DateTime.now(),
        slot: (j['slot'] ?? '') as String,
        slotText: (j['slotText'] ?? '') as String,
        status: (j['status'] ?? OfferStatuses.pending) as String,
        scheduledAt: _date(j['scheduledAt']),
        declineReasonText: j['declineReasonText'] as String?,
        createdAt: _date(j['createdAt']) ?? DateTime.now(),
        canCancel: (j['canCancel'] ?? false) as bool,
      );
}

class OfferRequestOption {
  final String requestId;
  final String bloodGroupText;
  final int unitsRemaining;
  final String priority;
  final DateTime deadline;

  const OfferRequestOption({
    required this.requestId,
    required this.bloodGroupText,
    required this.unitsRemaining,
    required this.priority,
    required this.deadline,
  });

  factory OfferRequestOption.fromJson(Map<String, dynamic> j) =>
      OfferRequestOption(
        requestId: j['requestId'] as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        unitsRemaining: (j['unitsRemaining'] ?? 0) as int,
        priority: (j['priority'] ?? '') as String,
        deadline: _date(j['deadline']) ?? DateTime.now(),
      );
}

class InboxOffer {
  final String id;
  final String donorId;
  final String donorName;
  final String? donorPhone;
  final String bloodGroupText;
  final bool bloodGroupVerified;
  final int age;
  final int donationCount;
  final DateTime preferredDate;
  final String slotText;
  final DateTime windowStart;
  final DateTime windowEnd;
  final String status;
  final DateTime? scheduledAt;
  final bool eligibleNow;
  final String? ineligibleReason;
  final String? donationId;
  final bool bloodTestRecorded;
  final List<OfferRequestOption> compatibleRequests;

  const InboxOffer({
    required this.id,
    required this.donorId,
    required this.donorName,
    this.donorPhone,
    required this.bloodGroupText,
    this.bloodGroupVerified = false,
    required this.age,
    required this.donationCount,
    required this.preferredDate,
    required this.slotText,
    required this.windowStart,
    required this.windowEnd,
    required this.status,
    this.scheduledAt,
    this.eligibleNow = true,
    this.ineligibleReason,
    this.donationId,
    this.bloodTestRecorded = false,
    this.compatibleRequests = const [],
  });

  bool get pending => status == OfferStatuses.pending;
  bool get accepted => status == OfferStatuses.accepted;
  bool get completed => status == OfferStatuses.completed;

  /// Da hien nhung chua ghi nhom mau xet nghiem (tinh nang B).
  bool get needsBloodTest =>
      completed && donationId != null && !bloodTestRecorded;

  /// "Khong den" chi bam duoc sau gio hen.
  bool canMarkNoShow(DateTime now) =>
      accepted && scheduledAt != null && !scheduledAt!.isAfter(now);

  factory InboxOffer.fromJson(Map<String, dynamic> j) => InboxOffer(
        id: j['id'] as String,
        donorId: (j['donorId'] ?? '') as String,
        donorName: (j['donorName'] ?? '') as String,
        donorPhone: j['donorPhone'] as String?,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        bloodGroupVerified: (j['bloodGroupVerified'] ?? false) as bool,
        age: (j['age'] ?? 0) as int,
        donationCount: (j['donationCount'] ?? 0) as int,
        preferredDate: _date(j['preferredDate']) ?? DateTime.now(),
        slotText: (j['slotText'] ?? '') as String,
        windowStart: _date(j['windowStart']) ?? DateTime.now(),
        windowEnd: _date(j['windowEnd']) ?? DateTime.now(),
        status: (j['status'] ?? OfferStatuses.pending) as String,
        scheduledAt: _date(j['scheduledAt']),
        eligibleNow: (j['eligibleNow'] ?? true) as bool,
        ineligibleReason: j['ineligibleReason'] as String?,
        donationId: j['donationId'] as String?,
        bloodTestRecorded: (j['bloodTestRecorded'] ?? false) as bool,
        compatibleRequests: ((j['compatibleRequests'] ?? const []) as List)
            .map((e) => OfferRequestOption.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class OfferActionResult {
  final String id;
  final String status;
  final DateTime? scheduledAt;
  final String? donationId;
  final bool countedTowardRequest;
  final String? requestStatus;

  const OfferActionResult({
    required this.id,
    required this.status,
    this.scheduledAt,
    this.donationId,
    this.countedTowardRequest = false,
    this.requestStatus,
  });

  factory OfferActionResult.fromJson(Map<String, dynamic> j) =>
      OfferActionResult(
        id: (j['id'] ?? '') as String,
        status: (j['status'] ?? '') as String,
        scheduledAt: _date(j['scheduledAt']),
        donationId: j['donationId'] as String?,
        countedTowardRequest: (j['countedTowardRequest'] ?? false) as bool,
        requestStatus: j['requestStatus'] as String?,
      );
}

class OfferDeclineReason {
  final String code;
  final String text;
  const OfferDeclineReason({required this.code, required this.text});

  factory OfferDeclineReason.fromJson(Map<String, dynamic> j) =>
      OfferDeclineReason(
        code: (j['code'] ?? '') as String,
        text: (j['text'] ?? '') as String,
      );
}
