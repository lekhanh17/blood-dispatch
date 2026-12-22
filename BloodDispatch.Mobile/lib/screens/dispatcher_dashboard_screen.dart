import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/auto_refresh.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/dispatcher_home.dart';
import '../models/inventory.dart';
import '../models/models.dart';
import '../providers/detail_provider.dart';
import '../providers/dispatcher_home_provider.dart';
import '../providers/offer_provider.dart';
import '../providers/request_provider.dart';
import 'ai_performance_screen.dart';
import 'arrival_check_in_screen.dart';
import 'create_request_screen.dart';
import 'inventory_screen.dart';
import 'blood_test_widgets.dart';
import 'offers_inbox_screen.dart';
import 'qr_scan_screen.dart';
import 'request_detail_screen.dart';
import 'walk_in_screen.dart';

// =====================================================================
// TRANG CHU DIEU PHOI VIEN
//
// Tu tren xuong:
//   1. Tong quan hom nay - 4 o so
//   2. Loi tat          - Tao yeu cau / Kho mau / Quet QR / Yeu cau
//   3. Can xu ly ngay   - sap het han, chua dieu phoi, cho xac nhan
//   4. Kho mau          - 8 nhom, nhom duoi nguong to do
//
// Tu tai lai moi 15 giay (AutoRefresh) de so "dang den" luon moi.
// =====================================================================

class DispatcherDashboardScreen extends ConsumerWidget {
  const DispatcherDashboardScreen({super.key, required this.onOpenRequests});

  /// Chuyen sang the "Yeu cau" o thanh duoi
  final VoidCallback onOpenRequests;

  void _refresh(WidgetRef ref) {
    ref.invalidate(dispatcherHomeProvider);
    ref.invalidate(openRequestsProvider);
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final AsyncValue<DispatcherHome> home = ref.watch(dispatcherHomeProvider);

    return AutoRefresh(
      interval: const Duration(seconds: 15),
      onTick: () => ref.invalidate(dispatcherHomeProvider),
      child: Scaffold(
        appBar: AppBar(
          titleSpacing: AppSpacing.lg,
          title: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Icon(Icons.bloodtype, color: AppColors.primary, size: 28),
              const SizedBox(width: AppSpacing.sm),
              Text('BloodDispatch', style: AppText.headingMd),
            ],
          ),
          actions: [
            CircleIconButton(
              icon: Icons.refresh,
              tooltip: 'Tải lại',
              onPressed: () => _refresh(ref),
            ),
            const SizedBox(width: AppSpacing.lg),
          ],
        ),
        body: home.when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (Object e, StackTrace _) => Center(
            child: StateView(
              icon: Icons.cloud_off_outlined,
              message: e.toString().replaceFirst('Exception: ', ''),
              actionLabel: 'Thử lại',
              onAction: () => _refresh(ref),
            ),
          ),
          data: (DispatcherHome h) => RefreshIndicator(
            color: AppColors.ink,
            backgroundColor: AppColors.canvas,
            onRefresh: () async {
              try {
                await ref.refresh(dispatcherHomeProvider.future);
              } catch (_) {}
            },
            child: ListView(
              padding: const EdgeInsets.fromLTRB(
                AppSpacing.lg,
                AppSpacing.xl,
                AppSpacing.lg,
                AppSpacing.xxl,
              ),
              children: [
                Text('Tổng quan hôm nay', style: AppText.headingXl),
                const SizedBox(height: AppSpacing.xs),
                Row(
                  children: [
                    const Icon(Icons.local_hospital_outlined,
                        size: 16, color: AppColors.mute),
                    const SizedBox(width: AppSpacing.xs),
                    Flexible(
                      child: Text(
                        h.hospitalName,
                        overflow: TextOverflow.ellipsis,
                        style: AppText.bodySm.copyWith(color: AppColors.mute),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: AppSpacing.lg),
                _StatsGrid(stats: h.stats),
                const SizedBox(height: AppSpacing.xl),
                _Shortcuts(
                  onCreate: () => _create(context, ref),
                  onInventory: () => _openInventory(context, ref),
                  onScan: () => _scan(context, ref),
                  onRequests: onOpenRequests,
                ),
                const SizedBox(height: AppSpacing.md),
                // Tinh nang C: nguoi hien chu dong dang ky hien.
                OffersTile(
                  pending: h.pendingOffers,
                  upcoming: h.upcomingOffers,
                  onTap: () => Navigator.of(context)
                      .push(MaterialPageRoute<void>(
                        builder: (_) => const OffersInboxScreen(),
                      ))
                      .then((_) => ref.invalidate(dispatcherHomeProvider)),
                ),
                const SizedBox(height: AppSpacing.md),
                _AiPerformanceTile(
                  onTap: () => Navigator.of(context).push(
                    MaterialPageRoute<void>(
                      builder: (_) => const AiPerformanceScreen(),
                    ),
                  ),
                ),
                const SizedBox(height: AppSpacing.xxl),
                _ActionSection(
                  items: h.actionItems,
                  onOpen: (ActionItem a) => _openRequest(context, ref, a),
                ),
                // Muc 6.8: chi hien khi co nhom sap thieu / can theo doi -
                // khong co thi khong chiem cho tren trang chu.
                if (h.supplyAlerts.isNotEmpty) ...[
                  const SizedBox(height: AppSpacing.xxl),
                  SupplyAlertSection(
                    alerts: h.supplyAlerts,
                    onOpen: () => _openInventory(context, ref),
                  ),
                ],
                if (h.inventory.isNotEmpty) ...[
                  const SizedBox(height: AppSpacing.xxl),
                  _InventorySection(
                    items: h.inventory,
                    lowStockUnits: h.lowStockUnits,
                    onEdit: () => _openInventory(context, ref),
                  ),
                ],
              ],
            ),
          ),
        ),
      ),
    );
  }

