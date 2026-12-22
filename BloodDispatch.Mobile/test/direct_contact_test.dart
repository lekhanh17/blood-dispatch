// =====================================================================
// Tinh nang A - lien he truc tiep nguoi hien (goi / SMS / Zalo).
//
// Chay rieng tep nay:  flutter test test/direct_contact_test.dart
// May chu va ung dung goi / SMS / Zalo duoc thay bang lop gia.
// =====================================================================

import 'package:blooddispatch_app/core/contact_launcher.dart';
import 'package:blooddispatch_app/models/donor.dart';
import 'package:blooddispatch_app/models/models.dart';
import 'package:blooddispatch_app/models/round.dart';
import 'package:blooddispatch_app/providers/detail_provider.dart';
import 'package:blooddispatch_app/providers/donor_provider.dart';
import 'package:blooddispatch_app/providers/register_provider.dart';
import 'package:blooddispatch_app/screens/direct_contact_bar.dart';
import 'package:blooddispatch_app/screens/direct_contact_consent.dart';
import 'package:blooddispatch_app/screens/register_screen.dart';
import 'package:blooddispatch_app/screens/request_detail_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

// ---------------------------------------------------------------------
// Lop gia
// ---------------------------------------------------------------------

/// Ghi lai thu tu cac buoc de kiem tra "ghi nhat ky truoc, mo app sau".
final List<String> _log = [];

class _FakeContactRepo extends ContactRepository {
  Object? fail;
  String phone = '0901 234 567';

  @override
  Future<ContactReveal> logContact(
      String requestId, String callId, String channel) async {
    _log.add('log:$requestId:$callId:$channel');
    if (fail != null) throw fail!;
    return ContactReveal(phone: phone, name: 'Nguyễn An');
  }
}

class _FakeLauncher extends ContactLauncher {
  _FakeLauncher({this.result = true});
  final bool result;
  final List<Uri> opened = [];

  @override
  Future<bool> open(Uri uri) async {
    _log.add('open:$uri');
    opened.add(uri);
    return result;
  }
}

class _FakeDonorRepo extends DonorRepository {
  final List<bool> sent = [];
  bool fail = false;

  @override
  Future<void> setDirectContact(bool allow) async {
    if (fail) throw Exception('Khong cap nhat duoc');
    sent.add(allow);
  }
}

// ---------------------------------------------------------------------
// Du lieu mau
// ---------------------------------------------------------------------

final BloodRequestModel _req = BloodRequestModel(
  id: 'req-1',
  hospitalName: 'Bệnh viện Chợ Rẫy',
  bloodGroupText: 'O+',
  unitsNeeded: 2,
  unitsFulfilled: 0,
  deadline: DateTime(2026, 12, 22, 14, 5),
  priority: 'Urgent',
  status: 'Open',
  escalationLevel: 1,
  totalCallsSent: 3,
  totalAccepted: 0,
  minutesRemaining: 180,
);

CallItem _call({
  String id = 'call-1',
  String status = 'Pending',
  String state = ContactStates.available,
  DateTime? availableAt,
  DateTime? sentAt,
  DateTime? lastAt,
  String? lastChannel,
  String? lastBy,
  String? contactName,
}) =>
    CallItem(
      id: id,
      donorId: 'd-$id',
      displayName: 'ND-${id.toUpperCase()}',
      bloodGroupText: 'O+',
      status: status,
      contactName: contactName,
      contactState: state,
      contactAvailableAt: availableAt,
      lastContactAt: lastAt,
      lastContactChannel: lastChannel,
      lastContactByName: lastBy,
      sentAt: sentAt ?? DateTime.now().subtract(const Duration(minutes: 8)),
      expiresAt: DateTime.now().add(const Duration(minutes: 30)),
      respondedAt: null,
      distanceKm: 2.4,
      travelTimeMinutes: 9,
      predictedProbability: 0.4,
      cost: 1,
      fatigueTerm: 0,
      rarityTerm: 0,
      distanceTerm: 0,
      availabilityTerm: 0,
      reason: null,
    );

Widget _host(Widget child,
        {required _FakeContactRepo repo, required _FakeLauncher launcher}) =>
    ProviderScope(
      overrides: [
        contactRepositoryProvider.overrideWithValue(repo),
        contactLauncherProvider.overrideWithValue(launcher),
      ],
      child: MaterialApp(
        home: Scaffold(body: SingleChildScrollView(child: child)),
      ),
    );

