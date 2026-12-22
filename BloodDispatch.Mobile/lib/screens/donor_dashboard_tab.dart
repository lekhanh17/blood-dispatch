import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/app_config.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../models/donor_home.dart';
import '../models/offer.dart';
import '../providers/donor_provider.dart';
import '../providers/offer_provider.dart';
import 'donor_banners.dart';
import 'donation_rules_screen.dart';
import 'donor_card_screen.dart';
import 'offer_widgets.dart';

// =====================================================================
// THE "TRANG CHU" CUA NGUOI HIEN
//
// Tu tren xuong:
//   1. The nguoi hien mau  - ten, nhom mau, dem nguoc 84 ngay, nut ma QR
//   2. Loi tat             - Ma QR / Loi goi / Lich su
//   2b. Banner             - sinh tu du lieu cua nguoi hien (donor_banners.dart)
//   3. Dang can mau gan ban - benh vien trong 30 km thieu nhom minh cho duoc
//   4. Thanh tich          - so lan hien, tong ml, so ca da giup, huy hieu
//   5. Nhom mau cua toi    - cho duoc ai, nhan duoc tu ai
//
// Du lieu: donorProfileProvider (ho so) + donorHomeProvider (4 phan con lai).
// =====================================================================

class DonorDashboardTab extends ConsumerStatefulWidget {
  const DonorDashboardTab({
    super.key,
    required this.onOpenCalls,
    required this.onOpenHistory,
  });

  final VoidCallback onOpenCalls;
  final VoidCallback onOpenHistory;

  @override
  ConsumerState<DonorDashboardTab> createState() => _DonorDashboardTabState();

  static void _openCard(BuildContext context, DonorProfile p, DonorHome h) {
    Navigator.of(context).push(MaterialPageRoute<void>(
      builder: (_) => DonorCardScreen(
        profile: p,
        qrPayload: h.qrPayload,
        qrExpiresAt: h.qrExpiresAt,
      ),
    ));
  }
}

class _DonorDashboardTabState extends ConsumerState<DonorDashboardTab> {
  // Moc de banner cuon toi dung muc
  final GlobalKey _shortageKey = GlobalKey();
  final GlobalKey _achievementKey = GlobalKey();
  final GlobalKey _compatKey = GlobalKey();

  void _scrollTo(GlobalKey key) {
    final BuildContext? ctx = key.currentContext;
    if (ctx == null) return;
    Scrollable.ensureVisible(
      ctx,
      duration: const Duration(milliseconds: 400),
      curve: Curves.easeOut,
    );
  }

