import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/contact_launcher.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/offer.dart';
import '../providers/blood_test_provider.dart';
import '../providers/dispatcher_home_provider.dart';
import '../providers/offer_provider.dart';
import '../providers/request_provider.dart';
import 'blood_test_widgets.dart';

// =====================================================================
// TINH NANG C - HOP THU "NGUOI HIEN DANG KY" CUA BENH VIEN
//
// Cho xac nhan -> Nhan lich (chon gio trong khung) / Tu choi (ly do).
// Da hen      -> Da hien (chon tinh vao yeu cau nao) / Khong den (sau gio hen).
// Vua hien    -> Ghi nhom mau xet nghiem (tinh nang B).
// =====================================================================

/// Cac gio hen chon duoc: moi 30 phut trong khung, bo gio da qua.
List<DateTime> offerTimeChoices(DateTime windowStart, DateTime windowEnd, DateTime now) {
  final List<DateTime> out = [];
  final DateTime start = windowStart.toLocal();
  final DateTime end = windowEnd.toLocal();
  for (DateTime t = start;
      !t.isAfter(end.subtract(const Duration(minutes: 30)));
      t = t.add(const Duration(minutes: 30))) {
    if (!t.isBefore(now)) out.add(t);
  }
  return out;
}

/// Dong mo ta lich trong hop thu.
String inboxWhenText(InboxOffer o) {
  final DateFormat hm = DateFormat('HH:mm');
  final DateFormat dm = DateFormat('dd/MM');
  if (o.scheduledAt != null) {
    final DateTime at = o.scheduledAt!.toLocal();
    return 'Hẹn ${hm.format(at)} · ${dm.format(at)}';
  }
  return '${o.slotText} · ${dm.format(o.preferredDate)}';
}

class OffersInboxScreen extends ConsumerStatefulWidget {
  const OffersInboxScreen({super.key, this.now});

  /// Gio "hien tai" - chi de kiem thu.
  final DateTime? now;

  @override
  ConsumerState<OffersInboxScreen> createState() => _OffersInboxScreenState();
}

class _OffersInboxScreenState extends ConsumerState<OffersInboxScreen> {
  String? _busyId;

  DateTime get _now => widget.now ?? DateTime.now();

  void _refreshAll() {
    ref.invalidate(offersInboxProvider);
    ref.invalidate(dispatcherHomeProvider);
    ref.invalidate(openRequestsProvider);
  }

