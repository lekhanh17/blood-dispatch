import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/auto_refresh.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/dispatcher_home.dart';
import '../models/models.dart';
import '../models/round.dart';
import '../providers/detail_provider.dart';
import '../providers/dispatcher_home_provider.dart';
import '../providers/request_provider.dart';
import 'arrival_check_in_screen.dart';
import 'blood_test_widgets.dart';
import 'direct_contact_bar.dart';
import 'dispatch_result_screen.dart';
import 'qr_scan_screen.dart';

// =====================================================================
// CHI TIET YEU CAU - trung tam theo doi mot ca dieu phoi.
//
// Gom hai thu vao mot man hinh:
//   1. Tien do phan hoi  - ai dong y, ai tu choi, con thieu may don vi.
//   2. Ban ghi quyet dinh - moi dot goi mo ra xem duoc bon thanh phan
//                           chi phi cua tung nguoi.
//
// Phan thu hai la thu bien luan diem "he ho tro ra quyet dinh" thanh
// cai nhin thay duoc: khong chi biet may chon ai, ma biet vi sao.
//
// Nguoi hien "Dong y" chi la hua se den. The "Dang den benh vien" o dau
// man hinh liet ke nhung nguoi nay de dieu phoi vien bam "Da hien" khi
// ho den va hien xong, hoac "Khong den" de tra lai so don vi con thieu.
// =====================================================================

class RequestDetailScreen extends ConsumerWidget {
  const RequestDetailScreen({super.key, required this.requestId});

  final String requestId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final AsyncValue<RequestDetail> detail =
        ref.watch(requestDetailProvider(requestId));

    // Co nguoi MOI nhan loi (so voi lan tai truoc) -> bao ngay cho dieu
    // phoi vien, ke ca khi ho dang cuon o cuoi man hinh.
    ref.listen<AsyncValue<RequestDetail>>(requestDetailProvider(requestId),
        (AsyncValue<RequestDetail>? prev, AsyncValue<RequestDetail> next) {
      if (prev == null || !prev.hasValue || !next.hasValue) return;

      final Set<String> before = {
        for (final CallItem c in prev.requireValue.awaitingConfirmation) c.id,
      };
      final List<CallItem> fresh = next.requireValue.awaitingConfirmation
          .where((CallItem c) => !before.contains(c.id))
          .toList();
      if (fresh.isEmpty) return;

      final String names = fresh.map((CallItem c) => c.nameToShow).join(', ');
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(fresh.length == 1
              ? '$names vừa nhận lời và đang đến bệnh viện'
              : '${fresh.length} người vừa nhận lời: $names'),
        ),
      );
    });

    // Tu tai lai moi 10 giay de thay nguoi hien vua nhan loi
    return AutoRefresh(
      onTick: () => ref.invalidate(requestDetailProvider(requestId)),
      child: Scaffold(
      appBar: AppBar(
        title: const Text('Chi tiết yêu cầu'),
        actions: [
          CircleIconButton(
            icon: Icons.refresh,
            tooltip: 'Tải lại',
            onPressed: () => ref.invalidate(requestDetailProvider(requestId)),
          ),
          const SizedBox(width: AppSpacing.lg),
        ],
      ),

      body: detail.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (Object e, StackTrace _) => Center(
          child: StateView(
            icon: Icons.cloud_off_outlined,
            message: e.toString().replaceFirst('Exception: ', ''),
            actionLabel: 'Thử lại',
            onAction: () => ref.invalidate(requestDetailProvider(requestId)),
          ),
        ),
        data: (RequestDetail d) => _Body(detail: d, requestId: requestId),
      ),

      bottomNavigationBar: detail.maybeWhen(
        data: (RequestDetail d) => d.request.status != 'Open'
            ? null
            : BottomActionBar(
                child: AppButton(
                  label: d.rounds.isEmpty
                      ? 'Chạy thuật toán điều phối'
                      : 'Gọi đợt tiếp theo',
                  icon: Icons.auto_awesome,
                  expand: true,
                  onPressed: () async {
                    await Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) =>
                            DispatchResultScreen(request: d.request),
                      ),
                    );
                    ref.invalidate(requestDetailProvider(requestId));
                    ref.invalidate(openRequestsProvider);
                  },
                ),
              ),
        orElse: () => null,
      ),
      ),
    );
  }
}

