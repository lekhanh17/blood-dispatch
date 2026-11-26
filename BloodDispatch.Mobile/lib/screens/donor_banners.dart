import 'dart:async';

import 'package:flutter/material.dart';

import '../core/design_tokens.dart';
import '../models/donor.dart';
import '../models/donor_home.dart';
import 'donation_rules_screen.dart';

// =====================================================================
// BANNER TRANG CHU NGUOI HIEN
//
// Khong dung anh tai ve hay logo cua to chuc nao: banner ve bang mau va
// bieu tuong cua Flutter. Noi dung SINH TU DU LIEU cua chinh nguoi hien,
// chi hien banner nao dang dung voi ho, xep theo muc quan trong:
//
//   1. Benh vien gan day dang can GAP nhom minh cho duoc
//   2. Da het thoi gian nghi 84 ngay, co the hien lai
//   3. Dang tat "san sang nhan loi goi"
//   4. Con 1 lan nua la dat moc huy hieu
//   5. Ngay le hien mau sap toi (trong 30 ngay):
//        - 7/4  Ngay toan dan hien mau tinh nguyen (Viet Nam)
//        - 14/6 Ngay Quoc te nguoi hien mau (WHO - World Blood Donor Day)
//   6. Luon co:
//        - the ma QR
//        - nhom mau cua ban cho duoc bao nhieu nhom
//        - he thong chi goi khi can, toi da 3 lan / 30 ngay (rang buoc C5)
//        - dieu kien hien mau: tuoi, can nang  (TT 26/2013/TT-BYT Dieu 4)
//        - khoang cach giua hai lan hien: 12 tuan (TT 26/2013/TT-BYT Dieu 6)
//
// Tu chuyen banner moi 5 giay, vuot tay de xem tiep.
// =====================================================================

/// Kieu mau cua banner - chi dung mau thuong hieu (do, den) va nen sang,
/// de dong bo voi the nguoi hien mau va cac nut phia tren.
enum BannerTone { red, dark, light }

class DonorBanner {
  /// Nhan nho o goc tren, vd. "CẦN GẤP", "SỰ KIỆN".
  final String tag;
  final IconData icon;
  final String title;
  final String subtitle;
  final BannerTone tone;

  /// Chu hanh dong cuoi banner, vd. "Xem ngay". Null = khong bam duoc.
  final String? action;
  final VoidCallback? onTap;

  const DonorBanner({
    required this.tag,
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.tone,
    this.action,
    this.onTap,
  });
}

/// So ngay tu hom nay toi lan gan nhat cua ngay [day]/[month] (0 = hom nay).
int _daysUntil(DateTime today, int month, int day) {
  DateTime next = DateTime(today.year, month, day);
  if (next.isBefore(today)) next = DateTime(today.year + 1, month, day);
  return next.difference(today).inDays;
}

