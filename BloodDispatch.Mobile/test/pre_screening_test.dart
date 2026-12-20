// =====================================================================
// Muc 6.9 - phieu khai truoc va bao gio den (phia nguoi hien).
//
// Chay rieng tep nay:  flutter test test/pre_screening_test.dart
// Du lieu may chu duoc thay bang provider gia, khong can mang hay backend.
// =====================================================================

import 'package:blooddispatch_app/core/widgets.dart';
import 'package:blooddispatch_app/models/donor.dart';
import 'package:blooddispatch_app/models/pre_screening.dart';
import 'package:blooddispatch_app/providers/donor_provider.dart';
import 'package:blooddispatch_app/screens/donor_calls_tab.dart';
import 'package:blooddispatch_app/screens/pre_screening_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

// ---------------------------------------------------------------------
// Bo cau hoi gia - cung hinh dang voi may chu that.
// ---------------------------------------------------------------------
const PreScreeningQuestion _feel = PreScreeningQuestion(
  id: 'feel-now',
  text: 'Lúc này bạn cảm thấy sức khỏe của mình thế nào?',
  kind: PreScreeningKind.single,
  options: [
    PreScreeningOption(code: 'good', text: 'Khỏe, như mọi ngày'),
    PreScreeningOption(code: 'unwell', text: 'Không khỏe'),
  ],
);

const PreScreeningQuestion _symptoms = PreScreeningQuestion(
  id: 'symptoms',
  text: 'Gần đây bạn có biểu hiện nào dưới đây không?',
  kind: PreScreeningKind.multiple,
  options: [
    PreScreeningOption(code: 'fever', text: 'Sốt kéo dài'),
    PreScreeningOption(code: 'lymph', text: 'Hạch to'),
    PreScreeningOption(
        code: 'none', text: 'Không có biểu hiện nào ở trên', exclusive: true),
  ],
);

const PreScreeningFormDef _form = PreScreeningFormDef(
  version: 'pl2-v1',
  questions: [_feel, _symptoms],
  consentText: 'Tôi xác nhận các câu trả lời trên là trung thực.',
  officialCommitments: ['Tình nguyện hiến máu'],
  source: 'Thông tư 26/2013/TT-BYT',
);

class _FakeRepo extends DonorRepository {
  final List<(String, Map<String, List<String>>, bool)> submitted = [];
  final List<(String, int)> etas = [];
  MyPreScreening? previous;
  bool flagResult = false;
  bool afterDeadline = false;

  @override
  Future<MyPreScreening?> fetchMyPreScreening(String callId) async => previous;

  @override
  Future<PreScreeningResult> submitPreScreening(
    String callId,
    Map<String, List<String>> answers, {
    required bool consent,
  }) async {
    submitted.add((callId, answers, consent));
    return PreScreeningResult(
      flagged: flagResult,
      message: flagResult ? 'Có thể không đạt khám.' : 'Đã gửi phiếu.',
      submittedAt: DateTime.now(),
    );
  }

  @override
  Future<EtaResult> setEta(String callId, int minutes) async {
    etas.add((callId, minutes));
    return EtaResult(
      etaAt: DateTime.now().add(Duration(minutes: minutes)),
      afterDeadline: afterDeadline,
    );
  }

  @override
  Future<void> cancelCall(String callId, String reasonCode) async {}
}

PendingCall _call({DateTime? etaAt, DateTime? preAt}) => PendingCall(
      id: 'call-1',
      requestId: 'req-1',
      hospitalName: 'Bệnh viện Chợ Rẫy',
      hospitalAddress: '201B Nguyễn Chí Thanh',
      hospitalPhone: null,
      bloodGroupText: 'O+',
      priority: 'Urgent',
      deadline: DateTime.now().add(const Duration(hours: 2)),
      unitsStillNeeded: 1,
      distanceKm: 3.2,
      travelTimeMinutes: 12,
      sentAt: DateTime.now().subtract(const Duration(minutes: 10)),
      expiresAt: DateTime.now().add(const Duration(minutes: 35)),
      etaAt: etaAt,
      preScreeningSubmittedAt: preAt,
    );

const DonorProfile _me = DonorProfile(
  donorId: 'donor-1',
  fullName: 'Nguyễn Văn A',
  bloodGroupText: 'O+',
  age: 30,
  weightKg: 60,
  addressText: 'Quận 5',
  isAvailable: true,
  healthEligible: true,
  lastDonationDate: null,
  totalDonations: 2,
  nextEligibleDate: null,
  eligibleNow: true,
  callsReceivedLast30Days: 1,
  latitude: 10.76,
  longitude: 106.67,
);

