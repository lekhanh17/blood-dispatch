import 'blood_component.dart';
import 'inventory.dart';
import 'offer.dart';
import 'pre_screening.dart';

// =====================================================================
// Du lieu man "Trang chu" dieu phoi vien - GET /dispatcher/home
// =====================================================================

class DispatcherHome {
  final String? hospitalId;
  final String hospitalName;
  final DispatcherStats stats;
  final List<ActionItem> actionItems;

  /// 8 nhom mau. Rong khi Admin xem tat ca benh vien.
  final List<InventoryItem> inventory;

  final int lowStockUnits;

  /// Muc 6.8: nhom / che pham sap thieu hoac can theo doi, it ngay truoc.
  final List<SupplyAlert> supplyAlerts;

  /// Benh vien du du lieu de du bao chua.
  final bool supplyForecastReady;

  /// Tinh nang C: dang ky hien cho xac nhan / lich da hen.
  final int pendingOffers;
  final int upcomingOffers;

  const DispatcherHome({
    required this.hospitalId,
    required this.hospitalName,
    required this.stats,
    required this.actionItems,
    required this.inventory,
    required this.lowStockUnits,
    this.supplyAlerts = const <SupplyAlert>[],
    this.supplyForecastReady = false,
    this.pendingOffers = 0,
    this.upcomingOffers = 0,
  });

  factory DispatcherHome.fromJson(Map<String, dynamic> j) => DispatcherHome(
        hospitalId: j['hospitalId'] as String?,
        hospitalName: (j['hospitalName'] ?? '') as String,
        stats: DispatcherStats.fromJson(
            (j['stats'] ?? <String, dynamic>{}) as Map<String, dynamic>),
        actionItems: ((j['actionItems'] ?? []) as List)
            .map((e) => ActionItem.fromJson(e as Map<String, dynamic>))
            .toList(),
        inventory: ((j['inventory'] ?? []) as List)
            .map((e) => InventoryItem.fromJson(e as Map<String, dynamic>))
            .toList(),
        lowStockUnits: (j['lowStockUnits'] ?? 5) as int,
        supplyAlerts: ((j['supplyAlerts'] ?? const <dynamic>[]) as List)
            .map((e) => SupplyAlert.fromJson(e as Map<String, dynamic>))
            .toList(),
        supplyForecastReady: (j['supplyForecastReady'] ?? false) as bool,
        pendingOffers: (j['pendingOffers'] ?? 0) as int,
        upcomingOffers: (j['upcomingOffers'] ?? 0) as int,
      );
}

/// Mot canh bao sap thieu mau (muc 6.8).
class SupplyAlert {
  final String bloodGroupText;
  final String component;
  final String componentText;
  final int unitsAvailable;
  final double avgDailyUse;
  final double daysOfSupply;

  /// SupplyStatus.shortage hoac SupplyStatus.watch.
  final String status;

  const SupplyAlert({
    required this.bloodGroupText,
    required this.component,
    required this.componentText,
    required this.unitsAvailable,
    required this.avgDailyUse,
    required this.daysOfSupply,
    required this.status,
  });

  bool get isShortage => status == SupplyStatus.shortage;

  String get componentLabel =>
      componentText.isNotEmpty ? componentText : BloodComponents.label(component);

  factory SupplyAlert.fromJson(Map<String, dynamic> j) => SupplyAlert(
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        component: BloodComponents.parse(j['component']),
        componentText: (j['componentText'] ?? '') as String,
        unitsAvailable: (j['unitsAvailable'] ?? 0) as int,
        avgDailyUse: (j['avgDailyUse'] as num?)?.toDouble() ?? 0,
        daysOfSupply: (j['daysOfSupply'] as num?)?.toDouble() ?? 0,
        status: (j['status'] ?? SupplyStatus.watch) as String,
      );
}

class DispatcherStats {
  final int openRequests;
  final int donorsOnTheWay;
  final int unitsCollectedToday;
  final int callsSentToday;

  const DispatcherStats({
    required this.openRequests,
    required this.donorsOnTheWay,
    required this.unitsCollectedToday,
    required this.callsSentToday,
  });

  factory DispatcherStats.fromJson(Map<String, dynamic> j) => DispatcherStats(
        openRequests: (j['openRequests'] ?? 0) as int,
        donorsOnTheWay: (j['donorsOnTheWay'] ?? 0) as int,
        unitsCollectedToday: (j['unitsCollectedToday'] ?? 0) as int,
        callsSentToday: (j['callsSentToday'] ?? 0) as int,
      );
}