// =====================================================================
class _Body extends StatelessWidget {
  const _Body({required this.detail, required this.requestId});

  final RequestDetail detail;
  final String requestId;

  @override
  Widget build(BuildContext context) {
    final BloodRequestModel r = detail.request;

    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.lg,
        AppSpacing.xl,
        AppSpacing.lg,
        AppSpacing.xxl,
      ),
      children: [
        _Header(request: r),
        const SizedBox(height: AppSpacing.xl),
        _ProgressCard(detail: detail),

        if (detail.awaitingConfirmation.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.xl),
          _ArrivalsCard(
            requestId: requestId,
            request: r,
            calls: detail.awaitingConfirmation,
          ),
        ],

        // Nguoi duoc goi chua tra loi: duong lui goi / SMS / Zalo truc tiep.
        if (r.status == 'Open' && detail.awaitingReply.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.xl),
          AwaitingReplyCard(
            requestId: requestId,
            request: r,
            calls: detail.awaitingReply,
          ),
        ],

        // Tinh nang B: ghi nhom mau xet nghiem cua tung don vi da hien.
        if (detail.donated.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.xl),
          DonatedCard(
            requestId: requestId,
            request: r,
            calls: detail.donated,
          ),
        ],

        if (detail.rounds.isEmpty) ...[
          const SizedBox(height: AppSpacing.xxl),
          const StateView(
            icon: Icons.auto_awesome_outlined,
            message: 'Chưa điều phối đợt nào.\n'
                'Chạy thuật toán để hệ thống chọn người cần gọi.',
          ),
        ] else ...[
          const SizedBox(height: AppSpacing.xxl),
          Row(
            children: [
              Expanded(
                child: Text('Lịch sử điều phối', style: AppText.headingLg),
              ),
              Pill(
                text: '${detail.rounds.length} đợt',
                background: AppColors.surfaceCard,
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.md),
          for (final CallRoundItem round in detail.rounds)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.sm),
              child: _RoundCard(round: round),
            ),
        ],
      ],
    );
  }
}

// =====================================================================
class _Header extends StatelessWidget {
  const _Header({required this.request});

  final BloodRequestModel request;

