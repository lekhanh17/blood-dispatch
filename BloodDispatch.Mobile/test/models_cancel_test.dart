// =====================================================================
// Muc 6.2 - ung dung doc dung JSON may chu tra ve cho viec bao huy.
// Khoa JSON o day khop voi BloodDispatch.Tests/Calls/JsonContractTests.cs
// ben may chu: doi ten mot ben ma quen ben kia thi mot trong hai test do.
// =====================================================================

import 'package:blooddispatch_app/models/dispatcher_home.dart';
import 'package:blooddispatch_app/models/donor.dart';
import 'package:blooddispatch_app/models/round.dart';
import 'package:flutter_test/flutter_test.dart';

Map<String, dynamic> _call(String status, {String? reason}) => {
      'id': 'c1',
      'donorId': 'd1',
      'displayName': 'ND-ABCDEF12',
      'bloodGroupText': 'O+',
      'status': status,
      'cancelReasonText': reason,
      'cancelledAt': reason == null ? null : '2026-12-19T10:00:00+07:00',
      'sentAt': '2026-12-19T09:30:00+07:00',
      'expiresAt': '2026-12-19T10:15:00+07:00',
      'respondedAt': '2026-12-19T09:35:00+07:00',
      'distanceKm': 3.2,
      'travelTimeMinutes': 12,
      'predictedProbability': 0.5,
      'cost': 1.5,
      'fatigueTerm': 0.1,
      'rarityTerm': 0.2,
      'distanceTerm': 0.1,
      'availabilityTerm': 0,
      'reason': null,
    };

void main() {
  test('CallItem đọc lý do hủy và nhãn "Đã báo hủy"', () {
    final CallItem c =
        CallItem.fromJson(_call('CancelledByDonor', reason: 'Kẹt việc đột xuất'));
    expect(c.statusLabel, 'Đã báo hủy');
    expect(c.cancelReasonText, 'Kẹt việc đột xuất');
    expect(c.cancelledAt, isNotNull);
    expect(c.awaitingConfirmation, isFalse);
  });

  test('CallItem bản cũ không có trường hủy vẫn đọc được', () {
    final Map<String, dynamic> j = _call('Accepted')
      ..remove('cancelReasonText')
      ..remove('cancelledAt');
    final CallItem c = CallItem.fromJson(j);
    expect(c.cancelReasonText, isNull);
    expect(c.awaitingConfirmation, isTrue);
  });

  test('RequestDetail cộng người hủy và tạm hoãn vào tổng lời gọi', () {
    final RequestDetail d = RequestDetail.fromJson({
      'request': {
        'id': 'r1',
        'hospitalName': 'BV',
        'bloodGroupText': 'O+',
        'unitsNeeded': 2,
        'unitsFulfilled': 0,
        'deadline': '2026-12-19T12:00:00+07:00',
        'priority': 'Urgent',
        'status': 'Open',
        'escalationLevel': 1,
        'createdAt': '2026-12-19T09:00:00+07:00',
        'totalCallsSent': 4,
        'totalAccepted': 1,
        'minutesRemaining': 120,
      },
      'pendingCount': 1,
      'acceptedCount': 1,
      'donatedCount': 0,
      'noShowCount': 0,
      'declinedCount': 0,
      'expiredCount': 0,
      'cancelledCount': 1,
      'healthDeferredCount': 1,
      'closedOnTheWayCount': 1,
      'rounds': <dynamic>[],
    });
    expect(d.cancelledCount, 1);
    expect(d.healthDeferredCount, 1);
    expect(d.closedOnTheWayCount, 1);
    expect(d.totalCalls, 5);
  });

  test('Mục 6.1: lời gọi bị đóng vì ca đã đóng có nhãn riêng', () {
    expect(CallItem.fromJson(_call('RequestClosed')).statusLabel, 'Ca đã đóng');
    expect(
        CallHistoryEntry.fromJson({
          'id': 'c1',
          'hospitalName': 'BV',
          'bloodGroup': 'O',
          'rhFactor': 'Positive',
          'sentAt': '2026-12-19T09:30:00+07:00',
          'status': 'RequestClosed',
        }).statusLabel,
        'Ca đã đóng');
  });

  test('ActionItem đọc số người vừa báo hủy, mặc định 0', () {
    final Map<String, dynamic> j = {
      'requestId': 'r1',
      'bloodGroupText': 'O+',
      'priority': 'Urgent',
      'unitsRemaining': 1,
      'deadline': '2026-12-19T12:00:00+07:00',
      'minutesRemaining': 90,
      'deadlineSoon': false,
      'notDispatched': false,
      'awaitingConfirmation': 0,
    };
    expect(ActionItem.fromJson(j).recentCancellations, 0);
    expect(
        ActionItem.fromJson({...j, 'recentCancellations': 2})
            .recentCancellations,
        2);
  });

  test('Lịch sử người hiến và lý do hủy đọc đúng', () {
    final CallHistoryEntry h = CallHistoryEntry.fromJson({
      'id': 'c1',
      'hospitalName': 'BV',
      'bloodGroup': 'O',
      'rhFactor': 'Positive',
      'sentAt': '2026-12-19T09:30:00+07:00',
      'respondedAt': '2026-12-19T09:35:00+07:00',
      'status': 'CancelledByDonor',
      'requestStatus': 'Open',
      'distanceKm': 3.2,
    });
    expect(h.statusLabel, 'Đã báo hủy');

    final CancelReason r =
        CancelReason.fromJson({'code': 'Busy', 'text': 'Kẹt việc đột xuất'});
    expect(r.code, 'Busy');
    expect(r.text, 'Kẹt việc đột xuất');
  });
}