/// Bo provider gia dung chung. Khong ghi kieu Override (doi cho giua cac
/// ban Riverpod) - dung thang ProviderScope.
Widget _scope(_FakeRepo repo, List<PendingCall> active, Widget child) =>
    ProviderScope(
      overrides: [
        donorRepositoryProvider.overrideWithValue(repo),
        preScreeningFormProvider.overrideWith((ref) async => _form),
        donorProfileProvider.overrideWith((ref) async => _me),
        pendingCallsProvider
            .overrideWith((ref) async => const <PendingCall>[]),
        activeCallsProvider.overrideWith((ref) async => active),
        cancelReasonsProvider.overrideWith((ref) async => const <CancelReason>[
              CancelReason(code: 'Unwell', text: 'Cảm thấy không khỏe'),
            ]),
        callHistoryProvider
            .overrideWith((ref) async => const <CallHistoryEntry>[]),
      ],
      child: child,
    );

Widget _screen(_FakeRepo repo, PendingCall call) =>
    _scope(repo, [call], MaterialApp(home: PreScreeningScreen(call: call)));

Widget _tab(_FakeRepo repo, PendingCall call) => _scope(
    repo, [call], const MaterialApp(home: Scaffold(body: DonorCallsTab())));

/// Nut gui o thanh duoi dang bat hay khong. Man hinh phieu chi co mot
/// AppButton (nut gui).
bool _submitEnabled(WidgetTester tester) =>
    tester.widget<AppButton>(find.byType(AppButton)).onPressed != null;