  @override
  Widget build(BuildContext context) {
    final String statusText = switch (request.status) {
      'Fulfilled' => 'Đã đáp ứng đủ',
      'Failed' => 'Quá hạn, chưa đủ',
      'Cancelled' => 'Đã huỷ',
      _ => request.minutesRemaining <= 0
          ? 'Quá hạn'
          : 'Còn ${formatRemaining(request.minutesRemaining)}',
    };

    final Color statusColor = switch (request.status) {
      'Fulfilled' => AppColors.successDeep,
      'Failed' || 'Cancelled' => AppColors.error,
      _ => request.minutesRemaining < 60 ? AppColors.error : AppColors.mute,
    };

    return Row(
      children: [
        BloodBadge(request.bloodGroupText, size: 64),
        const SizedBox(width: AppSpacing.lg),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                '${request.unitsFulfilled}/${request.unitsNeeded} đơn vị',
                style: AppText.headingXl,
              ),
              // Muc 6.4: che pham luon hien o day de khong ai nham tieu
              // cau / huyet tuong voi mau toan phan.
              Text(
                request.componentLabel,
                style: AppText.bodySmStrong,
              ),
              const SizedBox(height: AppSpacing.xxs),
              Text.rich(
                TextSpan(
                  children: [
                    TextSpan(
                      text: PriorityStyle.label(request.priority),
                      style: AppText.captionMd.copyWith(
                        color: PriorityStyle.color(request.priority),
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                    const TextSpan(text: '  ·  '),
                    TextSpan(
                      text: statusText,
                      style: AppText.captionMd.copyWith(color: statusColor),
                    ),
                  ],
                ),
              ),
              Text(
                request.hospitalName,
                style: AppText.bodySm.copyWith(color: AppColors.mute),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

// =====================================================================
class _ProgressCard extends StatelessWidget {
  const _ProgressCard({required this.detail});

  final RequestDetail detail;

  @override
  Widget build(BuildContext context) {
    final BloodRequestModel r = detail.request;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          ClipRRect(
            borderRadius: AppRadius.rFull,
            child: LinearProgressIndicator(
              value: r.progress,
              minHeight: 8,
              backgroundColor: AppColors.canvas,
              valueColor: AlwaysStoppedAnimation<Color>(
                r.progress >= 1 ? AppColors.successDeep : AppColors.ink,
              ),
            ),
          ),
          const SizedBox(height: AppSpacing.md),

          Text(
            detail.totalCalls == 0
                ? 'Chưa gửi lời gọi nào'
                : 'Đã gửi ${detail.totalCalls} lời gọi',
            style: AppText.bodySmStrong,
          ),

          if (detail.totalCalls > 0) ...[
            const SizedBox(height: AppSpacing.md),
            Wrap(
              spacing: AppSpacing.xs,
              runSpacing: AppSpacing.xs,
              children: [
                if (detail.donatedCount > 0)
                  Pill(
                    icon: Icons.check_circle_outline,
                    text: '${detail.donatedCount} đã hiến',
                    background: AppColors.successPale,
                    foreground: AppColors.successDeep,
                  ),
                if (detail.acceptedCount > 0)
                  Pill(
                    icon: Icons.directions_walk,
                    text: '${detail.acceptedCount} đang đến',
                    foreground: AppColors.successDeep,
                  ),
                if (detail.noShowCount > 0)
                  Pill(
                    icon: Icons.person_off_outlined,
                    text: '${detail.noShowCount} không đến',
                  ),
                if (detail.pendingCount > 0)
                  Pill(
                    icon: Icons.schedule,
                    text: '${detail.pendingCount} đang chờ',
                  ),
                if (detail.declinedCount > 0)
                  Pill(
                    icon: Icons.close,
                    text: '${detail.declinedCount} từ chối',
                  ),
                if (detail.expiredCount > 0)
                  Pill(
                    icon: Icons.timer_off_outlined,
                    text: '${detail.expiredCount} hết hạn',
                  ),
                if (detail.cancelledCount > 0)
                  Pill(
                    icon: Icons.person_remove_outlined,
                    text: '${detail.cancelledCount} báo hủy',
                    background: AppColors.primaryTint,
                    foreground: AppColors.error,
                  ),
                if (detail.healthDeferredCount > 0)
                  Pill(
                    icon: Icons.health_and_safety_outlined,
                    text: '${detail.healthDeferredCount} tạm hoãn sức khỏe',
                  ),
                if (detail.closedOnTheWayCount > 0)
                  Pill(
                    icon: Icons.event_busy_outlined,
                    text: '${detail.closedOnTheWayCount} chưa xác nhận khi đóng ca',
                  ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}

// =====================================================================
/// Nguoi da nhan loi, dang tren duong den. Dieu phoi vien xac nhan tai
/// benh vien: "Da hien" moi cong don vi va bat dau tinh 84 ngay.
class _ArrivalsCard extends ConsumerStatefulWidget {
  const _ArrivalsCard({
    required this.requestId,
    required this.request,
    required this.calls,
  });

  final String requestId;
  final BloodRequestModel request;
  final List<CallItem> calls;

  @override
  ConsumerState<_ArrivalsCard> createState() => _ArrivalsCardState();
}

class _ArrivalsCardState extends ConsumerState<_ArrivalsCard> {
  /// Loi goi dang gui len may chu, de khoa hai nut cua dung dong do
  String? _busyCallId;

  Future<void> _act(CallItem call, {required bool donated}) async {
    final bool ok = await _confirm(
      title: donated ? 'Xác nhận đã hiến?' : 'Đánh dấu không đến?',
      message: donated
          ? '${call.nameToShow} đã đến và hiến máu xong. Hệ thống sẽ cộng '
              '1 đơn vị và người này không nhận lời gọi trong 84 ngày.'
          : '${call.nameToShow} không đến hoặc khám không đạt. Số đơn vị '
              'còn thiếu sẽ tăng lại, bạn có thể gọi đợt tiếp theo.',
      action: donated ? 'Đã hiến' : 'Không đến',
    );
    if (!ok || !mounted) return;

    await _commit(call, donated: donated);
  }

  /// Gui ket qua len may chu (da duoc xac nhan o man hinh truoc).
  Future<void> _commit(CallItem call, {required bool donated}) async {
    setState(() => _busyCallId = call.id);

    try {
      final ArrivalRepository repo = ref.read(arrivalRepositoryProvider);
      if (donated) {
        await repo.confirmDonation(widget.requestId, call.id);
      } else {
        await repo.markNoShow(widget.requestId, call.id);
      }

      ref.invalidate(requestDetailProvider(widget.requestId));
      ref.invalidate(openRequestsProvider);

      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(donated
            ? 'Đã ghi nhận ${call.nameToShow} hiến máu.'
            : 'Đã đánh dấu không đến. Có thể gọi đợt tiếp theo.'),
      ));
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(e.toString().replaceFirst('Exception: ', '')),
      ));
    } finally {
      if (mounted) setState(() => _busyCallId = null);
    }
  }

  /// Quet ma QR tren "The nguoi hien mau" -> tim dung nguoi trong danh
  /// sach dang den -> man hinh tiep nhan (phieu khai truoc, muc 6.9) ->
  /// xac nhan "Da hien". Khong tai duoc man hinh tiep nhan thi quay ve hop
  /// xac nhan cu - khong de loi mang chan viec ghi nhan hien mau.
  Future<void> _scan() async {
    final String? donorId = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => const QrScanScreen()),
    );
    if (donorId == null || !mounted) return;

    CallItem? match;
    for (final CallItem c in widget.calls) {
      if (c.donorId.toLowerCase() == donorId.toLowerCase()) {
        match = c;
        break;
      }
    }

    if (match == null) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(
        content: Text('Người này không có trong danh sách đang đến của '
            'yêu cầu này.'),
      ));
      return;
    }

    ArrivalLookup? lookup;
    try {
      lookup = await ref
          .read(dispatcherHomeRepositoryProvider)
          .findArrival(match.donorId);
    } catch (_) {
      lookup = null;
    }
    if (!mounted) return;

    // Chi dung man hinh tiep nhan khi may chu tra DUNG loi goi nay.
    if (lookup == null || lookup.callId != match.id) {
      await _act(match, donated: true);
      return;
    }

    final bool? ok = await Navigator.of(context).push<bool>(
      MaterialPageRoute(builder: (_) => ArrivalCheckInScreen(arrival: lookup!)),
    );
    if (ok != true || !mounted) return;

    await _commit(match, donated: true);
  }

  Future<bool> _confirm({
    required String title,
    required String message,
    required String action,
  }) async {
    final bool? result = await showDialog<bool>(
      context: context,
      builder: (BuildContext ctx) => AlertDialog(
        backgroundColor: AppColors.canvas,
        title: Text(title, style: AppText.headingMd),
        content: Text(message, style: AppText.bodyMd),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: Text('Huỷ',
                style: AppText.buttonMd.copyWith(color: AppColors.mute)),
          ),
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: Text(action,
                style: AppText.buttonMd.copyWith(color: AppColors.ink)),
          ),
        ],
      ),
    );
    return result ?? false;
  }