  /// Tinh nang C: dang ky hien tai benh vien dang thieu mau.
  Future<void> _offer(HospitalShortage s) async {
    final MyOffer? o = await showOfferSheet(
      context,
      hospitalId: s.hospitalId,
      hospitalName: s.hospitalName,
    );
    ref.invalidate(offerEligibilityProvider);
    if (o == null || !mounted) return;
    ref.invalidate(myOffersProvider);
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(
      content: Text('Đã gửi đăng ký tới ${o.hospitalName}. '
          'Bệnh viện sẽ xác nhận giờ hẹn.'),
    ));
  }

  Future<void> _reload() async {
    ref.invalidate(myOffersProvider);
    ref.invalidate(donorProfileProvider);
    try {
      await ref.refresh(donorHomeProvider.future);
    } catch (_) {
      // Loi da hien bang trang thai error cua provider
    }
  }

  @override
  Widget build(BuildContext context) {
    final AsyncValue<DonorProfile> profile = ref.watch(donorProfileProvider);
    final AsyncValue<DonorHome> home = ref.watch(donorHomeProvider);

    // Ca hai deu can cho the dau trang - cho ca hai xong moi ve
    if ((profile.isLoading && !profile.hasValue) ||
        (home.isLoading && !home.hasValue)) {
      return const Center(child: CircularProgressIndicator());
    }

    final Object? error = profile.error ?? home.error;
    if (error != null && (!profile.hasValue || !home.hasValue)) {
      return Center(
        child: StateView(
          icon: Icons.cloud_off_outlined,
          message: error.toString().replaceFirst('Exception: ', ''),
          actionLabel: 'Thử lại',
          onAction: () {
            ref.invalidate(donorProfileProvider);
            ref.invalidate(donorHomeProvider);
          },
        ),
      );
    }

    final DonorProfile p = profile.requireValue;
    final DonorHome h = home.requireValue;

    return RefreshIndicator(
      color: AppColors.ink,
      backgroundColor: AppColors.canvas,
      onRefresh: _reload,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.lg,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        children: [
          _DonorCard(profile: p, home: h),
          const SizedBox(height: AppSpacing.lg),
          _QuickActions(
            onOpenCard: () => DonorDashboardTab._openCard(context, p, h),
            onOpenCalls: widget.onOpenCalls,
            onOpenHistory: widget.onOpenHistory,
          ),
          const SizedBox(height: AppSpacing.lg),
          BannerCarousel(
            banners: buildDonorBanners(
              profile: p,
              home: h,
              onShowShortages: () => _scrollTo(_shortageKey),
              onShowAchievements: () => _scrollTo(_achievementKey),
              onShowCompatibility: () => _scrollTo(_compatKey),
              onOpenRules: (RulesSection s) => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  builder: (_) => DonationRulesScreen(initial: s),
                ),
              ),
              onOpenCalls: widget.onOpenCalls,
              onOpenCard: () => DonorDashboardTab._openCard(context, p, h),
            ),
          ),
          const SizedBox(height: AppSpacing.xxl),
          // Tinh nang C: an khi chua dang ky lan nao
          const MyOffersSection(),
          KeyedSubtree(
            key: _shortageKey,
            child: _ShortageSection(home: h, profile: p, onOffer: _offer),
          ),
          const SizedBox(height: AppSpacing.xxl),
          KeyedSubtree(
            key: _achievementKey,
            child: _AchievementSection(achievement: h.achievements),
          ),
          const SizedBox(height: AppSpacing.xxl),
          KeyedSubtree(
            key: _compatKey,
            child: _CompatibilitySection(info: h.compatibility),
          ),
        ],
      ),
    );
  }
}

// =====================================================================
// 1. THE NGUOI HIEN MAU
// =====================================================================
class _DonorCard extends StatelessWidget {
  const _DonorCard({required this.profile, required this.home});

  final DonorProfile profile;
  final DonorHome home;

