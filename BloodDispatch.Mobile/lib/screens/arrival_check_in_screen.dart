import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/dispatcher_home.dart';
import '../models/pre_screening.dart';

// =====================================================================
// TIEP NHAN NGUOI HIEN SAU KHI QUET QR (muc 6.9)
//
// Truoc day quet QR chi hien hop "Xac nhan da hien?". Gio nhan vien thay
// ngay nhung gi can de kham nhanh:
//   - phieu khai truoc (dong can luu y to do, co bieu tuong canh bao);
//   - so lan da hien va lan gan nhat;
//   - gio den du kien.
// Nhan vien kham xong moi bam "Xac nhan da hien". Quet luc vua den de
// xem phieu, roi bam Dong; hien xong quet lai de xac nhan.
//
// Tra ve true khi bam xac nhan, null khi dong.
// =====================================================================

class ArrivalCheckInScreen extends StatelessWidget {
  const ArrivalCheckInScreen({super.key, required this.arrival});

  final ArrivalLookup arrival;

  @override
  Widget build(BuildContext context) {
    final ArrivalLookup a = arrival;
    final DateFormat tf = DateFormat('HH:mm');
    final DateFormat df = DateFormat('dd/MM/yyyy');

    return Scaffold(
      appBar: AppBar(title: const Text('Tiếp nhận người hiến')),
      bottomNavigationBar: BottomActionBar(
        child: AppButton(
          label: 'Xác nhận đã hiến xong',
          icon: Icons.check,
          expand: true,
          onPressed: () => Navigator.of(context).pop(true),
        ),
      ),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.xl,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        children: [
          // ---- Ai, cho yeu cau nao ----
          Row(
            children: [
              if (a.donorBloodGroupText.isNotEmpty) ...[
                BloodBadge(a.donorBloodGroupText),
                const SizedBox(width: AppSpacing.md),
              ],
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(a.donorName, style: AppText.headingMd),
                    const SizedBox(height: 2),
                    Text(
                      'Cho yêu cầu nhóm ${a.requestBloodGroupText} · '
                      'còn thiếu ${a.unitsRemaining} đơn vị',
                      style: AppText.captionSm,
                    ),
                    if (a.donorBloodGroupText.isNotEmpty) ...[
                      const SizedBox(height: 2),
                      // Tinh nang B: nhan vien biet nhom mau nay da co xet
                      // nghiem hay chi la tu khai.
                      Row(
                        children: [
                          Icon(
                            a.donorBloodGroupVerified
                                ? Icons.verified_outlined
                                : Icons.info_outline,
                            size: 14,
                            color: a.donorBloodGroupVerified
                                ? AppColors.successDeep
                                : AppColors.mute,
                          ),
                          const SizedBox(width: AppSpacing.xxs),
                          Expanded(
                            child: Text(
                              a.donorBloodGroupVerified
                                  ? 'Nhóm máu đã xác minh bằng xét nghiệm'
                                  : 'Nhóm máu tự khai, chưa xét nghiệm xác minh',
                              style: AppText.captionSm.copyWith(
                                color: a.donorBloodGroupVerified
                                    ? AppColors.successDeep
                                    : AppColors.mute,
                              ),
                            ),
                          ),
                        ],
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),

          const SizedBox(height: AppSpacing.lg),

          Wrap(
            spacing: AppSpacing.xs,
            runSpacing: AppSpacing.xs,
            children: [
              if (a.expectedArrivalAt != null)
                Pill(
                  icon: Icons.schedule,
                  text: a.etaReportedByDonor
                      ? 'Báo đến ${tf.format(a.expectedArrivalAt!.toLocal())}'
                      : 'Ước tính đến ${tf.format(a.expectedArrivalAt!.toLocal())}',
                  background: AppColors.surfaceCard,
                ),
              Pill(
                icon: Icons.history,
                text: a.donationCount == 0
                    ? 'Chưa có lần hiến nào trong hệ thống'
                    : 'Đã hiến ${a.donationCount} lần',
                background: AppColors.surfaceCard,
              ),
              if (a.lastDonationDate != null)
                Pill(
                  icon: Icons.event_outlined,
                  // DateOnly tu may chu: khong doi mui gio.
                  text: 'Lần gần nhất ${df.format(a.lastDonationDate!)}',
                  background: AppColors.surfaceCard,
                ),
            ],
          ),

          const SizedBox(height: AppSpacing.md),
          Text(
            'Đã trả lời "Không" với các câu tự khai nhanh lúc nhận lời.',
            style: AppText.captionSm,
          ),

          const SizedBox(height: AppSpacing.xl),
          Text('Phiếu khai trước', style: AppText.headingLg),
          const SizedBox(height: AppSpacing.md),

          if (a.preScreening == null)
            const NoticeBox(
              message: 'Người hiến chưa khai trước. Hỏi theo phiếu giấy '
                  'như bình thường.',
            )
          else
            _PreScreeningCard(sheet: a.preScreening!),

          const SizedBox(height: AppSpacing.lg),
          Text(
            'Phiếu này chỉ để đọc trước. Người hiến vẫn ký phiếu chính thức '
            'và được khám lâm sàng, xét nghiệm như quy định.',
            style: AppText.captionSm,
          ),
        ],
      ),
    );
  }
}

class _PreScreeningCard extends StatelessWidget {
  const _PreScreeningCard({required this.sheet});

  final PreScreeningStaffView sheet;

  @override
  Widget build(BuildContext context) {
    final DateFormat tf = DateFormat('HH:mm');

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (sheet.flagged) ...[
          const NoticeBox(
            tone: NoticeTone.error,
            title: 'Có điểm cần lưu ý',
            message: 'Khám kỹ các mục đánh dấu bên dưới trước khi lấy máu.',
          ),
          const SizedBox(height: AppSpacing.md),
        ],
        Container(
          padding: const EdgeInsets.all(AppSpacing.lg),
          decoration: const BoxDecoration(
            color: AppColors.surfaceCard,
            borderRadius: AppRadius.rMd,
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              for (int i = 0; i < sheet.lines.length; i++) ...[
                if (i > 0) const Divider(height: AppSpacing.xl, color: AppColors.hairline),
                _Line(line: sheet.lines[i]),
              ],
              const SizedBox(height: AppSpacing.md),
              Text(
                'Gửi lúc ${tf.format(sheet.submittedAt.toLocal())}',
                style: AppText.captionSm,
              ),
            ],
          ),
        ),
      ],
    );
  }
}

/// Mot cau. Dong can luu y: chu mau error + bieu tuong canh bao + chu
/// "Cần lưu ý" - khong chi dua vao mau de phan biet.
class _Line extends StatelessWidget {
  const _Line({required this.line});

  final PreScreeningLine line;

  @override
  Widget build(BuildContext context) {
    final Color fg = line.concerning ? AppColors.error : AppColors.ink;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(line.question, style: AppText.captionMd),
        const SizedBox(height: AppSpacing.xxs),
        Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (line.concerning) ...[
              const Padding(
                padding: EdgeInsets.only(top: 2),
                child: Icon(Icons.warning_amber_rounded,
                    size: 18, color: AppColors.error),
              ),
              const SizedBox(width: AppSpacing.xs),
            ],
            Expanded(
              child: Text(
                line.concerning ? '${line.answer} · Cần lưu ý' : line.answer,
                style: AppText.bodyStrong.copyWith(color: fg),
              ),
            ),
          ],
        ),
      ],
    );
  }
}