  @override
  Widget build(BuildContext context) {
    final DateFormat tf = DateFormat('HH:mm');

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.successPale,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              const Icon(Icons.directions_walk,
                  size: 20, color: AppColors.successDeep),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text(
                  'Đang đến bệnh viện (${widget.calls.length})',
                  style: AppText.headingMd
                      .copyWith(color: AppColors.successDeep),
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xxs),
          Text(
            'Bấm "Đã hiến" khi người hiến đến và hiến xong, hoặc quét mã QR '
            'trên thẻ người hiến.',
            style: AppText.captionSm.copyWith(color: AppColors.successDeep),
          ),
          const SizedBox(height: AppSpacing.md),
          AppButton(
            label: 'Quét mã QR người hiến',
            icon: Icons.qr_code_scanner,
            variant: AppButtonVariant.secondary,
            expand: true,
            onPressed: _busyCallId != null ? null : _scan,
          ),
          const SizedBox(height: AppSpacing.md),

          for (final CallItem c in widget.calls)
            Container(
              margin: const EdgeInsets.only(bottom: AppSpacing.sm),
              padding: const EdgeInsets.all(AppSpacing.md),
              decoration: const BoxDecoration(
                color: AppColors.canvas,
                borderRadius: AppRadius.rMd,
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(c.nameToShow, style: AppText.bodyStrong),
                      ),
                      BloodGroupPill(
                        text: c.bloodGroupText,
                        verified: c.bloodGroupVerified,
                      ),
                    ],
                  ),
                  const SizedBox(height: 2),
                  Text(
                    [
                      if (c.contactPhone != null && c.contactPhone!.isNotEmpty)
                        c.contactPhone!,
                      '${c.distanceKm.toStringAsFixed(1)} km',
                      'khoảng ${c.travelTimeMinutes} phút',
                      if (c.respondedAt != null)
                        'nhận lời ${tf.format(c.respondedAt!.toLocal())}',
                    ].join(' · '),
                    style: AppText.captionSm,
                  ),
                  // Muc 6.9: gio den va phieu khai truoc
                  const SizedBox(height: AppSpacing.sm),
                  Wrap(
                    spacing: AppSpacing.xs,
                    runSpacing: AppSpacing.xs,
                    children: [
                      if (c.expectedArrivalAt != null)
                        Pill(
                          icon: Icons.schedule,
                          text: c.etaReportedByDonor
                              ? 'Báo đến ${tf.format(c.expectedArrivalAt!.toLocal())}'
                              : 'Dự kiến đến ${tf.format(c.expectedArrivalAt!.toLocal())}',
                          background: AppColors.surfaceCard,
                        ),
                      if (c.preScreeningFlagged)
                        const Pill(
                          icon: Icons.warning_amber_rounded,
                          text: 'Phiếu cần lưu ý',
                          background: AppColors.primaryTint,
                          foreground: AppColors.error,
                        )
                      else if (c.preScreeningSubmitted)
                        const Pill(
                          icon: Icons.assignment_turned_in_outlined,
                          text: 'Đã khai phiếu',
                          background: AppColors.successPale,
                          foreground: AppColors.successDeep,
                        )
                      else
                        const Pill(
                          icon: Icons.assignment_outlined,
                          text: 'Chưa khai phiếu',
                          background: AppColors.surfaceCard,
                          foreground: AppColors.mute,
                        ),
                    ],
                  ),
                  const SizedBox(height: AppSpacing.md),
                  // Hoi gio den / chi duong cho nguoi dang tren duong
                  DirectContactBar(
                    requestId: widget.requestId,
                    request: widget.request,
                    call: c,
                    onRefresh: () =>
                        ref.invalidate(requestDetailProvider(widget.requestId)),
                  ),
                  const SizedBox(height: AppSpacing.md),
                  Row(
                    children: [
                      Expanded(
                        child: AppButton(
                          label: 'Không đến',
                          variant: AppButtonVariant.secondary,
                          expand: true,
                          onPressed: _busyCallId != null
                              ? null
                              : () => _act(c, donated: false),
                        ),
                      ),
                      const SizedBox(width: AppSpacing.sm),
                      Expanded(
                        child: AppButton(
                          label: 'Đã hiến',
                          expand: true,
                          loading: _busyCallId == c.id,
                          onPressed: _busyCallId != null
                              ? null
                              : () => _act(c, donated: true),
                        ),
                      ),
                    ],
                  ),
                ],
              ),
            ),
        ],
      ),
    );
  }
}