List<DonorBanner> buildDonorBanners({
  required DonorProfile profile,
  required DonorHome home,
  required VoidCallback onShowShortages,
  required VoidCallback onShowAchievements,
  required VoidCallback onShowCompatibility,
  required void Function(RulesSection) onOpenRules,
  required VoidCallback onOpenCalls,
  required VoidCallback onOpenCard,
}) {
  final List<DonorBanner> list = [];
  final DateTime today = DateUtils.dateOnly(DateTime.now());
  final bool deferred = home.deferredUntil != null;

  // 1. Dang can gap
  final List<HospitalShortage> urgent =
      home.shortages.where((HospitalShortage s) => s.urgent).toList();
  if (urgent.isNotEmpty) {
    final HospitalShortage s = urgent.first;
    list.add(DonorBanner(
      tag: 'CẦN GẤP',
      icon: Icons.bloodtype,
      title: '${s.hospitalName} cần nhóm ${s.bloodGroupText}',
      subtitle: 'Cách bạn ${s.distanceKm.toStringAsFixed(1)} km'
          '${urgent.length > 1 ? ' · và ${urgent.length - 1} nơi khác' : ''}',
      tone: BannerTone.red,
      action: 'Xem nơi cần máu',
      onTap: onShowShortages,
    ));
  } else if (home.shortages.isNotEmpty) {
    // 1b. Khong gap nhung co noi dang thieu (ton kho thap)
    final HospitalShortage s = home.shortages.first;
    list.add(DonorBanner(
      tag: 'ĐANG THIẾU MÁU',
      icon: Icons.bloodtype,
      title: home.shortages.length == 1
          ? '${s.hospitalName} thiếu nhóm ${s.bloodGroupText}'
          : '${home.shortages.length} nơi gần bạn đang thiếu máu',
      subtitle: home.shortages.length == 1
          ? 'Cách bạn ${s.distanceKm.toStringAsFixed(1)} km'
          : 'Nhóm máu bạn cho được · trong bán kính '
              '${home.shortageRadiusKm.toStringAsFixed(0)} km',
      tone: BannerTone.red,
      action: 'Xem nơi cần máu',
      onTap: onShowShortages,
    ));
  }

  // 2. Da co the hien lai (tung hien, het 84 ngay, khong bi tam hoan)
  if (profile.lastDonationDate != null &&
      profile.eligibleNow &&
      profile.healthEligible &&
      !deferred) {
    list.add(DonorBanner(
      tag: 'NHẮC NHỞ',
      icon: Icons.favorite,
      title: 'Bạn đã có thể hiến máu lại',
      subtitle: 'Đã đủ thời gian nghỉ giữa hai lần hiến',
      tone: BannerTone.dark,
      action: 'Xem lời gọi',
      onTap: onOpenCalls,
    ));
  }

  // 3. Dang tat san sang
  if (!profile.isAvailable) {
    list.add(DonorBanner(
      tag: 'NHẮC NHỞ',
      icon: Icons.notifications_off,
      title: 'Bạn đang tắt nhận lời gọi',
      subtitle: 'Bật lại khi bạn sẵn sàng hiến máu',
      tone: BannerTone.light,
      action: 'Bật lại',
      onTap: onOpenCalls,
    ));
  }

  // 4. Moc huy hieu tiep theo (chi khi con dung 1 lan)
  final int done = home.achievements.totalDonations;
  for (final DonationMilestone m in DonationMilestone.all) {
    if (done == m.times - 1) {
      list.add(DonorBanner(
        tag: 'THÀNH TÍCH',
        icon: Icons.emoji_events,
        title: done == 0
            ? 'Hiến máu lần đầu để nhận huy hiệu đầu tiên'
            : 'Còn 1 lần nữa đạt mốc "${m.title}"',
        subtitle: done == 0
            ? 'Mỗi lần hiến được hệ thống ghi nhận'
            : 'Bạn đã hiến $done lần',
        tone: BannerTone.light,
        action: 'Xem thành tích',
        onTap: onShowAchievements,
      ));
      break;
    }
  }

  // 5. Ngay le hien mau trong 30 ngay toi
  void event(int month, int day, String name, String note) {
    final int d = _daysUntil(today, month, day);
    if (d > 30) return;
    list.add(DonorBanner(
      tag: 'SỰ KIỆN',
      icon: Icons.event,
      title: name,
      subtitle: d == 0 ? 'Hôm nay · $note' : 'Còn $d ngày · $note',
      tone: BannerTone.red,
    ));
  }

  event(4, 7, 'Ngày toàn dân hiến máu tình nguyện', '7 tháng 4 hằng năm');
  event(6, 14, 'Ngày Quốc tế người hiến máu',
      '14 tháng 6 hằng năm (WHO)');

  // 6. Luon co
  list.add(DonorBanner(
    tag: 'THẺ CỦA BẠN',
    icon: Icons.qr_code_2,
    title: 'Mang mã QR khi đến hiến máu',
    subtitle: 'Điều phối viên quét để xác nhận nhanh',
    tone: BannerTone.dark,
    action: 'Mở mã QR',
    onTap: onOpenCard,
  ));

  final BloodCompatibilityInfo c = home.compatibility;
  list.add(DonorBanner(
    tag: 'NHÓM MÁU ${c.bloodGroupText}',
    icon: Icons.volunteer_activism,
    title: c.canDonateTo.length == 8
        ? 'Máu của bạn truyền được cho mọi nhóm'
        : 'Máu của bạn truyền được cho ${c.canDonateTo.length} nhóm',
    subtitle: c.canDonateTo.join(' · '),
    tone: BannerTone.light,
    action: 'Xem tương thích',
    onTap: onShowCompatibility,
  ));

  list.add(DonorBanner(
    tag: 'CÁCH HỆ THỐNG GỌI',
    icon: Icons.notifications_active,
    title: 'Chỉ gọi khi bệnh viện gần bạn cần máu',
    subtitle: 'Tối đa 3 lời gọi mỗi 30 ngày, không làm phiền',
    tone: BannerTone.dark,
    action: 'Xem lời gọi',
    onTap: onOpenCalls,
  ));

  list.add(DonorBanner(
    tag: 'ĐIỀU KIỆN HIẾN MÁU',
    icon: Icons.fact_check,
    title: 'Từ đủ 18 đến 60 tuổi',
    subtitle: 'Nam từ 45 kg, nữ từ 42 kg · TT 26/2013/TT-BYT',
    tone: BannerTone.light,
    action: 'Đọc điều kiện',
    onTap: () => onOpenRules(RulesSection.conditions),
  ));

  list.add(DonorBanner(
    tag: 'GIỮA HAI LẦN HIẾN',
    icon: Icons.hourglass_bottom,
    title: 'Nghỉ ít nhất 12 tuần',
    subtitle: 'Với hiến máu toàn phần · TT 26/2013/TT-BYT',
    tone: BannerTone.red,
    action: 'Xem chi tiết',
    onTap: () => onOpenRules(RulesSection.interval),
  ));

  list.add(DonorBanner(
    tag: 'TRƯỚC KHI ĐI HIẾN',
    icon: Icons.pause_circle,
    title: 'Khi nào cần tạm hoãn hiến máu?',
    subtitle: 'Cảm cúm, vừa tiêm vắc xin, xăm hình… · TT 26/2013/TT-BYT',
    tone: BannerTone.dark,
    action: 'Xem danh sách',
    onTap: () => onOpenRules(RulesSection.deferral),
  ));

  return list;
}

