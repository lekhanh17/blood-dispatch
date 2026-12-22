// =====================================================================
// Cac lop du lieu doi chieu voi DTO cua backend.
//
// Viet fromJson bang tay thay vi dung freezed / json_serializable.
// Ly do: hai thu viện do can chay build_runner sinh code, them mot buoc
// de hong va kho do loi. Voi so luong lop it nhu do an nay, viet tay
// ro rang hon va khong phu thuoc cong cu sinh ma.
//
// Backend da bat JsonStringEnumConverter nen enum ve duoi dang chuoi
// ("A", "Positive", "Urgent") chu khong phai so.
// =====================================================================

import 'blood_component.dart';

class AuthResult {
  final String userId;
  final String? donorId;
  final String? hospitalId;
  final String? hospitalName;
  final String fullName;
  final String email;
  final List<String> roles;
  final String accessToken;
  final String refreshToken;

  const AuthResult({
    required this.userId,
    required this.donorId,
    required this.hospitalId,
    required this.hospitalName,
    required this.fullName,
    required this.email,
    required this.roles,
    required this.accessToken,
    required this.refreshToken,
  });

  bool get isDispatcher => roles.contains('Dispatcher') || roles.contains('Admin');
  bool get isDonor => roles.contains('Donor');

  factory AuthResult.fromJson(Map<String, dynamic> j) => AuthResult(
        userId: j['userId'] as String,
        donorId: j['donorId'] as String?,
        hospitalId: j['hospitalId'] as String?,
        hospitalName: j['hospitalName'] as String?,
        fullName: (j['fullName'] ?? '') as String,
        email: (j['email'] ?? '') as String,
        roles: ((j['roles'] ?? []) as List).map((e) => e as String).toList(),
        accessToken: j['accessToken'] as String,
        refreshToken: j['refreshToken'] as String,
      );
}

// ---------------------------------------------------------------------
class BloodRequestModel {
  final String id;
  final String hospitalName;
  final String bloodGroupText;

  /// Ma che pham (muc 6.4) - xem BloodComponents.
  final String component;
  final String componentText;

  final int unitsNeeded;
  final int unitsFulfilled;
  final DateTime deadline;
  final String priority;
  final String status;
  final int escalationLevel;
  final int totalCallsSent;
  final int totalAccepted;
  final int minutesRemaining;

  const BloodRequestModel({
    required this.id,
    required this.hospitalName,
    required this.bloodGroupText,
    this.component = BloodComponents.wholeBlood,
    this.componentText = '',
    required this.unitsNeeded,
    required this.unitsFulfilled,
    required this.deadline,
    required this.priority,
    required this.status,
    required this.escalationLevel,
    required this.totalCallsSent,
    required this.totalAccepted,
    required this.minutesRemaining,
  });

  int get unitsRemaining => unitsNeeded - unitsFulfilled;

  bool get isWholeBlood => component == BloodComponents.wholeBlood;

  /// Nhan che pham: uu tien chu cua may chu.
  String get componentLabel =>
      componentText.isNotEmpty ? componentText : BloodComponents.label(component);
  double get progress => unitsNeeded == 0 ? 0 : unitsFulfilled / unitsNeeded;

  factory BloodRequestModel.fromJson(Map<String, dynamic> j) => BloodRequestModel(
        id: j['id'] as String,
        hospitalName: (j['hospitalName'] ?? '') as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        component: BloodComponents.parse(j['component']),
        componentText: (j['componentText'] ?? '') as String,
        unitsNeeded: (j['unitsNeeded'] ?? 0) as int,
        unitsFulfilled: (j['unitsFulfilled'] ?? 0) as int,
        deadline: DateTime.parse(j['deadline'] as String),
        priority: (j['priority'] ?? 'Normal') as String,
        status: (j['status'] ?? 'Open') as String,
        escalationLevel: (j['escalationLevel'] ?? 0) as int,
        totalCallsSent: (j['totalCallsSent'] ?? 0) as int,
        totalAccepted: (j['totalAccepted'] ?? 0) as int,
        minutesRemaining: (j['minutesRemaining'] ?? 0) as int,
      );
}

