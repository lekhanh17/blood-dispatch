import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/auto_refresh.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/account.dart';
import '../models/models.dart';
import '../providers/account_provider.dart';
import '../providers/detail_provider.dart';
import '../providers/request_provider.dart';
import 'create_request_screen.dart';
import 'inventory_screen.dart';
import 'profile_screen.dart';
import 'request_detail_screen.dart';

// =====================================================================
// MAN HINH CHINH CUA DIEU PHOI VIEN
//
// Bam vao mot the se mo man hinh Chi tiet yeu cau - noi theo doi tien do
// va xem ban ghi quyet dinh. Tu do moi bam chay thuat toan.
// =====================================================================

class RequestListScreen extends ConsumerWidget {
  const RequestListScreen({super.key});

  Future<void> _reload(WidgetRef ref) async {
    try {
      await ref.refresh(openRequestsProvider.future);
    } catch (_) {
      // Loi da duoc hien bang trang thai error cua provider
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final AsyncValue<List<BloodRequestModel>> requests =
        ref.watch(openRequestsProvider);
    final AsyncValue<Account> account = ref.watch(accountProvider);

    // Tu tai lai moi 10 giay: so "dong y" tren tung the tu cap nhat
    return AutoRefresh(
      onTick: () => ref.invalidate(openRequestsProvider),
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
          // Kho mau cua benh vien - he thong lay mau tu day truoc khi goi nguoi
          CircleIconButton(
            icon: Icons.inventory_2_outlined,
            tooltip: 'Kho máu',
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(builder: (_) => const InventoryScreen()),
            ),
          ),
          const SizedBox(width: AppSpacing.sm),
          CircleIconButton(
            icon: Icons.refresh,
            tooltip: 'Tải lại',
            onPressed: () => ref.invalidate(openRequestsProvider),
          ),
          const SizedBox(width: AppSpacing.sm),
          GestureDetector(
            onTap: () => Navigator.of(context)
                .push(MaterialPageRoute<void>(
                  builder: (_) => const ProfileScreen(),
                ))
                .then((_) => ref.invalidate(accountProvider)),
            child: account.maybeWhen(
              data: (Account a) => AccountAvatar(account: a, size: 36),
              orElse: () => Container(
                width: 36,
                height: 36,
                decoration: const BoxDecoration(
                  color: AppColors.surfaceCard,
                  shape: BoxShape.circle,
                ),
                child: const Icon(Icons.person_outline,
                    size: 18, color: AppColors.mute),
              ),
            ),
          ),
          const SizedBox(width: AppSpacing.lg),
        ],
      ),

      floatingActionButton: FloatingActionButton.extended(
        onPressed: () async {
          final bool? created = await Navigator.of(context).push<bool>(
            MaterialPageRoute(builder: (_) => const CreateRequestScreen()),
          );
          if (created == true) ref.invalidate(openRequestsProvider);
        },
        icon: const Icon(Icons.add),
        label: const Text('Tạo yêu cầu'),
      ),

      body: requests.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (Object e, StackTrace _) => Center(
          child: StateView(
            icon: Icons.cloud_off_outlined,
            message: e.toString().replaceFirst('Exception: ', ''),
            actionLabel: 'Thử lại',
            onAction: () => ref.invalidate(openRequestsProvider),
          ),
        ),
        data: (List<BloodRequestModel> list) => RefreshIndicator(
          color: AppColors.ink,
          backgroundColor: AppColors.canvas,
          onRefresh: () => _reload(ref),
          child: ListView(
            padding: const EdgeInsets.fromLTRB(
              AppSpacing.lg,
              AppSpacing.xl,
              AppSpacing.lg,
              96,
            ),
            children: [
              Text('Yêu cầu đang mở', style: AppText.headingXl),
              const SizedBox(height: AppSpacing.sm),
              Row(
                children: [
                  Expanded(
                    child: account.maybeWhen(
                      data: (Account a) => a.hospitalName == null
                          ? const SizedBox.shrink()
                          : Row(
                              children: [
                                const Icon(
                                  Icons.local_hospital_outlined,
                                  size: 16,
                                  color: AppColors.mute,
                                ),
                                const SizedBox(width: AppSpacing.xs),
                                Flexible(
                                  child: Text(
                                    a.hospitalName!,
                                    overflow: TextOverflow.ellipsis,
                                    style: AppText.bodySm
                                        .copyWith(color: AppColors.mute),
                                  ),
                                ),
                              ],
                            ),
                      orElse: () => const SizedBox.shrink(),
                    ),
                  ),
                  Pill(
                    text: '${list.length} yêu cầu',
                    background: AppColors.surfaceCard,
                  ),
                ],
              ),
              const SizedBox(height: AppSpacing.xl),

              if (list.isEmpty)
                const StateView(
                  icon: Icons.check_circle_outline,
                  message: 'Không có yêu cầu nào đang mở',
                )
              else
                for (final BloodRequestModel r in list)
                  Padding(
                    padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                    child: _RequestCard(request: r),
                  ),
            ],
          ),
        ),
      ),
      ),
    );
  }
}

// =====================================================================
class _RequestCard extends ConsumerWidget {
  const _RequestCard({required this.request});

  final BloodRequestModel request;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final DateFormat timeFormat = DateFormat('HH:mm dd/MM');
    final bool urgentTime = request.minutesRemaining < 60;

    return Pressable(
      onTap: () => _openDetail(context, ref),
      padding: const EdgeInsets.all(AppSpacing.lg),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              BloodBadge(request.bloodGroupText),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      '${request.unitsRemaining} đơn vị còn thiếu',
                      style: AppText.headingMd,
                    ),
                    const SizedBox(height: 2),
                    Text(
                      PriorityStyle.label(request.priority),
                      style: AppText.captionMd.copyWith(
                        color: PriorityStyle.color(request.priority),
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ],
                ),
              ),
              Pill(
                icon: Icons.schedule,
                text: formatRemaining(request.minutesRemaining),
                foreground: urgentTime ? AppColors.error : AppColors.ink,
              ),
            ],
          ),

          const SizedBox(height: AppSpacing.lg),

          ClipRRect(
            borderRadius: AppRadius.rFull,
            child: LinearProgressIndicator(
              value: request.progress,
              minHeight: 6,
              backgroundColor: AppColors.secondaryBg,
              valueColor: AlwaysStoppedAnimation<Color>(
                request.progress >= 1 ? AppColors.successDeep : AppColors.ink,
              ),
            ),
          ),

          const SizedBox(height: AppSpacing.md),

          Row(
            children: [
              Text(
                'Đã thu ${request.unitsFulfilled}/${request.unitsNeeded}',
                style: AppText.bodySmStrong,
              ),
              const Spacer(),
              Text(
                request.totalCallsSent > 0
                    ? '${request.totalCallsSent} lời gọi · '
                        '${request.totalAccepted} đồng ý'
                    : 'Chưa điều phối',
                style: AppText.bodySm.copyWith(color: AppColors.mute),
              ),
            ],
          ),

          const SizedBox(height: AppSpacing.xxs),
          Text(
            'Hạn chót ${timeFormat.format(request.deadline.toLocal())}',
            style: AppText.captionSm,
          ),
        ],
      ),
    );
  }

  void _openDetail(BuildContext context, WidgetRef ref) {
    Navigator.of(context)
        .push(MaterialPageRoute<void>(
          builder: (_) => RequestDetailScreen(requestId: request.id),
        ))
        .then((_) {
      ref.invalidate(openRequestsProvider);
      ref.invalidate(requestDetailProvider(request.id));
    });
  }
}