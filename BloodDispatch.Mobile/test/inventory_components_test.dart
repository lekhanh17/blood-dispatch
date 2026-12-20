// =====================================================================
// Muc 6.4 - kho theo che pham va lo, chon che pham khi tao yeu cau,
// nhan gan tach o the loi goi.
//
// Chay rieng tep nay:  flutter test test/inventory_components_test.dart
// =====================================================================

import 'package:blooddispatch_app/core/widgets.dart';
import 'package:blooddispatch_app/models/blood_component.dart';
import 'package:blooddispatch_app/models/dispatcher_home.dart';
import 'package:blooddispatch_app/models/donor.dart';
import 'package:blooddispatch_app/models/inventory.dart';
import 'package:blooddispatch_app/models/models.dart';
import 'package:blooddispatch_app/providers/auth_provider.dart';
import 'package:blooddispatch_app/providers/donor_provider.dart';
import 'package:blooddispatch_app/providers/inventory_provider.dart';
import 'package:blooddispatch_app/providers/request_provider.dart';
import 'package:blooddispatch_app/screens/create_request_screen.dart';
import 'package:blooddispatch_app/screens/donor_calls_tab.dart';
import 'package:blooddispatch_app/screens/inventory_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

// ---------------------------------------------------------------------
// Du lieu kho gia (cung hinh dang JSON may chu)
// ---------------------------------------------------------------------

Map<String, dynamic> _group(String g, String rh, String text,
        {int units = 0, int soon = 0, int expired = 0, List<Map<String, dynamic>> lots = const []}) =>
    {
      'bloodGroup': g,
      'rhFactor': rh,
      'bloodGroupText': text,
      'unitsAvailable': units,
      'expiringSoonUnits': soon,
      'expiredUnits': expired,
      'nearestExpiry': lots.isEmpty ? null : lots.first['expiryDate'],
      'lots': lots,
    };

Map<String, dynamic> _component(String code, String text, int shelf, int soonDays,
        {Map<String, dynamic>? oPlus}) =>
    {
      'component': code,
      'componentText': text,
      'shelfLifeDays': shelf,
      'expiringSoonDays': soonDays,
      'unitsAvailable': oPlus?['unitsAvailable'] ?? 0,
      'expiringSoonUnits': oPlus?['expiringSoonUnits'] ?? 0,
      'expiredUnits': oPlus?['expiredUnits'] ?? 0,
      'groups': [
        oPlus ?? _group('O', 'Positive', 'O+'),
        _group('A', 'Positive', 'A+'),
      ],
    };

Map<String, dynamic> _inventoryJson({int platelets = 3}) => {
      'hospitalId': 'h1',
      'hospitalName': 'Bệnh viện Chợ Rẫy',
      'items': [
        {'bloodGroup': 'O', 'rhFactor': 'Positive', 'bloodGroupText': 'O+', 'unitsAvailable': 7},
      ],
      'expiredUnits': 2,
      'components': [
        _component('WholeBlood', 'Máu toàn phần', 35, 7,
            oPlus: _group('O', 'Positive', 'O+', units: 7, expired: 2, lots: [
              {'id': 'lot-old', 'units': 2, 'expiryDate': '2026-12-18', 'expired': true, 'daysLeft': -1},
              {'id': 'lot-1', 'units': 7, 'expiryDate': '2027-01-10', 'expired': false, 'daysLeft': 21},
            ])),
        _component('RedCells', 'Khối hồng cầu', 42, 7),
        _component('Platelets', 'Khối tiểu cầu', 5, 1,
            oPlus: _group('O', 'Positive', 'O+', units: platelets, soon: 1, lots: [
              {'id': 'lot-p', 'units': platelets, 'expiryDate': '2026-12-20', 'expired': false, 'daysLeft': 1},
            ])),
        _component('Plasma', 'Huyết tương tươi đông lạnh', 365, 30),
      ],
    };

class _FakeInventory extends InventoryRepository {
  final List<Map<String, Object?>> added = [];
  final List<Map<String, Object?>> adjusted = [];
  int discards = 0;

  @override
  Future<Inventory> fetch() async => Inventory.fromJson(_inventoryJson());

  @override
  Future<Inventory> addLot({
    required String bloodGroup,
    required String rhFactor,
    required String component,
    required int units,
    DateTime? expiryDate,
  }) async {
    added.add({'group': bloodGroup, 'rh': rhFactor, 'component': component, 'units': units, 'expiry': expiryDate});
    return Inventory.fromJson(_inventoryJson(platelets: 3 + units));
  }