// ---------------------------------------------------------------------
class SelectedDonor {
  final String donorId;
  final String callId;
  final String displayName;
  final String bloodGroupText;

  /// Nhom mau da duoc benh vien xet nghiem xac minh (tinh nang B).
  final bool bloodGroupVerified;
  final double distanceKm;
  final int travelTimeMinutes;
  final double predictedProbability;
  final double cost;
  final double latitude;
  final double longitude;
  final String reason;

  const SelectedDonor({
    required this.donorId,
    required this.callId,
    required this.displayName,
    required this.bloodGroupText,
    this.bloodGroupVerified = false,
    required this.distanceKm,
    required this.travelTimeMinutes,
    required this.predictedProbability,
    required this.cost,
    required this.latitude,
    required this.longitude,
    required this.reason,
  });

  factory SelectedDonor.fromJson(Map<String, dynamic> j) => SelectedDonor(
        donorId: j['donorId'] as String,
        callId: j['callId'] as String,
        displayName: (j['displayName'] ?? '') as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
        bloodGroupVerified: (j['bloodGroupVerified'] ?? false) as bool,
        distanceKm: (j['distanceKm'] as num?)?.toDouble() ?? 0,
        travelTimeMinutes: (j['travelTimeMinutes'] ?? 0) as int,
        predictedProbability: (j['predictedProbability'] as num?)?.toDouble() ?? 0,
        cost: (j['cost'] as num?)?.toDouble() ?? 0,
        latitude: (j['latitude'] as num?)?.toDouble() ?? 0,
        longitude: (j['longitude'] as num?)?.toDouble() ?? 0,
        reason: (j['reason'] ?? '') as String,
      );
}

class ExclusionItem {
  final String reason;
  final String reasonText;
  final int count;

  const ExclusionItem({
    required this.reason,
    required this.reasonText,
    required this.count,
  });

  factory ExclusionItem.fromJson(Map<String, dynamic> j) => ExclusionItem(
        reason: (j['reason'] ?? '') as String,
        reasonText: (j['reasonText'] ?? '') as String,
        count: (j['count'] ?? 0) as int,
      );
}

class InventoryHint {
  final String hospitalName;
  final int unitsAvailable;
  final double distanceKm;

  const InventoryHint({
    required this.hospitalName,
    required this.unitsAvailable,
    required this.distanceKm,
  });

  factory InventoryHint.fromJson(Map<String, dynamic> j) => InventoryHint(
        hospitalName: (j['hospitalName'] ?? '') as String,
        unitsAvailable: (j['unitsAvailable'] ?? 0) as int,
        distanceKm: (j['distanceKm'] as num?)?.toDouble() ?? 0,
      );
}

// ---------------------------------------------------------------------
class DispatchResult {
  final bool servedFromInventory;
  final bool isFeasible;
  final int escalationLevel;
  final String escalationText;

  final double hospitalLatitude;
  final double hospitalLongitude;
  final double searchRadiusMeters;

  final String solverStatus;
  final int solverDurationMs;
  final int candidatePoolSize;
  final int eligibleCount;
  final int selectedCount;

  final double expectedUnits;
  final double requiredExpectedUnits;
  final double totalCost;

  final List<SelectedDonor> selected;
  final List<ExclusionItem> exclusionBreakdown;
  final List<InventoryHint> inventoryHints;
  final String? message;

  /// Muc 6.6: 'StraightLine' | 'Road' | 'Mixed' - thoi gian di chuyen cua
  /// nhung nguoi duoc chon lay tu dau.
  final String travelTimeSource;

  /// He so gio cao diem da nhan vao thoi gian di chuyen (1 = khong).
  final double rushHourFactor;

