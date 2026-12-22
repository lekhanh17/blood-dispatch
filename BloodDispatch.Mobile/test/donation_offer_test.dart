// =====================================================================
// Tinh nang C - nguoi hien chu dong dang ky hien.
//
// Chay rieng tep nay:  flutter test test/donation_offer_test.dart
// May chu duoc thay bang kho du lieu gia.
// =====================================================================

import 'package:blooddispatch_app/models/dispatcher_home.dart';
import 'package:blooddispatch_app/models/offer.dart';
import 'package:blooddispatch_app/providers/blood_test_provider.dart';
import 'package:blooddispatch_app/providers/offer_provider.dart';
import 'package:blooddispatch_app/screens/dispatcher_dashboard_screen.dart';
import 'package:blooddispatch_app/screens/offer_widgets.dart';
import 'package:blooddispatch_app/screens/offers_inbox_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

// ---------------------------------------------------------------------
class _FakeRepo extends OfferRepository {
  final List<String> log = [];
  Object? fail;

  @override
  Future<MyOffer> create(String hospitalId, DateTime date, String slot) async {
    log.add('create:$hospitalId:${isoDate(date)}:$slot');
    if (fail != null) throw fail!;
    return MyOffer(
      id: 'o-new',
      hospitalId: hospitalId,
      hospitalName: 'BV Chợ Rẫy',
      preferredDate: date,
      slot: slot,
      slotText: 'Sáng 07:30–11:30',
      status: OfferStatuses.pending,
      createdAt: DateTime(2026, 12, 22, 9),
      canCancel: true,
    );
  }

  @override
  Future<MyOffer> cancel(String offerId) async {
    log.add('cancel:$offerId');
    if (fail != null) throw fail!;
    return _mine(id: offerId, status: OfferStatuses.cancelled, canCancel: false);
  }

  @override
  Future<OfferActionResult> accept(String offerId, DateTime? scheduledAt) async {
    log.add('accept:$offerId:${scheduledAt?.toIso8601String()}');
    if (fail != null) throw fail!;
    return OfferActionResult(
        id: offerId, status: 'Accepted', scheduledAt: scheduledAt);
  }

  @override
  Future<OfferActionResult> decline(String offerId, String reasonCode) async {
    log.add('decline:$offerId:$reasonCode');
    return OfferActionResult(id: offerId, status: 'Declined');
  }

  @override
  Future<OfferActionResult> complete(String offerId, String? bloodRequestId) async {
    log.add('complete:$offerId:$bloodRequestId');
    return OfferActionResult(
      id: offerId,
      status: 'Completed',
      donationId: 'don-1',
      countedTowardRequest: bloodRequestId != null,
      requestStatus: bloodRequestId != null ? 'Fulfilled' : null,
    );
  }

  @override
  Future<OfferActionResult> noShow(String offerId) async {
    log.add('noshow:$offerId');
    return OfferActionResult(id: offerId, status: 'NoShow');
  }
}

class _WrongGroupRepo extends BloodTestRepository {
  @override
  Future<BloodTestResult> record(
          String donationId, String bloodGroup, String rhFactor) async =>
      const BloodTestResult(
        donationId: 'don-1',
        declaredBloodGroupText: 'O+',
        testedBloodGroupText: 'A+',
        matched: false,
        excludedFromRequest: true,
        requestReopened: true,
        requestStatus: 'Open',
      );
}

MyOffer _mine({
  String id = 'o1',
  String status = OfferStatuses.pending,
  bool canCancel = true,
  DateTime? scheduledAt,
  String? reason,
  String hospital = 'BV Chợ Rẫy',
}) =>
    MyOffer(
      id: id,
      hospitalId: 'h1',
      hospitalName: hospital,
      preferredDate: DateTime(2026, 12, 23),
      slot: 'Morning',
      slotText: 'Sáng 07:30–11:30',
      status: status,
      scheduledAt: scheduledAt,
      declineReasonText: reason,
      createdAt: DateTime(2026, 12, 22, 9),
      canCancel: canCancel,
    );