  /// Chay mot thao tac tren dang ky: khoa nut, bao loi / ket qua, tai lai.
  Future<void> _run(String offerId, Future<String?> Function() work) async {
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);
    setState(() => _busyId = offerId);
    try {
      final String? done = await work();
      if (done != null) messenger.showSnackBar(SnackBar(content: Text(done)));
    } catch (e) {
      messenger.showSnackBar(SnackBar(
          content: Text(e.toString().replaceFirst('Exception: ', ''))));
    } finally {
      if (mounted) {
        setState(() => _busyId = null);
        _refreshAll();
      }
    }
  }

  Future<void> _accept(InboxOffer o) async {
    final _TimeChoice? choice = await showModalBottomSheet<_TimeChoice>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (_) => _AcceptSheet(offer: o, now: _now),
    );
    if (choice == null || !mounted) return;
    await _run(o.id, () async {
      final OfferActionResult r =
          await ref.read(offerRepositoryProvider).accept(o.id, choice.at);
      final DateTime? at = r.scheduledAt?.toLocal();
      return at == null
          ? 'Đã nhận lịch.'
          : 'Đã hẹn ${o.donorName} lúc ${DateFormat('HH:mm dd/MM').format(at)}.';
    });
  }

  Future<void> _decline(InboxOffer o) async {
    final String? code = await showModalBottomSheet<String>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (_) => _DeclineSheet(offer: o),
    );
    if (code == null || !mounted) return;
    await _run(o.id, () async {
      await ref.read(offerRepositoryProvider).decline(o.id, code);
      return o.accepted ? 'Đã hủy lịch hẹn.' : 'Đã từ chối đăng ký.';
    });
  }

  Future<void> _complete(InboxOffer o) async {
    final _RequestChoice? choice = await showModalBottomSheet<_RequestChoice>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (_) => _CompleteSheet(offer: o),
    );
    if (choice == null || !mounted) return;
    await _run(o.id, () async {
      final OfferActionResult r = await ref
          .read(offerRepositoryProvider)
          .complete(o.id, choice.requestId);
      if (!r.countedTowardRequest) {
        return 'Đã ghi nhận lần hiến. Ghi nhóm máu xét nghiệm khi có kết quả.';
      }
      return r.requestStatus == 'Fulfilled'
          ? 'Đã ghi nhận lần hiến — yêu cầu đã đủ máu.'
          : 'Đã ghi nhận lần hiến và tính vào yêu cầu.';
    });
  }

  Future<void> _noShow(InboxOffer o) async {
    final bool? ok = await showDialog<bool>(
      context: context,
      builder: (BuildContext ctx) => AlertDialog(
        title: const Text('Đánh dấu không đến?'),
        content: Text('${o.donorName} không đến theo lịch hẹn '
            '${inboxWhenText(o).toLowerCase()}.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Chưa'),
          ),
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Không đến'),
          ),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    await _run(o.id, () async {
      await ref.read(offerRepositoryProvider).noShow(o.id);
      return 'Đã đánh dấu không đến.';
    });
  }

  Future<void> _bloodTest(InboxOffer o) async {
    final BloodTestResult? r = await showBloodTestSheet(
      context,
      donationId: o.donationId!,
      donorName: o.donorName,
      currentGroupText: o.bloodGroupText,
    );
    if (r == null || !mounted) return;
    _refreshAll();
    ScaffoldMessenger.of(context)
        .showSnackBar(SnackBar(content: Text(bloodTestOutcomeText(r))));
  }

  Future<void> _call(InboxOffer o) async {
    final bool opened = await ref
        .read(contactLauncherProvider)
        .open(phoneUri(o.donorPhone!));
    if (!opened && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
          content: Text('Máy không mở được ứng dụng gọi. Số: ${o.donorPhone}')));
    }
  }

  @override
  Widget build(BuildContext context) {
    final AsyncValue<List<InboxOffer>> inbox = ref.watch(offersInboxProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Người hiến đăng ký')),
      body: inbox.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (Object e, StackTrace _) => Center(
          child: StateView(
            icon: Icons.cloud_off_outlined,
            message: e.toString().replaceFirst('Exception: ', ''),
            actionLabel: 'Thử lại',
            onAction: () => ref.invalidate(offersInboxProvider),
          ),
        ),
        data: (List<InboxOffer> list) {
          if (list.isEmpty) {
            return const Center(
              child: StateView(
                icon: Icons.event_available_outlined,
                message: 'Chưa có người hiến nào đăng ký.\n'
                    'Người hiến thấy bệnh viện đang thiếu nhóm máu của họ '
                    'sẽ đăng ký từ ứng dụng.',
              ),
            );
          }
          final List<InboxOffer> pending =
              list.where((InboxOffer o) => o.pending).toList();
          final List<InboxOffer> accepted =
              list.where((InboxOffer o) => o.accepted).toList();
          final List<InboxOffer> done =
              list.where((InboxOffer o) => o.completed).toList();

          return RefreshIndicator(
            color: AppColors.ink,
            backgroundColor: AppColors.canvas,
            onRefresh: () async {
              ref.invalidate(offersInboxProvider);
              try {
                await ref.read(offersInboxProvider.future);
              } catch (_) {}
            },
            child: ListView(
              padding: const EdgeInsets.fromLTRB(
                  AppSpacing.lg, AppSpacing.lg, AppSpacing.lg, AppSpacing.xxl),
              children: [
                for (final (String title, List<InboxOffer> items) in [
                  ('Chờ xác nhận', pending),
                  ('Đã hẹn', accepted),
                  ('Vừa hiến', done),
                ])
                  if (items.isNotEmpty) ...[
                    Text('$title (${items.length})', style: AppText.headingMd),
                    const SizedBox(height: AppSpacing.md),
                    for (final InboxOffer o in items)
                      Padding(
                        padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                        child: _OfferCard(
                          offer: o,
                          now: _now,
                          busy: _busyId == o.id,
                          locked: _busyId != null,
                          onAccept: () => _accept(o),
                          onDecline: () => _decline(o),
                          onComplete: () => _complete(o),
                          onNoShow: () => _noShow(o),
                          onBloodTest: () => _bloodTest(o),
                          onCall: o.donorPhone == null ? null : () => _call(o),
                        ),
                      ),
                    const SizedBox(height: AppSpacing.lg),
                  ],
              ],
            ),
          );
        },
      ),
    );
  }
}

// ---------------------------------------------------------------------
class _OfferCard extends StatelessWidget {
  const _OfferCard({
    required this.offer,
    required this.now,
    required this.busy,
    required this.locked,
    required this.onAccept,
    required this.onDecline,
    required this.onComplete,
    required this.onNoShow,
    required this.onBloodTest,
    required this.onCall,
  });

  final InboxOffer offer;
  final DateTime now;
  final bool busy;

  /// Dang xu ly mot dang ky khac: khoa nut de khong bam chong.
  final bool locked;
  final VoidCallback onAccept;
  final VoidCallback onDecline;
  final VoidCallback onComplete;
  final VoidCallback onNoShow;
  final VoidCallback onBloodTest;
  final VoidCallback? onCall;