  // -------------------------------------------------------------------
  Future<void> _create(BuildContext context, WidgetRef ref) async {
    final bool? created = await Navigator.of(context).push<bool>(
      MaterialPageRoute(builder: (_) => const CreateRequestScreen()),
    );
    if (created == true) _refresh(ref);
  }

  Future<void> _openInventory(BuildContext context, WidgetRef ref) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(builder: (_) => const InventoryScreen()),
    );
    ref.invalidate(dispatcherHomeProvider);
  }

  Future<void> _openRequest(
      BuildContext context, WidgetRef ref, ActionItem a) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => RequestDetailScreen(requestId: a.requestId),
      ),
    );
    _refresh(ref);
  }

  /// Quet the nguoi hien -> tim loi goi dang den -> man hinh tiep nhan
  /// (phieu khai truoc, gio den, lich su hien) -> xac nhan "Da hien".
  /// Tinh nang D: quet ma ky so -> dang toi theo loi goi (man tiep nhan
  /// cu) / co lich hen / tu den (man tiep nhan moi).
  Future<void> _scan(BuildContext context, WidgetRef ref) async {
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);

    final String? qr = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => const QrScanScreen()),
    );
    if (qr == null || !context.mounted) return;

    try {
      final ScanResult s =
          await ref.read(dispatcherHomeRepositoryProvider).scan(qr);
      if (!context.mounted) return;

      if (s.kind == ScanKinds.arrival && s.arrival != null) {
        await _checkInArrival(context, ref, s.arrival!);
        return;
      }

      final WalkInChoice? choice = await Navigator.of(context).push<WalkInChoice>(
        MaterialPageRoute(builder: (_) => WalkInScreen(scan: s)),
      );
      if (choice == null || !context.mounted) return;

      final String? donationId = await submitWalkIn(
        scan: s,
        qr: qr,
        choice: choice,
        offers: ref.read(offerRepositoryProvider),
        home: ref.read(dispatcherHomeRepositoryProvider),
      );

      _refresh(ref);
      ref.invalidate(offersInboxProvider);
      if (!context.mounted) return;
      messenger.showSnackBar(SnackBar(
        content: Text('Đã ghi nhận ${s.donor.name} hiến máu.'),
        duration: const Duration(seconds: 10),
        // Tinh nang B: ghi nhom mau xet nghiem khi co ket qua.
        action: donationId == null || donationId.isEmpty
            ? null
            : SnackBarAction(
                label: 'Ghi nhóm máu',
                onPressed: () => recordBloodTest(
                  context,
                  donationId: donationId,
                  donorName: s.donor.name,
                  currentGroupText: s.donor.bloodGroupText,
                  onSaved: () => _refresh(ref),
                ),
              ),
      ));
    } catch (e) {
      messenger.showSnackBar(SnackBar(
        content: Text(e.toString().replaceFirst('Exception: ', '')),
      ));
    }
  }

  /// Nguoi dang toi theo loi goi khan: man tiep nhan cu (phieu khai truoc).
  Future<void> _checkInArrival(
      BuildContext context, WidgetRef ref, ArrivalLookup a) async {
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);
    try {
      final bool? ok = await Navigator.of(context).push<bool>(
        MaterialPageRoute(builder: (_) => ArrivalCheckInScreen(arrival: a)),
      );
      if (ok != true || !context.mounted) return;

      await ref
          .read(arrivalRepositoryProvider)
          .confirmDonation(a.requestId, a.callId);

      ref.invalidate(requestDetailProvider(a.requestId));
      _refresh(ref);
      messenger.showSnackBar(SnackBar(
        content: Text('Đã ghi nhận ${a.donorName} hiến máu.'),
      ));
    } catch (e) {
      messenger.showSnackBar(SnackBar(
        content: Text(e.toString().replaceFirst('Exception: ', '')),
      ));
    }
  }
}

