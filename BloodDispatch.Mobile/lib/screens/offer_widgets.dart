import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/offer.dart';
import '../providers/offer_provider.dart';
import 'blood_test_widgets.dart' show ChoicePill;

// =====================================================================
// TINH NANG C - PHIA NGUOI HIEN
//
// Thay benh vien gan minh dang thieu nhom mau minh cho duoc -> chon ngay
// + khung gio -> benh vien xac nhan gio hen. May chu kiem dieu kien hien
// (gian cach, tam hoan, tuoi, can nang); o day chi lam mo ngay chua toi
// luot de nguoi hien khong chon nham.
// =====================================================================

const List<String> _weekdays = ['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'];

DateTime _day(DateTime d) => DateTime(d.year, d.month, d.day);

/// "Hôm nay" / "Mai" / "T4 24/12".
String offerDateLabel(DateTime date, DateTime today) {
  final int diff = _day(date).difference(_day(today)).inDays;
  if (diff == 0) return 'Hôm nay';
  if (diff == 1) return 'Mai';
  return '${_weekdays[date.weekday - 1]} ${DateFormat('dd/MM').format(date)}';
}

/// Dong mo ta lich: gio hen neu da hen, khong thi ngay + khung gio.
String offerWhenText(MyOffer o) {
  if (o.scheduledAt != null) {
    final DateTime at = o.scheduledAt!.toLocal();
    return 'Hẹn ${DateFormat('HH:mm').format(at)} · ${DateFormat('dd/MM').format(at)}';
  }
  return '${o.slotText} · ${DateFormat('dd/MM').format(o.preferredDate)}';
}

// ---------------------------------------------------------------------
Future<MyOffer?> showOfferSheet(
  BuildContext context, {
  required String hospitalId,
  required String hospitalName,
}) =>
    showModalBottomSheet<MyOffer>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (_) =>
          OfferSheet(hospitalId: hospitalId, hospitalName: hospitalName),
    );

class OfferSheet extends ConsumerStatefulWidget {
  const OfferSheet({
    super.key,
    required this.hospitalId,
    required this.hospitalName,
    this.now,
  });

  final String hospitalId;
  final String hospitalName;

  /// Gio "hien tai" - chi de kiem thu, mac dinh DateTime.now().
  final DateTime? now;

  @override
  ConsumerState<OfferSheet> createState() => _OfferSheetState();
}

class _OfferSheetState extends ConsumerState<OfferSheet> {
  DateTime? _date;
  String? _slot;
  bool _busy = false;
  String? _error;

  DateTime get _now => widget.now ?? DateTime.now();

  /// Khung gio da qua (chi xay ra voi hom nay).
  bool _slotPassed(OfferSlotInfo s, DateTime date) =>
      !s.endOn(date).isAfter(_now);

  Future<void> _submit() async {
    if (_date == null || _slot == null) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final MyOffer o = await ref
          .read(offerRepositoryProvider)
          .create(widget.hospitalId, _date!, _slot!);
      if (mounted) Navigator.of(context).pop(o);
    } catch (e) {
      if (mounted) {
        setState(() {
          _busy = false;
          _error = e.toString().replaceFirst('Exception: ', '');
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final AsyncValue<OfferEligibility> elig =
        ref.watch(offerEligibilityProvider);

    return Container(
      padding: const EdgeInsets.all(AppSpacing.xl),
      decoration: const BoxDecoration(
        color: AppColors.canvas,
        borderRadius: BorderRadius.vertical(top: Radius.circular(AppRadius.lg)),
      ),
      child: SafeArea(
        top: false,
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text('Đăng ký hiến máu', style: AppText.headingLg),
              const SizedBox(height: AppSpacing.xs),
              Text(widget.hospitalName, style: AppText.bodyStrong),
              const SizedBox(height: AppSpacing.lg),
              elig.when(
                loading: () => const Padding(
                  padding: EdgeInsets.all(AppSpacing.lg),
                  child: Center(child: CircularProgressIndicator()),
                ),
                error: (Object e, StackTrace _) => NoticeBox(
                  tone: NoticeTone.error,
                  message: e.toString().replaceFirst('Exception: ', ''),
                ),
                data: _form,
              ),
            ],
          ),
        ),
      ),
    );
  }

