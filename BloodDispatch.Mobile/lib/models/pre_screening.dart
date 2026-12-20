// =====================================================================
// PHIEU KHAI TRUOC VA GIO DEN (muc 6.9)
//
// Bo cau hoi do MAY CHU quyet dinh (GET /calls/prescreening-form): ung
// dung chi ve theo kieu cau hoi, khong biet cau nao la "can luu y". Nho
// vay sua noi dung phieu khong phai phat hanh lai ung dung, va nguoi hien
// khong chon theo dap an "an toan".
// =====================================================================

/// Kieu cau hoi: chon mot, hoac chon nhieu (co lua chon "khong co").
enum PreScreeningKind { single, multiple }

class PreScreeningOption {
  final String code;
  final String text;

  /// Lua chon "khong co gi": chon no thi bo cac lua chon khac va nguoc lai.
  final bool exclusive;

  const PreScreeningOption({
    required this.code,
    required this.text,
    this.exclusive = false,
  });

  factory PreScreeningOption.fromJson(Map<String, dynamic> j) =>
      PreScreeningOption(
        code: (j['code'] ?? '') as String,
        text: (j['text'] ?? '') as String,
        exclusive: (j['exclusive'] ?? false) as bool,
      );
}

class PreScreeningQuestion {
  final String id;
  final String text;
  final PreScreeningKind kind;
  final List<PreScreeningOption> options;

  const PreScreeningQuestion({
    required this.id,
    required this.text,
    required this.kind,
    required this.options,
  });

  factory PreScreeningQuestion.fromJson(Map<String, dynamic> j) =>
      PreScreeningQuestion(
        id: (j['id'] ?? '') as String,
        text: (j['text'] ?? '') as String,
        // Kieu la thi coi nhu chon mot: an toan hon la cho chon bua.
        kind: j['kind'] == 'Multiple'
            ? PreScreeningKind.multiple
            : PreScreeningKind.single,
        options: ((j['options'] ?? const <dynamic>[]) as List)
            .map((e) => PreScreeningOption.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}

class PreScreeningFormDef {
  final String version;
  final List<PreScreeningQuestion> questions;
  final String consentText;
  final List<String> officialCommitments;
  final String source;

  const PreScreeningFormDef({
    required this.version,
    required this.questions,
    required this.consentText,
    required this.officialCommitments,
    required this.source,
  });

  factory PreScreeningFormDef.fromJson(Map<String, dynamic> j) =>
      PreScreeningFormDef(
        version: (j['version'] ?? '') as String,
        questions: ((j['questions'] ?? const <dynamic>[]) as List)
            .map((e) =>
                PreScreeningQuestion.fromJson(e as Map<String, dynamic>))
            .toList(),
        consentText: (j['consentText'] ?? '') as String,
        officialCommitments:
            ((j['officialCommitments'] ?? const <dynamic>[]) as List)
                .map((e) => e as String)
                .toList(),
        source: (j['source'] ?? '') as String,
      );
}

/// Ket qua gui phieu.
class PreScreeningResult {
  final bool flagged;
  final String message;
  final DateTime submittedAt;

  const PreScreeningResult({
    required this.flagged,
    required this.message,
    required this.submittedAt,
  });

  factory PreScreeningResult.fromJson(Map<String, dynamic> j) =>
      PreScreeningResult(
        flagged: (j['flagged'] ?? false) as bool,
        message: (j['message'] ?? '') as String,
        submittedAt: DateTime.parse(j['submittedAt'] as String),
      );
}

/// Doc ma cau tra loi dang {"cau": ["ma", ...]} tu JSON.
Map<String, List<String>> parseAnswers(Object? raw) {
  if (raw is! Map) return <String, List<String>>{};
  return raw.map((dynamic k, dynamic v) => MapEntry(
        k as String,
        (v is List) ? v.map((dynamic e) => e as String).toList() : <String>[],
      ));
}

/// Phieu da khai cua chinh minh - de mo lai sua.
class MyPreScreening {
  final String formVersion;
  final Map<String, List<String>> answers;
  final DateTime submittedAt;

  const MyPreScreening({
    required this.formVersion,
    required this.answers,
    required this.submittedAt,
  });

  factory MyPreScreening.fromJson(Map<String, dynamic> j) => MyPreScreening(
        formVersion: (j['formVersion'] ?? '') as String,
        answers: parseAnswers(j['answers']),
        submittedAt: DateTime.parse(j['submittedAt'] as String),
      );
}

/// Ket qua bao gio den.
class EtaResult {
  final DateTime etaAt;
  final bool afterDeadline;

  const EtaResult({required this.etaAt, required this.afterDeadline});

  factory EtaResult.fromJson(Map<String, dynamic> j) => EtaResult(
        etaAt: DateTime.parse(j['etaAt'] as String),
        afterDeadline: (j['afterDeadline'] ?? false) as bool,
      );
}

// ---------------------------------------------------------------------
// Phia nhan vien tiep nhan (man hinh quet QR)
// ---------------------------------------------------------------------

class PreScreeningLine {
  final String question;
  final String answer;
  final bool concerning;

  const PreScreeningLine({
    required this.question,
    required this.answer,
    required this.concerning,
  });

  factory PreScreeningLine.fromJson(Map<String, dynamic> j) => PreScreeningLine(
        question: (j['question'] ?? '') as String,
        answer: (j['answer'] ?? '') as String,
        concerning: (j['concerning'] ?? false) as bool,
      );
}

class PreScreeningStaffView {
  final DateTime submittedAt;
  final bool flagged;
  final List<PreScreeningLine> lines;

  const PreScreeningStaffView({
    required this.submittedAt,
    required this.flagged,
    required this.lines,
  });

  factory PreScreeningStaffView.fromJson(Map<String, dynamic> j) =>
      PreScreeningStaffView(
        submittedAt: DateTime.parse(j['submittedAt'] as String),
        flagged: (j['flagged'] ?? false) as bool,
        lines: ((j['lines'] ?? const <dynamic>[]) as List)
            .map((e) => PreScreeningLine.fromJson(e as Map<String, dynamic>))
            .toList(),
      );
}