// =====================================================================
// 1. TONG QUAN HOM NAY
// =====================================================================
class _StatsGrid extends StatelessWidget {
  const _StatsGrid({required this.stats});

  final DispatcherStats stats;

  @override
  Widget build(BuildContext context) {
    return Column(
      children: [
        Row(
          children: [
            Expanded(
              child: _StatCard(
                icon: Icons.assignment_outlined,
                value: stats.openRequests,
                label: 'Yêu cầu đang mở',
              ),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: _StatCard(
                icon: Icons.directions_walk,
                value: stats.donorsOnTheWay,
                label: 'Người đang đến',
                highlight: stats.donorsOnTheWay > 0,
              ),
            ),
          ],
        ),
        const SizedBox(height: AppSpacing.sm),
        Row(
          children: [
            Expanded(
              child: _StatCard(
                icon: Icons.bloodtype_outlined,
                value: stats.unitsCollectedToday,
                label: 'Đơn vị hiến hôm nay',
              ),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: _StatCard(
                icon: Icons.send_outlined,
                value: stats.callsSentToday,
                label: 'Lời gọi hôm nay',
              ),
            ),
          ],
        ),
      ],
    );
  }
}

class _StatCard extends StatelessWidget {
  const _StatCard({
    required this.icon,
    required this.value,
    required this.label,
    this.highlight = false,
  });

  final IconData icon;
  final int value;
  final String label;
  final bool highlight;

  @override
  Widget build(BuildContext context) {
    final Color fg = highlight ? AppColors.successDeep : AppColors.ink;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        color: highlight ? AppColors.successPale : AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(icon, size: 20, color: highlight ? fg : AppColors.mute),
          const SizedBox(height: AppSpacing.sm),
          Text('$value', style: AppText.headingXl.copyWith(color: fg)),
          const SizedBox(height: 2),
          Text(label, style: AppText.captionSm),
        ],
      ),
    );
  }
}

// =====================================================================
// 2. LOI TAT
// =====================================================================
class _Shortcuts extends StatelessWidget {
  const _Shortcuts({
    required this.onCreate,
    required this.onInventory,
    required this.onScan,
    required this.onRequests,
  });

