import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';
import 'health_check_screen.dart';
import 'route_map_screen.dart';

// =====================================================================
// THE "LOI GOI" - noi nguoi hien nhan va tra loi loi goi khan cap.
//
// Hai phan:
//   - "Dang tren duong den": loi goi da nhan. Xem lai dia chi, chi duong,
//     va bao huy neu khong den duoc nua (de dieu phoi vien goi nguoi thay
//     ngay, khong phai doi het gio moi danh dau Khong den).
//   - "Dang can ban": loi goi cho tra loi.
//
// Chua co thong bao day nen the nay tu hoi lai may chu moi 30 giay.
// Khi lam Firebase Cloud Messaging, loi goi se den ngay lap tuc va co
// the bo co che hoi dinh ky nay.
// =====================================================================

class DonorCallsTab extends ConsumerStatefulWidget {
  const DonorCallsTab({super.key});

  @override
  ConsumerState<DonorCallsTab> createState() => _DonorCallsTabState();
}

class _DonorCallsTabState extends ConsumerState<DonorCallsTab> {
  Timer? _timer;
  final Set<String> _busy = <String>{};

  @override
  void initState() {
    super.initState();
    _timer = Timer.periodic(const Duration(seconds: 30), (_) {
      if (!mounted) return;
      ref.invalidate(pendingCallsProvider);
      // Yeu cau du mau hoac dieu phoi vien da xac nhan thi the "dang den"
      // phai tu bien mat, khong de nguoi hien tiep tuc di.
      ref.invalidate(activeCallsProvider);
    });
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _reload() async {
    ref.invalidate(donorProfileProvider);
    ref.invalidate(activeCallsProvider);
    try {
      await ref.refresh(pendingCallsProvider.future);
    } catch (_) {
      // Loi hien bang trang thai error cua provider
    }
  }

  // -------------------------------------------------------------------
  /// Mo man chi duong tu nha den benh vien. Chi de xem duong di, khong
  /// anh huong ket qua dieu phoi.
  void _openRoute(PendingCall call, DonorProfile? me) {
    final double? lat = me?.latitude;
    final double? lng = me?.longitude;

    if (lat == null || lng == null) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(
        content: Text('Hồ sơ chưa có vị trí nhà. '
            'Hãy cập nhật địa chỉ trước khi xem đường đi.'),
      ));
      return;
    }

    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => RouteMapScreen(
          call: call,
          fromLatitude: lat,
          fromLongitude: lng,
        ),
      ),
    );
  }

  // -------------------------------------------------------------------
  Future<void> _respond(PendingCall call, bool accept) async {
    final bool? confirmed = await showModalBottomSheet<bool>(
      context: context,
      backgroundColor: Colors.transparent,
      builder: (_) => _ConfirmSheet(call: call, accept: accept),
    );

    if (confirmed != true || !mounted) return;

    // Dong y thi phai tu khai suc khoe truoc (Thong tu 26/2013/TT-BYT).
    // Bam quay lai o man khai bao = huy, loi goi van cho.
    List<String>? healthYes;
    if (accept) {
      healthYes = await Navigator.of(context).push<List<String>>(
        MaterialPageRoute(
          builder: (_) => HealthCheckScreen(hospitalName: call.hospitalName),
        ),
      );
      if (healthYes == null || !mounted) return;
    }

    setState(() => _busy.add(call.id));

    String message;
    try {
      await ref
          .read(donorRepositoryProvider)
          .respond(call.id, accept, healthYes: healthYes);
      message = !accept
          ? 'Đã từ chối. Điều phối viên sẽ tìm người khác.'
          : healthYes!.isEmpty
              ? 'Cảm ơn bạn! ${call.hospitalName} đang chờ bạn.'
              : 'Đã ghi nhận khai báo. Lần này bạn không cần đến, '
                  'hệ thống tạm không gọi bạn trong thời gian cần hoãn.';
    } catch (e) {
      message = e.toString().replaceFirst('Exception: ', '');
    }

    if (!mounted) return;

    setState(() => _busy.remove(call.id));
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));

    ref.invalidate(pendingCallsProvider);
    ref.invalidate(activeCallsProvider);
    ref.invalidate(callHistoryProvider);
    ref.invalidate(donorProfileProvider);
    ref.invalidate(donorHomeProvider);
  }

  // -------------------------------------------------------------------
  /// Bao khong den duoc nua. Chon ly do -> gui may chu. Bam ra ngoai
  /// bang chon = khong huy, loi goi van giu nguyen.
  Future<void> _cancel(PendingCall call) async {
    final String? reasonCode = await showModalBottomSheet<String>(
      context: context,
      backgroundColor: Colors.transparent,
      isScrollControlled: true,
      builder: (_) => _CancelSheet(hospitalName: call.hospitalName),
    );

    if (reasonCode == null || !mounted) return;

    setState(() => _busy.add(call.id));

    String message;
    try {
      await ref.read(donorRepositoryProvider).cancelCall(call.id, reasonCode);
      message = 'Đã báo hủy. Cảm ơn bạn đã báo sớm, '
          'điều phối viên sẽ gọi người khác.';
    } catch (e) {
      message = e.toString().replaceFirst('Exception: ', '');
    }

    if (!mounted) return;

    setState(() => _busy.remove(call.id));
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));

    ref.invalidate(activeCallsProvider);
    ref.invalidate(callHistoryProvider);
  }

  // -------------------------------------------------------------------
  @override
  Widget build(BuildContext context) {
    final AsyncValue<List<PendingCall>> calls = ref.watch(pendingCallsProvider);
    final AsyncValue<DonorProfile> profile = ref.watch(donorProfileProvider);

    // Loi khi tai danh sach "dang den" khong chan phan con lai: chi an the
    // nay, nguoi hien van tra loi duoc loi goi moi.
    final List<PendingCall> active = ref.watch(activeCallsProvider).maybeWhen(
          data: (List<PendingCall> l) => l,
          orElse: () => const <PendingCall>[],
        );

    final bool available = profile.maybeWhen(
      data: (DonorProfile p) => p.isAvailable,
      orElse: () => true,
    );

    final DonorProfile? me = profile.maybeWhen(
      data: (DonorProfile p) => p,
      orElse: () => null,
    );

    return RefreshIndicator(
      color: AppColors.ink,
      backgroundColor: AppColors.canvas,
      onRefresh: _reload,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.xl,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        children: [
          Text('Lời gọi', style: AppText.headingXl),
          const SizedBox(height: AppSpacing.lg),

          profile.when(
            data: (DonorProfile p) => _AvailabilityCard(profile: p),
            loading: () => const SizedBox(height: 84),
            error: (Object e, StackTrace _) => NoticeBox(
              tone: NoticeTone.error,
              message: e.toString().replaceFirst('Exception: ', ''),
            ),
          ),

          const SizedBox(height: AppSpacing.xxl),

          if (active.isNotEmpty) ...[
            Text('Bạn đang trên đường đến', style: AppText.headingLg),
            const SizedBox(height: AppSpacing.md),
            for (final PendingCall c in active)
              Padding(
                padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                child: _ActiveCallCard(
                  call: c,
                  busy: _busy.contains(c.id),
                  onCancel: () => _cancel(c),
                  onRoute: c.hasHospitalLocation
                      ? () => _openRoute(c, me)
                      : null,
                ),
              ),
            const SizedBox(height: AppSpacing.xl),
          ],

          calls.when(
            loading: () => const Padding(
              padding: EdgeInsets.all(AppSpacing.xxl),
              child: Center(child: CircularProgressIndicator()),
            ),
            error: (Object e, StackTrace _) => StateView(
              icon: Icons.cloud_off_outlined,
              message: e.toString().replaceFirst('Exception: ', ''),
              actionLabel: 'Thử lại',
              onAction: _reload,
            ),
            data: (List<PendingCall> list) {
              // Dang tren duong den thi khong hien "chua co ca nao can ban"
              // ngay ben duoi - de nguoi hien hieu nham la ca kia da huy.
              if (list.isEmpty && active.isNotEmpty) {
                return const SizedBox.shrink();
              }

              if (list.isEmpty) {
                return StateView(
                  icon: Icons.volunteer_activism_outlined,
                  message: available
                      ? 'Hiện chưa có ca nào cần bạn.\n'
                          'Cảm ơn bạn đã sẵn sàng.'
                      : 'Bạn đang tắt nhận lời gọi.\n'
                          'Bật lại ở thẻ phía trên khi sẵn sàng.',
                );
              }

              return Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text('Đang cần bạn', style: AppText.headingLg),
                      ),
                      Pill(
                        text: '${list.length} lời gọi',
                        background: AppColors.surfaceCard,
                      ),
                    ],
                  ),
                  const SizedBox(height: AppSpacing.md),
                  for (final PendingCall c in list)
                    Padding(
                      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                      child: _CallCard(
                        call: c,
                        busy: _busy.contains(c.id),
                        onAccept: () => _respond(c, true),
                        onDecline: () => _respond(c, false),
                        // May chu chua tra toa do benh vien thi an nut
                        onRoute: c.hasHospitalLocation
                            ? () => _openRoute(c, me)
                            : null,
                      ),
                    ),
                ],
              );
            },
          ),
        ],
      ),
    );
  }
}