const List<OfferSlotInfo> _slots = [
  OfferSlotInfo(slot: 'Morning', label: 'Sáng', start: '07:30', end: '11:30'),
  OfferSlotInfo(slot: 'Afternoon', label: 'Chiều', start: '13:30', end: '16:30'),
];

/// "Hom nay" trong kiem thu: thu Hai 22/12/2026, 12:00.
final DateTime _now = DateTime(2026, 12, 22, 12);

OfferEligibility _elig({
  bool can = true,
  DateTime? earliest,
  DateTime? next,
  String? reason,
}) =>
    OfferEligibility(
      canOffer: can,
      reason: reason,
      earliestDate: can ? (earliest ?? DateTime(2026, 12, 22)) : null,
      latestDate: DateTime(2026, 12, 28),
      nextEligibleDate: next,
      slots: _slots,
    );

InboxOffer _inbox({
  String id = 'i1',
  String status = OfferStatuses.pending,
  DateTime? scheduledAt,
  bool eligible = true,
  String? reason,
  String? donationId,
  bool tested = false,
  List<OfferRequestOption> requests = const [],
  String? phone = '0901234567',
}) =>
    InboxOffer(
      id: id,
      donorId: 'd-$id',
      donorName: 'Người $id',
      donorPhone: phone,
      bloodGroupText: 'O+',
      age: 30,
      donationCount: 2,
      preferredDate: DateTime(2026, 12, 23),
      slotText: 'Sáng 07:30–11:30',
      windowStart: DateTime(2026, 12, 23, 7, 30),
      windowEnd: DateTime(2026, 12, 23, 11, 30),
      status: status,
      scheduledAt: scheduledAt,
      eligibleNow: eligible,
      ineligibleReason: reason,
      donationId: donationId,
      bloodTestRecorded: tested,
      compatibleRequests: requests,
    );