  @override
  Widget build(BuildContext context) {
    final DonorProfile p = profile;
    final DateFormat df = DateFormat('dd/MM/yyyy');

    // Tien do giai doan nghi 84 ngay (1.0 = da du, hien duoc)
    double progress = 1;
    int daysLeft = 0;
    if (!p.eligibleNow && p.nextEligibleDate != null) {
      final DateTime today = DateUtils.dateOnly(DateTime.now());
      daysLeft = p.nextEligibleDate!.difference(today).inDays;
      if (daysLeft < 0) daysLeft = 0;
      progress = 1 - daysLeft / AppConfig.minGapDays;
      progress = progress.clamp(0.0, 1.0);
    }

    final DateTime? deferred = home.deferredUntil;
    // Dang tam hoan theo tu khai suc khoe: thanh tien do ve 0
    if (deferred != null) progress = 0;

    final String statusText = deferred != null
        ? 'Tạm hoãn hiến máu đến ${df.format(deferred.toLocal())} '
            '(theo khai báo sức khỏe)'
        : !p.healthEligible
        ? 'Tạm thời chưa đủ điều kiện sức khỏe'
        : p.eligibleNow
            ? 'Bạn có thể hiến máu ngay'
            : 'Có thể hiến lại sau $daysLeft ngày '
                '(${df.format(p.nextEligibleDate!)})';

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.primary,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 56,
                height: 56,
                alignment: Alignment.center,
                decoration: BoxDecoration(
                  color: Colors.white,
                  borderRadius: BorderRadius.circular(16),
                ),
                child: Text(
                  p.bloodGroupText,
                  style: AppText.headingLg.copyWith(color: AppColors.primary),
                ),
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'THẺ NGƯỜI HIẾN MÁU',
                      style: AppText.captionSm.copyWith(
                        color: Colors.white70,
                        letterSpacing: 1.2,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      p.fullName.toUpperCase(),
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppText.headingMd.copyWith(color: Colors.white),
                    ),
                  ],
                ),
              ),
              // Nut mo ma QR
              Material(
                color: Colors.white,
                borderRadius: BorderRadius.circular(12),
                child: InkWell(
                  borderRadius: BorderRadius.circular(12),
                  onTap: () => DonorDashboardTab._openCard(context, p, home),
                  child: const Padding(
                    padding: EdgeInsets.all(10),
                    child: Icon(Icons.qr_code_2,
                        size: 28, color: AppColors.primary),
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.lg),
          Text(
            statusText,
            style: AppText.bodySmStrong.copyWith(color: Colors.white),
          ),
          const SizedBox(height: AppSpacing.sm),
          ClipRRect(
            borderRadius: AppRadius.rFull,
            child: LinearProgressIndicator(
              value: progress,
              minHeight: 6,
              backgroundColor: Colors.white24,
              valueColor: const AlwaysStoppedAnimation<Color>(Colors.white),
            ),
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(
            p.lastDonationDate == null
                ? 'Chưa hiến lần nào'
                : 'Lần hiến gần nhất ${df.format(p.lastDonationDate!)}',
            style: AppText.captionSm.copyWith(color: Colors.white70),
          ),
        ],
      ),
    );
  }
}

// =====================================================================
// 2. LOI TAT
// =====================================================================
class _QuickActions extends StatelessWidget {
  const _QuickActions({
    required this.onOpenCard,
    required this.onOpenCalls,
    required this.onOpenHistory,
  });

  final VoidCallback onOpenCard;
  final VoidCallback onOpenCalls;
  final VoidCallback onOpenHistory;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: _ActionTile(
            icon: Icons.qr_code_2,
            label: 'Mã QR',
            onTap: onOpenCard,
          ),
        ),
        const SizedBox(width: AppSpacing.sm),
        Expanded(
          child: _ActionTile(
            icon: Icons.notifications_none,
            label: 'Lời gọi',
            onTap: onOpenCalls,
          ),
        ),
        const SizedBox(width: AppSpacing.sm),
        Expanded(
          child: _ActionTile(
            icon: Icons.history,
            label: 'Lịch sử',
            onTap: onOpenHistory,
          ),
        ),
      ],
    );
  }
}

class _ActionTile extends StatelessWidget {
  const _ActionTile({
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
          Text(label, style: AppText.bodySmStrong),
        ],
      ),
    );
  }
}

// =====================================================================
// 3. DANG CAN MAU GAN BAN
// =====================================================================
class _ShortageSection extends StatelessWidget {
  const _ShortageSection({
    required this.home,
    required this.profile,
    required this.onOffer,
  });

  final DonorHome home;
  final DonorProfile profile;
  final ValueChanged<HospitalShortage> onOffer;

  @override
  Widget build(BuildContext context) {
    final List<HospitalShortage> list = home.shortages;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _SectionTitle(
          title: 'Đang cần máu gần bạn',
          subtitle: 'Bệnh viện trong bán kính '
              '${home.shortageRadiusKm.toStringAsFixed(0)} km thiếu nhóm máu '
              'bạn cho được',
        ),
        const SizedBox(height: AppSpacing.md),
        if (list.isEmpty)
          _InfoBox(
            icon: Icons.check_circle_outline,
            text: 'Hiện các bệnh viện gần bạn chưa thiếu nhóm máu bạn cho '
                'được. Cảm ơn bạn đã sẵn sàng.',
          )
        else ...[
          for (final HospitalShortage s in list)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.sm),
              child: _ShortageCard(shortage: s, onOffer: () => onOffer(s)),
            ),
          if (!profile.eligibleNow)
            Padding(
              padding: const EdgeInsets.only(top: AppSpacing.xs),
              child: Text(
                'Bạn đang trong thời gian nghỉ giữa hai lần hiến, hệ thống '
                'sẽ không gọi bạn cho tới khi đủ 84 ngày.',
                style: AppText.captionSm,
              ),
            ),
        ],
      ],
    );
  }
}

