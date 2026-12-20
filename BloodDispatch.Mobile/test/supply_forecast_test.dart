// =====================================================================
// Muc 6.8 - canh bao sap thieu mau (so ngay cung ung).
//
// Chay rieng tep nay:  flutter test test/supply_forecast_test.dart
// =====================================================================

import 'package:blooddispatch_app/models/dispatcher_home.dart';
import 'package:blooddispatch_app/models/inventory.dart';
import 'package:blooddispatch_app/providers/dispatcher_home_provider.dart';
import 'package:blooddispatch_app/providers/inventory_provider.dart';
import 'package:blooddispatch_app/screens/dispatcher_dashboard_screen.dart';
import 'package:blooddispatch_app/screens/inventory_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

// ---------------------------------------------------------------------
// JSON gia, cung hinh dang may chu
// ---------------------------------------------------------------------

Map<String, dynamic> _group(String g, String rh, String text,
        {int units = 0,
        double avg = 0,
        num? days,
        String status = 'NoData'}) =>
    {
      'bloodGroup': g,
      'rhFactor': rh,
      'bloodGroupText': text,
      'unitsAvailable': units,
      'expiringSoonUnits': 0,
      'expiredUnits': 0,
      'nearestExpiry': null,
      'lots': const <dynamic>[],
      'avgDailyUse': avg,
      'daysOfSupply': days,
      'supplyStatus': status,
    };

Map<String, dynamic> _inventoryJson({bool enough = true, int history = 40}) => {
      'hospitalId': 'h1',
      'hospitalName': 'Bệnh viện Chợ Rẫy',
      'items': const <dynamic>[],
      'expiredUnits': 0,
      'enoughHistory': enough,
      'historyDays': history,
      'forecastWindowDays': enough ? 28 : history,
      'components': [
        {
          'component': 'RedCells',
          'componentText': 'Khối hồng cầu',
          'shelfLifeDays': 42,
          'expiringSoonDays': 7,
          'shortageDays': 7,
          'watchDays': 14,
          'unitsAvailable': 9,
          'expiringSoonUnits': 0,
          'expiredUnits': 0,
          'groups': [
            _group('O', 'Positive', 'O+',
                units: 3, avg: 2, days: 1.5, status: enough ? 'Shortage' : 'NoData'),
            _group('A', 'Positive', 'A+',
                units: 6, avg: 0.5, days: 12, status: enough ? 'Watch' : 'NoData'),
            _group('B', 'Positive', 'B+',
                units: 40, avg: 1, days: 40, status: enough ? 'Ok' : 'NoData'),
            _group('AB', 'Positive', 'AB+',
                units: 5, status: enough ? 'NoUsage' : 'NoData'),
          ],
        },
      ],
    };

class _FakeInventory extends InventoryRepository {
  _FakeInventory({this.enough = true});

  final bool enough;

  @override
  Future<Inventory> fetch() async => Inventory.fromJson(_inventoryJson(enough: enough));
}

Map<String, dynamic> _alert(String text, String comp, String compText,
        {int units = 3, num days = 1.5, String status = 'Shortage'}) =>
    {
      'bloodGroupText': text,
      'component': comp,
      'componentText': compText,
      'unitsAvailable': units,
      'avgDailyUse': 2,
      'daysOfSupply': days,
      'status': status,
    };

DispatcherHome _home({List<Map<String, dynamic>> alerts = const []}) =>
    DispatcherHome.fromJson({
      'hospitalId': 'h1',
      'hospitalName': 'Bệnh viện Chợ Rẫy',
      'stats': {
        'openRequests': 0,
        'donorsOnTheWay': 0,
        'unitsCollectedToday': 0,
        'callsSentToday': 0,
      },
      'actionItems': const <dynamic>[],
      'inventory': const <dynamic>[],
      'lowStockUnits': 5,
      'supplyAlerts': alerts,
      'supplyForecastReady': true,
    });