// =====================================================================
/// Bat tat trang thai san sang. Tat khong co nghia la khong bao gio bi
/// goi: no lam tang chi phi trong ham muc tieu, nen thuat toan chi goi
/// khi khong con lua chon nao khac.
class _AvailabilityCard extends ConsumerStatefulWidget {
  const _AvailabilityCard({required this.profile});

  final DonorProfile profile;

  @override
  ConsumerState<_AvailabilityCard> createState() => _AvailabilityCardState();
}

class _AvailabilityCardState extends ConsumerState<_AvailabilityCard> {
  bool _busy = false;

  Future<void> _toggle(bool value) async {
    setState(() => _busy = true);

    try {
      await ref.read(donorRepositoryProvider).setAvailability(value);
      ref.invalidate(donorProfileProvider);
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
          content: Text(e.toString().replaceFirst('Exception: ', '')),
        ));
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final DonorProfile p = widget.profile;
    final DateFormat df = DateFormat('dd/MM/yyyy');

    final String eligibility = !p.healthEligible
        ? 'Hồ sơ đang ghi chưa đủ điều kiện sức khoẻ'
        : p.eligibleNow
            ? 'Bạn đủ điều kiện hiến máu'
            : 'Có thể hiến lại từ ${df.format(p.nextEligibleDate!)}';

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  p.isAvailable
                      ? 'Đang sẵn sàng nhận lời gọi'
                      : 'Đã tắt nhận lời gọi',
                  style: AppText.bodyStrong,
                ),
                const SizedBox(height: 2),
                Text(eligibility, style: AppText.captionMd),
                if (!p.isAvailable) ...[
                  const SizedBox(height: 2),
                  Text(
                    'Hệ thống hạn chế gọi bạn, chỉ gọi khi thiếu người.',
                    style: AppText.captionSm,
                  ),
                ],
              ],
            ),
          ),
          const SizedBox(width: AppSpacing.md),
          Switch(
            value: p.isAvailable,
            onChanged: _busy ? null : _toggle,
            thumbColor: const WidgetStatePropertyAll<Color>(AppColors.canvas),
            trackColor: WidgetStateProperty.resolveWith<Color>(
              (Set<WidgetState> s) => s.contains(WidgetState.selected)
                  ? AppColors.ink
                  : AppColors.stone,
            ),
            trackOutlineColor:
                const WidgetStatePropertyAll<Color>(Colors.transparent),
          ),
        ],
      ),
    );
  }
}

