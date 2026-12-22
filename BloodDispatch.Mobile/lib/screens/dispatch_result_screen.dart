import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/models.dart';
import '../providers/request_provider.dart';
import 'blood_test_widgets.dart';
import 'donor_map_screen.dart';

// =====================================================================
// MAN HINH DE XUAT GOI - man hinh quan trong nhat cua ca do an.
//
// Noi thuat toan toi uu hoa to hop hien ra truoc mat nguoi dung. Moi
// nguoi trong danh sach deu kem cau giai thich vi sao duoc chon.
//
// Bo cuc theo he thiet ke: the kem bo goc 16, khong bong; thong tin phu
// dat trong vien thuoc trang (pin-overlay-pill); nut chay thuat toan
// mau do neo o day man hinh.
// =====================================================================

class DispatchResultScreen extends ConsumerStatefulWidget {
  const DispatchResultScreen({super.key, required this.request});

  final BloodRequestModel request;

  @override
  ConsumerState<DispatchResultScreen> createState() =>
      _DispatchResultScreenState();
}

class _DispatchResultScreenState extends ConsumerState<DispatchResultScreen> {
  DispatchResult? _result;
  bool _busy = false;
  String? _error;

  Future<void> _runDispatch() async {
    setState(() {
      _busy = true;
      _error = null;
    });

    try {
      final DispatchResult result =
          await ref.read(requestRepositoryProvider).dispatch(widget.request.id);
      setState(() {
        _result = result;
        _busy = false;
      });
    } catch (e) {
      setState(() {
        _busy = false;
        _error = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final BloodRequestModel r = widget.request;

    return Scaffold(
      appBar: AppBar(title: Text('Điều phối ${r.bloodGroupText}')),

      bottomNavigationBar: _result != null
          ? null
          : BottomActionBar(
              child: AppButton(
                label: 'Chạy thuật toán điều phối',
                icon: Icons.auto_awesome,
                onPressed: _runDispatch,
                loading: _busy,
                expand: true,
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
          _RequestSummary(request: r),
          if (_error != null) ...[
            const SizedBox(height: AppSpacing.xl),
            NoticeBox(tone: NoticeTone.error, message: _error!),
          ],
          if (_result != null) ..._buildResult(_result!),
        ],
      ),
    );
  }

  // -------------------------------------------------------------------
  List<Widget> _buildResult(DispatchResult result) {
    if (result.servedFromInventory) {
      return [
        const SizedBox(height: AppSpacing.xl),
        NoticeBox(
          tone: NoticeTone.success,
          title: 'Không cần gọi ai',
          message: result.message ??
              'Kho bệnh viện còn đủ máu để đáp ứng yêu cầu này.',
        ),
      ];
    }

    if (!result.isFeasible) {
      return [
        const SizedBox(height: AppSpacing.xl),
        NoticeBox(
          tone: NoticeTone.error,
          title: 'Không khả thi',
          message: result.message ??
              'Không đủ người hiến đáp ứng được yêu cầu này.',
        ),
        const SizedBox(height: AppSpacing.lg),
        _SolverStats(result: result),
        const SizedBox(height: AppSpacing.sm),
        _TravelSourceNote(result: result),
        if (result.exclusionBreakdown.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.sm),
          _ExclusionTable(items: result.exclusionBreakdown),
        ],
        if (result.inventoryHints.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.sm),
          _InventoryHints(hints: result.inventoryHints),
        ],
      ];
    }

    return [
      const SizedBox(height: AppSpacing.xl),
      NoticeBox(
        tone: NoticeTone.success,
        title: 'Đã gửi ${result.selectedCount} lời gọi',
        message: 'Bậc leo thang ${result.escalationLevel} — '
            '${result.escalationText}',
      ),
      const SizedBox(height: AppSpacing.lg),
      _SolverStats(result: result),
      const SizedBox(height: AppSpacing.sm),
      _TravelSourceNote(result: result),

      if (result.selected.isNotEmpty) ...[
        const SizedBox(height: AppSpacing.lg),
        AppButton(
          label: 'Xem trên bản đồ',
          icon: Icons.map_outlined,
          variant: AppButtonVariant.secondary,
          expand: true,
          onPressed: () => Navigator.of(context).push(
            MaterialPageRoute<void>(
              builder: (_) => DonorMapScreen(
                result: result,
                hospitalName: widget.request.hospitalName,
              ),
            ),
          ),
        ),
      ],

      const SizedBox(height: AppSpacing.xxl),
      Row(
        children: [
          Expanded(
            child: Text('Danh sách được chọn', style: AppText.headingLg),
          ),
          Pill(
            text: '${result.selected.length} người',
            background: AppColors.surfaceCard,
          ),
        ],
      ),
      const SizedBox(height: AppSpacing.md),
      for (int i = 0; i < result.selected.length; i++)
        Padding(
          padding: const EdgeInsets.only(bottom: AppSpacing.sm),
          child: _DonorCard(index: i + 1, donor: result.selected[i]),
        ),
    ];
  }
}

// =====================================================================
class _RequestSummary extends StatelessWidget {
  const _RequestSummary({required this.request});