  @override
  Widget build(BuildContext context) {
    final InboxOffer o = offer;
    VoidCallback? guard(VoidCallback f) => locked ? null : f;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              Expanded(child: Text(o.donorName, style: AppText.bodyStrong)),
              BloodGroupPill(
                text: o.bloodGroupText,
                verified: o.bloodGroupVerified,
                background: AppColors.canvas,
              ),
            ],
          ),
          const SizedBox(height: 2),
          Text(
            '${o.age} tuổi · '
            '${o.donationCount == 0 ? 'chưa hiến lần nào' : 'đã hiến ${o.donationCount} lần'}'
            '${o.donorPhone == null ? '' : ' · ${o.donorPhone}'}',
            style: AppText.captionSm,
          ),
          const SizedBox(height: 2),
          Text(
            o.completed ? 'Đã hiến' : inboxWhenText(o),
            style: AppText.captionMd.copyWith(color: AppColors.ink),
          ),
          if (!o.eligibleNow && o.ineligibleReason != null) ...[
            const SizedBox(height: AppSpacing.sm),
            NoticeBox(tone: NoticeTone.error, message: o.ineligibleReason!),
          ],
          const SizedBox(height: AppSpacing.sm),
          if (o.pending)
            Row(
              children: [
                Expanded(
                  child: AppButton(
                    label: 'Từ chối',
                    variant: AppButtonVariant.secondary,
                    expand: true,
                    onPressed: guard(onDecline),
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: AppButton(
                    label: 'Nhận lịch',
                    expand: true,
                    loading: busy,
                    // Khong du dieu kien thi may chu cung chan: khoa nut luon.
                    onPressed: o.eligibleNow ? guard(onAccept) : null,
                  ),
                ),
              ],
            )
          else if (o.accepted) ...[
            Row(
              children: [
                Expanded(
                  child: AppButton(
                    label: 'Không đến',
                    variant: AppButtonVariant.secondary,
                    expand: true,
                    onPressed: o.canMarkNoShow(now) ? guard(onNoShow) : null,
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: AppButton(
                    label: 'Đã hiến',
                    expand: true,
                    loading: busy,
                    onPressed: guard(onComplete),
                  ),
                ),
              ],
            ),
            const SizedBox(height: AppSpacing.xs),
            // Wrap: man hep (360 dp) thi xuong dong thay vi tran ngang.
            Wrap(
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: AppSpacing.sm,
              children: [
                if (onCall != null)
                  TextButton.icon(
                    onPressed: onCall,
                    icon: const Icon(Icons.call_outlined, size: 18),
                    label: const Text('Gọi người hiến'),
                  ),
                TextButton(
                  onPressed: guard(onDecline),
                  child: const Text('Hủy lịch'),
                ),
              ],
            ),
          ] else if (o.needsBloodTest)
            AppButton(
              label: 'Ghi nhóm máu xét nghiệm',
              icon: Icons.science_outlined,
              variant: AppButtonVariant.secondary,
              expand: true,
              onPressed: guard(onBloodTest),
            )
          else if (o.completed)
            Text('Đã ghi nhóm máu xét nghiệm.', style: AppText.captionSm),
        ],
      ),
    );
  }
}

// ---------------------------------------------------------------------
/// Ket qua bang chon gio: [at] null = may chu tu lam tron gio gan nhat.
class _TimeChoice {
  const _TimeChoice(this.at);
  final DateTime? at;
}

class _AcceptSheet extends StatefulWidget {
  const _AcceptSheet({required this.offer, required this.now});

  final InboxOffer offer;
  final DateTime now;

  @override
  State<_AcceptSheet> createState() => _AcceptSheetState();
}

class _AcceptSheetState extends State<_AcceptSheet> {
  late final List<DateTime> _choices = offerTimeChoices(
      widget.offer.windowStart, widget.offer.windowEnd, widget.now);
  late DateTime? _at = _choices.isEmpty ? null : _choices.first;

  @override
  Widget build(BuildContext context) {
    final DateFormat hm = DateFormat('HH:mm');
    return _Sheet(
      title: 'Nhận lịch hiến máu',
      subtitle: '${widget.offer.donorName} chọn '
          '${widget.offer.slotText.toLowerCase()} · '
          '${DateFormat('dd/MM').format(widget.offer.preferredDate)}.',
      confirmLabel: 'Nhận lịch',
      onConfirm: () => Navigator.of(context).pop(_TimeChoice(_at)),
      child: _choices.isEmpty
          ? Text('Khung giờ đã bắt đầu — hẹn vào giờ gần nhất.',
              style: AppText.bodyMd)
          : Wrap(
              spacing: AppSpacing.sm,
              runSpacing: AppSpacing.sm,
              children: [
                for (final DateTime t in _choices)
                  ChoicePill(
                    label: hm.format(t),
                    selected: _at == t,
                    onTap: () => setState(() => _at = t),
                  ),
              ],
            ),
    );
  }
}

