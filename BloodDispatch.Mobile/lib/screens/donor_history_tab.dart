import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';

// =====================================================================
// THE "LICH SU" - cac loi goi nguoi hien da nhan, moi nhat len dau.
// =====================================================================

class DonorHistoryTab extends ConsumerWidget {
  const DonorHistoryTab({super.key});

  Future<void> _reload(WidgetRef ref) async {
    try {
      await ref.refresh(callHistoryProvider.future);
    } catch (_) {}
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final AsyncValue<List<CallHistoryEntry>> history =
        ref.watch(callHistoryProvider);

    return RefreshIndicator(
      color: AppColors.ink,
      backgroundColor: AppColors.canvas,
      onRefresh: () => _reload(ref),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.xl,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        children: [
          Text('Lịch sử', style: AppText.headingXl),
          const SizedBox(height: AppSpacing.xl),
          history.when(
            loading: () => const Padding(
              padding: EdgeInsets.all(AppSpacing.xxl),
              child: Center(child: CircularProgressIndicator()),
            ),
            error: (Object e, StackTrace _) => StateView(
              icon: Icons.cloud_off_outlined,
              message: e.toString().replaceFirst('Exception: ', ''),
              actionLabel: 'Thử lại',
              onAction: () => ref.invalidate(callHistoryProvider),
            ),
            data: (List<CallHistoryEntry> list) => list.isEmpty
                ? const StateView(
                    icon: Icons.history,
                    message: 'Bạn chưa nhận lời gọi nào.',
                  )
                : Column(
                    children: [
                      for (final CallHistoryEntry e in list)
                        Padding(
                          padding:
                              const EdgeInsets.only(bottom: AppSpacing.sm),
                          child: _HistoryCard(entry: e),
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
class _HistoryCard extends StatelessWidget {
  const _HistoryCard({required this.entry});

  final CallHistoryEntry entry;

  @override
  Widget build(BuildContext context) {
    final DateFormat tf = DateFormat('HH:mm dd/MM/yyyy');

    final (Color bg, Color fg) = switch (entry.status) {
      'Donated' => (AppColors.successPale, AppColors.successDeep),
      'Accepted' => (AppColors.canvas, AppColors.successDeep),
      'NoShow' => (AppColors.secondaryBg, AppColors.body),
      'Declined' => (AppColors.secondaryBg, AppColors.body),
      'Expired' => (AppColors.secondaryBg, AppColors.ash),
      'HealthDeferred' => (AppColors.secondaryBg, AppColors.body),
      _ => (AppColors.canvas, AppColors.mute),
    };

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Row(
        children: [
          BloodBadge(entry.bloodGroupText, size: 44),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(entry.hospitalName, style: AppText.bodyStrong),
                const SizedBox(height: 2),
                Text(
                  'Nhận lúc ${tf.format(entry.sentAt.toLocal())}',
                  style: AppText.captionSm,
                ),
                if (entry.respondedAt != null)
                  Text(
                    'Trả lời lúc ${tf.format(entry.respondedAt!.toLocal())}',
                    style: AppText.captionSm,
                  ),
              ],
            ),
          ),
          const SizedBox(width: AppSpacing.sm),
          Pill(text: entry.statusLabel, background: bg, foreground: fg),
        ],
      ),
    );
  }
}