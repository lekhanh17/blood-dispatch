import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart' show DonorProfile, bloodText;
import '../models/models.dart';
import '../models/round.dart';
import '../providers/blood_test_provider.dart';
import '../providers/detail_provider.dart';

// =====================================================================
// TINH NANG B - NHOM MAU DA XAC MINH
//
// Nhom mau luc dang ky la TU KHAI. Moi don vi mau deu duoc phong xet
// nghiem dinh nhom; dieu phoi vien ghi ket qua do vao lan hien tuong ung
// la nhom mau cua nguoi hien thanh "da xac minh" - lan goi sau bo giai
// tin tuong hon, va neu khai sai thi ho so duoc sua theo xet nghiem.
// =====================================================================

/// "AB-" -> ('AB', 'Negative'). Null neu chuoi khong dung dang.
(String, String)? parseBloodText(String text) {
  final String t = text.trim().toUpperCase();
  if (t.length < 2) return null;
  final String sign = t.substring(t.length - 1);
  final String group = t.substring(0, t.length - 1);
  if (!const ['A', 'B', 'AB', 'O'].contains(group)) return null;
  if (sign == '+') return (group, 'Positive');
  if (sign == '-' || sign == '−') return (group, 'Negative');
  return null;
}

/// Thong bao sau khi ghi ket qua (chu co dau cho nguoi dung).
String bloodTestOutcomeText(BloodTestResult r, {String? requestGroupText}) {
  if (r.excludedFromRequest) {
    final String forWhom = requestGroupText == null
        ? 'bệnh nhân của yêu cầu này'
        : 'bệnh nhân nhóm $requestGroupText';
    final String tail = r.requestReopened
        ? ' Yêu cầu đã được mở lại — bấm "Gọi đợt tiếp theo" để gọi thêm người.'
        : r.requestStatus == 'Failed'
            ? ' Yêu cầu đã quá hạn nên được ghi là chưa đáp ứng.'
            : '';
    return 'Xét nghiệm là ${r.testedBloodGroupText} (người hiến khai '
        '${r.declaredBloodGroupText}), không truyền được cho $forWhom. '
        'Đã trừ 1 đơn vị khỏi số đã đủ.$tail';
  }
  if (!r.matched) {
    return 'Xét nghiệm là ${r.testedBloodGroupText}, khác khai báo '
        '${r.declaredBloodGroupText} — đã cập nhật hồ sơ người hiến.';
  }
  return 'Đã xác minh nhóm máu ${r.testedBloodGroupText}.';
}

// ---------------------------------------------------------------------
/// Nhom mau kem dau "da xac minh". Tu khai thi giu kieu thuong.
class BloodGroupPill extends StatelessWidget {
  const BloodGroupPill({
    super.key,
    required this.text,
    required this.verified,
    this.background = AppColors.surfaceCard,
  });

  final String text;
  final bool verified;
  final Color background;

  @override
  Widget build(BuildContext context) {
    final String meaning = verified
        ? 'đã được bệnh viện xét nghiệm xác minh'
        : 'do người hiến tự khai';
    return Semantics(
      label: 'Nhóm máu $text, $meaning',
      excludeSemantics: true,
      child: Tooltip(
        message: 'Nhóm máu $meaning',
        child: Pill(
          text: text,
          icon: verified ? Icons.verified_outlined : null,
          background: verified ? AppColors.successPale : background,
          foreground: verified ? AppColors.successDeep : AppColors.ink,
        ),
      ),
    );
  }
}

// ---------------------------------------------------------------------
/// Mo bang ghi ket qua xet nghiem. Tra ve null neu dong ma khong ghi.
Future<BloodTestResult?> showBloodTestSheet(
  BuildContext context, {
  required String donationId,
  required String donorName,
  required String currentGroupText,
}) =>
    showModalBottomSheet<BloodTestResult>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (_) => BloodTestSheet(
        donationId: donationId,
        donorName: donorName,
        currentGroupText: currentGroupText,
      ),
    );

/// Mo bang ghi ket qua roi BAO ket qua - dung chung cho moi noi co nut
/// "Ghi nhom mau", de khong noi nao bo sot canh bao don vi bi tru.
Future<void> recordBloodTest(
  BuildContext context, {
  required String donationId,
  required String donorName,
  required String currentGroupText,
  String? requestGroupText,
  required VoidCallback onSaved,
}) async {
  // Nut nam tren SnackBar: man hinh goi co the da dong khi bam.
  if (!context.mounted) return;
  final BloodTestResult? r = await showBloodTestSheet(
    context,
    donationId: donationId,
    donorName: donorName,
    currentGroupText: currentGroupText,
  );
  if (r == null || !context.mounted) return;

  onSaved();
  final String text =
      bloodTestOutcomeText(r, requestGroupText: requestGroupText);

  if (!r.excludedFromRequest) {
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(text)));
    return;
  }
  // Thay doi so don vi va co the mo lai yeu cau: phai bao ro, khong de
  // trong mot snackbar tu tat.
  await showDialog<void>(
    context: context,
    builder: (BuildContext ctx) => AlertDialog(
      title: const Text('Đơn vị không dùng được cho yêu cầu này'),
      content: Text(text),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(ctx).pop(),
          child: const Text('Đã hiểu'),
        ),
      ],
    ),
  );
}