  Widget _form(OfferEligibility e) {
    if (!e.canOffer || e.earliestDate == null) {
      return Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          NoticeBox(
            message: e.reason ?? 'Hiện bạn chưa đăng ký được.',
          ),
          const SizedBox(height: AppSpacing.xl),
          AppButton(
            label: 'Đóng',
            variant: AppButtonVariant.secondary,
            expand: true,
            onPressed: () => Navigator.of(context).pop(),
          ),
        ],
      );
    }

    final DateTime today = _day(_now);
    final List<DateTime> days = [
      for (DateTime d = today;
          !d.isAfter(_day(e.latestDate));
          d = DateTime(d.year, d.month, d.day + 1))
        d,
    ];
    bool dayOpen(DateTime d) =>
        !d.isBefore(_day(e.earliestDate!)) &&
        e.slots.any((OfferSlotInfo s) => !_slotPassed(s, d));

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text('Ngày', style: AppText.bodySmStrong),
        const SizedBox(height: AppSpacing.sm),
        Wrap(
          spacing: AppSpacing.sm,
          runSpacing: AppSpacing.sm,
          children: [
            for (final DateTime d in days)
              ChoicePill(
                label: offerDateLabel(d, today),
                selected: _date == d,
                onTap: _busy || !dayOpen(d)
                    ? null
                    : () => setState(() {
                          _date = d;
                          // Khung da chon co the da qua o ngay moi
                          if (_slot != null &&
                              e.slots.any((OfferSlotInfo s) =>
                                  s.slot == _slot && _slotPassed(s, d))) {
                            _slot = null;
                          }
                        }),
              ),
          ],
        ),
        if (e.nextEligibleDate != null &&
            e.nextEligibleDate!.isAfter(today)) ...[
          const SizedBox(height: AppSpacing.xs),
          Text(
            'Bạn hiến lại được từ ${DateFormat('dd/MM').format(e.nextEligibleDate!)} '
            '(đủ khoảng cách giữa hai lần hiến).',
            style: AppText.captionSm,
          ),
        ],
        const SizedBox(height: AppSpacing.lg),
        Text('Khung giờ', style: AppText.bodySmStrong),
        const SizedBox(height: AppSpacing.sm),
        Wrap(
          spacing: AppSpacing.sm,
          runSpacing: AppSpacing.sm,
          children: [
            for (final OfferSlotInfo s in e.slots)
              ChoicePill(
                label: s.text,
                selected: _slot == s.slot,
                onTap: _busy || (_date != null && _slotPassed(s, _date!))
                    ? null
                    : () => setState(() => _slot = s.slot),
              ),
          ],
        ),
        const SizedBox(height: AppSpacing.lg),
        const NoticeBox(
          message: 'Bệnh viện sẽ thấy họ tên, nhóm máu và số điện thoại của '
              'bạn để xếp lịch. Bạn hủy được bất cứ lúc nào trước giờ hẹn.',
        ),
        if (_error != null) ...[
          const SizedBox(height: AppSpacing.md),
          NoticeBox(tone: NoticeTone.error, message: _error!),
        ],
        const SizedBox(height: AppSpacing.xl),
        Row(
          children: [
            Expanded(
              child: AppButton(
                label: 'Để sau',
                variant: AppButtonVariant.secondary,
                expand: true,
                onPressed: _busy ? null : () => Navigator.of(context).pop(),
              ),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: AppButton(
                label: 'Gửi đăng ký',
                expand: true,
                loading: _busy,
                onPressed:
                    _date == null || _slot == null || _busy ? null : _submit,
              ),
            ),
          ],
        ),
      ],
    );
  }
}