class _DeclineSheet extends ConsumerStatefulWidget {
  const _DeclineSheet({required this.offer});

  final InboxOffer offer;

  @override
  ConsumerState<_DeclineSheet> createState() => _DeclineSheetState();
}

class _DeclineSheetState extends ConsumerState<_DeclineSheet> {
  String? _code;

  @override
  Widget build(BuildContext context) {
    final AsyncValue<List<OfferDeclineReason>> reasons =
        ref.watch(offerDeclineReasonsProvider);
    final bool cancelling = widget.offer.accepted;

    return _Sheet(
      title: cancelling ? 'Hủy lịch đã hẹn?' : 'Từ chối đăng ký?',
      subtitle: '${widget.offer.donorName} sẽ nhận thông báo kèm lý do.',
      confirmLabel: cancelling ? 'Hủy lịch' : 'Từ chối',
      onConfirm: _code == null ? null : () => Navigator.of(context).pop(_code),
      child: reasons.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (Object e, StackTrace _) => NoticeBox(
          tone: NoticeTone.error,
          message: e.toString().replaceFirst('Exception: ', ''),
        ),
        data: (List<OfferDeclineReason> list) => Wrap(
          spacing: AppSpacing.sm,
          runSpacing: AppSpacing.sm,
          children: [
            for (final OfferDeclineReason r in list)
              ChoicePill(
                label: r.text,
                selected: _code == r.code,
                onTap: () => setState(() => _code = r.code),
              ),
          ],
        ),
      ),
    );
  }
}

/// Ket qua bang Da hien: [requestId] null = khong tinh vao yeu cau nao.
class _RequestChoice {
  const _RequestChoice(this.requestId);
  final String? requestId;
}

class _CompleteSheet extends StatefulWidget {
  const _CompleteSheet({required this.offer});

  final InboxOffer offer;

  @override
  State<_CompleteSheet> createState() => _CompleteSheetState();
}

class _CompleteSheetState extends State<_CompleteSheet> {
  // Mac dinh: yeu cau gap nhat (may chu da sap theo han chot).
  late String? _requestId = widget.offer.compatibleRequests.isEmpty
      ? null
      : widget.offer.compatibleRequests.first.requestId;

  @override
  Widget build(BuildContext context) {
    final List<OfferRequestOption> options = widget.offer.compatibleRequests;
    final DateFormat hm = DateFormat('HH:mm dd/MM');

    return _Sheet(
      title: 'Xác nhận đã hiến',
      subtitle: '${widget.offer.donorName} · nhóm ${widget.offer.bloodGroupText}. '
          'Chọn yêu cầu được tính đơn vị máu này.',
      confirmLabel: 'Đã hiến',
      onConfirm: () => Navigator.of(context).pop(_RequestChoice(_requestId)),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          for (final OfferRequestOption r in options)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.sm),
              child: ChoicePill(
                label: 'Yêu cầu ${r.bloodGroupText} · còn thiếu '
                    '${r.unitsRemaining} · hạn ${hm.format(r.deadline.toLocal())}',
                selected: _requestId == r.requestId,
                onTap: () => setState(() => _requestId = r.requestId),
              ),
            ),
          ChoicePill(
            label: 'Không tính vào yêu cầu nào (nhập kho)',
            selected: _requestId == null,
            onTap: () => setState(() => _requestId = null),
          ),
        ],
      ),
    );
  }
}

/// Khung bang chung cho ba bang tren.
class _Sheet extends StatelessWidget {
  const _Sheet({
    required this.title,
    required this.subtitle,
    required this.confirmLabel,
    required this.onConfirm,
    required this.child,
  });

  final String title;
  final String subtitle;
  final String confirmLabel;
  final VoidCallback? onConfirm;
  final Widget child;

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
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(title, style: AppText.headingLg),
              const SizedBox(height: AppSpacing.sm),
              Text(subtitle, style: AppText.bodyMd),
              const SizedBox(height: AppSpacing.lg),
              child,
              const SizedBox(height: AppSpacing.xl),
              Row(
                children: [
                  Expanded(
                    child: AppButton(
                      label: 'Để sau',
                      variant: AppButtonVariant.secondary,
                      expand: true,
                      onPressed: () => Navigator.of(context).pop(),
                    ),
                  ),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(
                    child: AppButton(
                      label: confirmLabel,
                      expand: true,
                      onPressed: onConfirm,
                    ),
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}