  final BloodRequestModel request;

  @override
  Widget build(BuildContext context) {
    final String remaining = request.minutesRemaining <= 0
        ? 'Quá hạn'
        : 'còn ${formatRemaining(request.minutesRemaining)}';

    return Row(
      children: [
        BloodBadge(request.bloodGroupText, size: 64),
        const SizedBox(width: AppSpacing.lg),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Cần ${request.unitsRemaining} đơn vị',
                style: AppText.headingXl,
              ),
              const SizedBox(height: AppSpacing.xxs),
              Text.rich(
                TextSpan(
                  children: [
                    TextSpan(
                      text: PriorityStyle.label(request.priority),
                      style: AppText.captionMd.copyWith(
                        color: PriorityStyle.color(request.priority),
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                    TextSpan(text: '  ·  $remaining', style: AppText.captionMd),
                  ],
                ),
              ),
              Text(
                request.hospitalName,
                style: AppText.bodySm.copyWith(color: AppColors.mute),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

// =====================================================================
/// Muc 6.6: so phut di chuyen lay tu duong that hay uoc tinh.
class _TravelSourceNote extends StatelessWidget {
  const _TravelSourceNote({required this.result});

  final DispatchResult result;

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const Padding(
          padding: EdgeInsets.only(top: 1),
          child: Icon(Icons.route_outlined, size: 16, color: AppColors.mute),
        ),
        const SizedBox(width: AppSpacing.xs),
        Expanded(
          child: Text(travelSourceLabel(result), style: AppText.captionSm),
        ),
      ],
    );
  }
}

// =====================================================================
/// Cac chi so cua bo giai - phan chung minh he thong khong doan bua ma
/// giai mot bai toan toi uu co rang buoc ro rang.
class _SolverStats extends StatelessWidget {
  const _SolverStats({required this.result});

  final DispatchResult result;

  @override
  Widget build(BuildContext context) {
    final bool optimal = result.solverStatus == 'Optimal';

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Pill(
                icon: optimal ? Icons.verified_outlined : Icons.info_outline,
                text: optimal
                    ? 'Nghiệm tối ưu'
                    : (result.solverStatus.isEmpty
                        ? 'Chưa giải'
                        : result.solverStatus),
                foreground: optimal ? AppColors.successDeep : AppColors.ink,
              ),
              const Spacer(),
              Text('${result.solverDurationMs} ms', style: AppText.captionMd),
            ],
          ),

          if (optimal) ...[
            const SizedBox(height: AppSpacing.sm),
            Text(
              'Đã chứng minh không có tập nào rẻ hơn thỏa mãn ràng buộc.',
              style: AppText.captionSm,
            ),
          ],

          const SizedBox(height: AppSpacing.lg),

          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: _Metric(
                  value: '${result.candidatePoolSize}',
                  label: 'Trong bán kính',
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: _Metric(
                  value: '${result.eligibleCount}',
                  label: 'Qua ràng buộc cứng',
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: _Metric(
                  value: '${result.selectedCount}',
                  label: 'Được chọn gọi',
                ),
              ),
            ],
          ),

          const SizedBox(height: AppSpacing.lg),
          const Divider(),
          const SizedBox(height: AppSpacing.sm),

          _StatRow(
            label: 'Kỳ vọng thu được',
            value: '${result.expectedUnits.toStringAsFixed(2)} đơn vị',
          ),
          _StatRow(
            label: 'Ngưỡng tối thiểu (ràng buộc C6)',
            value: '${result.requiredExpectedUnits.toStringAsFixed(2)} đơn vị',
          ),
          _StatRow(
            label: 'Tổng chi phí làm phiền',
            value: result.totalCost.toStringAsFixed(2),
          ),
        ],
      ),
    );
  }
}

class _Metric extends StatelessWidget {
  const _Metric({required this.value, required this.label});

  final String value;
  final String label;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: const BoxDecoration(
        color: AppColors.canvas,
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
}

class _StatRow extends StatelessWidget {
  const _StatRow({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.xxs),
      child: Row(
        children: [
          Expanded(child: Text(label, style: AppText.bodySm)),
          Text(value, style: AppText.bodySmStrong),
        ],
      ),
    );
  }
}

// =====================================================================
class _DonorCard extends StatelessWidget {
  const _DonorCard({required this.index, required this.donor});

  final int index;
  final SelectedDonor donor;

