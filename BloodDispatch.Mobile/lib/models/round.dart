import 'models.dart';

// =====================================================================
// Lich su cac dot goi cua mot yeu cau mau.
//
// Bon thanh phan chi phi da duoc may chu ghep san vao tung loi goi tu
// bang DecisionLogs, nen phia ung dung khong phai tu doc JSON.
// =====================================================================

/// Trang thai lien he truc tiep - trung chuoi enum ContactState cua may chu.
class ContactStates {
  ContactStates._();

  /// Khong lien he (tu choi, het han, ca da dong...).
  static const String none = 'None';

  /// Da nhan loi: ten + so co san.
  static const String visible = 'Visible';

  /// Chua tra loi, da dong y, da cho du lau: so lay khi bam lien he.
  static const String available = 'Available';

  /// Da dong y nhung loi goi vua gui: cho toi contactAvailableAt.
  static const String waiting = 'Waiting';

  /// Chua dong y lien he truc tiep.
  static const String noConsent = 'NoConsent';

  /// Duoc phep nhung khong co so dien thoai.
  static const String noPhone = 'NoPhone';
}

class CallItem {
  final String id;
  final String donorId;
  final String displayName;
  final String bloodGroupText;

  // ---- Tinh nang B: nhom mau da xac minh ----

  /// Nhom mau nguoi hien da duoc benh vien xet nghiem xac minh.
  final bool bloodGroupVerified;

  /// Lan hien tuong ung (chi khi Donated) - de ghi ket qua xet nghiem.
  final String? donationId;

  /// Nhom mau theo xet nghiem cua don vi nay. Null = chua ghi.
  final String? testedBloodGroupText;

  /// Don vi khong dung duoc cho yeu cau (sai nhom), da tru khoi so da du.
  final bool excludedFromRequest;

  /// Pending / Accepted / Declined / Snoozed / Expired / Donated / NoShow /
  /// HealthDeferred / CancelledByDonor / RequestClosed
  final String status;

  /// Ly do nguoi hien bao huy (chu hien thi). Chi co khi status la
  /// CancelledByDonor.
  final String? cancelReasonText;
  final DateTime? cancelledAt;

  /// Gio den du kien (muc 6.9) - chi co khi dang "Da nhan loi".
  final DateTime? expectedArrivalAt;

  /// true = gio do nguoi hien tu bao; false = he thong uoc tinh.
  final bool etaReportedByDonor;

  /// Null = chua khai phieu; 'Submitted' = da khai; 'Flagged' = can luu y.
  final String? preScreeningStatus;

  /// Ho ten, so dien thoai that - chi co khi nguoi nay da nhan loi
  final String? contactName;
  final String? contactPhone;

  /// Lien he truc tiep (goi / SMS / Zalo) - xem ContactStates.
  final String contactState;

  /// Waiting: tu luc nay moi duoc lien he truc tiep.
  final DateTime? contactAvailableAt;

  /// Lan lien he truc tiep gan nhat cua dieu phoi vien.
  final DateTime? lastContactAt;
  final String? lastContactChannel;
  final String? lastContactByName;

  final DateTime sentAt;
  final DateTime expiresAt;
  final DateTime? respondedAt;

  final double distanceKm;
  final int travelTimeMinutes;
  final double predictedProbability;

  final double cost;
  final double fatigueTerm;
  final double rarityTerm;
  final double distanceTerm;
  final double availabilityTerm;

  final String? reason;

  const CallItem({
    required this.id,
    required this.donorId,
    required this.displayName,
    required this.bloodGroupText,
    this.bloodGroupVerified = false,
    this.donationId,
    this.testedBloodGroupText,
    this.excludedFromRequest = false,
    required this.status,
    this.cancelReasonText,
    this.cancelledAt,
    this.expectedArrivalAt,
    this.etaReportedByDonor = false,
    this.preScreeningStatus,
    this.contactName,
    this.contactPhone,
    this.contactState = ContactStates.none,
    this.contactAvailableAt,
    this.lastContactAt,
    this.lastContactChannel,
    this.lastContactByName,
    required this.sentAt,
    required this.expiresAt,
    required this.respondedAt,
    required this.distanceKm,
    required this.travelTimeMinutes,
    required this.predictedProbability,
    required this.cost,
    required this.fatigueTerm,
    required this.rarityTerm,
    required this.distanceTerm,
    required this.availabilityTerm,
    required this.reason,
  });

  String get statusLabel => switch (status) {
        'Accepted' => 'Đang đến',
        'Donated' => 'Đã hiến',
        'NoShow' => 'Không đến',
        'Declined' => 'Từ chối',
        'Expired' => 'Hết hạn',
        'Snoozed' => 'Để sau',
        'HealthDeferred' => 'Tạm hoãn (sức khỏe)',
        'CancelledByDonor' => 'Đã báo hủy',
        'RequestClosed' => 'Ca đã đóng',
        _ => 'Đang chờ',
      };