// =====================================================================
/// Nguoi da duoc chon nhung chua tra loi - kem duong lui lien he truc tiep.
class AwaitingReplyCard extends ConsumerWidget {
  const AwaitingReplyCard({
    super.key,
    required this.requestId,
    required this.request,
    required this.calls,
  });

  final String requestId;
  final BloodRequestModel request;
  final List<CallItem> calls;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final DateTime now = DateTime.now();

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rLg,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              const Icon(Icons.hourglass_top_rounded,
                  size: 20, color: AppColors.ink),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text('Chưa trả lời (${calls.length})',
                    style: AppText.headingMd),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xxs),
          Text(
            'Thông báo đã gửi trong app. Ai đồng ý cho liên hệ trực tiếp thì '
            'gọi, nhắn được sau vài phút chờ.',
            style: AppText.captionSm,
          ),
          const SizedBox(height: AppSpacing.md),
          for (final CallItem c in calls)
            Container(
              margin: const EdgeInsets.only(bottom: AppSpacing.sm),
              padding: const EdgeInsets.all(AppSpacing.md),
              decoration: const BoxDecoration(
                color: AppColors.canvas,
                borderRadius: AppRadius.rMd,
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(c.nameToShow, style: AppText.bodyStrong),
                      ),
                      BloodGroupPill(
                        text: c.bloodGroupText,
                        verified: c.bloodGroupVerified,
                      ),
                    ],
                  ),
                  const SizedBox(height: 2),
                  Text(
                    '${c.distanceKm.toStringAsFixed(1)} km · '
                    'gửi ${minutesAgoText(c.sentAt, now)}',
                    style: AppText.captionSm,
                  ),
                  const SizedBox(height: AppSpacing.sm),
                  DirectContactBar(
                    requestId: requestId,
                    request: request,
                    call: c,
                    onRefresh: () =>
                        ref.invalidate(requestDetailProvider(requestId)),
                  ),
                ],
              ),
            ),
        ],
      ),
    );
  }
}

