// =====================================================================
// Cau hoi tu khai suc khoe truoc khi nhan loi - GET /calls/health-questions
// Danh sach va thoi gian tam hoan do MAY CHU quyet dinh (Thong tu
// 26/2013/TT-BYT, Dieu 4 va Dieu 5). Ung dung chi hien thi.
// =====================================================================

class HealthQuestion {
  final String id;
  final String text;

  /// So ngay tam hoan neu tra loi "Co". Null = khong xac dinh duoc.
  final int? deferralDays;

  final String legalReference;

  const HealthQuestion({
    required this.id,
    required this.text,
    required this.deferralDays,
    required this.legalReference,
  });

  factory HealthQuestion.fromJson(Map<String, dynamic> j) => HealthQuestion(
        id: j['id'] as String,
        text: (j['text'] ?? '') as String,
        deferralDays: j['deferralDays'] as int?,
        legalReference: (j['legalReference'] ?? '') as String,
      );
}