/// Mot yeu cau can xu ly ngay.
class ActionItem {
  final String requestId;
  final String bloodGroupText;

  /// Ma che pham (muc 6.4) va nhan cua may chu.
  final String component;
  final String componentText;

  /// "Normal" / "Urgent" / "Critical"
  final String priority;

  final int unitsRemaining;
  final DateTime deadline;
  final int minutesRemaining;

  final bool deadlineSoon;
  final bool notDispatched;
  final int awaitingConfirmation;

  /// So nguoi vua bao huy (60 phut qua) ma yeu cau van con thieu nguoi
  final int recentCancellations;

  const ActionItem({
    required this.requestId,
    required this.bloodGroupText,
    this.component = BloodComponents.wholeBlood,
    this.componentText = '',
    required this.priority,
    required this.unitsRemaining,
    required this.deadline,
    required this.minutesRemaining,
    required this.deadlineSoon,
    required this.notDispatched,
    required this.awaitingConfirmation,
    this.recentCancellations = 0,
  });

  bool get isWholeBlood => component == BloodComponents.wholeBlood;

  String get componentLabel =>
      componentText.isNotEmpty ? componentText : BloodComponents.label(component);

  factory ActionItem.fromJson(Map<String, dynamic> j) => ActionItem(
        requestId: j['requestId'] as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        component: BloodComponents.parse(j['component']),
        componentText: (j['componentText'] ?? '') as String,
        priority: (j['priority'] ?? 'Normal') as String,
        unitsRemaining: (j['unitsRemaining'] ?? 0) as int,
        deadline: DateTime.parse(j['deadline'] as String),
        minutesRemaining: (j['minutesRemaining'] ?? 0) as int,
        deadlineSoon: (j['deadlineSoon'] ?? false) as bool,
        notDispatched: (j['notDispatched'] ?? false) as bool,
        awaitingConfirmation: (j['awaitingConfirmation'] ?? 0) as int,
        recentCancellations: (j['recentCancellations'] ?? 0) as int,
      );
}

/// Ket qua quet QR: loi goi dang den cua nguoi hien.
class ArrivalLookup {
  final String requestId;
  final String callId;
  final String donorName;
  final String donorBloodGroupText;

  /// Nhom mau da duoc xet nghiem xac minh; false = tu khai (tinh nang B).
  final bool donorBloodGroupVerified;
  final String requestBloodGroupText;
  final int unitsRemaining;

  // ---- Muc 6.9: de nhan vien chuan bi kham nhanh ----
  final DateTime? expectedArrivalAt;
  final bool etaReportedByDonor;
  final int donationCount;
  final DateTime? lastDonationDate;

  /// Null = nguoi hien chua khai truoc phieu.
  final PreScreeningStaffView? preScreening;

  const ArrivalLookup({
    required this.requestId,
    required this.callId,
    required this.donorName,
    required this.donorBloodGroupText,
    this.donorBloodGroupVerified = false,
    required this.requestBloodGroupText,
    required this.unitsRemaining,
    this.expectedArrivalAt,
    this.etaReportedByDonor = false,
    this.donationCount = 0,
    this.lastDonationDate,
    this.preScreening,
  });

  factory ArrivalLookup.fromJson(Map<String, dynamic> j) => ArrivalLookup(
        requestId: j['requestId'] as String,
        callId: j['callId'] as String,
        donorName: (j['donorName'] ?? '') as String,
        donorBloodGroupText: (j['donorBloodGroupText'] ?? '') as String,
        donorBloodGroupVerified: (j['donorBloodGroupVerified'] ?? false) as bool,
        requestBloodGroupText: (j['requestBloodGroupText'] ?? '') as String,
        unitsRemaining: (j['unitsRemaining'] ?? 0) as int,
        expectedArrivalAt: j['expectedArrivalAt'] == null
            ? null
            : DateTime.tryParse(j['expectedArrivalAt'] as String),
        etaReportedByDonor: (j['etaReportedByDonor'] ?? false) as bool,
        donationCount: (j['donationCount'] ?? 0) as int,
        // DateOnly tu may chu: "2026-08-01" - khong co gio, khong doi mui gio.
        lastDonationDate: j['lastDonationDate'] == null
            ? null
            : DateTime.tryParse(j['lastDonationDate'] as String),
        preScreening: j['preScreening'] == null
            ? null
            : PreScreeningStaffView.fromJson(
                j['preScreening'] as Map<String, dynamic>),
      );
}
// =====================================================================
// Tinh nang D - quet QR ky so: dang toi / co lich hen / tu den.
// =====================================================================