// =====================================================================
class _CallCard extends StatelessWidget {
  const _CallCard({
    required this.call,
    required this.busy,
    required this.onAccept,
    required this.onDecline,
    this.onRoute,
  });

  final PendingCall call;
  final bool busy;
  final VoidCallback onAccept;
  final VoidCallback onDecline;

  /// Mo man chi duong. Null thi an nut (chua co toa do benh vien).
  final VoidCallback? onRoute;

  @override
  Widget build(BuildContext context) {
    final int minutes = call.minutesToRespond;
    final String countdown =
        minutes <= 0 ? 'Đã hết hạn' : 'Trả lời trong ${formatRemaining(minutes)}';

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              BloodBadge(call.bloodGroupText),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Cần ${call.unitsStillNeeded} đơn vị',
                      style: AppText.headingMd,
                    ),
                    const SizedBox(height: 2),
                    Text(
                      PriorityStyle.label(call.priority),
                      style: AppText.captionMd.copyWith(
                        color: PriorityStyle.color(call.priority),
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ],
                ),
              ),
              Pill(
                icon: Icons.schedule,
                text: countdown,
                foreground: minutes < 10 ? AppColors.error : AppColors.ink,
              ),
            ],
          ),

          const SizedBox(height: AppSpacing.lg),

          Text(call.hospitalName, style: AppText.bodyStrong),
          if (call.hospitalAddress.isNotEmpty)
            Text(call.hospitalAddress, style: AppText.captionSm),

          const SizedBox(height: AppSpacing.md),

          Row(
            children: [
              Expanded(
                child: Wrap(
                  spacing: AppSpacing.xs,
                  runSpacing: AppSpacing.xs,
                  children: [
                    Pill(
                      icon: Icons.place_outlined,
                      text: '${call.distanceKm.toStringAsFixed(1)} km',
                    ),
                    Pill(
                      icon: Icons.directions_bike_outlined,
                      text: '${call.travelTimeMinutes} phút',
                    ),
                  ],
                ),
              ),
              if (onRoute != null)
                TextButton.icon(
                  onPressed: onRoute,
                  icon: const Icon(Icons.directions_outlined, size: 18),
                  label: const Text('Chỉ đường'),
                  style: TextButton.styleFrom(
                    foregroundColor: AppColors.ink,
                    textStyle: AppText.buttonSm,
                    padding: const EdgeInsets.symmetric(
                      horizontal: AppSpacing.sm,
                    ),
                  ),
                ),
            ],
          ),

          const SizedBox(height: AppSpacing.lg),

          Row(
            children: [
              Expanded(
                child: AppButton(
                  label: 'Từ chối',
                  variant: AppButtonVariant.secondary,
                  expand: true,
                  onPressed: busy ? null : onDecline,
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: AppButton(
                  label: 'Đồng ý hiến',
                  expand: true,
                  loading: busy,
                  onPressed: onAccept,
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

// =====================================================================
/// Loi goi da nhan, dang tren duong den. Khong con dem nguoc tra loi;
/// thay vao do la so dien thoai benh vien, chi duong va nut bao huy.
class _ActiveCallCard extends StatelessWidget {
  const _ActiveCallCard({
    required this.call,
    required this.busy,
    required this.onCancel,
    this.onRoute,
  });

  final PendingCall call;
  final bool busy;
  final VoidCallback onCancel;

  /// Mo man chi duong. Null thi an nut (chua co toa do benh vien).
  final VoidCallback? onRoute;

  @override
  Widget build(BuildContext context) {
    final DateFormat tf = DateFormat('HH:mm');

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(
        color: AppColors.canvas,
        borderRadius: AppRadius.rMd,
        border: Border.all(color: AppColors.successDeep, width: 1.5),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              BloodBadge(call.bloodGroupText),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(call.hospitalName, style: AppText.headingMd),
                    if (call.hospitalAddress.isNotEmpty) ...[
                      const SizedBox(height: 2),
                      Text(call.hospitalAddress, style: AppText.captionSm),
                    ],
                  ],
                ),
              ),
            ],
          ),

          const SizedBox(height: AppSpacing.md),

          Wrap(
            spacing: AppSpacing.xs,
            runSpacing: AppSpacing.xs,
            children: [
              Pill(
                icon: Icons.directions_bike_outlined,
                text: 'Khoảng ${call.travelTimeMinutes} phút',
                background: AppColors.successPale,
                foreground: AppColors.successDeep,
              ),
              Pill(
                icon: Icons.flag_outlined,
                text: 'Hạn chót ${tf.format(call.deadline.toLocal())}',
              ),
              if (call.hospitalPhone != null && call.hospitalPhone!.isNotEmpty)
                Pill(icon: Icons.phone_outlined, text: call.hospitalPhone!),
            ],
          ),

          const SizedBox(height: AppSpacing.lg),

          Row(
            children: [
              Expanded(
                child: AppButton(
                  label: 'Không đến được',
                  variant: AppButtonVariant.secondary,
                  expand: true,
                  loading: busy,
                  onPressed: busy ? null : onCancel,
                ),
              ),
              if (onRoute != null) ...[
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: AppButton(
                    label: 'Chỉ đường',
                    expand: true,
                    onPressed: onRoute,
                  ),
                ),
              ],
            ],
          ),
        ],
      ),
    );
  }
}

