// =====================================================================
// Tinh nang B - nhom mau da xac minh.
//
// Chay rieng tep nay:  flutter test test/blood_group_verification_test.dart
// May chu duoc thay bang kho du lieu gia.
// =====================================================================

import 'package:blooddispatch_app/core/design_tokens.dart';
import 'package:blooddispatch_app/core/widgets.dart';
import 'package:blooddispatch_app/models/dispatcher_home.dart';
import 'package:blooddispatch_app/models/donor.dart';
import 'package:blooddispatch_app/models/models.dart';
import 'package:blooddispatch_app/models/round.dart';
import 'package:blooddispatch_app/providers/blood_test_provider.dart';
import 'package:blooddispatch_app/screens/arrival_check_in_screen.dart';
import 'package:blooddispatch_app/screens/blood_test_widgets.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

// ---------------------------------------------------------------------
class _FakeRepo extends BloodTestRepository {
  _FakeRepo({this.result, this.fail});

  final BloodTestResult? result;
  final Object? fail;
  final List<(String, String, String)> sent = [];

  @override
  Future<BloodTestResult> record(
      String donationId, String bloodGroup, String rhFactor) async {
    sent.add((donationId, bloodGroup, rhFactor));
    if (fail != null) throw fail!;
    return result ??
        BloodTestResult(
          donationId: donationId,
          declaredBloodGroupText: 'O+',
          testedBloodGroupText: bloodText(bloodGroup, rhFactor),
          matched: bloodText(bloodGroup, rhFactor) == 'O+',
          excludedFromRequest: false,
          requestReopened: false,
          requestStatus: 'Open',
        );
  }
}

const BloodTestResult _excludedReopened = BloodTestResult(
  donationId: 'don-1',
  declaredBloodGroupText: 'O+',
  testedBloodGroupText: 'A+',
  matched: false,
  excludedFromRequest: true,
  requestReopened: true,
  requestStatus: 'Open',
);

final BloodRequestModel _req = BloodRequestModel(
  id: 'req-1',
  hospitalName: 'Bệnh viện Chợ Rẫy',
  bloodGroupText: 'O+',
  unitsNeeded: 2,
  unitsFulfilled: 1,
  deadline: DateTime(2026, 12, 22, 14),
  priority: 'Urgent',
  status: 'Open',
  escalationLevel: 1,
  totalCallsSent: 3,
  totalAccepted: 1,
  minutesRemaining: 120,
);

CallItem _call({
  String id = 'c1',
  String status = 'Donated',
  String group = 'O+',
  bool verified = false,
  String? donationId = 'don-1',
  String? tested,
  bool excluded = false,
  DateTime? sentAt,
}) =>
    CallItem(
      id: id,
      donorId: 'd-$id',
      displayName: 'ND-${id.toUpperCase()}',
      bloodGroupText: group,
      bloodGroupVerified: verified,
      donationId: donationId,
      testedBloodGroupText: tested,
      excludedFromRequest: excluded,
      contactName: 'Người $id',
      status: status,
      sentAt: sentAt ?? DateTime(2026, 12, 22, 9),
      expiresAt: DateTime(2026, 12, 22, 9, 45),
      respondedAt: null,
      distanceKm: 1,
      travelTimeMinutes: 5,
      predictedProbability: 0.5,
      cost: 1,
      fatigueTerm: 0,
      rarityTerm: 0,
      distanceTerm: 0,
      availabilityTerm: 0,
      reason: null,
    );

