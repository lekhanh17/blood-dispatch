// =====================================================================
// Du lieu man "Hieu qua AI" - GET /dispatcher/ai-performance
// =====================================================================

double? _d(Object? v) => (v as num?)?.toDouble();

class AiPerformance {
  final String hospitalName;
  final int days;
  final int minReliableCalls;
  final List<EstimatorPerformance> estimators;

  const AiPerformance({
    required this.hospitalName,
    required this.days,
    required this.minReliableCalls,
    required this.estimators,
  });

  factory AiPerformance.fromJson(Map<String, dynamic> j) => AiPerformance(
        hospitalName: (j['hospitalName'] ?? '') as String,
        days: (j['days'] ?? 90) as int,
        minReliableCalls: (j['minReliableCalls'] ?? 30) as int,
        estimators: ((j['estimators'] ?? []) as List)
            .map((e) =>
                EstimatorPerformance.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class EstimatorPerformance {
  /// "FastTree" hoac "Cong thuc tay"
  final String estimator;
  final int callCount;
  final int acceptedCount;
  final double meanPredicted;
  final double actualRate;
  final double? ratio;
  final double brier;
  final double ece;
  final double? auc;
  final double? arrivalRate;
  final List<CalibrationBin> bins;

  const EstimatorPerformance({
    required this.estimator,
    required this.callCount,
    required this.acceptedCount,
    required this.meanPredicted,
    required this.actualRate,
    required this.ratio,
    required this.brier,
    required this.ece,
    required this.auc,
    required this.arrivalRate,
    required this.bins,
  });

  bool get isMachineLearning => estimator != 'Cong thuc tay';

  String get displayName => isMachineLearning
      ? 'Mô hình học máy ($estimator)'
      : 'Công thức tay (trước khi dùng AI)';

  factory EstimatorPerformance.fromJson(Map<String, dynamic> j) =>
      EstimatorPerformance(
        estimator: (j['estimator'] ?? '') as String,
        callCount: (j['callCount'] ?? 0) as int,
        acceptedCount: (j['acceptedCount'] ?? 0) as int,
        meanPredicted: _d(j['meanPredicted']) ?? 0,
        actualRate: _d(j['actualRate']) ?? 0,
        ratio: _d(j['ratio']),
        brier: _d(j['brier']) ?? 0,
        ece: _d(j['ece']) ?? 0,
        auc: _d(j['auc']),
        arrivalRate: _d(j['arrivalRate']),
        bins: ((j['bins'] ?? []) as List)
            .map((e) => CalibrationBin.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class CalibrationBin {
  final String label;
  final int count;
  final double? meanPredicted;
  final double? actualRate;

  const CalibrationBin({
    required this.label,
    required this.count,
    required this.meanPredicted,
    required this.actualRate,
  });

  factory CalibrationBin.fromJson(Map<String, dynamic> j) => CalibrationBin(
        label: (j['label'] ?? '') as String,
        count: (j['count'] ?? 0) as int,
        meanPredicted: _d(j['meanPredicted']),
        actualRate: _d(j['actualRate']),
      );
}