// =====================================================================
/// Chon ly do bao huy. Tra ve ma ly do, hoac null neu dong bang chon.
/// Phai chon ly do moi bat nut xac nhan: dieu phoi vien can biet de
/// quyet dinh goi bu ngay hay cho.
class _CancelSheet extends ConsumerStatefulWidget {
  const _CancelSheet({required this.hospitalName});

  final String hospitalName;

  @override
  ConsumerState<_CancelSheet> createState() => _CancelSheetState();
}

class _CancelSheetState extends ConsumerState<_CancelSheet> {
  String? _selected;

  @override
  Widget build(BuildContext context) {
    final AsyncValue<List<CancelReason>> reasons =
        ref.watch(cancelReasonsProvider);

    return Container(
      padding: const EdgeInsets.all(AppSpacing.xl),
      decoration: const BoxDecoration(
        color: AppColors.canvas,
        borderRadius: BorderRadius.vertical(top: Radius.circular(AppRadius.lg)),
      ),
      child: SafeArea(
        top: false,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Báo không đến được?', style: AppText.headingLg),
            const SizedBox(height: AppSpacing.sm),
            Text(
              '${widget.hospitalName} sẽ được báo ngay để gọi người khác. '
              'Báo sớm giúp người bệnh không phải chờ.',
              style: AppText.bodyMd,
            ),
            const SizedBox(height: AppSpacing.lg),

            reasons.when(
              loading: () => const Padding(
                padding: EdgeInsets.all(AppSpacing.lg),
                child: Center(child: CircularProgressIndicator()),
              ),
              error: (Object e, StackTrace _) => NoticeBox(
                tone: NoticeTone.error,
                message: e.toString().replaceFirst('Exception: ', ''),
              ),
              data: (List<CancelReason> list) => Column(
                children: [
                  for (final CancelReason r in list)
                    _ReasonTile(
                      text: r.text,
                      selected: _selected == r.code,
                      onTap: () => setState(() => _selected = r.code),
                    ),
                ],
              ),
            ),

            const SizedBox(height: AppSpacing.xl),
            Row(
              children: [
                Expanded(
                  child: AppButton(
                    label: 'Vẫn sẽ đến',
                    variant: AppButtonVariant.secondary,
                    expand: true,
                    onPressed: () => Navigator.of(context).pop(),
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: AppButton(
                    label: 'Báo hủy',
                    expand: true,
                    onPressed: _selected == null
                        ? null
                        : () => Navigator.of(context).pop(_selected),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

/// Mot dong ly do trong bang chon. Dung Semantics de trinh doc man hinh
/// doc duoc trang thai dang chon.
class _ReasonTile extends StatelessWidget {
  const _ReasonTile({
    required this.text,
    required this.selected,
    required this.onTap,
  });

  final String text;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.xs),
      child: Semantics(
        selected: selected,
        button: true,
        child: Material(
          color: selected ? AppColors.surfaceCard : AppColors.canvas,
          shape: RoundedRectangleBorder(
            borderRadius: AppRadius.rMd,
            side: BorderSide(
              color: selected ? AppColors.ink : AppColors.hairline,
              width: selected ? 1.5 : 1,
            ),
          ),
          child: InkWell(
            borderRadius: AppRadius.rMd,
            onTap: onTap,
            child: Padding(
              padding: const EdgeInsets.symmetric(
                horizontal: AppSpacing.lg,
                vertical: AppSpacing.md,
              ),
              child: Row(
                children: [
                  Icon(
                    selected
                        ? Icons.radio_button_checked
                        : Icons.radio_button_unchecked,
                    size: 20,
                    color: selected ? AppColors.ink : AppColors.mute,
                  ),
                  const SizedBox(width: AppSpacing.md),
                  Expanded(child: Text(text, style: AppText.bodyMd)),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

// =====================================================================
class _ConfirmSheet extends StatelessWidget {
  const _ConfirmSheet({required this.call, required this.accept});

  final PendingCall call;
  final bool accept;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.xl),
      decoration: const BoxDecoration(
        color: AppColors.canvas,
        borderRadius: BorderRadius.vertical(top: Radius.circular(AppRadius.lg)),
      ),
      child: SafeArea(
        top: false,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              accept ? 'Xác nhận đến hiến máu' : 'Từ chối lời gọi này?',
              style: AppText.headingLg,
            ),
            const SizedBox(height: AppSpacing.sm),
            Text(
              accept
                  ? 'Bệnh viện sẽ chờ bạn. Thời gian di chuyển ước tính '
                      'khoảng ${call.travelTimeMinutes} phút.'
                  : 'Điều phối viên sẽ tìm người khác cho ca này.',
              style: AppText.bodyMd,
            ),

            if (accept) ...[
              const SizedBox(height: AppSpacing.lg),
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(AppSpacing.lg),
                decoration: const BoxDecoration(
                  color: AppColors.surfaceCard,
                  borderRadius: AppRadius.rMd,
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(call.hospitalName, style: AppText.bodyStrong),
                    if (call.hospitalAddress.isNotEmpty) ...[
                      const SizedBox(height: 2),
                      Text(call.hospitalAddress, style: AppText.bodySm),
                    ],
                    if (call.hospitalPhone != null &&
                        call.hospitalPhone!.isNotEmpty) ...[
                      const SizedBox(height: AppSpacing.xs),
                      Row(
                        children: [
                          const Icon(Icons.phone_outlined,
                              size: 16, color: AppColors.mute),
                          const SizedBox(width: AppSpacing.xs),
                          Text(call.hospitalPhone!, style: AppText.bodySmStrong),
                        ],
                      ),
                    ],
                  ],
                ),
              ),
            ],

            const SizedBox(height: AppSpacing.xl),
            Row(
              children: [
                Expanded(
                  child: AppButton(
                    label: 'Huỷ',
                    variant: AppButtonVariant.secondary,
                    expand: true,
                    onPressed: () => Navigator.of(context).pop(false),
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: AppButton(
                    label: accept ? 'Đồng ý' : 'Từ chối',
                    expand: true,
                    onPressed: () => Navigator.of(context).pop(true),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}