InventoryGroup _g({double? days, String status = SupplyStatus.ok, double avg = 1}) =>
    InventoryGroup(
      bloodGroup: 'O',
      rhFactor: 'Positive',
      bloodGroupText: 'O+',
      unitsAvailable: 3,
      expiringSoonUnits: 0,
      expiredUnits: 0,
      nearestExpiry: null,
      lots: const <InventoryLot>[],
      avgDailyUse: avg,
      daysOfSupply: days,
      supplyStatus: status,
    );

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  // -------------------------------------------------------------------
  group('Đọc JSON', () {
    test('Nhóm kho đọc mức dùng, số ngày (kể cả số nguyên) và trạng thái', () {
      final InventoryGroup g = InventoryGroup.fromJson(
          _group('O', 'Positive', 'O+', units: 3, avg: 2, days: 2, status: 'Shortage'));
      expect(g.avgDailyUse, 2.0);
      expect(g.daysOfSupply, 2.0);
      expect(g.supplyStatus, SupplyStatus.shortage);
    });

    test('Máy chủ cũ không trả trường mới thì về mặc định an toàn', () {
      final InventoryGroup g = InventoryGroup.fromJson({
        'bloodGroup': 'O',
        'rhFactor': 'Positive',
        'bloodGroupText': 'O+',
        'unitsAvailable': 3,
      });
      expect(g.daysOfSupply, isNull);
      expect(g.avgDailyUse, 0);
      expect(g.supplyStatus, SupplyStatus.noData);

      final Inventory inv = Inventory.fromJson({
        'hospitalId': 'h1',
        'hospitalName': 'X',
        'items': const <dynamic>[],
      });
      expect(inv.enoughHistory, isFalse);
      expect(inv.historyDays, 0);

      final DispatcherHome h = DispatcherHome.fromJson({
        'hospitalId': 'h1',
        'hospitalName': 'X',
        'stats': const <String, dynamic>{},
        'actionItems': const <dynamic>[],
        'inventory': const <dynamic>[],
      });
      expect(h.supplyAlerts, isEmpty);
      expect(h.supplyForecastReady, isFalse);
    });

    test('Kho và chế phẩm đọc ngưỡng và độ dài lịch sử', () {
      final Inventory inv = Inventory.fromJson(_inventoryJson(enough: false, history: 9));
      expect(inv.enoughHistory, isFalse);
      expect(inv.historyDays, 9);
      expect(inv.forecastWindowDays, 9);
      final InventoryComponent c = inv.component('RedCells')!;
      expect(c.shortageDays, 7);
      expect(c.watchDays, 14);
    });

    test('Cảnh báo trên trang chủ đọc đủ trường', () {
      final DispatcherHome h = _home(alerts: [
        _alert('O+', 'Platelets', 'Khối tiểu cầu', units: 2, days: 1),
        _alert('A+', 'RedCells', '', days: 10.5, status: 'Watch'),
      ]);
      expect(h.supplyForecastReady, isTrue);
      expect(h.supplyAlerts, hasLength(2));
      final SupplyAlert a = h.supplyAlerts.first;
      expect(a.component, 'Platelets');
      expect(a.unitsAvailable, 2);
      expect(a.daysOfSupply, 1.0);
      expect(a.isShortage, isTrue);
      expect(h.supplyAlerts[1].isShortage, isFalse);
      // Thieu chu tu may chu thi lay nhan san co.
      expect(h.supplyAlerts[1].componentLabel, isNotEmpty);
    });
  });

  // -------------------------------------------------------------------
  group('Chữ hiển thị', () {
    test('Số ngày: dấu phẩy thập phân, bỏ ",0", trên 60, hết', () {
      expect(formatSupplyDays(2.5), '~2,5 ngày');
      expect(formatSupplyDays(3), '~3 ngày');
      expect(formatSupplyDays(60), 'trên 60 ngày');
      expect(formatSupplyDays(59.9), '~59,9 ngày');
      expect(formatSupplyDays(0), 'đã hết');
    });

    test('Dòng cung ứng của nhóm', () {
      expect(supplyLine(_g(days: 1.5, status: SupplyStatus.shortage, avg: 2)),
          'Sắp thiếu · Đủ ~1,5 ngày · dùng 2/ngày');
      expect(supplyLine(_g(days: 12, status: SupplyStatus.watch, avg: 0.5)),
          'Đủ ~12 ngày · dùng 0,5/ngày');
      expect(supplyLine(_g(days: 40, status: SupplyStatus.ok)), 'Đủ ~40 ngày · dùng 1/ngày');
      expect(supplyLine(_g(days: 0, status: SupplyStatus.shortage, avg: 3)),
          'Sắp thiếu · Đã hết · dùng 3/ngày');
      // Khong co gi de noi thi khong ve dong.
      expect(supplyLine(_g(status: SupplyStatus.noData)), isNull);
      expect(supplyLine(_g(status: SupplyStatus.noUsage, avg: 0)), isNull);
      expect(supplyLine(_g(days: 5, status: SupplyStatus.noData)), isNull);
    });

    test('Ghi chú cách tính / lý do chưa dự báo', () {
      final Inventory ok = Inventory.fromJson(_inventoryJson());
      expect(forecastNote(ok, ok.component('RedCells')!),
          'Số ngày cung ứng tính theo mức dùng 28 ngày qua, từng thứ trong tuần. '
          'Dưới 7 ngày là sắp thiếu, dưới 14 ngày cần theo dõi.');
      final Inventory few = Inventory.fromJson(_inventoryJson(enough: false, history: 9));
      expect(forecastNote(few, few.component('RedCells')!),
          'Chưa dự báo số ngày cung ứng: cần ít nhất 14 ngày dữ liệu (hiện có 9 ngày).');
    });

    test('Ngày trên thẻ cảnh báo', () {
      final DispatcherHome h = _home(alerts: [
        _alert('O+', 'RedCells', 'Khối hồng cầu', days: 0),
        _alert('A+', 'RedCells', 'Khối hồng cầu', days: 4.5),
      ]);
      expect(supplyAlertDays(h.supplyAlerts[0]), 'Đã hết');
      expect(supplyAlertDays(h.supplyAlerts[1]), '~4,5 ngày');
    });
  });

  // -------------------------------------------------------------------
  testWidgets('Màn kho: mỗi nhóm hiện số ngày cung ứng, mức sắp thiếu tô đỏ',
      (WidgetTester tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [inventoryRepositoryProvider.overrideWithValue(_FakeInventory())],
      child: const MaterialApp(home: InventoryScreen()),
    ));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Hồng cầu'));
    await tester.pumpAndSettle();

    final Finder short = find.text('Sắp thiếu · Đủ ~1,5 ngày · dùng 2/ngày');
    await tester.scrollUntilVisible(short, 150, scrollable: find.byType(Scrollable).first);
    expect(short, findsOneWidget);
    expect(tester.widget<Text>(short).style?.color, const Color(0xFF9E0A0A));

    final Finder watch = find.text('Đủ ~12 ngày · dùng 0,5/ngày');
    await tester.scrollUntilVisible(watch, 150, scrollable: find.byType(Scrollable).first);
    expect(tester.widget<Text>(watch).style?.fontWeight, FontWeight.w700);

    final Finder ok = find.text('Đủ ~40 ngày · dùng 1/ngày');
    await tester.scrollUntilVisible(ok, 150, scrollable: find.byType(Scrollable).first);
    expect(tester.widget<Text>(ok).style?.fontWeight, isNot(FontWeight.w700));

    // Nhom khong ai dung: khong co dong so ngay.
    expect(find.textContaining('dùng 0/ngày'), findsNothing);
    expect(find.textContaining('dưới 14 ngày cần theo dõi'), findsOneWidget);
  });

  testWidgets('Màn kho: chưa đủ dữ liệu thì nói rõ và không hiện số ngày',
      (WidgetTester tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [
        inventoryRepositoryProvider.overrideWithValue(_FakeInventory(enough: false))
      ],
      child: const MaterialApp(home: InventoryScreen()),
    ));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Hồng cầu'));
    await tester.pumpAndSettle();

    expect(find.textContaining('cần ít nhất 14 ngày dữ liệu (hiện có 40 ngày)'),
        findsOneWidget);
    expect(find.textContaining('/ngày'), findsNothing);
  });

  testWidgets('Khối "Sắp thiếu máu": đếm, tô màu theo mức, chạm thì mở kho',
      (WidgetTester tester) async {
    int opened = 0;
    final DispatcherHome h = _home(alerts: [
      _alert('O+', 'Platelets', 'Khối tiểu cầu', units: 2, days: 1),
      _alert('A+', 'RedCells', 'Khối hồng cầu', units: 6, days: 10.5, status: 'Watch'),
    ]);
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(
        body: SupplyAlertSection(alerts: h.supplyAlerts, onOpen: () => opened++),
      ),
    ));

    expect(find.text('Sắp thiếu máu'), findsOneWidget);
    expect(find.text('2'), findsOneWidget);
    expect(find.text('Còn 2 đơn vị · Sắp thiếu'), findsOneWidget);
    expect(find.text('Còn 6 đơn vị · Cần theo dõi'), findsOneWidget);
    expect(tester.widget<Text>(find.text('~1 ngày')).style?.color, const Color(0xFF9E0A0A));
    expect(tester.widget<Text>(find.text('~10,5 ngày')).style?.color, const Color(0xFF000000));

    await tester.tap(find.text('Khối hồng cầu'));
    await tester.pumpAndSettle();
    expect(opened, 1);
  });

  testWidgets('Khối chỉ có mức theo dõi thì nhãn đếm không tô đỏ',
      (WidgetTester tester) async {
    final DispatcherHome h = _home(alerts: [
      _alert('A+', 'RedCells', 'Khối hồng cầu', days: 10.5, status: 'Watch'),
    ]);
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(body: SupplyAlertSection(alerts: h.supplyAlerts, onOpen: () {})),
    ));
    final Container pill = tester.widget<Container>(find
        .ancestor(of: find.text('1'), matching: find.byType(Container))
        .first);
    expect((pill.decoration as BoxDecoration).color, isNot(const Color(0xFFE60023)));
  });

  testWidgets('Trang chủ: có cảnh báo thì hiện khối, chạm mở màn kho; không có thì ẩn',
      (WidgetTester tester) async {
    Future<void> pump(DispatcherHome h) => tester.pumpWidget(ProviderScope(
          overrides: [
            dispatcherHomeProvider.overrideWith((ref) async => h),
            inventoryRepositoryProvider.overrideWithValue(_FakeInventory()),
          ],
          child: MaterialApp(
            home: Scaffold(body: DispatcherDashboardScreen(onOpenRequests: () {})),
          ),
        ));

    await pump(_home(alerts: [_alert('O+', 'RedCells', 'Khối hồng cầu')]));
    await tester.pumpAndSettle();
    final Finder title = find.text('Sắp thiếu máu');
    await tester.scrollUntilVisible(title, 150, scrollable: find.byType(Scrollable).first);
    expect(title, findsOneWidget);

    final Finder row = find.text('Còn 3 đơn vị · Sắp thiếu');
    await tester.scrollUntilVisible(row, 150, scrollable: find.byType(Scrollable).first);
    await tester.ensureVisible(row);
    await tester.pumpAndSettle();
    await tester.tap(row);
    await tester.pumpAndSettle();
    expect(find.byType(InventoryScreen), findsOneWidget);

    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('Trang chủ không có cảnh báo thì không có khối',
      (WidgetTester tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [dispatcherHomeProvider.overrideWith((ref) async => _home())],
      child: MaterialApp(
        home: Scaffold(body: DispatcherDashboardScreen(onOpenRequests: () {})),
      ),
    ));
    await tester.pumpAndSettle();
    // Danh sach dung lazy: cuon het xuong de chac chan khoi khong nam ngoai
    // vung da dung.
    await tester.drag(find.byType(Scrollable).first, const Offset(0, -4000));
    await tester.pumpAndSettle();
    expect(find.text('Không có việc gấp lúc này.'), findsOneWidget);
    expect(find.text('Sắp thiếu máu'), findsNothing);
    await tester.pumpWidget(const SizedBox());
  });
}