// =====================================================================
// KHUNG TRUOT BANNER
// =====================================================================
class BannerCarousel extends StatefulWidget {
  const BannerCarousel({super.key, required this.banners});

  final List<DonorBanner> banners;

  @override
  State<BannerCarousel> createState() => _BannerCarouselState();
}

class _BannerCarouselState extends State<BannerCarousel> {
  final PageController _controller = PageController();
  Timer? _timer;
  int _page = 0;

  @override
  void initState() {
    super.initState();
    _timer = Timer.periodic(const Duration(seconds: 5), (_) => _next());
  }

  @override
  void dispose() {
    _timer?.cancel();
    _controller.dispose();
    super.dispose();
  }

  void _next() {
    if (!mounted || widget.banners.length < 2 || !_controller.hasClients) return;
    final int target = (_page + 1) % widget.banners.length;
    _controller.animateToPage(
      target,
      duration: const Duration(milliseconds: 450),
      curve: Curves.easeOutCubic,
    );
  }

  @override
  Widget build(BuildContext context) {
    final List<DonorBanner> b = widget.banners;
    if (b.isEmpty) return const SizedBox.shrink();

    // So banner co the doi sau khi tai lai - giu trang hien tai trong pham vi
    if (_page >= b.length) _page = 0;

    return Column(
      children: [
        SizedBox(
          height: 136,
          child: PageView.builder(
            controller: _controller,
            itemCount: b.length,
            onPageChanged: (int i) => setState(() => _page = i),
            itemBuilder: (_, int i) => _BannerCard(banner: b[i]),
          ),
        ),
        if (b.length > 1) ...[
          const SizedBox(height: AppSpacing.sm),
          Row(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              for (int i = 0; i < b.length; i++)
                AnimatedContainer(
                  duration: const Duration(milliseconds: 250),
                  margin: const EdgeInsets.symmetric(horizontal: 3),
                  width: i == _page ? 18 : 6,
                  height: 6,
                  decoration: BoxDecoration(
                    color: i == _page ? AppColors.ink : AppColors.hairline,
                    borderRadius: BorderRadius.circular(3),
                  ),
                ),
            ],
          ),
        ],
      ],
    );
  }
}

