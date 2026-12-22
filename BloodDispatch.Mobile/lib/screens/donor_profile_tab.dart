import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';
import 'blood_test_widgets.dart';
import 'direct_contact_consent.dart';
import 'edit_location_screen.dart';
import 'profile_screen.dart';

// =====================================================================
// THE "HO SO" CUA NGUOI HIEN - thong tin hien mau.
// Anh dai dien, mat khau, dang xuat nam o man hinh Tai khoan dung chung
// voi dieu phoi vien.
// =====================================================================

class DonorProfileTab extends ConsumerWidget {
  const DonorProfileTab({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final AsyncValue<DonorProfile> profile = ref.watch(donorProfileProvider);

    return profile.when(
      loading: () => const Center(child: CircularProgressIndicator()),
      error: (Object e, StackTrace _) => Center(
        child: StateView(
          icon: Icons.person_off_outlined,
          message: e.toString().replaceFirst('Exception: ', ''),
          actionLabel: 'Thử lại',
          onAction: () => ref.invalidate(donorProfileProvider),
        ),
      ),
      data: (DonorProfile p) => _Body(profile: p),
    );
  }
}

// =====================================================================
class _Body extends StatelessWidget {
  const _Body({required this.profile});

  final DonorProfile profile;

  @override
  Widget build(BuildContext context) {
    final DonorProfile p = profile;
    final DateFormat df = DateFormat('dd/MM/yyyy');

    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.lg,
        AppSpacing.xl,
        AppSpacing.lg,
        AppSpacing.xxl,
      ),
      children: [
        Row(
          children: [
            BloodBadge(p.bloodGroupText, size: 72),
            const SizedBox(width: AppSpacing.lg),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(p.fullName, style: AppText.headingLg),
                  const SizedBox(height: 2),
                  Text('Nhóm máu ${p.bloodGroupText}', style: AppText.captionMd),
                  const SizedBox(height: 2),
                  Text(
                    bloodGroupStatusText(p),
                    style: AppText.captionSm.copyWith(
                      color: p.bloodGroupVerified
                          ? AppColors.successDeep
                          : AppColors.mute,
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),

        const SizedBox(height: AppSpacing.xl),

        Row(
          children: [
            Expanded(
              child: _Stat(value: '${p.totalDonations}', label: 'Lần hiến máu'),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: _Stat(
                value: '${p.callsReceivedLast30Days}',
                label: 'Lời gọi 30 ngày',
              ),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(child: _Stat(value: '${p.age}', label: 'Tuổi')),
          ],
        ),

        const SizedBox(height: AppSpacing.xl),

        Container(
          padding: const EdgeInsets.all(AppSpacing.lg),
          decoration: const BoxDecoration(
            color: AppColors.surfaceCard,
            borderRadius: AppRadius.rMd,
          ),
          child: Column(
            children: [
              _Row(
                icon: Icons.event_available_outlined,
                label: 'Lần hiến gần nhất',
                value: p.lastDonationDate == null
                    ? 'Chưa hiến lần nào'
                    : df.format(p.lastDonationDate!),
              ),
              const Divider(height: AppSpacing.xl),
              _Row(
                icon: Icons.update,
                label: 'Có thể hiến lại',
                value: p.eligibleNow || p.nextEligibleDate == null
                    ? 'Ngay bây giờ'
                    : 'Từ ${df.format(p.nextEligibleDate!)}',
              ),
              const Divider(height: AppSpacing.xl),
              _Row(
                icon: Icons.monitor_weight_outlined,
                label: 'Cân nặng',
                value: '${p.weightKg.toStringAsFixed(0)} kg',
              ),
              const Divider(height: AppSpacing.xl),
              // Cham de doi dia chi va vi tri tren ban do
              InkWell(
                borderRadius: AppRadius.rSm,
                onTap: () => Navigator.of(context).push(
                  MaterialPageRoute<void>(
                    builder: (_) => EditLocationScreen(profile: p),
                  ),
                ),
                child: _Row(
                  icon: Icons.home_outlined,
                  label: 'Địa chỉ',
                  value: p.addressText.isEmpty
                      ? 'Chưa có địa chỉ'
                      : p.addressText,
                  trailing: const Icon(Icons.edit_outlined,
                      size: 18, color: AppColors.mute),
                ),
              ),
            ],
          ),
        ),

        const SizedBox(height: AppSpacing.md),
        DirectContactConsentCard(profile: p),

        const SizedBox(height: AppSpacing.md),
        const NoticeBox(
          message: 'Hệ thống áp dụng khoảng cách tối thiểu 84 ngày giữa hai '
              'lần hiến máu. Trong thời gian này bạn sẽ không nhận lời gọi.',
        ),

        const SizedBox(height: AppSpacing.xl),

        Pressable(
          onTap: () => Navigator.of(context).push(
            MaterialPageRoute<void>(builder: (_) => const ProfileScreen()),
          ),
          padding: const EdgeInsets.all(AppSpacing.lg),
          child: Row(
            children: [
              const Icon(Icons.manage_accounts_outlined,
                  size: 20, color: AppColors.ink),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text('Tài khoản', style: AppText.bodyStrong),
                    const SizedBox(height: 1),
                    Text('Ảnh đại diện, mật khẩu, đăng xuất',
                        style: AppText.captionSm),
                  ],
                ),
              ),
              const Icon(Icons.chevron_right, size: 20, color: AppColors.ash),
            ],
          ),
        ),
      ],
    );
  }
}

// =====================================================================
class _Stat extends StatelessWidget {
  const _Stat({required this.value, required this.label});

  final String value;
  final String label;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.all(AppSpacing.md),
        decoration: const BoxDecoration(
          color: AppColors.surfaceCard,
          borderRadius: AppRadius.rMd,
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(value, style: AppText.headingLg),
            const SizedBox(height: 2),
            Text(label, style: AppText.captionSm),
          ],
        ),
      );
}

class _Row extends StatelessWidget {
  const _Row({
    required this.icon,
    required this.label,
    required this.value,
    this.trailing,
  });

  final IconData icon;
  final String label;
  final String value;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) => Row(
        children: [
          Icon(icon, size: 20, color: AppColors.mute),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(label, style: AppText.captionSm),
                const SizedBox(height: 1),
                Text(value, style: AppText.bodyStrong),
              ],
            ),
          ),
          if (trailing != null) ...[
            const SizedBox(width: AppSpacing.sm),
            trailing!,
          ],
        ],
      );
}