class ScanKinds {
  ScanKinds._();
  static const String arrival = 'Arrival';
  static const String offer = 'Offer';
  static const String walkIn = 'WalkIn';
}

/// Ho so toi thieu cua nguoi duoc quet - de nhan vien kham sang loc.
class WalkInDonor {
  final String donorId;
  final String name;
  final int age;
  final double weightKg;

  /// 'Male' | 'Female' | 'Other'
  final String gender;
  final String bloodGroupText;
  final bool bloodGroupVerified;
  final DateTime? lastDonationDate;
  final DateTime? nextEligibleDate;
  final int donationCount;
  final bool eligibleNow;
  final String? ineligibleReason;
  final List<OfferRequestOption> compatibleRequests;

  const WalkInDonor({
    required this.donorId,
    required this.name,
    required this.age,
    required this.weightKg,
    required this.gender,
    required this.bloodGroupText,
    this.bloodGroupVerified = false,
    this.lastDonationDate,
    this.nextEligibleDate,
    this.donationCount = 0,
    this.eligibleNow = true,
    this.ineligibleReason,
    this.compatibleRequests = const [],
  });

  String get genderText => switch (gender) {
        'Male' => 'Nam',
        'Female' => 'Nữ',
        _ => 'Khác',
      };

  factory WalkInDonor.fromJson(Map<String, dynamic> j) => WalkInDonor(
        donorId: (j['donorId'] ?? '') as String,
        name: (j['name'] ?? '') as String,
        age: (j['age'] ?? 0) as int,
        weightKg: (j['weightKg'] as num?)?.toDouble() ?? 0,
        gender: (j['gender'] ?? '') as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        bloodGroupVerified: (j['bloodGroupVerified'] ?? false) as bool,
        lastDonationDate: j['lastDonationDate'] == null
            ? null
            : DateTime.tryParse(j['lastDonationDate'] as String),
        nextEligibleDate: j['nextEligibleDate'] == null
            ? null
            : DateTime.tryParse(j['nextEligibleDate'] as String),
        donationCount: (j['donationCount'] ?? 0) as int,
        eligibleNow: (j['eligibleNow'] ?? true) as bool,
        ineligibleReason: j['ineligibleReason'] as String?,
        compatibleRequests: ((j['compatibleRequests'] ?? const []) as List)
            .map((e) => OfferRequestOption.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class ScanResult {
  /// ScanKinds.arrival / offer / walkIn
  final String kind;
  final ArrivalLookup? arrival;
  final String? offerId;
  final DateTime? offerScheduledAt;
  final WalkInDonor donor;
  final DateTime? qrExpiresAt;

  const ScanResult({
    required this.kind,
    this.arrival,
    this.offerId,
    this.offerScheduledAt,
    required this.donor,
    this.qrExpiresAt,
  });

  factory ScanResult.fromJson(Map<String, dynamic> j) => ScanResult(
        kind: (j['kind'] ?? ScanKinds.walkIn) as String,
        arrival: j['arrival'] == null
            ? null
            : ArrivalLookup.fromJson(j['arrival'] as Map<String, dynamic>),
        offerId: j['offerId'] as String?,
        offerScheduledAt: j['offerScheduledAt'] == null
            ? null
            : DateTime.tryParse(j['offerScheduledAt'] as String),
        donor: WalkInDonor.fromJson(
            (j['donor'] ?? <String, dynamic>{}) as Map<String, dynamic>),
        qrExpiresAt: j['qrExpiresAt'] == null
            ? null
            : DateTime.tryParse(j['qrExpiresAt'] as String),
      );
}

class WalkInResult {
  final String donationId;
  final bool countedTowardRequest;
  final String? requestStatus;

  const WalkInResult({
    required this.donationId,
    this.countedTowardRequest = false,
    this.requestStatus,
  });

  factory WalkInResult.fromJson(Map<String, dynamic> j) => WalkInResult(
        donationId: (j['donationId'] ?? '') as String,
        countedTowardRequest: (j['countedTowardRequest'] ?? false) as bool,
        requestStatus: j['requestStatus'] as String?,
      );
}