/// "vừa xong" / "7 phút trước".
String minutesAgoText(DateTime sentAt, DateTime now) {
  final int m = now.difference(sentAt).inMinutes;
  return m < 1 ? 'vừa xong' : '$m phút trước';
}

// =====================================================================
/// Mot dot goi. Bam vao de mo ra danh sach tung loi goi.
class _RoundCard extends StatefulWidget {
  const _RoundCard({required this.round});

  final CallRoundItem round;

  @override
  State<_RoundCard> createState() => _RoundCardState();
}

class _RoundCardState extends State<_RoundCard> {
  bool _open = false;

  @override
  Widget build(BuildContext context) {
    final CallRoundItem r = widget.round;
    final DateFormat tf = DateFormat('HH:mm dd/MM');
    final bool optimal = r.solverStatus == 'Optimal';

    return Container(
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        children: [
          Pressable(
            onTap: () => setState(() => _open = !_open),
            color: Colors.transparent,
            pressedColor: AppColors.secondaryBg,
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Container(
                      width: 32,
                      height: 32,
                      alignment: Alignment.center,
                      decoration: const BoxDecoration(
                        color: AppColors.canvas,
                        shape: BoxShape.circle,
                      ),
                      child: Text('${r.roundNumber}', style: AppText.buttonSm),
                    ),
                    const SizedBox(width: AppSpacing.md),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            'Đợt ${r.roundNumber} · ${r.calls.length} lời gọi',
                            style: AppText.bodyStrong,
                          ),
                          Text(
                            tf.format(r.createdAt.toLocal()),
                            style: AppText.captionSm,
                          ),
                        ],
                      ),
                    ),
                    Icon(
                      _open ? Icons.expand_less : Icons.expand_more,
                      color: AppColors.mute,
                    ),
                  ],
                ),

                const SizedBox(height: AppSpacing.md),

                Wrap(
                  spacing: AppSpacing.xs,
                  runSpacing: AppSpacing.xs,
                  children: [
                    Pill(
                      icon: optimal ? Icons.verified_outlined : Icons.info_outline,
                      text: optimal ? 'Tối ưu' : (r.solverStatus.isEmpty
                          ? 'Không rõ'
                          : r.solverStatus),
                      foreground:
                          optimal ? AppColors.successDeep : AppColors.ink,
                    ),
                    Pill(text: '${r.solverDurationMs} ms'),
                    Pill(text: 'Bậc ${r.escalationLevel}'),
                    if (r.acceptedCount > 0)
                      Pill(
                        text: '${r.acceptedCount} nhận lời',
                        background: AppColors.successPale,
                        foreground: AppColors.successDeep,
                      ),
                  ],
                ),

                if (r.escalationText.isNotEmpty) ...[
                  const SizedBox(height: AppSpacing.sm),
                  Text(r.escalationText, style: AppText.captionSm),
                ],
              ],
            ),
          ),

          if (_open) ...[
            const Divider(height: 1),
            Padding(
              padding: const EdgeInsets.fromLTRB(
                AppSpacing.lg,
                AppSpacing.md,
                AppSpacing.lg,
                AppSpacing.lg,
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  _RoundSummary(round: r),
                  const SizedBox(height: AppSpacing.lg),
                  for (final CallItem c in r.calls)
                    Padding(
                      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                      child: _CallCard(call: c),
                    ),
                ],
              ),
            ),
          ],
        ],
      ),
    );
  }
}