  @override
  Future<Inventory> adjustLot(String lotId,
      {required int units, required int expectedUnits, required String reason}) async {
    adjusted.add({'lot': lotId, 'units': units, 'expected': expectedUnits, 'reason': reason});
    return Inventory.fromJson(_inventoryJson());
  }

  @override
  Future<Inventory> discardExpired() async {
    discards++;
    return Inventory.fromJson(_inventoryJson());
  }
}

Widget _inventoryApp(_FakeInventory repo) => ProviderScope(
      overrides: [inventoryRepositoryProvider.overrideWithValue(repo)],
      child: const MaterialApp(home: InventoryScreen()),
    );

Future<void> _tapVisible(WidgetTester tester, Finder f) async {
  if (f.evaluate().isEmpty) {
    await tester.scrollUntilVisible(f, 150, scrollable: find.byType(Scrollable).first);
  }
  await tester.ensureVisible(f);
  await tester.pumpAndSettle();
  await tester.tap(f);
  await tester.pumpAndSettle();
}

// ---------------------------------------------------------------------
// Tao yeu cau
// ---------------------------------------------------------------------

class _FakeAuth extends AuthNotifier {
  @override
  AuthState build() => const AuthState(
        status: AuthStatus.signedIn,
        user: AuthResult(
          userId: 'u1',
          donorId: null,
          hospitalId: 'h1',
          hospitalName: 'Bệnh viện Chợ Rẫy',
          fullName: 'Điều phối viên',
          email: 'dpv@example.com',
          roles: ['Dispatcher'],
          accessToken: 'x',
          refreshToken: 'y',
        ),
      );
}

class _FakeRequests extends RequestRepository {
  String? component;