final List<OfferRequestOption> _requests = [
  OfferRequestOption(
      requestId: 'r-urgent',
      bloodGroupText: 'O+',
      unitsRemaining: 2,
      priority: 'Critical',
      deadline: DateTime(2026, 12, 23, 10)),
  OfferRequestOption(
      requestId: 'r-later',
      bloodGroupText: 'A+',
      unitsRemaining: 1,
      priority: 'Urgent',
      deadline: DateTime(2026, 12, 23, 18)),
];

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  // -------------------------------------------------------------------
  group('Chữ và dữ liệu', () {
    test('Nhãn ngày và ngày gửi máy chủ', () {
      final DateTime today = DateTime(2026, 12, 22, 15);
      expect(offerDateLabel(DateTime(2026, 12, 22), today), 'Hôm nay');
      expect(offerDateLabel(DateTime(2026, 12, 23), today), 'Mai');
      expect(offerDateLabel(DateTime(2026, 12, 24), today), 'T5 24/12');
      expect(offerDateLabel(DateTime(2026, 12, 27), today), 'CN 27/12');
      expect(isoDate(DateTime(2026, 1, 5)), '2026-01-05');
    });

    test('Giờ hẹn chọn được: mỗi 30 phút, bỏ giờ đã qua', () {
      final DateTime s = DateTime(2026, 12, 23, 7, 30);
      final DateTime e = DateTime(2026, 12, 23, 11, 30);
      final List<DateTime> all = offerTimeChoices(s, e, DateTime(2026, 12, 23, 6));
      expect(all.length, 8);
      expect(all.first, s);
      expect(all.last, DateTime(2026, 12, 23, 11));

      expect(offerTimeChoices(s, e, DateTime(2026, 12, 23, 9, 10)).first,
          DateTime(2026, 12, 23, 9, 30));
      expect(offerTimeChoices(s, e, DateTime(2026, 12, 23, 9, 30)).first,
          DateTime(2026, 12, 23, 9, 30));
      expect(offerTimeChoices(s, e, DateTime(2026, 12, 23, 11, 20)), isEmpty);
    });

    test('Mô tả lịch: giờ hẹn nếu đã hẹn, không thì khung giờ', () {
      expect(offerWhenText(_mine()), 'Sáng 07:30–11:30 · 23/12');
      expect(offerWhenText(_mine(scheduledAt: DateTime(2026, 12, 23, 8, 30))),
          'Hẹn 08:30 · 23/12');
      expect(inboxWhenText(_inbox()), 'Sáng 07:30–11:30 · 23/12');
      expect(inboxWhenText(_inbox(scheduledAt: DateTime(2026, 12, 23, 9))),
          'Hẹn 09:00 · 23/12');
    });

    test('Đọc dữ liệu đăng ký từ máy chủ', () {
      final OfferEligibility e = OfferEligibility.fromJson({
        'canOffer': true,
        'earliestDate': '2026-12-24',
        'latestDate': '2026-12-28',
        'nextEligibleDate': '2026-12-24',
        'slots': [
          {'slot': 'Morning', 'label': 'Sáng', 'start': '07:30', 'end': '11:30'},
        ],
      });
      expect(e.canOffer, isTrue);
      expect(e.earliestDate, DateTime(2026, 12, 24));
      expect(e.slots.single.text, 'Sáng 07:30–11:30');
      expect(e.slots.single.endOn(DateTime(2026, 12, 24)),
          DateTime(2026, 12, 24, 11, 30));

      final MyOffer m = MyOffer.fromJson({
        'id': 'o1',
        'hospitalName': 'BV',
        'preferredDate': '2026-12-23',
        'slot': 'Afternoon',
        'slotText': 'Chiều 13:30–16:30',
        'status': 'Declined',
        'declineReasonText': 'Bệnh viện đã đủ máu nhóm này',
        'createdAt': '2026-12-22T02:00:00Z',
        'canCancel': false,
      });
      expect(m.active, isFalse);
      expect(m.declineReasonText, contains('đủ máu'));

      final InboxOffer i = InboxOffer.fromJson({
        'id': 'i1',
        'donorName': 'An',
        'bloodGroupText': 'O+',
        'bloodGroupVerified': true,
        'age': 30,
        'donationCount': 1,
        'preferredDate': '2026-12-23',
        'windowStart': '2026-12-23T00:30:00Z',
        'windowEnd': '2026-12-23T04:30:00Z',
        'status': 'Completed',
        'eligibleNow': false,
        'ineligibleReason': 'x',
        'donationId': 'don-1',
        'bloodTestRecorded': false,
        'compatibleRequests': [
          {
            'requestId': 'r1',
            'bloodGroupText': 'A+',
            'unitsRemaining': 2,
            'priority': 'Urgent',
            'deadline': '2026-12-23T05:00:00Z',
          }
        ],
      });
      expect(i.bloodGroupVerified, isTrue);
      expect(i.completed, isTrue);
      expect(i.needsBloodTest, isTrue);
      expect(i.compatibleRequests.single.unitsRemaining, 2);

      final OfferActionResult r = OfferActionResult.fromJson({
        'id': 'o1',
        'status': 'Completed',
        'donationId': 'don-1',
        'countedTowardRequest': true,
        'requestStatus': 'Fulfilled',
      });
      expect(r.countedTowardRequest, isTrue);
      expect(r.donationId, 'don-1');

      final DispatcherHome h = DispatcherHome.fromJson({
        'hospitalName': 'BV',
        'stats': <String, dynamic>{},
        'pendingOffers': 3,
        'upcomingOffers': 1,
      });
      expect(h.pendingOffers, 3);
      expect(h.upcomingOffers, 1);
      expect(DispatcherHome.fromJson({'hospitalName': 'BV', 'stats': <String, dynamic>{}})
          .pendingOffers, 0);
    });

    test('Không đến chỉ sau giờ hẹn; nhãn trạng thái', () {
      final InboxOffer a = _inbox(
          status: OfferStatuses.accepted, scheduledAt: DateTime(2026, 12, 23, 8));
      expect(a.canMarkNoShow(DateTime(2026, 12, 23, 7, 59)), isFalse);
      expect(a.canMarkNoShow(DateTime(2026, 12, 23, 8)), isTrue);
      expect(_inbox().canMarkNoShow(DateTime(2027)), isFalse);
      expect(_inbox(status: OfferStatuses.completed, donationId: 'd', tested: true)
          .needsBloodTest, isFalse);
      expect(OfferStatuses.label('Pending'), 'Chờ bệnh viện xác nhận');
      expect(OfferStatuses.label('NoShow'), 'Không đến');
    });
  });

  // -------------------------------------------------------------------
  group('Người hiến', () {
    /// Mo bang dang ky tu mot nut; tra ve danh sach ket qua khi dong.
    Future<List<MyOffer?>> openSheet(
        WidgetTester tester, _FakeRepo repo, OfferEligibility e) async {
      tester.view.physicalSize = const Size(1080, 2400);
      tester.view.devicePixelRatio = 2.5;
      addTearDown(tester.view.reset);

      final List<MyOffer?> results = [];
      await tester.pumpWidget(ProviderScope(
        overrides: [
          offerRepositoryProvider.overrideWithValue(repo),
          offerEligibilityProvider.overrideWith((ref) async => e),
        ],
        child: MaterialApp(
          home: Builder(
            builder: (BuildContext context) => Scaffold(
              body: TextButton(
                onPressed: () async {
                  results.add(await showModalBottomSheet<MyOffer>(
                    context: context,
                    isScrollControlled: true,
                    builder: (_) => OfferSheet(
                        hospitalId: 'h1', hospitalName: 'BV Chợ Rẫy', now: _now),
                  ));
                },
                child: const Text('mo'),
              ),
            ),
          ),
        ),
      ));
      await tester.tap(find.text('mo'));
      await tester.pumpAndSettle();
      return results;
    }

    testWidgets('Chọn ngày + khung giờ rồi gửi đúng dữ liệu',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      final List<MyOffer?> results = await openSheet(tester, repo, _elig());

      expect(find.text('Đăng ký hiến máu'), findsOneWidget);
      // Chua chon gi: nut Gui bi khoa
      await tester.tap(find.text('Gửi đăng ký'));
      await tester.pumpAndSettle();
      expect(repo.log, isEmpty);

      await tester.tap(find.text('Mai'));
      await tester.tap(find.text('Sáng 07:30–11:30'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Gửi đăng ký'));
      await tester.pumpAndSettle();

      expect(repo.log, ['create:h1:2026-12-23:Morning']);
      expect(results.single?.id, 'o-new');
    });

    testWidgets('Hôm nay đã quá trưa: khung sáng hôm nay không chọn được',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await openSheet(tester, repo, _elig());

      await tester.tap(find.text('Hôm nay'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Sáng 07:30–11:30'));   // da qua 11:30
      await tester.pumpAndSettle();
      await tester.tap(find.text('Gửi đăng ký'));
      await tester.pumpAndSettle();
      expect(repo.log, isEmpty);

      await tester.tap(find.text('Chiều 13:30–16:30'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Gửi đăng ký'));
      await tester.pumpAndSettle();
      expect(repo.log, ['create:h1:2026-12-22:Afternoon']);
    });

    testWidgets('Chưa đủ khoảng cách: ngày trước đó bị khoá, có ghi chú',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await openSheet(tester, repo,
          _elig(earliest: DateTime(2026, 12, 25), next: DateTime(2026, 12, 25)));

      expect(find.textContaining('Bạn hiến lại được từ 25/12'), findsOneWidget);
      await tester.tap(find.text('Mai'));        // 23/12: khoa
      await tester.tap(find.text('Sáng 07:30–11:30'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Gửi đăng ký'));
      await tester.pumpAndSettle();
      expect(repo.log, isEmpty);

      await tester.tap(find.text('T6 25/12'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Gửi đăng ký'));
      await tester.pumpAndSettle();
      expect(repo.log, ['create:h1:2026-12-25:Morning']);
    });

    testWidgets('Không đăng ký được: chỉ hiện lý do và nút Đóng',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      final List<MyOffer?> results = await openSheet(tester, repo,
          _elig(can: false, reason: 'Ban da co mot dang ky hien mau dang cho xu ly.'));

      expect(find.text('Ban da co mot dang ky hien mau dang cho xu ly.'),
          findsOneWidget);
      expect(find.text('Gửi đăng ký'), findsNothing);
      await tester.tap(find.text('Đóng'));
      await tester.pumpAndSettle();
      expect(results, [null]);
    });

    testWidgets('Máy chủ từ chối: bảng vẫn mở và báo lỗi',
        (WidgetTester tester) async {
      final repo = _FakeRepo()..fail = Exception('Ban co the hien lai tu ngay 25/12/2026.');
      final List<MyOffer?> results = await openSheet(tester, repo, _elig());

      await tester.tap(find.text('Mai'));
      await tester.tap(find.text('Chiều 13:30–16:30'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Gửi đăng ký'));
      await tester.pumpAndSettle();

      expect(results, isEmpty);
      expect(find.text('Ban co the hien lai tu ngay 25/12/2026.'), findsOneWidget);
    });

    Widget mineHost(_FakeRepo repo, List<MyOffer> list) => ProviderScope(
          overrides: [
            offerRepositoryProvider.overrideWithValue(repo),
            myOffersProvider.overrideWith((ref) async => list),
            offerEligibilityProvider.overrideWith((ref) async => _elig()),
          ],
          child: const MaterialApp(
            home: Scaffold(body: SingleChildScrollView(child: MyOffersSection())),
          ),
        );

    testWidgets('Đăng ký của tôi: hiện đang mở + kết quả gần nhất, hủy có hỏi lại',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await tester.pumpWidget(mineHost(repo, [
        _mine(id: 'a', status: OfferStatuses.accepted,
            scheduledAt: DateTime(2026, 12, 23, 8, 30)),
        _mine(id: 'b', status: OfferStatuses.declined, canCancel: false,
            reason: 'Bệnh viện đã đủ máu nhóm này', hospital: 'BV Nhân dân'),
        _mine(id: 'c', status: OfferStatuses.expired, canCancel: false,
            hospital: 'BV Cũ'),
      ]));
      await tester.pumpAndSettle();

      expect(find.text('Đăng ký hiến của bạn'), findsOneWidget);
      expect(find.text('Hẹn 08:30 · 23/12'), findsOneWidget);
      expect(find.text('Đã hẹn'), findsOneWidget);
      expect(find.text('Lý do: Bệnh viện đã đủ máu nhóm này'), findsOneWidget);
      expect(find.text('BV Cũ'), findsNothing);   // chi mot ket qua gan nhat

      await tester.tap(find.text('Hủy đăng ký'));
      await tester.pumpAndSettle();
      expect(find.textContaining('sẽ được báo là bạn không đến'), findsOneWidget);
      await tester.tap(find.text('Giữ lại'));
      await tester.pumpAndSettle();
      expect(repo.log, isEmpty);

      await tester.tap(find.text('Hủy đăng ký').first);
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(TextButton, 'Hủy đăng ký'));
      await tester.pumpAndSettle();
      expect(repo.log, ['cancel:a']);
      expect(find.text('Đã hủy đăng ký hiến máu.'), findsOneWidget);
    });

    testWidgets('Chưa đăng ký lần nào thì không chiếm chỗ',
        (WidgetTester tester) async {
      await tester.pumpWidget(mineHost(_FakeRepo(), const []));
      await tester.pumpAndSettle();
      expect(find.text('Đăng ký hiến của bạn'), findsNothing);
    });
  });

  // -------------------------------------------------------------------
  group('Bệnh viện', () {
    Future<void> openInbox(WidgetTester tester, _FakeRepo repo,
        List<InboxOffer> list, {DateTime? now}) async {
      tester.view.physicalSize = const Size(1080, 2600);
      tester.view.devicePixelRatio = 2.5;
      addTearDown(tester.view.reset);

      await tester.pumpWidget(ProviderScope(
        overrides: [
          offerRepositoryProvider.overrideWithValue(repo),
          offersInboxProvider.overrideWith((ref) async => list),
          bloodTestRepositoryProvider.overrideWithValue(_WrongGroupRepo()),
          offerDeclineReasonsProvider.overrideWith((ref) async => const [
                OfferDeclineReason(code: 'EnoughStock', text: 'Bệnh viện đã đủ máu nhóm này'),
                OfferDeclineReason(code: 'Other', text: 'Lý do khác'),
              ]),
        ],
        child: MaterialApp(home: OffersInboxScreen(now: now ?? DateTime(2026, 12, 23, 6))),
      ));
      await tester.pumpAndSettle();
    }

    testWidgets('Chia nhóm việc cần làm; trống thì có hướng dẫn',
        (WidgetTester tester) async {
      await openInbox(tester, _FakeRepo(), [
        _inbox(id: 'p'),
        _inbox(id: 'a', status: OfferStatuses.accepted,
            scheduledAt: DateTime(2026, 12, 23, 8)),
        _inbox(id: 'c', status: OfferStatuses.completed, donationId: 'don-1'),
      ]);

      expect(find.text('Chờ xác nhận (1)'), findsOneWidget);
      expect(find.text('Đã hẹn (1)'), findsOneWidget);
      expect(find.text('Vừa hiến (1)'), findsOneWidget);
      expect(find.text('Nhận lịch'), findsOneWidget);
      expect(find.text('Đã hiến'), findsWidgets);
      expect(find.text('Ghi nhóm máu xét nghiệm'), findsOneWidget);
      expect(find.textContaining('30 tuổi · đã hiến 2 lần · 0901234567'),
          findsNWidgets(3));
    });

    testWidgets('Ghi nhóm máu sai nhóm từ hộp thư: cảnh báo bằng hộp thoại',
        (WidgetTester tester) async {
      await openInbox(tester, _FakeRepo(), [
        _inbox(id: 'c', status: OfferStatuses.completed, donationId: 'don-1'),
      ]);
      await tester.tap(find.text('Ghi nhóm máu xét nghiệm'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Lưu kết quả'));
      await tester.pumpAndSettle();
      expect(find.byType(AlertDialog), findsOneWidget);
      expect(find.textContaining('mở lại'), findsOneWidget);
    });

    testWidgets('Hộp thư trống thì có hướng dẫn', (WidgetTester tester) async {
      await openInbox(tester, _FakeRepo(), const []);
      expect(find.textContaining('Chưa có người hiến nào đăng ký'), findsOneWidget);
    });

    testWidgets('Màn hẹp 360 dp: thẻ đã hẹn không tràn', (WidgetTester tester) async {
      await openInbox(tester, _FakeRepo(), [
        _inbox(id: 'a', status: OfferStatuses.accepted,
            scheduledAt: DateTime(2026, 12, 23, 8), requests: _requests),
      ]);
      tester.view.physicalSize = const Size(900, 2400);   // 360 dp
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
      expect(find.text('Gọi người hiến'), findsOneWidget);
      expect(find.text('Hủy lịch'), findsOneWidget);
    });

    testWidgets('Nhận lịch: chọn giờ trong khung rồi gửi đúng giờ',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await openInbox(tester, repo, [_inbox(id: 'p')]);

      await tester.tap(find.text('Nhận lịch'));
      await tester.pumpAndSettle();
      expect(find.text('07:30'), findsOneWidget);
      expect(find.text('11:00'), findsOneWidget);
      expect(find.text('11:30'), findsNothing);

      await tester.tap(find.text('09:00'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(Expanded, 'Nhận lịch').last);
      await tester.pumpAndSettle();

      expect(repo.log, ['accept:p:${DateTime(2026, 12, 23, 9).toIso8601String()}']);
      expect(find.textContaining('Đã hẹn Người p lúc 09:00'), findsOneWidget);
    });

    testWidgets('Người hiến không còn đủ điều kiện: khoá Nhận lịch, hiện lý do',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await openInbox(tester, repo, [
        _inbox(id: 'p', eligible: false,
            reason: 'Nguoi hien dang tren duong toi mot ca cap cuu.'),
      ]);

      expect(find.text('Nguoi hien dang tren duong toi mot ca cap cuu.'),
          findsOneWidget);
      await tester.tap(find.text('Nhận lịch'));
      await tester.pumpAndSettle();
      expect(find.text('Nhận lịch hiến máu'), findsNothing);
      expect(repo.log, isEmpty);
    });

    testWidgets('Từ chối: phải chọn lý do, gửi đúng mã',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await openInbox(tester, repo, [_inbox(id: 'p')]);

      await tester.tap(find.text('Từ chối'));
      await tester.pumpAndSettle();
      expect(find.text('Từ chối đăng ký?'), findsOneWidget);

      // Chua chon ly do: nut Tu choi trong bang bi khoa
      await tester.tap(find.widgetWithText(Expanded, 'Từ chối').last);
      await tester.pumpAndSettle();
      expect(repo.log, isEmpty);

      await tester.tap(find.text('Bệnh viện đã đủ máu nhóm này'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(Expanded, 'Từ chối').last);
      await tester.pumpAndSettle();
      expect(repo.log, ['decline:p:EnoughStock']);
    });

    testWidgets('Đã hiến: mặc định tính vào yêu cầu gấp nhất, đổi được',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await openInbox(tester, repo, [
        _inbox(id: 'a', status: OfferStatuses.accepted,
            scheduledAt: DateTime(2026, 12, 23, 8), requests: _requests),
      ]);

      await tester.tap(find.widgetWithText(Expanded, 'Đã hiến').first);
      await tester.pumpAndSettle();
      expect(find.text('Xác nhận đã hiến'), findsOneWidget);
      expect(find.textContaining('Yêu cầu O+ · còn thiếu 2'), findsOneWidget);
      await tester.tap(find.widgetWithText(Expanded, 'Đã hiến').last);
      await tester.pumpAndSettle();
      expect(repo.log, ['complete:a:r-urgent']);
      expect(find.text('Đã ghi nhận lần hiến — yêu cầu đã đủ máu.'), findsOneWidget);
    });

    testWidgets('Đã hiến không tính vào yêu cầu nào',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      await openInbox(tester, repo, [
        _inbox(id: 'a', status: OfferStatuses.accepted,
            scheduledAt: DateTime(2026, 12, 23, 8), requests: _requests),
      ]);

      await tester.tap(find.widgetWithText(Expanded, 'Đã hiến').first);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Không tính vào yêu cầu nào (nhập kho)'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(Expanded, 'Đã hiến').last);
      await tester.pumpAndSettle();
      expect(repo.log, ['complete:a:null']);
      expect(find.textContaining('Ghi nhóm máu xét nghiệm khi có kết quả'),
          findsOneWidget);
    });

    testWidgets('Không đến: khoá trước giờ hẹn, sau giờ hẹn thì hỏi lại rồi gửi',
        (WidgetTester tester) async {
      final repo = _FakeRepo();
      final InboxOffer a = _inbox(id: 'a', status: OfferStatuses.accepted,
          scheduledAt: DateTime(2026, 12, 23, 8));

      await openInbox(tester, repo, [a], now: DateTime(2026, 12, 23, 7));
      await tester.tap(find.text('Không đến'));
      await tester.pumpAndSettle();
      expect(find.text('Đánh dấu không đến?'), findsNothing);

      await openInbox(tester, repo, [a], now: DateTime(2026, 12, 23, 9));
      await tester.tap(find.text('Không đến'));
      await tester.pumpAndSettle();
      expect(find.text('Đánh dấu không đến?'), findsOneWidget);
      await tester.tap(find.widgetWithText(TextButton, 'Không đến'));
      await tester.pumpAndSettle();
      expect(repo.log, ['noshow:a']);
    });

    testWidgets('Ô trang chủ điều phối: số chờ xác nhận và lịch đã hẹn',
        (WidgetTester tester) async {
      int taps = 0;
      await tester.pumpWidget(MaterialApp(
        home: Scaffold(
          body: Column(children: [
            OffersTile(pending: 3, upcoming: 1, onTap: () => taps++),
            OffersTile(pending: 0, upcoming: 0, onTap: () {}),
          ]),
        ),
      ));

      expect(find.text('3 chờ xác nhận · 1 lịch đã hẹn'), findsOneWidget);
      expect(find.text('Chưa có đăng ký mới'), findsOneWidget);
      expect(find.text('3'), findsOneWidget);
      await tester.tap(find.text('Người hiến đăng ký').first);
      expect(taps, 1);
    });
  });
}