class BloodTestSheet extends ConsumerStatefulWidget {
  const BloodTestSheet({
    super.key,
    required this.donationId,
    required this.donorName,
    required this.currentGroupText,
  });

  final String donationId;
  final String donorName;

  /// Nhom mau dang khai - chon san de chi can bam Luu khi khop.
  final String currentGroupText;

  @override
  ConsumerState<BloodTestSheet> createState() => _BloodTestSheetState();
}

class _BloodTestSheetState extends ConsumerState<BloodTestSheet> {
  String? _group;
  String? _rh;
  bool _busy = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    final (String, String)? current = parseBloodText(widget.currentGroupText);
    _group = current?.$1;
    _rh = current?.$2;
  }

  Future<void> _save() async {
    if (_group == null || _rh == null) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final BloodTestResult r = await ref
          .read(bloodTestRepositoryProvider)
          .record(widget.donationId, _group!, _rh!);
      if (mounted) Navigator.of(context).pop(r);
    } catch (e) {
      if (mounted) {
        setState(() {
          _busy = false;
          _error = e.toString().replaceFirst('Exception: ', '');
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final bool changed = _group != null &&
        _rh != null &&
        bloodText(_group!, _rh!) != widget.currentGroupText;

    return Padding(
      // Ban phim khong che nut (phong khi sau nay them o ghi chu)
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: Container(
        padding: const EdgeInsets.all(AppSpacing.xl),
        decoration: const BoxDecoration(
          color: AppColors.canvas,
          borderRadius:
              BorderRadius.vertical(top: Radius.circular(AppRadius.lg)),
        ),
        child: SafeArea(
          top: false,
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text('Nhóm máu theo xét nghiệm', style: AppText.headingLg),
              const SizedBox(height: AppSpacing.sm),
              Text(
                '${widget.donorName} khai ${widget.currentGroupText}. Chọn '
                'theo phiếu kết quả của đơn vị máu này — chỉ ghi được một lần.',
                style: AppText.bodyMd,
              ),
              const SizedBox(height: AppSpacing.lg),
              Text('Nhóm ABO', style: AppText.bodySmStrong),
              const SizedBox(height: AppSpacing.sm),
              Wrap(
                spacing: AppSpacing.sm,
                runSpacing: AppSpacing.sm,
                children: [
                  for (final String g in const ['A', 'B', 'AB', 'O'])
                    ChoicePill(
                      label: g,
                      selected: _group == g,
                      onTap: _busy ? null : () => setState(() => _group = g),
                    ),
                ],
              ),
              const SizedBox(height: AppSpacing.lg),
              Text('Rh', style: AppText.bodySmStrong),
              const SizedBox(height: AppSpacing.sm),
              Wrap(
                spacing: AppSpacing.sm,
                children: [
                  ChoicePill(
                    label: 'Rh+',
                    selected: _rh == 'Positive',
                    onTap:
                        _busy ? null : () => setState(() => _rh = 'Positive'),
                  ),
                  ChoicePill(
                    label: 'Rh−',
                    selected: _rh == 'Negative',
                    onTap:
                        _busy ? null : () => setState(() => _rh = 'Negative'),
                  ),
                ],
              ),
              if (changed) ...[
                const SizedBox(height: AppSpacing.lg),
                NoticeBox(
                  message: 'Khác với nhóm người hiến đã khai. Hồ sơ người hiến '
                      'sẽ được sửa theo xét nghiệm; nếu đơn vị không dùng được '
                      'cho yêu cầu này, hệ thống trừ lại 1 đơn vị.',
                ),
              ],
              if (_error != null) ...[
                const SizedBox(height: AppSpacing.lg),
                NoticeBox(tone: NoticeTone.error, message: _error!),
              ],
              const SizedBox(height: AppSpacing.xl),
              Row(
                children: [
                  Expanded(
                    child: AppButton(
                      label: 'Để sau',
                      variant: AppButtonVariant.secondary,
                      expand: true,
                      onPressed:
                          _busy ? null : () => Navigator.of(context).pop(),
                    ),
                  ),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(
                    child: AppButton(
                      label: 'Lưu kết quả',
                      expand: true,
                      loading: _busy,
                      onPressed: _group == null || _rh == null || _busy
                          ? null
                          : _save,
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

/// Nut chon dang vien thuoc (giong o dang ky).
class ChoicePill extends StatelessWidget {
  const ChoicePill({
    super.key,
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => Semantics(
        selected: selected,
        button: true,
        child: Material(
          color: selected ? AppColors.ink : AppColors.secondaryBg,
          borderRadius: AppRadius.rFull,
          child: InkWell(
            borderRadius: AppRadius.rFull,
            onTap: onTap,
            child: Padding(
              padding: const EdgeInsets.symmetric(
                horizontal: AppSpacing.xl,
                vertical: AppSpacing.md,
              ),
              child: Text(
                label,
                style: AppText.bodySmStrong.copyWith(
                  color: selected ? AppColors.onDark : AppColors.ink,
                ),
              ),
            ),
          ),
        ),
      );
}

// ---------------------------------------------------------------------
/// The "Da hien (n)" o man chi tiet yeu cau: ghi ket qua xet nghiem.
class DonatedCard extends ConsumerWidget {
  const DonatedCard({
    super.key,
    required this.requestId,
    required this.request,
    required this.calls,
  });

  final String requestId;
  final BloodRequestModel request;
  final List<CallItem> calls;

  Future<void> _record(BuildContext context, WidgetRef ref, CallItem c) =>
      recordBloodTest(
        context,
        donationId: c.donationId!,
        donorName: c.nameToShow,
        currentGroupText: c.bloodGroupText,
        requestGroupText: request.bloodGroupText,
        onSaved: () => ref.invalidate(requestDetailProvider(requestId)),
      );

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final int pending = calls.where((CallItem c) => c.needsBloodTest).length;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rLg,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              const Icon(Icons.bloodtype_outlined,
                  size: 20, color: AppColors.ink),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text('Đã hiến (${calls.length})',
                    style: AppText.headingMd),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xxs),
          Text(
            pending == 0
                ? 'Đã ghi nhóm máu xét nghiệm cho tất cả đơn vị.'
                : 'Còn $pending đơn vị chưa ghi nhóm máu xét nghiệm. Ghi xong, '
                    'nhóm máu người hiến thành "đã xác minh".',
            style: AppText.captionSm,
          ),
          const SizedBox(height: AppSpacing.md),
          for (final CallItem c in calls)
            Container(
              margin: const EdgeInsets.only(bottom: AppSpacing.sm),
              padding: const EdgeInsets.all(AppSpacing.md),
              decoration: const BoxDecoration(
                color: AppColors.canvas,
                borderRadius: AppRadius.rMd,
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(c.nameToShow, style: AppText.bodyStrong),
                      ),
                      BloodGroupPill(
                        text: c.bloodGroupText,
                        verified: c.bloodGroupVerified,
                      ),
                    ],
                  ),
                  const SizedBox(height: AppSpacing.xs),
                  if (c.testedBloodGroupText != null) ...[
                    Text('Xét nghiệm: ${c.testedBloodGroupText}',
                        style: AppText.captionSm),
                    if (c.excludedFromRequest) ...[
                      const SizedBox(height: 2),
                      Text(
                        'Không dùng được cho yêu cầu này — đã trừ 1 đơn vị.',
                        style: AppText.captionMd.copyWith(color: AppColors.error),
                      ),
                    ],
                  ] else if (c.donationId != null)
                    AppButton(
                      label: 'Ghi nhóm máu xét nghiệm',
                      icon: Icons.science_outlined,
                      variant: AppButtonVariant.secondary,
                      expand: true,
                      onPressed: () => _record(context, ref, c),
                    ),
                ],
              ),
            ),
        ],
      ),
    );
  }
}

// ---------------------------------------------------------------------
/// Dong trang thai nhom mau trong Ho so nguoi hien.
String bloodGroupStatusText(DonorProfile p) {
  if (!p.bloodGroupVerified) {
    return 'Tự khai · bệnh viện xác minh khi bạn hiến máu';
  }
  final DateTime? at = p.bloodGroupVerifiedAt?.toLocal();
  final String when = at == null
      ? ''
      : ' · ${at.day.toString().padLeft(2, '0')}/'
          '${at.month.toString().padLeft(2, '0')}/${at.year}';
  final String where = (p.bloodGroupVerifiedHospitalName ?? '').trim();
  final String base =
      'Đã xác minh${where.isEmpty ? '' : ' tại $where'}$when';
  final String? declared = p.declaredBloodGroupText;
  return declared == null
      ? base
      : '$base. Bạn từng khai $declared, kết quả xét nghiệm là ${p.bloodGroupText}.';
}