/// Danh sach dung ListView (chi dung phan tu gan man hinh): cuon toi khi
/// phan tu duoc dung roi moi bam.
Future<void> _tapVisible(WidgetTester tester, Finder f) async {
  if (f.evaluate().isEmpty) {
    await tester.scrollUntilVisible(f, 150,
        scrollable: find.byType(Scrollable).first);
  }
  await tester.ensureVisible(f);
  await tester.pumpAndSettle();
  await tester.tap(f);
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  // -------------------------------------------------------------------
  // Logic chon / bo chon
  // -------------------------------------------------------------------
  group('PreScreeningAnswers', () {
    test('Câu chọn một: chọn mới thay chọn cũ', () {
      final PreScreeningAnswers a = PreScreeningAnswers()
        ..tap(_feel, _feel.options[0])
        ..tap(_feel, _feel.options[1]);
      expect(a.of('feel-now'), {'unwell'});
    });

    test('Câu chọn nhiều: bật / tắt từng ý', () {
      final PreScreeningAnswers a = PreScreeningAnswers()
        ..tap(_symptoms, _symptoms.options[0])
        ..tap(_symptoms, _symptoms.options[1]);
      expect(a.of('symptoms'), {'fever', 'lymph'});
      a.tap(_symptoms, _symptoms.options[0]);
      expect(a.of('symptoms'), {'lymph'});
    });

    test('"Không có" bỏ hết ý khác và ngược lại', () {
      final PreScreeningAnswers a = PreScreeningAnswers()
        ..tap(_symptoms, _symptoms.options[0])
        ..tap(_symptoms, _symptoms.options[2]);
      expect(a.of('symptoms'), {'none'});
      a.tap(_symptoms, _symptoms.options[1]);
      expect(a.of('symptoms'), {'lymph'});
    });

    test('Chỉ đủ khi mọi câu có ít nhất một ý hợp lệ', () {
      final PreScreeningAnswers a = PreScreeningAnswers();
      expect(a.isComplete(_form.questions), isFalse);
      a.tap(_feel, _feel.options[0]);
      expect(a.isComplete(_form.questions), isFalse);
      a.tap(_symptoms, _symptoms.options[2]);
      expect(a.isComplete(_form.questions), isTrue);
      // Bỏ ý duy nhất -> lại thiếu
      a.tap(_symptoms, _symptoms.options[2]);
      expect(a.isComplete(_form.questions), isFalse);
    });

    test('Phiếu cũ có mã lạ không tính là đã trả lời và không gửi lên', () {
      final PreScreeningAnswers a = PreScreeningAnswers({
        'feel-now': ['good'],
        'symptoms': ['old-code'],
        'old-question': ['x'],
      });
      expect(a.isComplete(_form.questions), isFalse);
      expect(a.toJson(_form.questions), {
        'feel-now': ['good'],
        'symptoms': <String>[],
      });
    });
  });

  // -------------------------------------------------------------------
  // Man hinh phieu
  // -------------------------------------------------------------------
  testWidgets('Ô xác nhận không tích sẵn; đủ câu và tích mới gửi được',
      (WidgetTester tester) async {
    final _FakeRepo repo = _FakeRepo();
    await tester.pumpWidget(_screen(repo, _call()));
    await tester.pumpAndSettle();

    expect(find.text('Chỉ điền khi bạn không lái xe'), findsOneWidget);
    expect(find.text('Trả lời hết các câu để gửi'), findsOneWidget);
    expect(_submitEnabled(tester), isFalse);

    await _tapVisible(tester, find.text('Khỏe, như mọi ngày'));
    await _tapVisible(tester, find.text('Không có biểu hiện nào ở trên'));

    // Đủ câu nhưng chưa tích xác nhận: vẫn chưa gửi được
    expect(find.text('Tích ô xác nhận để gửi'), findsOneWidget);
    expect(_submitEnabled(tester), isFalse);

    await _tapVisible(tester, find.text(_form.consentText));
    expect(find.text('Gửi phiếu'), findsOneWidget);
    expect(_submitEnabled(tester), isTrue);

    await tester.tap(find.text('Gửi phiếu'));
    await tester.pumpAndSettle();

    expect(repo.submitted, hasLength(1));
    final (String id, Map<String, List<String>> answers, bool consent) =
        repo.submitted.single;
    expect(id, 'call-1');
    expect(consent, isTrue);
    expect(answers, {
      'feel-now': ['good'],
      'symptoms': ['none'],
    });
  });

  testWidgets('Sửa phiếu: điền sẵn câu trả lời cũ nhưng phải tích lại xác nhận',
      (WidgetTester tester) async {
    final _FakeRepo repo = _FakeRepo()
      ..previous = MyPreScreening(
        formVersion: 'pl2-v1',
        answers: const {
          'feel-now': ['unwell'],
          'symptoms': ['fever'],
        },
        submittedAt: DateTime.now(),
      );
    await tester.pumpWidget(_screen(repo, _call(preAt: DateTime.now())));
    await tester.pumpAndSettle();

    expect(find.text('Tích ô xác nhận để gửi'), findsOneWidget);
    await _tapVisible(tester, find.text(_form.consentText));
    expect(find.text('Gửi lại phiếu'), findsOneWidget);

    await tester.tap(find.text('Gửi lại phiếu'));
    await tester.pumpAndSettle();

    expect(repo.submitted.single.$2, {
      'feel-now': ['unwell'],
      'symptoms': ['fever'],
    });
  });

  // -------------------------------------------------------------------
  // The "dang den"
  // -------------------------------------------------------------------
  testWidgets('Bấm mốc phút thì báo đúng số phút cho đúng lời gọi',
      (WidgetTester tester) async {
    final _FakeRepo repo = _FakeRepo();
    await tester.pumpWidget(_tab(repo, _call()));
    await tester.pumpAndSettle();

    expect(find.text('Bệnh viện đang ước tính theo quãng đường.'),
        findsOneWidget);
    await _tapVisible(tester, find.text('30 phút'));

    expect(repo.etas, [('call-1', 30)]);
    expect(find.textContaining('Đã báo bệnh viện: bạn đến khoảng'),
        findsOneWidget);
  });

  testWidgets('Báo giờ trễ hạn chót thì nói rõ bệnh viện đã được báo',
      (WidgetTester tester) async {
    final _FakeRepo repo = _FakeRepo()..afterDeadline = true;
    await tester.pumpWidget(_tab(repo, _call()));
    await tester.pumpAndSettle();

    await _tapVisible(tester, find.text('60 phút'));
    expect(find.textContaining('trễ hơn hạn chót'), findsOneWidget);
  });

  testWidgets('Đã báo giờ thì hiện giờ đã báo', (WidgetTester tester) async {
    await tester.pumpWidget(_tab(
        _FakeRepo(), _call(etaAt: DateTime.now().add(const Duration(minutes: 20)))));
    await tester.pumpAndSettle();
    expect(find.textContaining('Bạn đã báo đến khoảng'), findsOneWidget);
  });

  testWidgets('Chưa khai thì có nút khai phiếu', (WidgetTester tester) async {
    await tester.pumpWidget(_tab(_FakeRepo(), _call()));
    await tester.pumpAndSettle();
    expect(find.text('Khai trước phiếu sức khỏe (1 phút)'), findsOneWidget);
    expect(find.text('Đã khai phiếu sức khỏe'), findsNothing);
  });

  testWidgets('Đã khai thì hiện đã khai và nút Sửa phiếu',
      (WidgetTester tester) async {
    await tester.pumpWidget(_tab(_FakeRepo(), _call(preAt: DateTime.now())));
    await tester.pumpAndSettle();
    expect(find.text('Đã khai phiếu sức khỏe'), findsOneWidget);
    expect(find.text('Sửa phiếu'), findsOneWidget);
    expect(find.text('Khai trước phiếu sức khỏe (1 phút)'), findsNothing);
  });

  testWidgets('Phiếu cần lưu ý thì gợi ý báo hủy, chọn "Tôi vẫn đến" thì không hủy',
      (WidgetTester tester) async {
    final _FakeRepo repo = _FakeRepo()..flagResult = true;
    await tester.pumpWidget(_tab(repo, _call()));
    await tester.pumpAndSettle();

    await _tapVisible(tester, find.text('Khai trước phiếu sức khỏe (1 phút)'));
    await _tapVisible(tester, find.text('Không khỏe'));
    await _tapVisible(tester, find.text('Sốt kéo dài'));
    await _tapVisible(tester, find.text(_form.consentText));
    await tester.tap(find.text('Gửi phiếu'));
    await tester.pumpAndSettle();

    expect(find.text('Bạn có thể chưa hiến được hôm nay'), findsOneWidget);
    await tester.tap(find.text('Tôi vẫn đến'));
    await tester.pumpAndSettle();

    expect(find.text('Bạn có thể chưa hiến được hôm nay'), findsNothing);
    expect(find.text('Báo không đến được?'), findsNothing);
  });

  testWidgets('Phiếu cần lưu ý, chọn báo không đến thì mở bảng chọn lý do',
      (WidgetTester tester) async {
    final _FakeRepo repo = _FakeRepo()..flagResult = true;
    await tester.pumpWidget(_tab(repo, _call()));
    await tester.pumpAndSettle();

    await _tapVisible(tester, find.text('Khai trước phiếu sức khỏe (1 phút)'));
    await _tapVisible(tester, find.text('Không khỏe'));
    await _tapVisible(tester, find.text('Không có biểu hiện nào ở trên'));
    await _tapVisible(tester, find.text(_form.consentText));
    await tester.tap(find.text('Gửi phiếu'));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Báo không đến được'));
    await tester.pumpAndSettle();
    expect(find.text('Báo không đến được?'), findsOneWidget);
  });

  // -------------------------------------------------------------------
  // Doc JSON
  // -------------------------------------------------------------------
  test('Đọc bộ câu hỏi, phiếu cũ và lời gọi đang đến từ JSON', () {
    final PreScreeningFormDef f = PreScreeningFormDef.fromJson({
      'version': 'pl2-v1',
      'questions': [
        {
          'id': 'symptoms',
          'text': 'q',
          'kind': 'Multiple',
          'options': [
            {'code': 'none', 'text': 'Không', 'exclusive': true},
          ],
        },
        {'id': 'feel-now', 'text': 'q2', 'kind': 'Single', 'options': []},
        {'id': 'odd', 'text': 'q3', 'kind': 'Weird', 'options': []},
      ],
      'consentText': 'c',
      'officialCommitments': ['a', 'b'],
      'source': 's',
    });
    expect(f.questions[0].kind, PreScreeningKind.multiple);
    expect(f.questions[0].options.single.exclusive, isTrue);
    expect(f.questions[1].kind, PreScreeningKind.single);
    expect(f.questions[2].kind, PreScreeningKind.single);
    expect(f.officialCommitments, ['a', 'b']);

    final MyPreScreening m = MyPreScreening.fromJson({
      'formVersion': 'pl2-v1',
      'answers': {
        'feel-now': ['tired'],
      },
      'submittedAt': '2026-12-19T09:00:00+07:00',
    });
    expect(m.answers['feel-now'], ['tired']);

    final PendingCall c = PendingCall.fromJson({
      'id': 'c1',
      'requestId': 'r1',
      'hospitalName': 'H',
      'hospitalAddress': 'A',
      'bloodGroup': 'O',
      'rhFactor': 'Positive',
      'priority': 'Urgent',
      'deadline': '2026-12-19T12:00:00+07:00',
      'unitsStillNeeded': 1,
      'distanceKm': 2.5,
      'travelTimeMinutes': 9,
      'sentAt': '2026-12-19T09:00:00+07:00',
      'expiresAt': '2026-12-19T09:45:00+07:00',
      'etaAt': '2026-12-19T09:30:00+07:00',
      'preScreeningSubmittedAt': '2026-12-19T09:10:00+07:00',
    });
    expect(c.etaAt, DateTime.parse('2026-12-19T09:30:00+07:00'));
    expect(c.hasPreScreening, isTrue);

    // Danh sach cho tra loi khong co hai truong nay: van doc duoc
    final PendingCall p = PendingCall.fromJson({
      'id': 'c2',
      'requestId': 'r1',
      'deadline': '2026-12-19T12:00:00+07:00',
      'sentAt': '2026-12-19T09:00:00+07:00',
      'expiresAt': '2026-12-19T09:45:00+07:00',
    });
    expect(p.etaAt, isNull);
    expect(p.hasPreScreening, isFalse);
  });
}