// =====================================================================
class _RoundSummary extends StatelessWidget {
  const _RoundSummary({required this.round});

  final CallRoundItem round;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: const BoxDecoration(
        color: AppColors.canvas,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        children: [
          _row('Ứng viên qua ràng buộc cứng', '${round.candidateCount}'),
          _row('Kỳ vọng thu được',
              '${round.expectedUnits.toStringAsFixed(2)} đơn vị'),
          _row('Ngưỡng tối thiểu (C6)',
              '${round.requiredExpectedUnits.toStringAsFixed(2)} đơn vị'),
          _row('Tổng chi phí làm phiền', round.totalCost.toStringAsFixed(2)),
        ],
      ),
    );
  }

  Widget _row(String label, String value) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 3),
        child: Row(
          children: [
            Expanded(child: Text(label, style: AppText.bodySm)),
            Text(value, style: AppText.bodySmStrong),
          ],
        ),
      );
}

// =====================================================================
class _CallCard extends StatelessWidget {
  const _CallCard({required this.call});

  final CallItem call;

  @override
  Widget build(BuildContext context) {
    final int percent = (call.predictedProbability * 100).round();

    final (Color bg, Color fg) = switch (call.status) {
      'Donated' => (AppColors.successPale, AppColors.successDeep),
      'Accepted' => (AppColors.surfaceCard, AppColors.successDeep),
      'NoShow' => (AppColors.secondaryBg, AppColors.body),
      'Declined' => (AppColors.secondaryBg, AppColors.body),
      'Expired' => (AppColors.secondaryBg, AppColors.ash),
      'CancelledByDonor' => (AppColors.primaryTint, AppColors.error),
      _ => (AppColors.canvas, AppColors.mute),
    };

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: const BoxDecoration(
        color: AppColors.canvas,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(call.nameToShow, style: AppText.bodySmStrong),
              ),
              BloodGroupPill(
                text: call.bloodGroupText,
                verified: call.bloodGroupVerified,
              ),
              const SizedBox(width: AppSpacing.xs),
              Pill(
                text: call.statusLabel,
                background: bg,
                foreground: fg,
              ),
            ],
          ),

          if (call.contactPhone != null && call.contactPhone!.isNotEmpty) ...[
            const SizedBox(height: 2),
            Text('${call.displayName} · ${call.contactPhone}',
                style: AppText.captionSm),
          ],

          if (call.cancelReasonText != null &&
              call.cancelReasonText!.isNotEmpty) ...[
            const SizedBox(height: AppSpacing.xs),
            Text(
              'Lý do hủy: ${call.cancelReasonText}',
              style: AppText.captionMd.copyWith(color: AppColors.error),
            ),
          ],

          if (call.reason != null && call.reason!.isNotEmpty) ...[
            const SizedBox(height: AppSpacing.xs),
            Text(call.reason!, style: AppText.captionMd),
          ],

          const SizedBox(height: AppSpacing.sm),

          // Bon thanh phan cua ham chi phi. Day la phan quan trong nhat
          // ve mat hoc thuat: no cho thay thuat toan can nhac nhung gi.
          _CostBreakdown(call: call),

          const SizedBox(height: AppSpacing.sm),
          Row(
            children: [
              Text('${call.distanceKm.toStringAsFixed(1)} km · '
                  '${call.travelTimeMinutes} phút · $percent%',
                  style: AppText.captionSm),
              const Spacer(),
              Text('Chi phí ${call.cost.toStringAsFixed(3)}',
                  style: AppText.captionMd),
            ],
          ),
        ],
      ),
    );
  }
}