  @override
  Future<BloodRequestModel> create({
    required String hospitalId,
    required String bloodGroup,
    required String rhFactor,
    String component = 'WholeBlood',
    required int unitsNeeded,
    required DateTime deadline,
    required String priority,
  }) async {
    this.component = component;
    return BloodRequestModel(
      id: 'r1',
      hospitalName: 'H',
      bloodGroupText: 'O+',
      component: component,
      unitsNeeded: unitsNeeded,
      unitsFulfilled: 0,
      deadline: deadline,
      priority: priority,
      status: 'Open',
      escalationLevel: 0,
      totalCallsSent: 0,
      totalAccepted: 0,
      minutesRemaining: 240,
    );
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  // -------------------------------------------------------------------
  group('Đọc JSON', () {
    test('Kho theo chế phẩm, lô và ngày không đổi múi giờ', () {
      final Inventory inv = Inventory.fromJson(_inventoryJson());
      expect(inv.components, hasLength(4));
      expect(inv.expiredUnits, 2);

      final InventoryComponent whole = inv.component(BloodComponents.wholeBlood)!;
      final InventoryGroup o = whole.groups.first;
      expect(o.unitsAvailable, 7);
      expect(o.lots.first.expired, isTrue);
      expect(o.lots.first.expiryDate, DateTime(2026, 12, 18));
      expect(o.lots[1].daysLeft, 21);
      expect(inv.component(BloodComponents.platelets)!.expiringSoonDays, 1);
      expect(inv.component('Unknown'), isNull);
    });

    test('Máy chủ cũ không có chế phẩm vẫn đọc được', () {
      final Inventory inv = Inventory.fromJson({
        'hospitalId': 'h1',
        'hospitalName': 'H',
        'items': [],
      });
      expect(inv.components, isEmpty);
      expect(inv.expiredUnits, 0);
    });

    test('Thiếu hoặc lạ chế phẩm thì coi là máu toàn phần', () {
      expect(BloodComponents.parse(null), BloodComponents.wholeBlood);
      expect(BloodComponents.parse('Bogus'), BloodComponents.wholeBlood);
      expect(BloodComponents.parse('Plasma'), BloodComponents.plasma);

      final ActionItem a = ActionItem.fromJson({
        'requestId': 'r',
        'bloodGroupText': 'O+',
        'component': 'Platelets',
        'componentText': 'Khối tiểu cầu',
        'deadline': '2026-12-20T12:00:00+07:00',
      });
      expect(a.isWholeBlood, isFalse);
      expect(a.componentLabel, 'Khối tiểu cầu');

      final PendingCall c = PendingCall.fromJson({
        'id': 'c',
        'requestId': 'r',
        'component': 'Platelets',
        'deadline': '2026-12-20T12:00:00+07:00',
        'sentAt': '2026-12-20T09:00:00+07:00',
        'expiresAt': '2026-12-20T09:45:00+07:00',
      });
      expect(c.component, BloodComponents.platelets);
      expect(c.isApheresis, isTrue);

      final BloodRequestModel r = BloodRequestModel.fromJson({
        'id': 'r',
        'deadline': '2026-12-20T12:00:00+07:00',
      });
      expect(r.isWholeBlood, isTrue);
      expect(r.componentLabel, 'Máu toàn phần');
    });
  });

  group('Chữ hiển thị', () {
    test('Nhãn hạn dùng của lô', () {
      expect(lotExpiryLabel(const InventoryLot(id: 'a', units: 1, expiryDate: null, expired: false, daysLeft: null)),
          'Chưa nhập hạn dùng');
      expect(lotExpiryLabel(InventoryLot(id: 'a', units: 1, expiryDate: DateTime(2026, 12, 18), expired: true, daysLeft: -1)),
          'Đã quá hạn (18/12/2026)');
      expect(lotExpiryLabel(InventoryLot(id: 'a', units: 1, expiryDate: DateTime(2026, 12, 19), expired: false, daysLeft: 0)),
          'Hết hạn cuối hôm nay (19/12/2026)');
      expect(lotExpiryLabel(InventoryLot(id: 'a', units: 1, expiryDate: DateTime(2027, 1, 10), expired: false, daysLeft: 21)),
          'Hạn 10/01/2027 · còn 21 ngày');
    });

    test('Dòng phụ của nhóm ưu tiên quá hạn rồi sắp hết hạn', () {
      InventoryGroup g({int units = 0, int soon = 0, int expired = 0, DateTime? nearest}) => InventoryGroup(
          bloodGroup: 'O', rhFactor: 'Positive', bloodGroupText: 'O+',
          unitsAvailable: units, expiringSoonUnits: soon, expiredUnits: expired,
          nearestExpiry: nearest, lots: const []);
      expect(groupSubtitle(g(units: 3, soon: 1, expired: 2)), '2 đơn vị đã quá hạn');
      expect(groupSubtitle(g(units: 3, soon: 1)), '1 đơn vị sắp hết hạn');
      expect(groupSubtitle(g()), 'Hết');
      expect(groupSubtitle(g(units: 3, nearest: DateTime(2027, 1, 10))), 'Hạn gần nhất 10/01');
      expect(groupSubtitle(g(units: 3)), 'Chưa nhập hạn dùng');
    });
  });

  // -------------------------------------------------------------------
  testWidgets('Đổi chế phẩm thì đổi số liệu; có lô quá hạn thì hiện cảnh báo',
      (WidgetTester tester) async {
    await tester.pumpWidget(_inventoryApp(_FakeInventory()));
    await tester.pumpAndSettle();

    expect(find.text('2 đơn vị đã quá hạn'), findsWidgets);
    expect(find.text('7 đơn vị'), findsOneWidget);

    await _tapVisible(tester, find.text('Tiểu cầu'));
    expect(find.text('3 đơn vị'), findsOneWidget);
    expect(find.text('1 đơn vị sắp hết hạn'), findsOneWidget);
  });

  testWidgets('Hủy lô quá hạn phải xác nhận rồi mới gọi máy chủ',
      (WidgetTester tester) async {
    final _FakeInventory repo = _FakeInventory();
    await tester.pumpWidget(_inventoryApp(repo));
    await tester.pumpAndSettle();

    await _tapVisible(tester, find.text('Hủy các lô quá hạn'));
    expect(find.text('Hủy 2 đơn vị đã quá hạn?'), findsOneWidget);
    await tester.tap(find.text('Để sau'));
    await tester.pumpAndSettle();
    expect(repo.discards, 0);

    await _tapVisible(tester, find.text('Hủy các lô quá hạn'));
    await tester.tap(find.text('Hủy các lô'));
    await tester.pumpAndSettle();
    expect(repo.discards, 1);
  });

  testWidgets('Nhập lô mới gửi đúng chế phẩm, nhóm, số đơn vị và hạn gợi ý',
      (WidgetTester tester) async {
    final _FakeInventory repo = _FakeInventory();
    await tester.pumpWidget(_inventoryApp(repo));
    await tester.pumpAndSettle();

    await _tapVisible(tester, find.text('Tiểu cầu'));
    await _tapVisible(tester, find.text('3 đơn vị'));        // mo nhom O+
    expect(find.text('Khối tiểu cầu'), findsWidgets);

    await tester.tap(find.text('Nhập lô mới'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const ValueKey<String>('lot-units')), '4');
    await tester.pumpAndSettle();
    await tester.tap(find.text('Nhập kho'));
    await tester.pumpAndSettle();

    final Map<String, Object?> a = repo.added.single;
    expect(a['component'], 'Platelets');
    expect(a['group'], 'O');
    expect(a['rh'], 'Positive');
    expect(a['units'], 4);
    final DateTime now = DateTime.now();
    expect(a['expiry'], DateTime(now.year, now.month, now.day).add(const Duration(days: 5)));

    // Bang lo ve lai ngay voi so moi tu may chu
    expect(find.text('7 đơn vị dùng được'), findsOneWidget);
  });

  testWidgets('Sửa lô: mặc định "Đã phát", tăng số phải chọn kiểm kê',
      (WidgetTester tester) async {
    final _FakeInventory repo = _FakeInventory();
    await tester.pumpWidget(_inventoryApp(repo));
    await tester.pumpAndSettle();

    await _tapVisible(tester, find.text('7 đơn vị'));        // mau toan phan O+
    await tester.tap(find.text('Sửa').last);                 // lo 7 don vi
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const ValueKey<String>('lot-new-units')), '9');
    await tester.pumpAndSettle();
    expect(find.textContaining('hãy chọn "Kiểm kê"'), findsOneWidget);
    await tester.tap(find.text('Lưu'));
    await tester.pumpAndSettle();
    expect(repo.adjusted, isEmpty);                          // nut Luu dang tat

    await tester.tap(find.text('Kiểm kê'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Lưu'));
    await tester.pumpAndSettle();

    expect(repo.adjusted.single, {'lot': 'lot-1', 'units': 9, 'expected': 7, 'reason': 'Adjusted'});
  });

  // -------------------------------------------------------------------
  testWidgets('Tạo yêu cầu: chọn huyết tương thì có giải thích và gửi đúng chế phẩm',
      (WidgetTester tester) async {
    final _FakeRequests repo = _FakeRequests();
    await tester.pumpWidget(ProviderScope(
      overrides: [
        authProvider.overrideWith(_FakeAuth.new),
        requestRepositoryProvider.overrideWithValue(repo),
      ],
      child: const MaterialApp(home: CreateRequestScreen()),
    ));
    await tester.pumpAndSettle();

    await _tapVisible(tester, find.text('Huyết tương'));
    expect(find.textContaining('nhóm AB dùng được cho mọi nhóm'), findsOneWidget);

    final Finder submit = find.byType(AppButton).last;
    await tester.ensureVisible(submit);
    await tester.pumpAndSettle();
    await tester.tap(submit);
    await tester.pumpAndSettle();

    expect(repo.component, 'Plasma');
  });

  // -------------------------------------------------------------------
  testWidgets('Lời gọi tiểu cầu cho người hiến biết là gạn tách',
      (WidgetTester tester) async {
    final PendingCall call = PendingCall(
      id: 'c1',
      requestId: 'r1',
      hospitalName: 'Bệnh viện Chợ Rẫy',
      hospitalAddress: '',
      hospitalPhone: null,
      bloodGroupText: 'O+',
      component: BloodComponents.platelets,
      priority: 'Urgent',
      deadline: DateTime.now().add(const Duration(hours: 2)),
      unitsStillNeeded: 1,
      distanceKm: 2,
      travelTimeMinutes: 8,
      sentAt: DateTime.now(),
      expiresAt: DateTime.now().add(const Duration(minutes: 30)),
    );

    await tester.pumpWidget(ProviderScope(
      overrides: [
        donorProfileProvider.overrideWith((ref) async => const DonorProfile(
              donorId: 'd1', fullName: 'A', bloodGroupText: 'O+', age: 30, weightKg: 60,
              addressText: '', isAvailable: true, healthEligible: true, lastDonationDate: null,
              totalDonations: 0, nextEligibleDate: null, eligibleNow: true,
              callsReceivedLast30Days: 0, latitude: null, longitude: null)),
        pendingCallsProvider.overrideWith((ref) async => [call]),
        activeCallsProvider.overrideWith((ref) async => const <PendingCall>[]),
        callHistoryProvider.overrideWith((ref) async => const <CallHistoryEntry>[]),
      ],
      child: const MaterialApp(home: Scaffold(body: DonorCallsTab())),
    ));
    await tester.pumpAndSettle();

    expect(find.text('Hiến tiểu cầu (gạn tách)'), findsOneWidget);
  });
}
