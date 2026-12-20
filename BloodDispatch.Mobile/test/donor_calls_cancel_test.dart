// =====================================================================
// Muc 6.2 - nguoi hien bao huy sau khi da nhan loi (the "Loi goi").
//
// Chay rieng tep nay:  flutter test test/donor_calls_cancel_test.dart
// Du lieu may chu duoc thay bang provider gia, khong can mang hay backend.
// =====================================================================

import 'package:blooddispatch_app/models/donor.dart';
import 'package:blooddispatch_app/providers/donor_provider.dart';
import 'package:blooddispatch_app/screens/donor_calls_tab.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

/// Kho du lieu gia: ghi lai loi goi huy de kiem tra, khong goi mang.
class _FakeRepo extends DonorRepository {
  final List<(String callId, String reason)> cancelled = [];
  bool failCancel = false;

  @override
  Future<void> cancelCall(String callId, String reasonCode) async {
    if (failCancel) throw Exception('Chi huy duoc loi goi ban da nhan.');
    cancelled.add((callId, reasonCode));
  }
}

PendingCall _activeCall() => PendingCall(
      id: 'call-1',
      requestId: 'req-1',
      hospitalName: 'Bệnh viện Chợ Rẫy',
      hospitalAddress: '201B Nguyễn Chí Thanh',
      hospitalPhone: '02838554137',
      bloodGroupText: 'O+',
      priority: 'Urgent',
      deadline: DateTime.now().add(const Duration(hours: 2)),
      unitsStillNeeded: 1,
      distanceKm: 3.2,
      travelTimeMinutes: 12,
      sentAt: DateTime.now().subtract(const Duration(minutes: 10)),
      expiresAt: DateTime.now().add(const Duration(minutes: 35)),
      hospitalLatitude: 10.757,
      hospitalLongitude: 106.66,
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

const List<CancelReason> _reasons = [
  CancelReason(code: 'Busy', text: 'Kẹt việc đột xuất'),
  CancelReason(code: 'Traffic', text: 'Không kịp đến (kẹt xe, đường xa)'),
];

Widget _app(_FakeRepo repo, {required List<PendingCall> active}) =>
    ProviderScope(
      overrides: [
        donorRepositoryProvider.overrideWithValue(repo),
        donorProfileProvider.overrideWith((ref) async => _me),
        pendingCallsProvider.overrideWith((ref) async => const <PendingCall>[]),
        activeCallsProvider.overrideWith((ref) async => active),
        cancelReasonsProvider.overrideWith((ref) async => _reasons),
        callHistoryProvider
            .overrideWith((ref) async => const <CallHistoryEntry>[]),
      ],
      child: const MaterialApp(home: Scaffold(body: DonorCallsTab())),
    );

void main() {
  setUpAll(() {
    // Khong tai phong chu tu mang trong luc kiem thu
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('Đang trên đường đến: hiện thẻ, không hiện "chưa có ca nào"',
      (WidgetTester tester) async {
    await tester.pumpWidget(_app(_FakeRepo(), active: [_activeCall()]));
    await tester.pumpAndSettle();

    expect(find.text('Bạn đang trên đường đến'), findsOneWidget);
    expect(find.text('Bệnh viện Chợ Rẫy'), findsOneWidget);
    expect(find.text('Không đến được'), findsOneWidget);
    expect(find.text('Chỉ đường'), findsOneWidget);
    expect(find.textContaining('Hiện chưa có ca nào'), findsNothing);
  });

  testWidgets('Không có lời gọi đã nhận thì không hiện phần đang đến',
      (WidgetTester tester) async {
    await tester.pumpWidget(_app(_FakeRepo(), active: const []));
    await tester.pumpAndSettle();

    expect(find.text('Bạn đang trên đường đến'), findsNothing);
    expect(find.textContaining('Hiện chưa có ca nào'), findsOneWidget);
  });

  testWidgets('Phải chọn lý do mới bấm được Báo hủy, rồi gửi đúng mã',
      (WidgetTester tester) async {
    final repo = _FakeRepo();
    await tester.pumpWidget(_app(repo, active: [_activeCall()]));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Không đến được'));
    await tester.pumpAndSettle();

    expect(find.text('Báo không đến được?'), findsOneWidget);
    expect(find.text('Kẹt việc đột xuất'), findsOneWidget);

    // Chua chon ly do: bam Bao huy khong lam gi
    await tester.tap(find.text('Báo hủy'));
    await tester.pumpAndSettle();
    expect(repo.cancelled, isEmpty);
    expect(find.text('Báo không đến được?'), findsOneWidget);

    await tester.tap(find.text('Không kịp đến (kẹt xe, đường xa)'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Báo hủy'));
    await tester.pumpAndSettle();

    expect(repo.cancelled, [('call-1', 'Traffic')]);
    expect(find.textContaining('Đã báo hủy'), findsOneWidget);
  });

  testWidgets('Bấm "Vẫn sẽ đến" thì không gửi gì',
      (WidgetTester tester) async {
    final repo = _FakeRepo();
    await tester.pumpWidget(_app(repo, active: [_activeCall()]));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Không đến được'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Kẹt việc đột xuất'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Vẫn sẽ đến'));
    await tester.pumpAndSettle();

    expect(repo.cancelled, isEmpty);
    expect(find.text('Báo không đến được?'), findsNothing);
  });

  testWidgets('Máy chủ từ chối thì hiện đúng thông báo lỗi',
      (WidgetTester tester) async {
    final repo = _FakeRepo()..failCancel = true;
    await tester.pumpWidget(_app(repo, active: [_activeCall()]));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Không đến được'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Kẹt việc đột xuất'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Báo hủy'));
    await tester.pumpAndSettle();

    expect(find.text('Chi huy duoc loi goi ban da nhan.'), findsOneWidget);
  });
}