  final VoidCallback onCreate;
  final VoidCallback onInventory;
  final VoidCallback onScan;
  final VoidCallback onRequests;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: _ShortcutTile(
              icon: Icons.add_circle_outline,
              label: 'Tạo yêu cầu',
              onTap: onCreate),
        ),
        const SizedBox(width: AppSpacing.sm),
        Expanded(
          child: _ShortcutTile(
              icon: Icons.inventory_2_outlined,
              label: 'Kho máu',
              onTap: onInventory),
        ),
        const SizedBox(width: AppSpacing.sm),
        Expanded(
          child: _ShortcutTile(
              icon: Icons.qr_code_scanner,
              label: 'Quét QR',
              onTap: onScan),
        ),
        const SizedBox(width: AppSpacing.sm),
        Expanded(
          child: _ShortcutTile(
              icon: Icons.list_alt,
              label: 'Yêu cầu',
              onTap: onRequests),
        ),
      ],
    );
  }
}

class _ShortcutTile extends StatelessWidget {
  const _ShortcutTile({
    required this.icon,
    required this.label,
    required this.onTap,
  });

  final IconData icon;
  final String label;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Pressable(
      onTap: onTap,
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.md),
      child: Column(
        children: [
          Icon(icon, color: AppColors.primary, size: 26),
          const SizedBox(height: AppSpacing.xs),
          Text(
            label,
            textAlign: TextAlign.center,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: AppText.captionMd.copyWith(fontWeight: FontWeight.w700),
          ),
        ],
      ),
    );
  }
}

// =====================================================================
// O mo hop thu "Nguoi hien dang ky" (tinh nang C)
// =====================================================================
class OffersTile extends StatelessWidget {
  const OffersTile({
    super.key,
    required this.pending,
    required this.upcoming,
    required this.onTap,
  });

  final int pending;
  final int upcoming;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final String sub = pending == 0 && upcoming == 0
        ? 'Chưa có đăng ký mới'
        : [
            if (pending > 0) '$pending chờ xác nhận',
            if (upcoming > 0) '$upcoming lịch đã hẹn',
          ].join(' · ');

    return Pressable(
      onTap: onTap,
      padding: const EdgeInsets.all(AppSpacing.md),
      child: Row(
        children: [
          const Icon(Icons.event_available_outlined, color: AppColors.primary),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text('Người hiến đăng ký', style: AppText.bodyStrong),
                Text(sub, style: AppText.captionSm),
              ],
            ),
          ),
          if (pending > 0) ...[
            Semantics(
              label: '$pending đăng ký chờ xác nhận',
              excludeSemantics: true,
              child: Pill(
                text: '$pending',
                background: AppColors.ink,
                foreground: AppColors.onDark,
              ),
            ),
            const SizedBox(width: AppSpacing.xs),
          ],
          const Icon(Icons.chevron_right, color: AppColors.mute),
        ],
      ),
    );
  }
}

// =====================================================================
// O mo man "Hieu qua AI"
// =====================================================================
class _AiPerformanceTile extends StatelessWidget {
  const _AiPerformanceTile({required this.onTap});

  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Pressable(
      onTap: onTap,
      padding: const EdgeInsets.all(AppSpacing.md),
      child: Row(
        children: [
          const Icon(Icons.insights_outlined, color: AppColors.primary),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text('Hiệu quả AI', style: AppText.bodyStrong),
                Text(
                  'So xác suất AI dự đoán với kết quả thật',
                  style: AppText.captionSm,
                ),
              ],
            ),
          ),
          const Icon(Icons.chevron_right, color: AppColors.mute),
        ],
      ),
    );
  }
}

// =====================================================================
// 3. CAN XU LY NGAY
// =====================================================================
class _ActionSection extends StatelessWidget {
  const _ActionSection({required this.items, required this.onOpen});

