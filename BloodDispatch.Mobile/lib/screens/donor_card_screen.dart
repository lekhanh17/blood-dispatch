import 'package:flutter/material.dart';
import 'package:qr_flutter/qr_flutter.dart';

import '../core/design_tokens.dart';
import '../models/donor.dart';

// =====================================================================
// THE NGUOI HIEN MAU - MA QR
//
// Den benh vien, nguoi hien mo man nay va dua cho nhan vien. Dieu phoi
// vien quet ma o the "Dang den benh vien" de xac nhan "Da hien" dung
// nguoi, khong phai do ten trong danh sach.
//
// Noi dung ma: BLOODDISPATCH:DONOR:<donorId> (may chu tao san).
// Nen trang, ma lon: de may quet doc duoc ca khi man hinh toi.
// =====================================================================

class DonorCardScreen extends StatelessWidget {
  const DonorCardScreen({
    super.key,
    required this.profile,
    required this.qrPayload,
  });

  final DonorProfile profile;
  final String qrPayload;

  @override
  Widget build(BuildContext context) {
    final DonorProfile p = profile;
    final String shortId = p.donorId.length >= 8
        ? 'ND-${p.donorId.substring(0, 8).toUpperCase()}'
        : p.donorId;

    return Scaffold(
      appBar: AppBar(title: const Text('Thẻ người hiến máu')),
      body: ListView(
        padding: const EdgeInsets.all(AppSpacing.lg),
        children: [
          Container(
            padding: const EdgeInsets.all(AppSpacing.xl),
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: AppRadius.rMd,
              border: Border.all(color: AppColors.hairline),
            ),
            child: Column(
              children: [
                Row(
                  children: [
                    const Icon(Icons.bloodtype,
                        color: AppColors.primary, size: 28),
                    const SizedBox(width: AppSpacing.sm),
                    Text('BloodDispatch', style: AppText.headingMd),
                    const Spacer(),
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: AppSpacing.md,
                        vertical: AppSpacing.xs,
                      ),
                      decoration: BoxDecoration(
                        color: AppColors.primary,
                        borderRadius: BorderRadius.circular(12),
                      ),
                      child: Text(
                        p.bloodGroupText,
                        style: AppText.headingMd.copyWith(color: Colors.white),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: AppSpacing.xl),
                QrImageView(
                  data: qrPayload,
                  size: 240,
                  backgroundColor: Colors.white,
                ),
                const SizedBox(height: AppSpacing.lg),
                Text(
                  p.fullName.toUpperCase(),
                  textAlign: TextAlign.center,
                  style: AppText.headingLg,
                ),
                const SizedBox(height: 2),
                Text(shortId, style: AppText.captionMd),
              ],
            ),
          ),
          const SizedBox(height: AppSpacing.lg),
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.info_outline, size: 18, color: AppColors.mute),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text(
                  'Khi đến bệnh viện, đưa mã này cho nhân viên điều phối để '
                  'xác nhận bạn đã hiến máu. Tăng độ sáng màn hình nếu máy '
                  'quét khó đọc.',
                  style: AppText.bodySm.copyWith(color: AppColors.mute),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}