  /// Da nhan loi, dang cho dieu phoi vien xac nhan tai benh vien
  bool get awaitingConfirmation => status == 'Accepted';

  /// Da hien that (dieu phoi vien da xac nhan tai benh vien).
  bool get donated => status == 'Donated';

  /// Da hien, co ma lan hien va chua ghi ket qua xet nghiem nhom mau.
  bool get needsBloodTest =>
      donated && donationId != null && testedBloodGroupText == null;

  /// Duoc bam Goi / SMS / Zalo ngay bay gio.
  bool get canContact =>
      contactState == ContactStates.visible ||
      contactState == ContactStates.available;

  /// Chua tra loi va con trong han (may chu da loai loi goi het han / ca da dong).
  bool get awaitingReply =>
      status == 'Pending' && contactState != ContactStates.none;

  bool get preScreeningFlagged => preScreeningStatus == 'Flagged';
  bool get preScreeningSubmitted => preScreeningStatus != null;

  /// Ten hien thi: ten that neu da nhan loi, neu khong la ma che ND-xxxx
  String get nameToShow =>
      (contactName != null && contactName!.isNotEmpty) ? contactName! : displayName;

  /// Tong bon thanh phan, khong tinh chi phi nen bang 1 cua moi nguoi.
  double get extraCost =>
      fatigueTerm + rarityTerm + distanceTerm + availabilityTerm;

  factory CallItem.fromJson(Map<String, dynamic> j) => CallItem(
        id: j['id'] as String,
        donorId: j['donorId'] as String,
        displayName: (j['displayName'] ?? '') as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        bloodGroupVerified: (j['bloodGroupVerified'] ?? false) as bool,
        donationId: j['donationId'] as String?,
        testedBloodGroupText: j['testedBloodGroupText'] as String?,
        excludedFromRequest: (j['excludedFromRequest'] ?? false) as bool,
        status: (j['status'] ?? 'Pending') as String,
        cancelReasonText: j['cancelReasonText'] as String?,
        cancelledAt: j['cancelledAt'] == null
            ? null
            : DateTime.tryParse(j['cancelledAt'] as String),
        expectedArrivalAt: j['expectedArrivalAt'] == null
            ? null
            : DateTime.tryParse(j['expectedArrivalAt'] as String),
        etaReportedByDonor: (j['etaReportedByDonor'] ?? false) as bool,
        preScreeningStatus: j['preScreeningStatus'] as String?,
        contactName: j['contactName'] as String?,
        contactPhone: j['contactPhone'] as String?,
        contactState: (j['contactState'] ?? ContactStates.none) as String,
        contactAvailableAt: j['contactAvailableAt'] == null
            ? null
            : DateTime.tryParse(j['contactAvailableAt'] as String),
        lastContactAt: j['lastContactAt'] == null
            ? null
            : DateTime.tryParse(j['lastContactAt'] as String),
        lastContactChannel: j['lastContactChannel'] as String?,
        lastContactByName: j['lastContactByName'] as String?,
        sentAt: DateTime.parse(j['sentAt'] as String),
        expiresAt: DateTime.parse(j['expiresAt'] as String),
        respondedAt: j['respondedAt'] == null
            ? null
            : DateTime.tryParse(j['respondedAt'] as String),
        distanceKm: (j['distanceKm'] as num?)?.toDouble() ?? 0,
        travelTimeMinutes: ((j['travelTimeMinutes'] ?? 0) as num).round(),
        predictedProbability:
            (j['predictedProbability'] as num?)?.toDouble() ?? 0,
        cost: (j['cost'] as num?)?.toDouble() ?? 0,
        fatigueTerm: (j['fatigueTerm'] as num?)?.toDouble() ?? 0,
        rarityTerm: (j['rarityTerm'] as num?)?.toDouble() ?? 0,
        distanceTerm: (j['distanceTerm'] as num?)?.toDouble() ?? 0,
        availabilityTerm: (j['availabilityTerm'] as num?)?.toDouble() ?? 0,
        reason: j['reason'] as String?,
      );
}

// ---------------------------------------------------------------------
class CallRoundItem {
  final String id;
  final int roundNumber;
  final int escalationLevel;
  final String escalationText;

  final int candidateCount;
  final int solverDurationMs;
  final String solverStatus;
  final DateTime createdAt;

  final double expectedUnits;
  final double requiredExpectedUnits;
  final double totalCost;

  final int acceptedCount;
  final List<CallItem> calls;

