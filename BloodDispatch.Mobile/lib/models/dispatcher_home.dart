import 'inventory.dart';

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

  const DispatcherHome({
    required this.hospitalId,
    required this.hospitalName,
    required this.stats,
    required this.actionItems,
    required this.inventory,
    required this.lowStockUnits,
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
    required this.priority,
    required this.unitsRemaining,
    required this.deadline,
    required this.minutesRemaining,
    required this.deadlineSoon,
    required this.notDispatched,
    required this.awaitingConfirmation,
    this.recentCancellations = 0,
  });

  factory ActionItem.fromJson(Map<String, dynamic> j) => ActionItem(
        requestId: j['requestId'] as String,
        bloodGroupText: (j['bloodGroupText'] ?? '') as String,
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
  final String requestBloodGroupText;
  final int unitsRemaining;

  const ArrivalLookup({
    required this.requestId,
    required this.callId,
    required this.donorName,
    required this.donorBloodGroupText,
    required this.requestBloodGroupText,
    required this.unitsRemaining,
  });

  factory ArrivalLookup.fromJson(Map<String, dynamic> j) => ArrivalLookup(
        requestId: j['requestId'] as String,
        callId: j['callId'] as String,
        donorName: (j['donorName'] ?? '') as String,
        donorBloodGroupText: (j['donorBloodGroupText'] ?? '') as String,
        requestBloodGroupText: (j['requestBloodGroupText'] ?? '') as String,
        unitsRemaining: (j['unitsRemaining'] ?? 0) as int,
      );
}