const DonorProfile _profile = DonorProfile(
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
);

void main() {
  setUpAll(() {
    // Khong tai phong chu tu mang trong luc kiem thu
    GoogleFonts.config.allowRuntimeFetching = false;
  });
  setUp(_log.clear);

  // -------------------------------------------------------------------
  group('Tao link goi / SMS / Zalo', () {
    test('Số điện thoại bỏ khoảng trắng, dấu chấm, gạch ngang; giữ dấu +', () {
      expect(normalizePhone(' 0901.234-567 '), '0901234567');
      expect(normalizePhone('+84 901 234 567'), '+84901234567');
      expect(phoneUri('0901 234 567').toString(), 'tel:0901234567');
    });

    test('SMS mã hoá nội dung: khoảng trắng là %20, giữ được tiếng Việt', () {
      final Uri u = smsUri('0901 234 567', 'Cần gấp máu O+');
      expect(u.scheme, 'sms');
      expect(u.toString(), startsWith('sms:0901234567?body='));
      expect(u.toString(), isNot(contains('+máu')));
      expect(u.toString(), contains('%20'));
      expect(Uri.decodeComponent(u.toString().split('body=').last),
          'Cần gấp máu O+');
    });

    test('Zalo: đổi 84xxx về 0xxx, giữ nguyên số 0xxx', () {
      expect(zaloUri('+84 901 234 567').toString(),
          'https://zalo.me/0901234567');
      expect(zaloUri('84901234567').toString(), 'https://zalo.me/0901234567');
      expect(zaloUri('0901234567').toString(), 'https://zalo.me/0901234567');
      // Dau so 084 khong phai ma quoc gia: khong doi
      expect(zaloUri('0841234567').toString(), 'https://zalo.me/0841234567');
    });

    test('Chọn đúng link theo kênh', () {
      expect(contactUri(ContactChannels.phone, '0901').scheme, 'tel');
      expect(contactUri(ContactChannels.sms, '0901', smsBody: 'x').scheme,
          'sms');
      expect(contactUri(ContactChannels.zalo, '0901').host, 'zalo.me');
    });

    test('Nội dung SMS có tên bệnh viện, nhóm máu và giờ hạn chót', () {
      final String s = directContactSms(
        hospitalName: 'Bệnh viện Chợ Rẫy',
        bloodGroupText: 'AB-',
        deadline: DateTime(2026, 12, 22, 9, 5),
      );
      expect(s, contains('Bệnh viện Chợ Rẫy'));
      expect(s, contains('AB-'));
      expect(s, contains('09:05 ngày 22/12'));
    });
  });

  // -------------------------------------------------------------------
  group('Đọc dữ liệu từ máy chủ', () {
    test('CallItem đọc trạng thái liên hệ và lần liên hệ gần nhất', () {
      final CallItem c = CallItem.fromJson({
        'id': 'c1',
        'donorId': 'd1',
        'displayName': 'ND-1',
        'bloodGroupText': 'O+',
        'status': 'Pending',
        'contactState': 'Waiting',
        'contactAvailableAt': '2026-12-22T03:15:00Z',
        'lastContactAt': '2026-12-22T03:20:00Z',
        'lastContactChannel': 'Zalo',
        'lastContactByName': 'Điều phối A',
        'sentAt': '2026-12-22T03:10:00Z',
        'expiresAt': '2026-12-22T03:55:00Z',
      });
      expect(c.contactState, ContactStates.waiting);
      expect(c.contactAvailableAt, DateTime.utc(2026, 12, 22, 3, 15));
      expect(c.lastContactChannel, 'Zalo');
      expect(c.lastContactByName, 'Điều phối A');
      expect(c.canContact, isFalse);
      expect(c.awaitingReply, isTrue);
    });

    test('Máy chủ cũ không gửi contactState thì coi như None', () {
      final CallItem c = CallItem.fromJson({
        'id': 'c1',
        'donorId': 'd1',
        'status': 'Pending',
        'sentAt': '2026-12-22T03:10:00Z',
        'expiresAt': '2026-12-22T03:55:00Z',
      });
      expect(c.contactState, ContactStates.none);
      expect(c.canContact, isFalse);
      expect(c.awaitingReply, isFalse);
    });

    test('Chỉ Visible và Available mới bấm liên hệ được', () {
      expect(_call(state: ContactStates.visible).canContact, isTrue);
      expect(_call(state: ContactStates.available).canContact, isTrue);
      for (final String s in [
        ContactStates.none,
        ContactStates.waiting,
        ContactStates.noConsent,
        ContactStates.noPhone,
      ]) {
        expect(_call(state: s).canContact, isFalse, reason: s);
      }
    });

    test('Danh sách "chưa trả lời": chỉ Pending còn hạn, cũ nhất lên đầu', () {
      final DateTime t = DateTime(2026, 12, 22, 10);
      final RequestDetail d = RequestDetail(
        request: _req,
        pendingCount: 3,
        acceptedCount: 1,
        donatedCount: 0,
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
            createdAt: t,
            expectedUnits: 1,
            requiredExpectedUnits: 1,
            totalCost: 1,
            acceptedCount: 1,
            calls: [
              _call(id: 'new', sentAt: t),
              _call(id: 'old', sentAt: t.subtract(const Duration(minutes: 5))),
              _call(id: 'gone', state: ContactStates.none),
              _call(
                  id: 'acc', status: 'Accepted', state: ContactStates.visible),
            ],
          ),
        ],
      );
      expect(d.awaitingReply.map((CallItem c) => c.id), ['old', 'new']);
    });

    test('Đăng ký gửi kèm lựa chọn đồng ý, mặc định là không', () {
      RegisterRequest r({bool? allow}) => RegisterRequest(
            fullName: 'A',
            email: 'a@b.c',
            phoneNumber: '0901',
            password: 'x',
            bloodGroup: 'O',
            rhFactor: 'Positive',
            gender: 'Male',
            dateOfBirth: DateTime(2000),
            weightKg: 60,
            latitude: 10.7,
            longitude: 106.6,
            addressText: 'Q5',
            allowDirectContact: allow ?? false,
          );
      expect(r().toJson()['allowDirectContact'], isFalse);
      expect(r(allow: true).toJson()['allowDirectContact'], isTrue);
    });

    test('Hồ sơ người hiến đọc cờ đồng ý, thiếu thì là không', () {
      final Map<String, dynamic> j = {
        'donorId': 'd1',
        'fullName': 'A',
        'age': 30,
        'weightKg': 60,
      };
      expect(DonorProfile.fromJson(j).allowDirectContact, isFalse);
      expect(
          DonorProfile.fromJson({...j, 'allowDirectContact': true})
              .allowDirectContact,
          isTrue);
    });
  });

  // -------------------------------------------------------------------
  group('Chữ gợi ý', () {
    test('Lần liên hệ gần nhất: gọi / nhắn, giờ, người liên hệ', () {
      final DateTime at = DateTime(2026, 12, 22, 10, 21);
      expect(
          lastContactLine(_call(
              lastAt: at, lastChannel: ContactChannels.zalo, lastBy: 'An')),
          'Đã nhắn Zalo lúc 10:21 · An');
      expect(
          lastContactLine(
              _call(lastAt: at, lastChannel: ContactChannels.phone)),
          'Đã gọi lúc 10:21');
      expect(lastContactLine(_call()), isNull);
    });

    test('Lý do chưa liên hệ được', () {
      expect(
          contactHint(_call(
              state: ContactStates.waiting,
              availableAt: DateTime(2026, 12, 22, 10, 5))),
          contains('10:05'));
      expect(contactHint(_call(state: ContactStates.noConsent)),
          contains('chưa cho phép'));
      expect(contactHint(_call(state: ContactStates.noPhone)),
          contains('chưa có số'));
      expect(contactHint(_call(state: ContactStates.available)), isNull);
      expect(contactHint(_call(state: ContactStates.none)), isNull);
    });
  });

  // -------------------------------------------------------------------
  group('Thanh Gọi / SMS / Zalo', () {
    testWidgets('Bấm Zalo: ghi nhật ký trên máy chủ TRƯỚC rồi mới mở Zalo',
        (WidgetTester tester) async {
      final repo = _FakeContactRepo();
      final launcher = _FakeLauncher();
      int refreshed = 0;
      await tester.pumpWidget(_host(
        DirectContactBar(
          requestId: 'req-1',
          request: _req,
          call: _call(),
          onRefresh: () => refreshed++,
        ),
        repo: repo,
        launcher: launcher,
      ));

      expect(find.text('Gọi'), findsOneWidget);
      expect(find.text('SMS'), findsOneWidget);
      expect(find.text('Zalo'), findsOneWidget);

      await tester.tap(find.text('Zalo'));
      await tester.pumpAndSettle();

      expect(_log, [
        'log:req-1:call-1:Zalo',
        'open:https://zalo.me/0901234567',
      ]);
      expect(refreshed, 1);
      expect(find.byType(SnackBar), findsNothing);
    });

    testWidgets('Bấm SMS: mở tin nhắn có sẵn nội dung của ca này',
        (WidgetTester tester) async {
      final launcher = _FakeLauncher();
      await tester.pumpWidget(_host(
        DirectContactBar(requestId: 'req-1', request: _req, call: _call()),
        repo: _FakeContactRepo(),
        launcher: launcher,
      ));

      await tester.tap(find.text('SMS'));
      await tester.pumpAndSettle();

      final Uri u = launcher.opened.single;
      expect(u.scheme, 'sms');
      final String body = Uri.decodeComponent(u.toString().split('body=').last);
      expect(body, contains('Bệnh viện Chợ Rẫy'));
      expect(body, contains('O+'));
    });

    testWidgets('Máy không mở được app: hiện số để tự gọi',
        (WidgetTester tester) async {
      await tester.pumpWidget(_host(
        DirectContactBar(requestId: 'req-1', request: _req, call: _call()),
        repo: _FakeContactRepo(),
        launcher: _FakeLauncher(result: false),
      ));

      await tester.tap(find.text('Gọi'));
      await tester.pumpAndSettle();

      expect(find.textContaining('0901 234 567'), findsOneWidget);
    });

    testWidgets('Máy chủ từ chối (409): báo lý do, KHÔNG mở app, vẫn tải lại',
        (WidgetTester tester) async {
      final repo = _FakeContactRepo()
        ..fail = Exception('Nguoi hien chua dong y cho lien he truc tiep.');
      final launcher = _FakeLauncher();
      int refreshed = 0;
      await tester.pumpWidget(_host(
        DirectContactBar(
          requestId: 'req-1',
          request: _req,
          call: _call(),
          onRefresh: () => refreshed++,
        ),
        repo: repo,
        launcher: launcher,
      ));

      await tester.tap(find.text('Gọi'));
      await tester.pumpAndSettle();

      expect(launcher.opened, isEmpty);
      expect(find.text('Nguoi hien chua dong y cho lien he truc tiep.'),
          findsOneWidget);
      expect(refreshed, 1);
    });

    testWidgets('Đang chờ: chỉ hiện lý do, không có nút',
        (WidgetTester tester) async {
      await tester.pumpWidget(_host(
        DirectContactBar(
          requestId: 'req-1',
          request: _req,
          call: _call(
              state: ContactStates.waiting,
              availableAt: DateTime(2026, 12, 22, 10, 5)),
        ),
        repo: _FakeContactRepo(),
        launcher: _FakeLauncher(),
      ));

      expect(find.text('Gọi'), findsNothing);
      expect(find.textContaining('10:05'), findsOneWidget);
    });

    testWidgets('Không liên hệ và chưa từng liên hệ: không vẽ gì',
        (WidgetTester tester) async {
      await tester.pumpWidget(_host(
        DirectContactBar(
            requestId: 'req-1',
            request: _req,
            call: _call(state: ContactStates.none)),
        repo: _FakeContactRepo(),
        launcher: _FakeLauncher(),
      ));

      expect(find.byType(Text), findsNothing);
    });

    testWidgets('Đã liên hệ trước đó: hiện dòng "Đã gọi lúc..."',
        (WidgetTester tester) async {
      await tester.pumpWidget(_host(
        DirectContactBar(
          requestId: 'req-1',
          request: _req,
          call: _call(
              state: ContactStates.none,
              lastAt: DateTime(2026, 12, 22, 9, 40),
              lastChannel: ContactChannels.phone,
              lastBy: 'An'),
        ),
        repo: _FakeContactRepo(),
        launcher: _FakeLauncher(),
      ));

      expect(find.text('Đã gọi lúc 09:40 · An'), findsOneWidget);
      expect(find.text('Gọi'), findsNothing);
    });
  });

  // -------------------------------------------------------------------
  testWidgets('Thẻ "Chưa trả lời" liệt kê người chờ với mã che và thời gian',
      (WidgetTester tester) async {
    await tester.pumpWidget(_host(
      AwaitingReplyCard(
        requestId: 'req-1',
        request: _req,
        calls: [
          _call(id: 'a'),
          _call(id: 'b', state: ContactStates.noConsent),
        ],
      ),
      repo: _FakeContactRepo(),
      launcher: _FakeLauncher(),
    ));

    expect(find.text('Chưa trả lời (2)'), findsOneWidget);
    expect(find.text('ND-A'), findsOneWidget);
    expect(find.text('ND-B'), findsOneWidget);
    expect(find.textContaining('8 phút trước'), findsNWidgets(2));
    expect(find.text('Gọi'), findsOneWidget); // chi nguoi a
    expect(find.textContaining('chưa cho phép'), findsOneWidget);
  });

  test('"vừa xong" / "n phút trước"', () {
    final DateTime now = DateTime(2026, 12, 22, 10);
    expect(minutesAgoText(now.subtract(const Duration(seconds: 30)), now),
        'vừa xong');
    expect(minutesAgoText(now.subtract(const Duration(minutes: 1)), now),
        '1 phút trước');
    expect(minutesAgoText(now.subtract(const Duration(minutes: 7)), now),
        '7 phút trước');
  });

  // -------------------------------------------------------------------
  testWidgets('Đăng ký bước 2 có ô đồng ý, mặc định TẮT, bấm thì bật',
      (WidgetTester tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    tester.view.devicePixelRatio = 2.5;
    addTearDown(tester.view.reset);

    await tester.pumpWidget(
        const ProviderScope(child: MaterialApp(home: RegisterScreen())));
    await tester.pumpAndSettle();

    // Buoc 1: ho ten, email, so dien thoai, mat khau, nhap lai
    final Finder fields = find.byType(TextField);
    await tester.enterText(fields.at(0), 'Nguyễn Văn A');
    await tester.enterText(fields.at(1), 'a@example.com');
    await tester.enterText(fields.at(2), '0901234567');
    await tester.enterText(fields.at(3), 'matkhau123');
    await tester.enterText(fields.at(4), 'matkhau123');
    await tester.tap(find.text('Tiếp tục'));
    await tester.pumpAndSettle();

    await tester.scrollUntilVisible(
        find.text(directContactConsentTitle), 200,
        scrollable: find.byType(Scrollable).first);
    final Finder sw = find.descendant(
        of: find.byType(DirectContactConsentTile),
        matching: find.byType(Switch));
    expect(tester.widget<Switch>(sw).value, isFalse);

    await tester.tap(sw);
    await tester.pumpAndSettle();
    expect(tester.widget<Switch>(sw).value, isTrue);
  });

  // -------------------------------------------------------------------
  group('Người hiến bật / tắt đồng ý', () {
    Widget app(_FakeDonorRepo repo, DonorProfile p, {void Function()? onLoad}) =>
        ProviderScope(
          overrides: [
            donorRepositoryProvider.overrideWithValue(repo),
            donorProfileProvider.overrideWith((ref) async {
              onLoad?.call();
              return p;
            }),
          ],
          child: MaterialApp(
            home: Scaffold(
              body: Consumer(
                builder: (BuildContext c, WidgetRef ref, _) =>
                    ref.watch(donorProfileProvider).maybeWhen(
                          data: (DonorProfile x) =>
                              DirectContactConsentCard(profile: x),
                          orElse: () => const SizedBox.shrink(),
                        ),
              ),
            ),
          ),
        );

    testWidgets('Bật: gửi lên máy chủ và tải lại hồ sơ',
        (WidgetTester tester) async {
      final repo = _FakeDonorRepo();
      int loads = 0;
      await tester.pumpWidget(app(repo, _profile, onLoad: () => loads++));
      await tester.pumpAndSettle();
      expect(loads, 1);

      final Switch sw = tester.widget(find.byType(Switch));
      expect(sw.value, isFalse);
      expect(find.text(directContactConsentTitle), findsOneWidget);

      await tester.tap(find.byType(Switch));
      await tester.pumpAndSettle();

      expect(repo.sent, [true]);
      expect(loads, 2);
    });

    testWidgets('Lỗi: báo lỗi, không đổi', (WidgetTester tester) async {
      final repo = _FakeDonorRepo()..fail = true;
      await tester.pumpWidget(app(repo, _profile));
      await tester.pumpAndSettle();

      await tester.tap(find.byType(Switch));
      await tester.pumpAndSettle();

      expect(repo.sent, isEmpty);
      expect(find.text('Khong cap nhat duoc'), findsOneWidget);
    });
  });
}