  final List<ActionItem> items;
  final void Function(ActionItem) onOpen;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(child: Text('Cần xử lý ngay', style: AppText.headingLg)),
            Pill(
              text: '${items.length}',
              background:
                  items.isEmpty ? AppColors.surfaceCard : AppColors.primary,
              foreground: items.isEmpty ? AppColors.ink : Colors.white,
            ),
          ],
        ),
        const SizedBox(height: 2),
        Text(
          'Sắp hết hạn, chưa điều phối, hoặc có người đang chờ xác nhận',
          style: AppText.captionSm,
        ),
        const SizedBox(height: AppSpacing.md),
        if (items.isEmpty)
          Container(
            padding: const EdgeInsets.all(AppSpacing.md),
            decoration: const BoxDecoration(
              color: AppColors.surfaceCard,
              borderRadius: AppRadius.rMd,
            ),
            child: Row(
              children: [
                const Icon(Icons.check_circle_outline,
                    size: 20, color: AppColors.successDeep),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: Text('Không có việc gấp lúc này.',
                      style: AppText.bodySm),
                ),
              ],
            ),
          )
        else
          for (final ActionItem a in items)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.sm),
              child: _ActionCard(item: a, onTap: () => onOpen(a)),
            ),
      ],
    );
  }
}

class _ActionCard extends StatelessWidget {
  const _ActionCard({required this.item, required this.onTap});

  final ActionItem item;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final ActionItem a = item;
    final DateFormat tf = DateFormat('HH:mm');

    return Pressable(
      onTap: onTap,
      padding: const EdgeInsets.all(AppSpacing.md),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          BloodBadge(a.bloodGroupText),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                    a.isWholeBlood
                        ? '${a.unitsRemaining} đơn vị còn thiếu'
                        : '${a.unitsRemaining} đơn vị ${a.componentLabel.toLowerCase()} còn thiếu',
                    style: AppText.bodyStrong),
                const SizedBox(height: 2),
                Text(
                  '${PriorityStyle.label(a.priority)} · hạn chót '
                  '${tf.format(a.deadline.toLocal())}',
                  style: AppText.captionSm.copyWith(
                    color: PriorityStyle.color(a.priority),
                    fontWeight: FontWeight.w700,
                  ),
                ),
                const SizedBox(height: AppSpacing.sm),
                Wrap(
                  spacing: AppSpacing.xs,
                  runSpacing: AppSpacing.xs,
                  children: [
                    if (a.deadlineSoon)
                      Pill(
                        icon: Icons.schedule,
                        text: 'Còn ${formatRemaining(a.minutesRemaining)}',
                        background: AppColors.primary,
                        foreground: Colors.white,
                      ),
                    if (a.notDispatched)
                      Pill(
                        icon: Icons.auto_awesome_outlined,
                        text: 'Chưa điều phối',
                        background: AppColors.canvas,
                      ),
                    if (a.awaitingConfirmation > 0)
                      Pill(
                        icon: Icons.directions_walk,
                        text: '${a.awaitingConfirmation} người chờ xác nhận',
                        background: AppColors.successPale,
                        foreground: AppColors.successDeep,
                      ),
                    if (a.recentCancellations > 0)
                      Pill(
                        icon: Icons.person_remove_outlined,
                        text: '${a.recentCancellations} người vừa báo hủy',
                        background: AppColors.primaryTint,
                        foreground: AppColors.error,
                      ),
                  ],
                ),
              ],
            ),
          ),
          const Icon(Icons.chevron_right, color: AppColors.mute),
        ],
      ),
    );
  }
}

// =====================================================================
// 4. KHO MAU TOM TAT
// =====================================================================
/// Chu so ngay cung ung tren the canh bao: "~1,5 ngày" / "Đã hết".
String supplyAlertDays(SupplyAlert a) =>
    a.daysOfSupply <= 0 ? 'Đã hết' : formatSupplyDays(a.daysOfSupply);

/// Khoi "Sắp thiếu máu" tren trang chu dieu phoi vien (muc 6.8).
class SupplyAlertSection extends StatelessWidget {
  const SupplyAlertSection({
    super.key,
    required this.alerts,
    required this.onOpen,
  });

  final List<SupplyAlert> alerts;
  final VoidCallback onOpen;

