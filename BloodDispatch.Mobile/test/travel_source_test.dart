// =====================================================================
// Muc 6.6 - man ket qua dieu phoi noi ro so phut di chuyen lay tu dau.
//
// Chay rieng tep nay:  flutter test test/travel_source_test.dart
// =====================================================================

import 'package:blooddispatch_app/models/models.dart';
import 'package:blooddispatch_app/providers/request_provider.dart';
import 'package:blooddispatch_app/screens/dispatch_result_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

Map<String, dynamic> _resultJson({
  bool feasible = true,
  String? source,
  num? rush,
}) {
  final Map<String, dynamic> j = {
    'servedFromInventory': false,
    'isFeasible': feasible,
    'escalationLevel': 1,
    'escalationText': 'Cùng nhóm máu, bán kính 10 km',
    'hospitalLatitude': 10.757,
    'hospitalLongitude': 106.66,
    'searchRadiusMeters': 10000,
    'solverStatus': feasible ? 'OPTIMAL' : 'INFEASIBLE',
    'solverDurationMs': 12,
    'candidatePoolSize': 5,
    'eligibleCount': 5,
    'selectedCount': feasible ? 1 : 0,
    'expectedUnits': 1.2,
    'requiredExpectedUnits': 1.0,
    'totalCost': 0.5,
    'selected': feasible
        ? [
            {
              'donorId': 'd1',
              'callId': 'c1',
              'displayName': 'N***',
              'bloodGroupText': 'O+',
              'distanceKm': 2.2,
              'travelTimeMinutes': 6,
              'predictedProbability': 0.6,
              'cost': 0.5,
              'latitude': 10.757,
              'longitude': 106.68,
              'reason': 'gan',
            },
          ]
        : const <dynamic>[],
    'exclusionBreakdown': const <dynamic>[],
    'inventoryHints': const <dynamic>[],
    'message': null,
  };
  // Khong co khoa = may chu cu chua tra truong nay
  if (source != null) j['travelTimeSource'] = source;
  if (rush != null) j['rushHourFactor'] = rush;
  return j;
}

class _FakeRequests extends RequestRepository {
  _FakeRequests(this.json);

  final Map<String, dynamic> json;

  @override
  Future<DispatchResult> dispatch(String requestId) async =>
      DispatchResult.fromJson(json);
}

BloodRequestModel _request() => BloodRequestModel.fromJson({
  'id': 'r1',
  'hospitalName': 'Bệnh viện Chợ Rẫy',
  'bloodGroupText': 'O+',
  'component': 'WholeBlood',
  'unitsNeeded': 1,
  'unitsFulfilled': 0,
  'deadline': '2026-12-21T12:00:00+07:00',
  'priority': 'Urgent',
  'status': 'Open',
  'minutesRemaining': 120,
});

Future<void> _run(WidgetTester tester, Map<String, dynamic> json) async {
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        requestRepositoryProvider.overrideWithValue(_FakeRequests(json)),
      ],
      child: MaterialApp(home: DispatchResultScreen(request: _request())),
    ),
  );
  await tester.tap(find.text('Chạy thuật toán điều phối'));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('Đọc JSON', () {
    test('Đọc nguồn và hệ số giờ cao điểm (kể cả số nguyên)', () {
      final DispatchResult a = DispatchResult.fromJson(
        _resultJson(source: 'Road', rush: 1.5),
      );
      expect(a.travelTimeSource, TravelTimeSource.road);
      expect(a.rushHourFactor, 1.5);
      final DispatchResult b = DispatchResult.fromJson(
        _resultJson(source: 'Mixed', rush: 2),
      );
      expect(b.travelTimeSource, TravelTimeSource.mixed);
      expect(b.rushHourFactor, 2.0);
    });

    test(
      'Máy chủ cũ không trả trường mới thì coi như đường chim bay, không hệ số',
      () {
        final DispatchResult r = DispatchResult.fromJson(_resultJson());
        expect(r.travelTimeSource, TravelTimeSource.straightLine);
        expect(r.rushHourFactor, 1.0);
      },
    );
  });

  group('Chữ hiển thị', () {
    DispatchResult r(String s, num rush) =>
        DispatchResult.fromJson(_resultJson(source: s, rush: rush));

    test('Theo từng nguồn', () {
      expect(
        travelSourceLabel(r('Road', 1)),
        'Thời gian di chuyển tính theo đường thật (bản đồ OSRM).',
      );
      expect(
        travelSourceLabel(r('Mixed', 1)),
        'Thời gian di chuyển theo đường thật; vài người ước tính theo đường chim bay.',
      );
      expect(
        travelSourceLabel(r('StraightLine', 1)),
        'Thời gian di chuyển ước tính theo đường chim bay.',
      );
      // Gia tri la tu may chu moi hon: khong noi qua la "duong that"
      expect(
        travelSourceLabel(r('Something', 1)),
        'Thời gian di chuyển ước tính theo đường chim bay.',
      );
    });

    test('Giờ cao điểm: dấu phẩy thập phân, bỏ ",0", 1 thì không nhắc', () {
      expect(
        travelSourceLabel(r('Road', 1.5)),
        'Thời gian di chuyển tính theo đường thật (bản đồ OSRM). Đã tính giờ cao điểm (×1,5).',
      );
      expect(
        travelSourceLabel(r('StraightLine', 2)),
        'Thời gian di chuyển ước tính theo đường chim bay. Đã tính giờ cao điểm (×2).',
      );
      expect(travelSourceLabel(r('Road', 1)), isNot(contains('cao điểm')));
    });
  });

  testWidgets('Kết quả khả thi hiện dòng nguồn thời gian di chuyển', (
    WidgetTester tester,
  ) async {
    await _run(tester, _resultJson(source: 'Road', rush: 1.4));
    expect(
      find.text(
        'Thời gian di chuyển tính theo đường thật (bản đồ OSRM). '
        'Đã tính giờ cao điểm (×1,4).',
      ),
      findsOneWidget,
    );
  });

  testWidgets('Không khả thi cũng hiện (để biết vì sao "không kịp hạn chốt")', (
    WidgetTester tester,
  ) async {
    await _run(tester, _resultJson(feasible: false, source: 'Mixed', rush: 1));
    expect(find.text('Không khả thi'), findsOneWidget);
    expect(
      find.text(
        'Thời gian di chuyển theo đường thật; vài người ước tính theo đường chim bay.',
      ),
      findsOneWidget,
    );
  });

  testWidgets('Kho đủ máu thì không có dòng này', (WidgetTester tester) async {
    await _run(tester, {..._resultJson(), 'servedFromInventory': true});
    expect(find.text('Không cần gọi ai'), findsOneWidget);
    expect(find.textContaining('Thời gian di chuyển'), findsNothing);
  });
}