Widget _host(Widget child, _FakeRepo repo) => ProviderScope(
      overrides: [bloodTestRepositoryProvider.overrideWithValue(repo)],
      child: MaterialApp(
        home: Scaffold(body: SingleChildScrollView(child: child)),
      ),
    );

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  // -------------------------------------------------------------------
  group('Chữ và dữ liệu', () {
    test('Tách nhóm máu dạng "AB-"', () {
      expect(parseBloodText('AB-'), ('AB', 'Negative'));
      expect(parseBloodText('O+'), ('O', 'Positive'));
      expect(parseBloodText(' a+ '), ('A', 'Positive'));
      expect(parseBloodText('B−'), ('B', 'Negative'));
      expect(parseBloodText('X+'), isNull);
      expect(parseBloodText('A'), isNull);
      expect(parseBloodText(''), isNull);
    });

    test('Thông báo sau khi ghi: khớp / khác / không dùng được', () {
      BloodTestResult r({
        bool matched = true,
        bool excluded = false,
        bool reopened = false,
        String status = 'Open',
      }) =>
          BloodTestResult(
            donationId: 'x',
            declaredBloodGroupText: 'O+',
            testedBloodGroupText: matched ? 'O+' : 'A+',
            matched: matched,
            excludedFromRequest: excluded,
            requestReopened: reopened,
            requestStatus: status,
          );

      expect(bloodTestOutcomeText(r()), 'Đã xác minh nhóm máu O+.');
      expect(bloodTestOutcomeText(r(matched: false)),
          contains('khác khai báo O+'));

      final String reopened = bloodTestOutcomeText(
          r(matched: false, excluded: true, reopened: true),
          requestGroupText: 'O+');
      expect(reopened, contains('không truyền được cho bệnh nhân nhóm O+'));
      expect(reopened, contains('Đã trừ 1 đơn vị'));
      expect(reopened, contains('mở lại'));

      final String failed = bloodTestOutcomeText(
          r(matched: false, excluded: true, status: 'Failed'));
      expect(failed, contains('quá hạn'));
      expect(failed, isNot(contains('mở lại')));

      expect(
          bloodTestOutcomeText(r(matched: false, excluded: true)),
          allOf(contains('Đã trừ 1 đơn vị'), isNot(contains('mở lại')),
              isNot(contains('quá hạn'))));
    });

    test('CallItem đọc trạng thái xác minh và kết quả xét nghiệm', () {
      final CallItem c = CallItem.fromJson({
        'id': 'c1',
        'donorId': 'd1',
        'status': 'Donated',
        'bloodGroupText': 'A+',
        'bloodGroupVerified': true,
        'donationId': 'don-1',
        'testedBloodGroupText': 'A+',
        'excludedFromRequest': true,
        'sentAt': '2026-12-22T03:10:00Z',
        'expiresAt': '2026-12-22T03:55:00Z',
      });
      expect(c.bloodGroupVerified, isTrue);
      expect(c.donationId, 'don-1');
      expect(c.testedBloodGroupText, 'A+');
      expect(c.excludedFromRequest, isTrue);
      expect(c.needsBloodTest, isFalse);

      final CallItem old = CallItem.fromJson({
        'id': 'c1',
        'donorId': 'd1',
        'status': 'Donated',
        'sentAt': '2026-12-22T03:10:00Z',
        'expiresAt': '2026-12-22T03:55:00Z',
      });
      expect(old.bloodGroupVerified, isFalse);
      expect(old.donationId, isNull);
      expect(old.needsBloodTest, isFalse); // khong co ma lan hien
    });

    test('Danh sách đã hiến: chưa ghi kết quả lên đầu, bỏ người chưa hiến', () {
      final RequestDetail d = RequestDetail(
        request: _req,
        pendingCount: 0,
        acceptedCount: 0,
        donatedCount: 3,
        noShowCount: 0,
        declinedCount: 0,
        expiredCount: 0,
        rounds: [
          CallRoundItem(
            id: 'r1',
            roundNumber: 1,
            escalationLevel: 1,
            escalationText: '',
            candidateCount: 4,
            solverDurationMs: 10,
            solverStatus: 'Optimal',
            createdAt: DateTime(2026, 12, 22, 9),
            expectedUnits: 1,
            requiredExpectedUnits: 1,
            totalCost: 1,
            acceptedCount: 3,
            calls: [
              _call(id: 'a', tested: 'O+', sentAt: DateTime(2026, 12, 22, 8)),
              _call(id: 'b', sentAt: DateTime(2026, 12, 22, 10)),
              _call(id: 'c', sentAt: DateTime(2026, 12, 22, 9)),
              _call(id: 'p', status: 'Pending', donationId: null),
              _call(id: 'w', status: 'Accepted', donationId: null),
              _call(id: 'n', status: 'NoShow', donationId: null),
            ],
          ),
        ],
      );
      expect(d.donated.map((CallItem c) => c.id), ['c', 'b', 'a']);
    });

    test('Người được đề xuất, quét QR, hồ sơ: đọc cờ xác minh', () {
      expect(
          SelectedDonor.fromJson({
            'donorId': 'd',
            'callId': 'c',
            'bloodGroupVerified': true,
          }).bloodGroupVerified,
          isTrue);
      expect(SelectedDonor.fromJson({'donorId': 'd', 'callId': 'c'})
          .bloodGroupVerified, isFalse);
      expect(
          ArrivalLookup.fromJson({
            'requestId': 'r',
            'callId': 'c',
            'donorBloodGroupVerified': true,
          }).donorBloodGroupVerified,
          isTrue);

      final DonorProfile p = DonorProfile.fromJson({
        'donorId': 'd1',
        'bloodGroupText': 'A+',
        'bloodGroupVerified': true,
        'bloodGroupVerifiedAt': '2026-12-20T03:00:00Z',
        'bloodGroupVerifiedHospitalName': 'BV Chợ Rẫy',
        'declaredBloodGroupText': 'O+',
      });
      expect(p.bloodGroupVerified, isTrue);
      expect(p.bloodGroupVerifiedAt, DateTime.utc(2026, 12, 20, 3));
      expect(p.bloodGroupVerifiedHospitalName, 'BV Chợ Rẫy');
      expect(p.declaredBloodGroupText, 'O+');
      expect(DonorProfile.fromJson({'donorId': 'x'}).bloodGroupVerified,
          isFalse);
    });

    test('Dòng trạng thái nhóm máu trong Hồ sơ', () {
      DonorProfile p({bool v = false, String? hospital, String? declared}) =>
          DonorProfile(
            donorId: 'd',
            fullName: 'A',
            bloodGroupText: 'A+',
            age: 30,
            weightKg: 60,
            addressText: '',
            isAvailable: true,
            healthEligible: true,
            lastDonationDate: null,
            totalDonations: 1,
            nextEligibleDate: null,
            eligibleNow: true,
            callsReceivedLast30Days: 0,
            bloodGroupVerified: v,
            bloodGroupVerifiedAt: v ? DateTime(2026, 12, 20, 10) : null,
            bloodGroupVerifiedHospitalName: hospital,
            declaredBloodGroupText: declared,
          );

      expect(bloodGroupStatusText(p()), startsWith('Tự khai'));
      expect(bloodGroupStatusText(p(v: true, hospital: 'BV Chợ Rẫy')),
          'Đã xác minh tại BV Chợ Rẫy · 20/12/2026');
      expect(bloodGroupStatusText(p(v: true)), 'Đã xác minh · 20/12/2026');
      expect(
          bloodGroupStatusText(p(v: true, hospital: 'BV', declared: 'O+')),
          endsWith('Bạn từng khai O+, kết quả xét nghiệm là A+.'));
    });
  });

  // -------------------------------------------------------------------
  group('Giao diện', () {
    testWidgets('Nhãn nhóm máu: đã xác minh có dấu và lời đọc riêng',
        (WidgetTester tester) async {
      await tester.pumpWidget(_host(
        const Column(children: [
          BloodGroupPill(text: 'A+', verified: true),
          BloodGroupPill(text: 'O-', verified: false),
        ]),
        _FakeRepo(),
      ));

      expect(find.byIcon(Icons.verified_outlined), findsOneWidget);
      // Da xac minh: nen xanh nhat, chu xanh dam; tu khai giu mau thuong
      final List<Pill> pills = tester.widgetList<Pill>(find.byType(Pill)).toList();
      expect(pills[0].background, AppColors.successPale);
      expect(pills[0].foreground, AppColors.successDeep);
      expect(pills[1].background, AppColors.surfaceCard);
      expect(pills[1].foreground, AppColors.ink);
      expect(find.bySemanticsLabel(RegExp('Nhóm máu A\\+, đã được bệnh viện')),
          findsOneWidget);
      expect(find.bySemanticsLabel(RegExp('Nhóm máu O-, do người hiến tự khai')),
          findsOneWidget);
    });

    testWidgets('Thẻ Đã hiến: chưa ghi thì có nút, đã ghi thì hiện kết quả',
        (WidgetTester tester) async {
      await tester.pumpWidget(_host(
        DonatedCard(
          requestId: 'req-1',
          request: _req,
          calls: [
            _call(id: 'a'),
            _call(id: 'b', donationId: 'don-2', tested: 'B+', excluded: true,
                group: 'B+', verified: true),
          ],
        ),
        _FakeRepo(),
      ));

      expect(find.text('Đã hiến (2)'), findsOneWidget);
      expect(find.textContaining('Còn 1 đơn vị chưa ghi'), findsOneWidget);
      expect(find.text('Ghi nhóm máu xét nghiệm'), findsOneWidget);
      expect(find.text('Xét nghiệm: B+'), findsOneWidget);
      expect(find.textContaining('Không dùng được cho yêu cầu này'),
          findsOneWidget);
    });

    testWidgets('Ghi khớp khai báo: chọn sẵn nhóm đang khai, lưu, báo ngắn',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await tester.pumpWidget(_host(
        DonatedCard(requestId: 'req-1', request: _req, calls: [_call()]),
        repo,
      ));

      await tester.tap(find.text('Ghi nhóm máu xét nghiệm'));
      await tester.pumpAndSettle();
      expect(find.text('Nhóm máu theo xét nghiệm'), findsOneWidget);
      // Chua doi gi: khong co canh bao "khac voi nhom da khai"
      expect(find.textContaining('Khác với nhóm'), findsNothing);

      await tester.tap(find.text('Lưu kết quả'));
      await tester.pumpAndSettle();

      expect(repo.sent, [('don-1', 'O', 'Positive')]);
      expect(find.text('Đã xác minh nhóm máu O+.'), findsOneWidget);
      expect(find.byType(AlertDialog), findsNothing);
    });

    testWidgets('Đổi nhóm, đơn vị không dùng được: cảnh báo trước, hộp thoại sau',
        (WidgetTester tester) async {
      final repo = _FakeRepo(result: _excludedReopened);
      await tester.pumpWidget(_host(
        DonatedCard(requestId: 'req-1', request: _req, calls: [_call()]),
        repo,
      ));

      await tester.tap(find.text('Ghi nhóm máu xét nghiệm'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('A'));
      await tester.pumpAndSettle();
      expect(find.textContaining('Khác với nhóm người hiến đã khai'),
          findsOneWidget);

      await tester.tap(find.text('Lưu kết quả'));
      await tester.pumpAndSettle();

      expect(repo.sent, [('don-1', 'A', 'Positive')]);
      expect(find.text('Đơn vị không dùng được cho yêu cầu này'),
          findsOneWidget);
      expect(find.textContaining('mở lại'), findsOneWidget);

      await tester.tap(find.text('Đã hiểu'));
      await tester.pumpAndSettle();
      expect(find.byType(AlertDialog), findsNothing);
    });

    testWidgets('Máy chủ từ chối: bảng vẫn mở, báo lỗi, không đóng',
        (WidgetTester tester) async {
      final repo = _FakeRepo(
          fail: Exception('Don vi mau nay da ghi ket qua xet nghiem.'));
      await tester.pumpWidget(_host(
        DonatedCard(requestId: 'req-1', request: _req, calls: [_call()]),
        repo,
      ));

      await tester.tap(find.text('Ghi nhóm máu xét nghiệm'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Lưu kết quả'));
      await tester.pumpAndSettle();

      expect(find.text('Nhóm máu theo xét nghiệm'), findsOneWidget);
      expect(find.text('Don vi mau nay da ghi ket qua xet nghiem.'),
          findsOneWidget);
    });

    testWidgets('Để sau: đóng bảng, không gửi gì', (WidgetTester tester) async {
      final repo = _FakeRepo();
      await tester.pumpWidget(_host(
        DonatedCard(requestId: 'req-1', request: _req, calls: [_call()]),
        repo,
      ));

      await tester.tap(find.text('Ghi nhóm máu xét nghiệm'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Để sau'));
      await tester.pumpAndSettle();

      expect(repo.sent, isEmpty);
      expect(find.text('Nhóm máu theo xét nghiệm'), findsNothing);
      expect(find.byType(SnackBar), findsNothing);
    });

    testWidgets('Quét QR: báo nhóm máu tự khai hay đã xác minh',
        (WidgetTester tester) async {
      Future<void> open(bool verified) async {
        await tester.pumpWidget(MaterialApp(
          home: ArrivalCheckInScreen(
            arrival: ArrivalLookup(
              requestId: 'req-1',
              callId: 'call-1',
              donorName: 'Nguyễn Văn A',
              donorBloodGroupText: 'O+',
              donorBloodGroupVerified: verified,
              requestBloodGroupText: 'O+',
              unitsRemaining: 2,
            ),
          ),
        ));
        await tester.pumpAndSettle();
      }

      await open(false);
      expect(find.text('Nhóm máu tự khai, chưa xét nghiệm xác minh'),
          findsOneWidget);
      await open(true);
      expect(find.text('Nhóm máu đã xác minh bằng xét nghiệm'), findsOneWidget);
    });
  });
}