// =====================================================================
// MOT BANNER
//
// Bo cuc: nhan nho + tieu de + mo ta ben trai, nut hanh dong o duoi;
// ben phai la bieu tuong lon, mo, cat mep de tao chieu sau (thay cho anh
// minh hoa - khong dung anh co ban quyen).
// =====================================================================
class _BannerCard extends StatelessWidget {
  const _BannerCard({required this.banner});

  final DonorBanner banner;

  @override
  Widget build(BuildContext context) {
    final DonorBanner b = banner;

    // Mau theo kieu banner
    final (Gradient? gradient, Color bg, Color fg, Color sub, Color deco, Color tagBg) =
        switch (b.tone) {
      BannerTone.red => (
          const LinearGradient(
            colors: [Color(0xFFE8202F), Color(0xFFB0101E)],
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
          ),
          AppColors.primary,
          Colors.white,
          Colors.white70,
          Colors.white.withAlpha(36),
          Colors.white.withAlpha(46),
        ),
      BannerTone.dark => (
          const LinearGradient(
            colors: [Color(0xFF2A2A2A), Color(0xFF111111)],
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
          ),
          AppColors.ink,
          Colors.white,
          Colors.white70,
          Colors.white.withAlpha(22),
          AppColors.primary,
        ),
      BannerTone.light => (
          null,
          AppColors.surfaceCard,
          AppColors.ink,
          AppColors.mute,
          AppColors.primary.withAlpha(28),
          AppColors.primary,
        ),
    };
    const Color tagFg = Colors.white;

    return ClipRRect(
      borderRadius: BorderRadius.circular(16),
      child: Container(
        decoration: BoxDecoration(color: bg, gradient: gradient),
        child: Material(
          color: Colors.transparent,
          child: InkWell(
            onTap: b.onTap,
            child: Stack(
              children: [
                // Bieu tuong lon trang tri, tran ra ngoai mep phai
                Positioned(
                  right: -18,
                  bottom: -22,
                  child: Icon(b.icon, size: 132, color: deco),
                ),
                Positioned(
                  right: 52,
                  top: -30,
                  child: Container(
                    width: 70,
                    height: 70,
                    decoration: BoxDecoration(shape: BoxShape.circle, color: deco),
                  ),
                ),

                Padding(
                  padding: const EdgeInsets.fromLTRB(
                    AppSpacing.lg,
                    AppSpacing.md,
                    96,
                    AppSpacing.md,
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: AppSpacing.sm,
                          vertical: 2,
                        ),
                        decoration: BoxDecoration(
                          color: tagBg,
                          borderRadius: BorderRadius.circular(6),
                        ),
                        child: Text(
                          b.tag,
                          style: AppText.captionSm.copyWith(
                            color: tagFg,
                            fontWeight: FontWeight.w800,
                            letterSpacing: 0.8,
                          ),
                        ),
                      ),
                      const SizedBox(height: AppSpacing.sm),
                      Text(
                        b.title,
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: AppText.bodyStrong.copyWith(color: fg, height: 1.25),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        b.subtitle,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: AppText.captionSm.copyWith(color: sub),
                      ),
                      const Spacer(),
                      if (b.action != null)
                        Row(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Text(
                              b.action!,
                              style: AppText.captionMd.copyWith(
                                color: fg,
                                fontWeight: FontWeight.w700,
                              ),
                            ),
                            const SizedBox(width: 4),
                            Icon(Icons.arrow_forward, size: 14, color: fg),
                          ],
                        ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}