// ---------------------------------------------------------------------
/// "Dang ky hien cua ban" tren trang chu nguoi hien. An khi chua co gi.
class MyOffersSection extends ConsumerWidget {
  const MyOffersSection({super.key});

  Future<void> _cancel(BuildContext context, WidgetRef ref, MyOffer o) async {
    final bool? ok = await showDialog<bool>(
      context: context,
      builder: (BuildContext ctx) => AlertDialog(
        title: const Text('Hủy đăng ký hiến máu?'),
        content: Text(o.status == OfferStatuses.accepted
            ? '${o.hospitalName} sẽ được báo là bạn không đến theo lịch hẹn.'
            : 'Đăng ký tại ${o.hospitalName} sẽ được rút lại.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Giữ lại'),
          ),
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Hủy đăng ký'),
          ),
        ],
      ),
    );
    if (ok != true || !context.mounted) return;

    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);
    try {
      await ref.read(offerRepositoryProvider).cancel(o.id);
      messenger.showSnackBar(
          const SnackBar(content: Text('Đã hủy đăng ký hiến máu.')));
    } catch (e) {
      messenger.showSnackBar(SnackBar(
          content: Text(e.toString().replaceFirst('Exception: ', ''))));
    }
    ref.invalidate(myOffersProvider);
    ref.invalidate(offerEligibilityProvider);
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final List<MyOffer> all = ref.watch(myOffersProvider).maybeWhen(
          data: (List<MyOffer> l) => l,
          orElse: () => const <MyOffer>[],
        );
    // Dang mo, cong them mot ket qua gan nhat (de thay benh vien tra loi gi)
    final List<MyOffer> shown = [
      ...all.where((MyOffer o) => o.active),
      ...all.where((MyOffer o) => !o.active).take(1),
    ];
    if (shown.isEmpty) return const SizedBox.shrink();

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text('Đăng ký hiến của bạn', style: AppText.headingMd),
        const SizedBox(height: AppSpacing.md),
        for (final MyOffer o in shown)
          Container(
            margin: const EdgeInsets.only(bottom: AppSpacing.sm),
            padding: const EdgeInsets.all(AppSpacing.md),
            decoration: const BoxDecoration(
              color: AppColors.surfaceCard,
              borderRadius: AppRadius.rMd,
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Expanded(
                      child: Text(o.hospitalName,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: AppText.bodyStrong),
                    ),
                    OfferStatusPill(status: o.status),
                  ],
                ),
                const SizedBox(height: 2),
                Text(offerWhenText(o), style: AppText.captionSm),
                if (o.declineReasonText != null) ...[
                  const SizedBox(height: 2),
                  Text('Lý do: ${o.declineReasonText}',
                      style: AppText.captionSm),
                ],
                if (o.canCancel) ...[
                  const SizedBox(height: AppSpacing.sm),
                  AppButton(
                    label: 'Hủy đăng ký',
                    variant: AppButtonVariant.secondary,
                    expand: true,
                    onPressed: () => _cancel(context, ref, o),
                  ),
                ],
              ],
            ),
          ),
        const SizedBox(height: AppSpacing.xxl),
      ],
    );
  }
}

/// Nhan trang thai dang ky (dung chung cho nguoi hien va benh vien).
class OfferStatusPill extends StatelessWidget {
  const OfferStatusPill({super.key, required this.status});

  final String status;

  @override
  Widget build(BuildContext context) {
    final (Color bg, Color fg) = switch (status) {
      OfferStatuses.accepted ||
      OfferStatuses.completed =>
        (AppColors.successPale, AppColors.successDeep),
      OfferStatuses.pending => (AppColors.canvas, AppColors.ink),
      OfferStatuses.declined ||
      OfferStatuses.noShow =>
        (AppColors.primaryTint, AppColors.error),
      _ => (AppColors.secondaryBg, AppColors.body),
    };
    return Pill(
        text: OfferStatuses.label(status), background: bg, foreground: fg);
  }
}