  @override
  Widget build(BuildContext context) {
    final int shortCount = alerts.where((SupplyAlert a) => a.isShortage).length;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(child: Text('Sắp thiếu máu', style: AppText.headingLg)),
            Pill(
              text: '${alerts.length}',
              background:
                  shortCount > 0 ? AppColors.primary : AppColors.surfaceCard,
              foreground: shortCount > 0 ? Colors.white : AppColors.ink,
            ),
          ],
        ),
        const SizedBox(height: 2),
        Text(
          'Kho hiện tại đủ bao nhiêu ngày theo mức dùng gần đây',
          style: AppText.captionSm,
        ),
        const SizedBox(height: AppSpacing.md),
        for (final SupplyAlert a in alerts)
          Padding(
            padding: const EdgeInsets.only(bottom: AppSpacing.sm),
            child: _SupplyAlertRow(alert: a, onTap: onOpen),
          ),
      ],
    );
  }
}

class _SupplyAlertRow extends StatelessWidget {
  const _SupplyAlertRow({required this.alert, required this.onTap});

  final SupplyAlert alert;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final SupplyAlert a = alert;
    final String days = supplyAlertDays(a);
    final String level = a.isShortage ? 'Sắp thiếu' : 'Cần theo dõi';

    return Semantics(
      button: true,
      excludeSemantics: true,
      label: '$level: ${a.bloodGroupText}, ${a.componentLabel}, '
          'còn ${a.unitsAvailable} đơn vị, đủ $days',
      onTap: onTap,
      child: Pressable(
        onTap: onTap,
        padding: const EdgeInsets.all(AppSpacing.md),
        child: Row(
          children: [
            BloodBadge(a.bloodGroupText, size: 44),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(a.componentLabel, style: AppText.bodySmStrong),
                  const SizedBox(height: 2),
                  Text(
                    'Còn ${a.unitsAvailable} đơn vị · $level',
                    style: AppText.captionSm,
                  ),
                ],
              ),
            ),
            const SizedBox(width: AppSpacing.sm),
            Text(
              days,
              style: AppText.bodySmStrong.copyWith(
                color: a.isShortage ? AppColors.error : AppColors.ink,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _InventorySection extends StatelessWidget {
  const _InventorySection({
    required this.items,
    required this.lowStockUnits,
    required this.onEdit,
  });

  final List<InventoryItem> items;
  final int lowStockUnits;
  final VoidCallback onEdit;

  @override
  Widget build(BuildContext context) {
    final int lowCount =
        items.where((InventoryItem i) => i.unitsAvailable < lowStockUnits).length;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(child: Text('Kho máu', style: AppText.headingLg)),
            TextButton.icon(
              onPressed: onEdit,
              icon: const Icon(Icons.edit_outlined, size: 18),
              label: const Text('Cập nhật'),
            ),
          ],
        ),
        Text(
          lowCount == 0
              ? 'Tất cả nhóm máu đủ từ $lowStockUnits đơn vị trở lên'
              : '$lowCount nhóm dưới $lowStockUnits đơn vị (tô đỏ)',
          style: AppText.captionSm,
        ),
        const SizedBox(height: AppSpacing.md),
        GridView.count(
          crossAxisCount: 4,
          shrinkWrap: true,
          physics: const NeverScrollableScrollPhysics(),
          mainAxisSpacing: AppSpacing.sm,
          crossAxisSpacing: AppSpacing.sm,
          childAspectRatio: 1,
          children: [
            for (final InventoryItem i in items)
              _InventoryCell(item: i, low: i.unitsAvailable < lowStockUnits),
          ],
        ),
      ],
    );
  }
}

class _InventoryCell extends StatelessWidget {
  const _InventoryCell({required this.item, required this.low});

  final InventoryItem item;
  final bool low;

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: low ? AppColors.primary : AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Text(
            item.bloodGroupText,
            style: AppText.bodySmStrong.copyWith(
              color: low ? Colors.white : AppColors.primary,
            ),
          ),
          const SizedBox(height: 2),
          Text(
            '${item.unitsAvailable}',
            style: AppText.headingLg.copyWith(
              color: low ? Colors.white : AppColors.ink,
            ),
          ),
        ],
      ),
    );
  }
}