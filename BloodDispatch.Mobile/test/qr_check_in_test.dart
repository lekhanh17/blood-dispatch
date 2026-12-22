// =====================================================================
// Tinh nang D - ma QR ky so co han + tiep nhan nguoi tu den.
//
// Chay rieng tep nay:  flutter test test/qr_check_in_test.dart
// May chu duoc thay bang kho du lieu gia; dong ho gia de tua thoi gian.
// =====================================================================

import 'package:blooddispatch_app/models/dispatcher_home.dart';
import 'package:blooddispatch_app/models/donor.dart';
import 'package:blooddispatch_app/models/donor_home.dart';
import 'package:blooddispatch_app/models/offer.dart';
import 'package:blooddispatch_app/providers/dispatcher_home_provider.dart';
import 'package:blooddispatch_app/providers/donor_provider.dart';
import 'package:blooddispatch_app/providers/offer_provider.dart';
import 'package:blooddispatch_app/screens/donor_card_screen.dart';
import 'package:blooddispatch_app/screens/qr_scan_screen.dart';
import 'package:blooddispatch_app/screens/walk_in_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:qr_flutter/qr_flutter.dart';

// ---------------------------------------------------------------------
class _FakeDonorRepo extends DonorRepository {
  _FakeDonorRepo(this.now);

  final DateTime Function() now;
  int calls = 0;
  bool fail = false;

  @override
  Future<DonorQr> fetchQr() async {
    calls++;
    if (fail) throw Exception('mat mang');
    return DonorQr(
      payload: 'BD1.moi$calls',
      expiresAt: now().add(const Duration(minutes: 10)),
    );
  }
}

class _FakeOffers extends OfferRepository {
  final List<String> log = [];

  @override
  Future<OfferActionResult> complete(String offerId, String? bloodRequestId) async {
    log.add('complete:$offerId:$bloodRequestId');
    return OfferActionResult(id: offerId, status: 'Completed', donationId: 'don-offer');
  }
}

class _FakeHome extends DispatcherHomeRepository {
  final List<String> log = [];

  @override
  Future<WalkInResult> walkIn(String qr, String? bloodRequestId) async {
    log.add('walkin:$qr:$bloodRequestId');
    return const WalkInResult(donationId: 'don-walk');
  }
}

const DonorProfile _profile = DonorProfile(
  donorId: 'abcdef12-0000-0000-0000-000000000000',
  fullName: 'Nguyễn Văn A',
  bloodGroupText: 'O+',
  age: 30,
  weightKg: 60,
  addressText: '',
  isAvailable: true,
  healthEligible: true,
  lastDonationDate: null,
  totalDonations: 0,
  nextEligibleDate: null,
  eligibleNow: true,
  callsReceivedLast30Days: 0,
);

WalkInDonor _donor({bool eligible = true, String? reason, List<OfferRequestOption> requests = const []}) =>
    WalkInDonor(
      donorId: 'd1',
      name: 'Trần Bình',
      age: 28,
      weightKg: 58,
      gender: 'Female',
      bloodGroupText: 'A+',
      lastDonationDate: null,
      nextEligibleDate: null,
      donationCount: 0,
      eligibleNow: eligible,
      ineligibleReason: reason,
      compatibleRequests: requests,
    );