class _ShortageCard extends StatelessWidget {
  const _ShortageCard({required this.shortage, required this.onOffer});

  final HospitalShortage shortage;
  final VoidCallback onOffer;

  @override
  Widget build(BuildContext context) {
    final HospitalShortage s = shortage;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
        border: Border.all(
          color: s.urgent ? AppColors.primary : Colors.transparent,
          width: 1.5,
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              BloodBadge(s.bloodGroupText),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      s.hospitalName,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppText.bodyStrong,
                    ),
                    const SizedBox(height: 2),
                    Text(
                      s.summary,
                      style: AppText.captionSm.copyWith(
                        color: s.urgent ? AppColors.primary : AppColors.mute,
                        fontWeight: s.urgent ? FontWeight.w700 : null,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Pill(
                icon: Icons.place_outlined,
                text: '${s.distanceKm.toStringAsFixed(1)} km',
                background: AppColors.canvas,
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.sm),
          // Tinh nang C: nguoi hien chu dong hen lich hien tai day.
          AppButton(
            label: 'Đăng ký hiến tại đây',
            icon: Icons.event_available_outlined,
            variant: AppButtonVariant.secondary,
            expand: true,
            onPressed: onOffer,
          ),
        ],
      ),
    );
  }
}

// =====================================================================
// 4. THANH TICH
// =====================================================================
class _AchievementSection extends StatelessWidget {
  const _AchievementSection({required this.achievement});

  final DonorAchievement achievement;

  @override
  Widget build(BuildContext context) {
    final DonorAchievement a = achievement;
    final DateFormat df = DateFormat('dd/MM/yyyy');

    DonationMilestone? next;
    for (final DonationMilestone m in DonationMilestone.all) {
      if (a.totalDonations < m.times) {
        next = m;
        break;
      }
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _SectionTitle(
          title: 'Thành tích của bạn',
          subtitle: a.firstDonationAt == null
              ? 'Mỗi lần hiến máu được hệ thống ghi nhận tại đây'
              : 'Hiến lần đầu ngày ${df.format(a.firstDonationAt!.toLocal())}',
        ),
        const SizedBox(height: AppSpacing.md),
        Row(
          children: [
            Expanded(
              child: _Stat(value: '${a.totalDonations}', label: 'Lần hiến'),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: _Stat(value: '${a.totalVolumeMl}', label: 'ml máu'),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: _Stat(value: '${a.requestsHelped}', label: 'Ca đã giúp'),
            ),
          ],
        ),
        const SizedBox(height: AppSpacing.md),
        Container(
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
                  for (final DonationMilestone m in DonationMilestone.all)
                    Expanded(
                      child: _Badge(
                        milestone: m,
                        achieved: a.totalDonations >= m.times,
                      ),
                    ),
                ],
              ),
              const SizedBox(height: AppSpacing.md),
              Text(
                next == null
                    ? 'Bạn đã đạt tất cả các mốc. Cảm ơn bạn!'
                    : 'Còn ${next.times - a.totalDonations} lần nữa để đạt '
                        'mốc "${next.title}"',
                style: AppText.captionMd,
              ),
              if (a.lastHospitalName != null) ...[
                const SizedBox(height: 2),
                Text(
                  'Lần gần nhất tại ${a.lastHospitalName}',
                  style: AppText.captionSm,
                ),
              ],
            ],
          ),
        ),
      ],
    );
  }
}

class _Badge extends StatelessWidget {
  const _Badge({required this.milestone, required this.achieved});