  const DispatchResult({
    required this.servedFromInventory,
    required this.isFeasible,
    required this.escalationLevel,
    required this.escalationText,
    required this.hospitalLatitude,
    required this.hospitalLongitude,
    required this.searchRadiusMeters,
    required this.solverStatus,
    required this.solverDurationMs,
    required this.candidatePoolSize,
    required this.eligibleCount,
    required this.selectedCount,
    required this.expectedUnits,
    required this.requiredExpectedUnits,
    required this.totalCost,
    required this.selected,
    required this.exclusionBreakdown,
    required this.inventoryHints,
    required this.message,
    this.travelTimeSource = TravelTimeSource.straightLine,
    this.rushHourFactor = 1,
  });

  factory DispatchResult.fromJson(Map<String, dynamic> j) => DispatchResult(
        servedFromInventory: (j['servedFromInventory'] ?? false) as bool,
        isFeasible: (j['isFeasible'] ?? false) as bool,
        escalationLevel: (j['escalationLevel'] ?? 0) as int,
        escalationText: (j['escalationText'] ?? '') as String,
        hospitalLatitude: (j['hospitalLatitude'] as num?)?.toDouble() ?? 0,
        hospitalLongitude: (j['hospitalLongitude'] as num?)?.toDouble() ?? 0,
        searchRadiusMeters:
            (j['searchRadiusMeters'] as num?)?.toDouble() ?? 0,
        solverStatus: (j['solverStatus'] ?? '') as String,
        solverDurationMs: (j['solverDurationMs'] ?? 0) as int,
        candidatePoolSize: (j['candidatePoolSize'] ?? 0) as int,
        eligibleCount: (j['eligibleCount'] ?? 0) as int,
        selectedCount: (j['selectedCount'] ?? 0) as int,
        expectedUnits: (j['expectedUnits'] as num?)?.toDouble() ?? 0,
        requiredExpectedUnits: (j['requiredExpectedUnits'] as num?)?.toDouble() ?? 0,
        totalCost: (j['totalCost'] as num?)?.toDouble() ?? 0,
        selected: ((j['selected'] ?? []) as List)
            .map((e) => SelectedDonor.fromJson(e as Map<String, dynamic>))
            .toList(),
        exclusionBreakdown: ((j['exclusionBreakdown'] ?? []) as List)
            .map((e) => ExclusionItem.fromJson(e as Map<String, dynamic>))
            .toList(),
        inventoryHints: ((j['inventoryHints'] ?? []) as List)
            .map((e) => InventoryHint.fromJson(e as Map<String, dynamic>))
            .toList(),
        message: j['message'] as String?,
        travelTimeSource:
            (j['travelTimeSource'] ?? TravelTimeSource.straightLine) as String,
        rushHourFactor: (j['rushHourFactor'] as num?)?.toDouble() ?? 1,
      );
}

/// Gia tri cua DispatchResult.travelTimeSource (trung chuoi may chu).
class TravelTimeSource {
  TravelTimeSource._();

  static const String straightLine = 'StraightLine';
  static const String road = 'Road';
  static const String mixed = 'Mixed';
}

/// Mot dong cho dieu phoi vien biet so phut di chuyen tin duoc toi dau.
String travelSourceLabel(DispatchResult r) {
  final String base = switch (r.travelTimeSource) {
    TravelTimeSource.road => 'Thời gian di chuyển tính theo đường thật (bản đồ OSRM).',
    TravelTimeSource.mixed =>
      'Thời gian di chuyển theo đường thật; vài người ước tính theo đường chim bay.',
    _ => 'Thời gian di chuyển ước tính theo đường chim bay.',
  };
  if (r.rushHourFactor <= 1) return base;
  final String f = r.rushHourFactor == r.rushHourFactor.roundToDouble()
      ? r.rushHourFactor.toStringAsFixed(0)
      : r.rushHourFactor.toStringAsFixed(1).replaceAll('.', ',');
  return '$base Đã tính giờ cao điểm (×$f).';
}