final List<OfferRequestOption> _requests = [
  OfferRequestOption(
      requestId: 'r1',
      bloodGroupText: 'A+',
      unitsRemaining: 2,
      priority: 'Critical',
      deadline: DateTime(2026, 12, 22, 15)),
];

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  // -------------------------------------------------------------------
  group('Chữ và dữ liệu', () {
    test('Đếm ngược', () {
      expect(qrCountdownText(const Duration(minutes: 9, seconds: 5)), '9:05');
      expect(qrCountdownText(const Duration(seconds: 59)), '0:59');
      expect(qrCountdownText(const Duration(seconds: -3)), '0:00');
    });

    test('Máy quét nhận mã ký số và mã cũ, bỏ QR khác', () {
      expect(QrScanScreen.isDonorCode('BD1.AAAA'), isTrue);
      expect(QrScanScreen.isDonorCode('BLOODDISPATCH:DONOR:abc'), isTrue);
      expect(QrScanScreen.isDonorCode('https://zalo.me/0901'), isFalse);
      expect(QrScanScreen.isDonorCode('bd1.AAAA'), isFalse);
    });

    test('Đọc mã QR, kết quả quét và người tự đến', () {
      final DonorQr q = DonorQr.fromJson(
          {'payload': 'BD1.x', 'expiresAt': '2026-12-22T03:10:00Z'});
      expect(q.payload, 'BD1.x');
      expect(q.expiresAt, DateTime.utc(2026, 12, 22, 3, 10));

      final ScanResult arrival = ScanResult.fromJson({
        'kind': 'Arrival',
        'arrival': {
          'requestId': 'r',
          'callId': 'c',
          'donorName': 'An',
          'donorBloodGroupText': 'O+',
          'requestBloodGroupText': 'O+',
          'unitsRemaining': 1,
        },
        'donor': {'donorId': 'd', 'name': 'An', 'gender': 'Male', 'weightKg': 60.5},
        'qrExpiresAt': '2026-12-22T03:10:00Z',
      });
      expect(arrival.kind, ScanKinds.arrival);
      expect(arrival.arrival!.callId, 'c');
      expect(arrival.donor.genderText, 'Nam');
      expect(arrival.donor.weightKg, 60.5);
      expect(arrival.qrExpiresAt, DateTime.utc(2026, 12, 22, 3, 10));

      final ScanResult walk = ScanResult.fromJson({
        'kind': 'WalkIn',
        'donor': {
          'donorId': 'd',
          'name': 'Bình',
          'gender': 'Female',
          'eligibleNow': false,
          'ineligibleReason': 'x',
          'lastDonationDate': '2026-09-01',
          'nextEligibleDate': '2026-11-24',
          'compatibleRequests': [
            {
              'requestId': 'r1',
              'bloodGroupText': 'A+',
              'unitsRemaining': 1,
              'priority': 'Urgent',
              'deadline': '2026-12-22T08:00:00Z',
            }
          ],
        },
      });
      expect(walk.arrival, isNull);
      expect(walk.donor.genderText, 'Nữ');
      expect(walk.donor.eligibleNow, isFalse);
      expect(walk.donor.lastDonationDate, DateTime(2026, 9, 1));
      expect(walk.donor.compatibleRequests.single.requestId, 'r1');
      expect(WalkInDonor.fromJson({'gender': 'Other'}).genderText, 'Khác');

      final DonorHome h = DonorHome.fromJson({
        'donorId': 'd',
        'qrPayload': 'BD1.y',
        'qrExpiresAt': '2026-12-22T03:10:00Z',
      });
      expect(h.qrExpiresAt, DateTime.utc(2026, 12, 22, 3, 10));
      expect(DonorHome.fromJson({'donorId': 'd'}).qrExpiresAt, isNull);
    });

    test('Đồng hồ điện thoại lệch: hạn mã tính theo số giây còn lại', () {
      // Giờ máy chủ cách giờ điện thoại rất xa (máy ảo): vẫn còn đúng 10 phút.
      final DateTime before = DateTime.now();
      final DateTime a = DonorQr.fromJson({
        'payload': 'BD1.x',
        'expiresAt': '2020-01-01T00:00:00Z',
        'expiresInSeconds': 600,
      }).expiresAt;
      final DateTime b = DonorHome.fromJson({
        'donorId': 'd',
        'qrPayload': 'BD1.y',
        'qrExpiresAt': '2099-01-01T00:00:00Z',
        'qrExpiresInSeconds': 600,
      }).qrExpiresAt!;
      for (final DateTime t in [a, b]) {
        expect(t.difference(before).inSeconds, inInclusiveRange(600, 605));
      }
    });

    test('Ghi nhận: có lịch hẹn thì hoàn tất lịch, tự đến thì gửi lại mã', () async {
      final offers = _FakeOffers();
      final home = _FakeHome();

      final String? a = await submitWalkIn(
        scan: ScanResult(kind: ScanKinds.offer, offerId: 'o1', donor: _donor()),
        qr: 'BD1.q',
        choice: const WalkInChoice('r1'),
        offers: offers,
        home: home,
      );
      expect(a, 'don-offer');
      expect(offers.log, ['complete:o1:r1']);
      expect(home.log, isEmpty);

      final String? b = await submitWalkIn(
        scan: ScanResult(kind: ScanKinds.walkIn, donor: _donor()),
        qr: 'BD1.q',
        choice: const WalkInChoice(null),
        offers: offers,
        home: home,
      );
      expect(b, 'don-walk');
      expect(home.log, ['walkin:BD1.q:null']);
    });
  });

  // -------------------------------------------------------------------
  group('Thẻ người hiến', () {
    late DateTime clock;

    Future<_FakeDonorRepo> openCard(WidgetTester tester,
        {required String payload, DateTime? expiresAt, bool fail = false}) async {
      final repo = _FakeDonorRepo(() => clock)..fail = fail;
      await tester.pumpWidget(ProviderScope(
        overrides: [donorRepositoryProvider.overrideWithValue(repo)],
        child: MaterialApp(
          home: DonorCardScreen(
            profile: _profile,
            qrPayload: payload,
            qrExpiresAt: expiresAt,
            clock: () => clock,
          ),
        ),
      ));
      await tester.pump();
      return repo;
    }

    String shownQr(WidgetTester tester) =>
        (tester.widget<QrImageView>(find.byType(QrImageView)).key! as ValueKey<String>).value;

    setUp(() => clock = DateTime(2026, 12, 22, 9));

    testWidgets('Mã còn hạn: hiện mã và đếm ngược, không gọi máy chủ',
        (WidgetTester tester) async {
      final repo = await openCard(tester,
          payload: 'BD1.cu', expiresAt: clock.add(const Duration(minutes: 10)));

      expect(shownQr(tester), 'BD1.cu');
      expect(find.text('Mã tự đổi sau 9:00'), findsOneWidget);
      expect(repo.calls, 0);

      clock = clock.add(const Duration(minutes: 2));
      await tester.pump(const Duration(seconds: 1));
      expect(find.text('Mã tự đổi sau 7:00'), findsOneWidget);
      expect(repo.calls, 0);
    });

    testWidgets('Còn dưới 1 phút: tự lấy mã mới', (WidgetTester tester) async {
      final repo = await openCard(tester,
          payload: 'BD1.cu', expiresAt: clock.add(const Duration(minutes: 10)));

      clock = clock.add(const Duration(minutes: 9, seconds: 1));
      await tester.pump(const Duration(seconds: 1));
      await tester.pump();

      expect(repo.calls, 1);
      expect(shownQr(tester), 'BD1.moi1');
      expect(find.text('Mã tự đổi sau 9:00'), findsOneWidget);
    });

    testWidgets('Dữ liệu trang chủ đã cũ: lấy mã mới ngay khi mở thẻ',
        (WidgetTester tester) async {
      final repo = await openCard(tester,
          payload: 'BD1.cu', expiresAt: clock.subtract(const Duration(minutes: 5)));
      await tester.pump();

      expect(repo.calls, 1);
      expect(shownQr(tester), 'BD1.moi1');
    });

    testWidgets('Mất mạng: báo lỗi, giấu mã hết hạn, chờ 15 giây mới thử lại',
        (WidgetTester tester) async {
      final repo = await openCard(tester,
          payload: 'BD1.cu', expiresAt: clock.subtract(const Duration(seconds: 1)), fail: true);
      await tester.pump();

      expect(repo.calls, 1);
      expect(find.byType(QrImageView), findsNothing);
      expect(find.text('Mã đã hết hạn'), findsOneWidget);
      expect(find.textContaining('Không làm mới được mã'), findsOneWidget);

      for (int i = 0; i < 10; i++) {
        clock = clock.add(const Duration(seconds: 1));
        await tester.pump(const Duration(seconds: 1));
      }
      expect(repo.calls, 1);   // chua toi 15 giay

      repo.fail = false;
      clock = clock.add(const Duration(seconds: 6));
      await tester.pump(const Duration(seconds: 1));
      await tester.pump();
      expect(repo.calls, 2);
      expect(shownQr(tester), 'BD1.moi2');
      expect(find.textContaining('Không làm mới được mã'), findsNothing);
    });
  });

  // -------------------------------------------------------------------
  group('Tiếp nhận', () {
    Future<List<WalkInChoice?>> open(WidgetTester tester, ScanResult s) async {
      tester.view.physicalSize = const Size(1080, 2400);
      tester.view.devicePixelRatio = 2.5;
      addTearDown(tester.view.reset);

      final List<WalkInChoice?> results = [];
      await tester.pumpWidget(MaterialApp(
        home: Builder(
          builder: (BuildContext context) => Scaffold(
            body: TextButton(
              onPressed: () async {
                results.add(await Navigator.of(context).push<WalkInChoice>(
                    MaterialPageRoute(builder: (_) => WalkInScreen(scan: s))));
              },
              child: const Text('mo'),
            ),
          ),
        ),
      ));
      await tester.tap(find.text('mo'));
      await tester.pumpAndSettle();
      return results;
    }

    testWidgets('Người tự đến: hồ sơ tối thiểu, mặc định yêu cầu gấp nhất',
        (WidgetTester tester) async {
      final List<WalkInChoice?> results = await open(
        tester,
        ScanResult(
          kind: ScanKinds.walkIn,
          donor: _donor(requests: _requests),
          qrExpiresAt: DateTime(2026, 12, 22, 9, 10),
        ),
      );

      expect(find.text('Trần Bình'), findsOneWidget);
      expect(find.textContaining('Người tự đến'), findsOneWidget);
      expect(find.text('Nữ'), findsOneWidget);
      expect(find.text('58 kg'), findsOneWidget);
      expect(find.text('Chưa hiến lần nào'), findsOneWidget);
      expect(find.textContaining('Mã QR còn hiệu lực đến 09:10'), findsOneWidget);
      expect(find.text('Nhóm máu tự khai, chưa xét nghiệm xác minh'), findsOneWidget);

      // Man hep 360 dp: nhan yeu cau dai van xuong dong, khong tran
      tester.view.physicalSize = const Size(900, 2400);
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);

      await tester.tap(find.text('Ghi nhận đã hiến'));
      await tester.pumpAndSettle();
      expect(results.single?.requestId, 'r1');
    });

    testWidgets('Chọn không tính vào yêu cầu nào', (WidgetTester tester) async {
      final List<WalkInChoice?> results = await open(tester,
          ScanResult(kind: ScanKinds.walkIn, donor: _donor(requests: _requests)));

      expect(find.text(notCountedHint), findsNothing);
      await tester.tap(find.text('Không tính vào yêu cầu nào'));
      await tester.pump();
      // Máy chủ không tự cộng kho: phải nói rõ, không để hiểu nhầm.
      expect(find.text(notCountedHint), findsOneWidget);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Ghi nhận đã hiến'));
      await tester.pumpAndSettle();
      expect(results.single, isNotNull);
      expect(results.single!.requestId, isNull);
    });

    testWidgets('Có lịch hẹn: nút xác nhận theo lịch hẹn, không nhắc hạn mã',
        (WidgetTester tester) async {
      await open(
        tester,
        ScanResult(
          kind: ScanKinds.offer,
          offerId: 'o1',
          offerScheduledAt: DateTime(2026, 12, 22, 8, 30),
          donor: _donor(),
          qrExpiresAt: DateTime(2026, 12, 22, 9, 10),
        ),
      );

      expect(find.text('Có lịch hẹn lúc 08:30 22/12'), findsOneWidget);
      expect(find.text('Đã hiến theo lịch hẹn'), findsOneWidget);
      expect(find.textContaining('Mã QR còn hiệu lực'), findsNothing);
    });

    testWidgets('Chưa đủ điều kiện: hiện lý do và khoá nút',
        (WidgetTester tester) async {
      final List<WalkInChoice?> results = await open(
        tester,
        ScanResult(
          kind: ScanKinds.walkIn,
          donor: _donor(eligible: false,
              reason: 'Nguoi hien co the hien lai tu ngay 01/01/2027.'),
        ),
      );

      expect(find.text('Chưa tiếp nhận được'), findsOneWidget);
      expect(find.text('Nguoi hien co the hien lai tu ngay 01/01/2027.'),
          findsOneWidget);
      await tester.tap(find.text('Ghi nhận đã hiến'));
      await tester.pumpAndSettle();
      expect(results, isEmpty);
    });
  });
}