  final DonationMilestone milestone;
  final bool achieved;

  @override
  Widget build(BuildContext context) {
    return Column(
      children: [
        Container(
          width: 48,
          height: 48,
          alignment: Alignment.center,
          decoration: BoxDecoration(
            shape: BoxShape.circle,
            color: achieved ? AppColors.primary : AppColors.canvas,
            border: Border.all(
              color: achieved ? AppColors.primary : AppColors.hairline,
            ),
          ),
          child: Text(
            '${milestone.times}',
            style: AppText.headingMd.copyWith(
              color: achieved ? Colors.white : AppColors.mute,
            ),
          ),
        ),
        const SizedBox(height: AppSpacing.xs),
        Text(
          milestone.title,
          textAlign: TextAlign.center,
          style: AppText.captionSm.copyWith(
            color: achieved ? AppColors.ink : AppColors.mute,
            fontWeight: achieved ? FontWeight.w700 : null,
          ),
        ),
      ],
    );
  }
}

// =====================================================================
// 5. NHOM MAU CUA TOI
// =====================================================================
class _CompatibilitySection extends StatelessWidget {
  const _CompatibilitySection({required this.info});

  final BloodCompatibilityInfo info;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _SectionTitle(
          title: 'Nhóm máu ${info.bloodGroupText} của bạn',
          subtitle: 'Theo quy tắc tương thích ABO/Rh hệ thống dùng khi '
              'điều phối',
        ),
        const SizedBox(height: AppSpacing.md),
        Container(
          width: double.infinity,
          padding: const EdgeInsets.all(AppSpacing.md),
          decoration: const BoxDecoration(
            color: AppColors.surfaceCard,
            borderRadius: AppRadius.rMd,
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              _GroupRow(
                icon: Icons.volunteer_activism_outlined,
                label: 'Bạn có thể cho',
                groups: info.canDonateTo,
                highlight: true,
              ),
              const Divider(height: AppSpacing.xl),
              _GroupRow(
                icon: Icons.bloodtype_outlined,
                label: 'Bạn có thể nhận từ',
                groups: info.canReceiveFrom,
                highlight: false,
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class _GroupRow extends StatelessWidget {
  const _GroupRow({
    required this.icon,
    required this.label,
    required this.groups,
    required this.highlight,
  });

  final IconData icon;
  final String label;
  final List<String> groups;
  final bool highlight;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Icon(icon, size: 18, color: AppColors.mute),
            const SizedBox(width: AppSpacing.xs),
            Text(label, style: AppText.bodySmStrong),
          ],
        ),
        const SizedBox(height: AppSpacing.sm),
        Wrap(
          spacing: AppSpacing.xs,
          runSpacing: AppSpacing.xs,
          children: [
            for (final String g in groups)
              Pill(
                text: g,
                background: highlight ? AppColors.primary : AppColors.canvas,
                foreground: highlight ? Colors.white : AppColors.ink,
              ),
          ],
        ),
      ],
    );
  }
}

// =====================================================================
// Thanh phan dung chung
// =====================================================================
class _SectionTitle extends StatelessWidget {
  const _SectionTitle({required this.title, required this.subtitle});

  final String title;
  final String subtitle;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(title, style: AppText.headingLg),
        const SizedBox(height: 2),
        Text(subtitle, style: AppText.captionSm),
      ],
    );
  }
}

class _Stat extends StatelessWidget {
  const _Stat({required this.value, required this.label});

  final String value;
  final String label;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(value, style: AppText.headingXl),
          const SizedBox(height: 2),
          Text(label, style: AppText.captionSm),
        ],
      ),
    );
  }
}

class _InfoBox extends StatelessWidget {
  const _InfoBox({required this.icon, required this.text});

  final IconData icon;
  final String text;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Row(
        children: [
          Icon(icon, size: 20, color: AppColors.successDeep),
          const SizedBox(width: AppSpacing.sm),
          Expanded(child: Text(text, style: AppText.bodySm)),
        ],
      ),
    );
  }
}