// =====================================================================
class _CostBreakdown extends StatelessWidget {
  const _CostBreakdown({required this.call});

  final CallItem call;

  @override
  Widget build(BuildContext context) {
    // Chuan hoa theo thanh phan lon nhat de thanh ngang de so sanh.
    final double maxTerm = [
      call.fatigueTerm,
      call.rarityTerm,
      call.distanceTerm,
      call.availabilityTerm,
    ].reduce((a, b) => a > b ? a : b);

    if (maxTerm <= 0) {
      return Text(
        'Cả bốn thành phần chi phí đều bằng 0 — người này không bị phạt gì.',
        style: AppText.captionSm.copyWith(color: AppColors.ash),
      );
    }

    return Column(
      children: [
        _bar('Mệt mỏi', call.fatigueTerm, maxTerm),
        _bar('Quý hiếm', call.rarityTerm, maxTerm),
        _bar('Khoảng cách', call.distanceTerm, maxTerm),
        _bar('Không sẵn sàng', call.availabilityTerm, maxTerm),
      ],
    );
  }

  Widget _bar(String label, double value, double max) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 2),
        child: Row(
          children: [
            SizedBox(
              width: 96,
              child: Text(label, style: AppText.captionSm),
            ),
            Expanded(
              child: ClipRRect(
                borderRadius: AppRadius.rFull,
                child: LinearProgressIndicator(
                  value: max == 0 ? 0 : value / max,
                  minHeight: 5,
                  backgroundColor: AppColors.surfaceCard,
                  valueColor: AlwaysStoppedAnimation<Color>(
                    value == 0 ? AppColors.stone : AppColors.ink,
                  ),
                ),
              ),
            ),
            SizedBox(
              width: 44,
              child: Text(
                value.toStringAsFixed(2),
                textAlign: TextAlign.right,
                style: AppText.captionSm,
              ),
            ),
          ],
        ),
      );
}