  @override
  Widget build(BuildContext context) {
    final int percent = (donor.predictedProbability * 100).round();
    final bool likely = percent >= 70;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Container(
            width: 32,
            height: 32,
            alignment: Alignment.center,
            decoration: const BoxDecoration(
              color: AppColors.canvas,
              shape: BoxShape.circle,
            ),
            child: Text('$index', style: AppText.buttonSm),
          ),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Flexible(
                      child: Text(
                        donor.displayName,
                        overflow: TextOverflow.ellipsis,
                        style: AppText.bodyStrong,
                      ),
                    ),
                    const SizedBox(width: AppSpacing.sm),
                    BloodGroupPill(
                      text: donor.bloodGroupText,
                      verified: donor.bloodGroupVerified,
                      background: AppColors.canvas,
                    ),
                  ],
                ),
                const SizedBox(height: AppSpacing.xs),

                // Cau giai thich do backend sinh tu ham chi phi.
                // Khong phai chu trang tri - no phan anh dung cac thanh
                // phan da duoc dua vao bai toan toi uu.
                Text(donor.reason, style: AppText.bodySm),

                const SizedBox(height: AppSpacing.md),
                Wrap(
                  spacing: AppSpacing.xs,
                  runSpacing: AppSpacing.xs,
                  children: [
                    Pill(
                      icon: Icons.place_outlined,
                      text: '${donor.distanceKm.toStringAsFixed(1)} km',
                    ),
                    Pill(
                      icon: Icons.directions_bike_outlined,
                      text: '${donor.travelTimeMinutes} phút',
                    ),
                    Pill(
                      icon: Icons.insights_outlined,
                      text: '$percent%',
                      background:
                          likely ? AppColors.successPale : AppColors.canvas,
                      foreground:
                          likely ? AppColors.successDeep : AppColors.ink,
                    ),
                  ],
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
/// Bang ly do loai tru - cau tra loi cho "vi sao khong goi duoc ai".
/// He thong phai biet noi khong, va noi ro vi sao.
class _ExclusionTable extends StatelessWidget {
  const _ExclusionTable({required this.items});

  final List<ExclusionItem> items;

  @override
  Widget build(BuildContext context) {
    final int total =
        items.fold<int>(0, (int sum, ExclusionItem e) => sum + e.count);

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text('Lý do loại trừ', style: AppText.headingMd),
          const SizedBox(height: AppSpacing.xxs),
          Text(
            'Đã loại $total người khỏi tập ứng viên',
            style: AppText.captionSm,
          ),
          const SizedBox(height: AppSpacing.lg),
          ...items.map<Widget>((ExclusionItem e) {
            final double ratio = total == 0 ? 0.0 : e.count / total;

            return Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.md),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(child: Text(e.reasonText, style: AppText.bodySm)),
                      Text('${e.count}', style: AppText.bodySmStrong),
                    ],
                  ),
                  const SizedBox(height: AppSpacing.xs),
                  ClipRRect(
                    borderRadius: AppRadius.rFull,
                    child: LinearProgressIndicator(
                      value: ratio,
                      minHeight: 6,
                      backgroundColor: AppColors.canvas,
                      valueColor:
                          const AlwaysStoppedAnimation<Color>(AppColors.ink),
                    ),
                  ),
                ],
              ),
            );
          }),
        ],
      ),
    );
  }
}

// =====================================================================
class _InventoryHints extends StatelessWidget {
  const _InventoryHints({required this.hints});

  final List<InventoryHint> hints;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text('Tồn kho tại bệnh viện khác', style: AppText.headingMd),
          const SizedBox(height: AppSpacing.xxs),
          Text('Đề nghị điều phối liên viện', style: AppText.captionSm),
          const SizedBox(height: AppSpacing.sm),
          for (int i = 0; i < hints.length; i++) ...[
            if (i > 0) const Divider(),
            Padding(
              padding: const EdgeInsets.symmetric(vertical: AppSpacing.md),
              child: Row(
                children: [
                  Container(
                    width: 40,
                    height: 40,
                    decoration: const BoxDecoration(
                      color: AppColors.canvas,
                      shape: BoxShape.circle,
                    ),
                    child: const Icon(Icons.local_hospital_outlined, size: 20),
                  ),
                  const SizedBox(width: AppSpacing.md),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(hints[i].hospitalName, style: AppText.bodyStrong),
                        Text(
                          'Cách ${hints[i].distanceKm.toStringAsFixed(1)} km',
                          style: AppText.captionSm,
                        ),
                      ],
                    ),
                  ),
                  Text(
                    '${hints[i].unitsAvailable} đơn vị',
                    style: AppText.bodySmStrong
                        .copyWith(color: AppColors.successDeep),
                  ),
                ],
              ),
            ),
          ],
        ],
      ),
    );
  }
}