  const CallRoundItem({
    required this.id,
    required this.roundNumber,
    required this.escalationLevel,
    required this.escalationText,
    required this.candidateCount,
    required this.solverDurationMs,
    required this.solverStatus,
    required this.createdAt,
    required this.expectedUnits,
    required this.requiredExpectedUnits,
    required this.totalCost,
    required this.acceptedCount,
    required this.calls,
  });

  factory CallRoundItem.fromJson(Map<String, dynamic> j) => CallRoundItem(
        id: j['id'] as String,
        roundNumber: (j['roundNumber'] ?? 0) as int,
        escalationLevel: (j['escalationLevel'] ?? 0) as int,
        escalationText: (j['escalationText'] ?? '') as String,
        candidateCount: (j['candidateCount'] ?? 0) as int,
        solverDurationMs: (j['solverDurationMs'] ?? 0) as int,
        solverStatus: (j['solverStatus'] ?? '') as String,
        createdAt: DateTime.parse(j['createdAt'] as String),
        expectedUnits: (j['expectedUnits'] as num?)?.toDouble() ?? 0,
        requiredExpectedUnits:
            (j['requiredExpectedUnits'] as num?)?.toDouble() ?? 0,
        totalCost: (j['totalCost'] as num?)?.toDouble() ?? 0,
        acceptedCount: (j['acceptedCount'] ?? 0) as int,
        calls: ((j['calls'] ?? []) as List)
            .map((e) => CallItem.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

// ---------------------------------------------------------------------
class RequestDetail {
  final BloodRequestModel request;

  final int pendingCount;

  /// Da nhan loi, dang tren duong den
  final int acceptedCount;

  /// Da den va da hien that
  final int donatedCount;

  /// Da nhan loi nhung khong den
  final int noShowCount;

  final int declinedCount;
  final int expiredCount;

  /// Da nhan loi roi bao huy
  final int cancelledCount;

  /// Bam dong y nhung tu khai suc khoe khong dat
  final int healthDeferredCount;

  /// Da nhan loi nhung ca da dong truoc khi xac nhan
  final int closedOnTheWayCount;

  final List<CallRoundItem> rounds;

  const RequestDetail({
    required this.request,
    required this.pendingCount,
    required this.acceptedCount,
    required this.donatedCount,
    required this.noShowCount,
    required this.declinedCount,
    required this.expiredCount,
    this.cancelledCount = 0,
    this.healthDeferredCount = 0,
    this.closedOnTheWayCount = 0,
    required this.rounds,
  });

  int get totalCalls => pendingCount + acceptedCount + donatedCount +
      noShowCount + declinedCount + expiredCount + cancelledCount +
      healthDeferredCount + closedOnTheWayCount;

  /// Nguoi dang tren duong den, cho xac nhan tai benh vien (moi dot goi)
  List<CallItem> get awaitingConfirmation => [
        for (final CallRoundItem r in rounds)
          for (final CallItem c in r.calls)
            if (c.awaitingConfirmation) c,
      ];

  /// Nguoi duoc goi chua tra loi (con trong han), gui som nhat truoc.
  List<CallItem> get awaitingReply => [
        for (final CallRoundItem r in rounds)
          for (final CallItem c in r.calls)
            if (c.awaitingReply) c,
      ]..sort((CallItem a, CallItem b) => a.sentAt.compareTo(b.sentAt));

  /// Da hien (moi dot goi) - noi ghi ket qua xet nghiem nhom mau.
  /// Chua ghi ket qua len dau de dieu phoi vien thay viec con lai.
  List<CallItem> get donated => [
        for (final CallRoundItem r in rounds)
          for (final CallItem c in r.calls)
            if (c.donated) c,
      ]..sort((CallItem a, CallItem b) {
          if (a.needsBloodTest != b.needsBloodTest) {
            return a.needsBloodTest ? -1 : 1;
          }
          return a.sentAt.compareTo(b.sentAt);
        });

  factory RequestDetail.fromJson(Map<String, dynamic> j) => RequestDetail(
        request:
            BloodRequestModel.fromJson(j['request'] as Map<String, dynamic>),
        pendingCount: (j['pendingCount'] ?? 0) as int,
        acceptedCount: (j['acceptedCount'] ?? 0) as int,
        donatedCount: (j['donatedCount'] ?? 0) as int,
        noShowCount: (j['noShowCount'] ?? 0) as int,
        declinedCount: (j['declinedCount'] ?? 0) as int,
        expiredCount: (j['expiredCount'] ?? 0) as int,
        cancelledCount: (j['cancelledCount'] ?? 0) as int,
        healthDeferredCount: (j['healthDeferredCount'] ?? 0) as int,
        closedOnTheWayCount: (j['closedOnTheWayCount'] ?? 0) as int,
        rounds: ((j['rounds'] ?? []) as List)
            .map((e) => CallRoundItem.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}