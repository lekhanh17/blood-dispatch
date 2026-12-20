// =====================================================================
// Muc 6.9 - man hinh tiep nhan sau khi quet QR (phia dieu phoi vien).
//
// Chay rieng tep nay:  flutter test test/arrival_check_in_test.dart
// =====================================================================

import 'package:blooddispatch_app/models/dispatcher_home.dart';
import 'package:blooddispatch_app/models/pre_screening.dart';
import 'package:blooddispatch_app/models/round.dart';
import 'package:blooddispatch_app/screens/arrival_check_in_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

ArrivalLookup _lookup({PreScreeningStaffView? sheet, bool reported = true}) =>
    ArrivalLookup(
      requestId: 'req-1',
      callId: 'call-1',
      donorName: 'Nguyễn Văn A',
      donorBloodGroupText: 'O+',
      requestBloodGroupText: 'O+',
      unitsRemaining: 2,
      expectedArrivalAt: DateTime(2026, 12, 19, 9, 40),
      etaReportedByDonor: reported,
      donationCount: 3,
      lastDonationDate: DateTime(2026, 8, 1),
      preScreening: sheet,
    );

final PreScreeningStaffView _flagged = PreScreeningStaffView(
  submittedAt: DateTime(2026, 12, 19, 9, 10),
  flagged: true,
  lines: const [
    PreScreeningLine(
        question: 'Lúc này bạn cảm thấy thế nào?',
        answer: 'Hơi mệt',
        concerning: true),
    PreScreeningLine(
        question: 'Có biểu hiện nào không?',
        answer: 'Không có biểu hiện nào ở trên',
        concerning: false),
  ],
);

/// Mo man hinh tiep nhan tu mot nut, de doc duoc gia tri tra ve khi dong.
Future<List<bool?>> _open(WidgetTester tester, ArrivalLookup a) async {
  final List<bool?> results = [];
  await tester.pumpWidget(MaterialApp(
    home: Builder(
      builder: (BuildContext context) => Scaffold(
        body: TextButton(
          onPressed: () async {
            results.add(await Navigator.of(context).push<bool>(
              MaterialPageRoute(
                  builder: (_) => ArrivalCheckInScreen(arrival: a)),
            ));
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

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('Phiếu cần lưu ý: có cảnh báo và đánh dấu đúng dòng',
      (WidgetTester tester) async {
    await _open(tester, _lookup(sheet: _flagged));

    expect(find.text('Nguyễn Văn A'), findsOneWidget);
    expect(find.text('Có điểm cần lưu ý'), findsOneWidget);
    expect(find.text('Hơi mệt · Cần lưu ý'), findsOneWidget);
    expect(find.text('Không có biểu hiện nào ở trên'), findsOneWidget);
    expect(find.byIcon(Icons.warning_amber_rounded), findsOneWidget);
    expect(find.text('Báo đến 09:40'), findsOneWidget);
    expect(find.text('Đã hiến 3 lần'), findsOneWidget);
    expect(find.text('Lần gần nhất 01/08/2026'), findsOneWidget);
  });

  testWidgets('Chưa khai phiếu thì nhắc hỏi theo phiếu giấy',
      (WidgetTester tester) async {
    await _open(tester, _lookup(reported: false));

    expect(find.textContaining('Người hiến chưa khai trước'), findsOneWidget);
    expect(find.text('Có điểm cần lưu ý'), findsNothing);
    expect(find.text('Ước tính đến 09:40'), findsOneWidget);
  });

  testWidgets('Bấm xác nhận thì trả về true, bấm quay lại thì null',
      (WidgetTester tester) async {
    List<bool?> r = await _open(tester, _lookup(sheet: _flagged));
    await tester.tap(find.text('Xác nhận đã hiến xong'));
    await tester.pumpAndSettle();
    expect(r, [true]);

    r = await _open(tester, _lookup());
    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(r, [null]);
  });

  test('Đọc JSON màn hình quét QR và lời gọi trong chi tiết yêu cầu', () {
    final ArrivalLookup a = ArrivalLookup.fromJson({
      'requestId': 'r',
      'callId': 'c',
      'donorName': 'A',
      'donorBloodGroupText': 'O+',
      'requestBloodGroupText': 'O+',
      'unitsRemaining': 1,
      'expectedArrivalAt': '2026-12-19T09:40:00+07:00',
      'etaReportedByDonor': true,
      'donationCount': 4,
      'lastDonationDate': '2026-08-01',
      'preScreening': {
        'submittedAt': '2026-12-19T09:10:00+07:00',
        'flagged': true,
        'lines': [
          {'question': 'q', 'answer': 'a', 'concerning': true},
        ],
      },
    });
    expect(a.donationCount, 4);
    expect(a.lastDonationDate, DateTime(2026, 8, 1));
    expect(a.preScreening!.flagged, isTrue);
    expect(a.preScreening!.lines.single.concerning, isTrue);

    // Ban may chu cu khong co cac truong moi: van doc duoc
    final ArrivalLookup old = ArrivalLookup.fromJson({
      'requestId': 'r',
      'callId': 'c',
      'unitsRemaining': 1,
    });
    expect(old.preScreening, isNull);
    expect(old.expectedArrivalAt, isNull);
    expect(old.donationCount, 0);

    Map<String, dynamic> call(Map<String, dynamic> extra) => {
          'id': 'c',
          'donorId': 'd',
          'sentAt': '2026-12-19T09:00:00+07:00',
          'expiresAt': '2026-12-19T09:45:00+07:00',
          'status': 'Accepted',
          ...extra,
        };
    final CallItem flagged = CallItem.fromJson(call({
      'expectedArrivalAt': '2026-12-19T09:40:00+07:00',
      'etaReportedByDonor': true,
      'preScreeningStatus': 'Flagged',
    }));
    expect(flagged.preScreeningFlagged, isTrue);
    expect(flagged.preScreeningSubmitted, isTrue);
    expect(flagged.etaReportedByDonor, isTrue);

    final CallItem plain = CallItem.fromJson(call({}));
    expect(plain.preScreeningSubmitted, isFalse);
    expect(plain.expectedArrivalAt, isNull);
    expect(plain.etaReportedByDonor, isFalse);
  });
}
