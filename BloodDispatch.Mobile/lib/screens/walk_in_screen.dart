import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/dispatcher_home.dart';
import '../models/offer.dart';
import '../providers/dispatcher_home_provider.dart';
import '../providers/offer_provider.dart';
import 'blood_test_widgets.dart';

// =====================================================================
// TINH NANG D - TIEP NHAN NGUOI HIEN SAU KHI QUET QR
//
// Dung cho hai truong hop sau khi quet:
//   - Co lich hen (tinh nang C): xac nhan Da hien theo lich hen.
//   - Tu den: ghi nhan lan hien moi.
// Man nay chi HIEN ho so toi thieu va hoi "tinh vao yeu cau nao"; tra ve
// lua chon cho man goi (trang chu dieu phoi) goi may chu - giong man tiep
// nhan cu, de kiem thu duoc ma khong can mang.
// =====================================================================

/// He thong KHONG tu cong kho: mau phai xet nghiem dat roi nhan vien moi nhap lo.
const String notCountedHint = 'Đơn vị này chưa tự cộng vào kho. Khi xét nghiệm '
    'đạt, thêm lô ở màn Kho máu.';

/// Lua chon khi bam xac nhan: [requestId] null = khong tinh vao yeu cau nao.
class WalkInChoice {
  const WalkInChoice(this.requestId);
  final String? requestId;
}

/// Ghi nhan sau khi xac nhan o WalkInScreen: co lich hen -> hoan tat lich
/// hen (tinh nang C); tu den -> ghi lan hien moi kem CHINH ma vua quet.
/// Tra ve ma lan hien (de ghi nhom mau xet nghiem - tinh nang B).
Future<String?> submitWalkIn({
  required ScanResult scan,
  required String qr,
  required WalkInChoice choice,
  required OfferRepository offers,
  required DispatcherHomeRepository home,
}) async {
  if (scan.kind == ScanKinds.offer && scan.offerId != null) {
    final OfferActionResult r =
        await offers.complete(scan.offerId!, choice.requestId);
    return r.donationId;
  }
  final WalkInResult r = await home.walkIn(qr, choice.requestId);
  return r.donationId;
}

class WalkInScreen extends StatefulWidget {
  const WalkInScreen({super.key, required this.scan});

  final ScanResult scan;

  @override
  State<WalkInScreen> createState() => _WalkInScreenState();
}

class _WalkInScreenState extends State<WalkInScreen> {
  // Mac dinh: yeu cau gap nhat (may chu sap theo han chot).
  late String? _requestId = widget.scan.donor.compatibleRequests.isEmpty
      ? null
      : widget.scan.donor.compatibleRequests.first.requestId;

  bool get _isOffer => widget.scan.kind == ScanKinds.offer;

  @override
  Widget build(BuildContext context) {
    final WalkInDonor d = widget.scan.donor;
    final DateFormat dmy = DateFormat('dd/MM/yyyy');
    final DateFormat hm = DateFormat('HH:mm');
    final DateFormat hmdm = DateFormat('HH:mm dd/MM');

    final String when = _isOffer
        ? (widget.scan.offerScheduledAt == null
            ? 'Có lịch hẹn hiến tại đây'
            : 'Có lịch hẹn lúc ${hmdm.format(widget.scan.offerScheduledAt!.toLocal())}')
        : 'Người tự đến — chưa có lời gọi hay lịch hẹn';

    return Scaffold(
      appBar: AppBar(title: const Text('Tiếp nhận người hiến')),
      bottomNavigationBar: SafeArea(
        minimum: const EdgeInsets.all(AppSpacing.lg),
        child: AppButton(
          label: _isOffer ? 'Đã hiến theo lịch hẹn' : 'Ghi nhận đã hiến',
          expand: true,
          // Chua du dieu kien thi may chu cung chan: khoa nut, hien ly do.
          onPressed: d.eligibleNow
              ? () => Navigator.of(context).pop(WalkInChoice(_requestId))
              : null,
        ),
      ),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg, AppSpacing.xl, AppSpacing.lg, AppSpacing.xxl),
        children: [
          Row(
            children: [
              BloodBadge(d.bloodGroupText),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(d.name, style: AppText.headingMd),
                    const SizedBox(height: 2),
                    Text(when, style: AppText.captionSm),
                    const SizedBox(height: 2),
                    Text(
                      d.bloodGroupVerified
                          ? 'Nhóm máu đã xác minh bằng xét nghiệm'
                          : 'Nhóm máu tự khai, chưa xét nghiệm xác minh',
                      style: AppText.captionSm.copyWith(
                        color: d.bloodGroupVerified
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
          if (!d.eligibleNow && d.ineligibleReason != null) ...[
            NoticeBox(
              tone: NoticeTone.error,
              title: 'Chưa tiếp nhận được',
              message: d.ineligibleReason!,
            ),
            const SizedBox(height: AppSpacing.lg),
          ],
          Container(
            padding: const EdgeInsets.all(AppSpacing.lg),
            decoration: const BoxDecoration(
              color: AppColors.surfaceCard,
              borderRadius: AppRadius.rMd,
            ),
            child: Column(
              children: [
                _Fact(label: 'Tuổi', value: '${d.age}'),
                _Fact(label: 'Giới tính', value: d.genderText),
                _Fact(
                    label: 'Cân nặng',
                    value: '${d.weightKg.toStringAsFixed(0)} kg'),
                _Fact(
                  label: 'Lần hiến gần nhất',
                  value: d.lastDonationDate == null
                      ? 'Chưa hiến lần nào'
                      : dmy.format(d.lastDonationDate!),
                ),
                _Fact(label: 'Đã hiến', value: '${d.donationCount} lần'),
                if (d.nextEligibleDate != null)
                  _Fact(
                    label: 'Hiến lại được từ',
                    value: dmy.format(d.nextEligibleDate!),
                  ),
              ],
            ),
          ),
          const SizedBox(height: AppSpacing.xl),
          Text('Tính đơn vị máu này vào', style: AppText.bodySmStrong),
          const SizedBox(height: AppSpacing.sm),
          for (final OfferRequestOption r in d.compatibleRequests)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.sm),
              child: ChoicePill(
                label: 'Yêu cầu ${r.bloodGroupText} · còn thiếu '
                    '${r.unitsRemaining} · hạn ${hmdm.format(r.deadline.toLocal())}',
                selected: _requestId == r.requestId,
                onTap: () => setState(() => _requestId = r.requestId),
              ),
            ),
          ChoicePill(
            label: 'Không tính vào yêu cầu nào',
            selected: _requestId == null,
            onTap: () => setState(() => _requestId = null),
          ),
          if (_requestId == null) ...[
            const SizedBox(height: AppSpacing.sm),
            Text(notCountedHint, style: AppText.captionSm),
          ],
          if (!_isOffer && widget.scan.qrExpiresAt != null) ...[
            const SizedBox(height: AppSpacing.lg),
            Text(
              'Mã QR còn hiệu lực đến '
              '${hm.format(widget.scan.qrExpiresAt!.toLocal())} — ghi nhận '
              'trước giờ này, quá giờ thì quét lại thẻ.',
              style: AppText.captionSm,
            ),
          ],
        ],
      ),
    );
  }
}

class _Fact extends StatelessWidget {
  const _Fact({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs),
        child: Row(
          children: [
            Expanded(child: Text(label, style: AppText.bodySm)),
            Text(value, style: AppText.bodySmStrong),
          ],
        ),
      );
}
