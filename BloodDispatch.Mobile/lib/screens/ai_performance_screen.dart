import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/ai_performance.dart';
import '../providers/ai_performance_provider.dart';

// =====================================================================
// HIEU QUA AI TREN DU LIEU THAT
//
// Mo hinh hoc may duoc huan luyen tren du lieu mo phong. Man nay so xac
// suat no du doan voi viec nguoi hien THAT SU nhan loi hay khong, tach
// rieng mo hinh hoc may va cong thuc tay cu.
//
//   - Du doan trung binh vs ty le thuc te (va ty so giua hai so)
//   - Bang theo khoang xac suat: trong nhom AI noi 20-30%, thuc te bao nhieu?
//   - Brier, ECE, AUC - cung chi so voi bang danh gia luc huan luyen
// =====================================================================

class AiPerformanceScreen extends ConsumerStatefulWidget {
  const AiPerformanceScreen({super.key});

  @override
  ConsumerState<AiPerformanceScreen> createState() =>
      _AiPerformanceScreenState();
}

class _AiPerformanceScreenState extends ConsumerState<AiPerformanceScreen> {
  static const List<int> _periods = [30, 90, 365];
  int _days = 90;

  @override
  Widget build(BuildContext context) {
    final AsyncValue<AiPerformance> data =
        ref.watch(aiPerformanceProvider(_days));

    return Scaffold(
      appBar: AppBar(
        title: const Text('Hiệu quả AI'),
        actions: [
          CircleIconButton(
            icon: Icons.refresh,
            tooltip: 'Tải lại',
            onPressed: () => ref.invalidate(aiPerformanceProvider(_days)),
          ),
          const SizedBox(width: AppSpacing.lg),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.xl,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        children: [
          Text('AI dự đoán có đúng không?', style: AppText.headingXl),
          const SizedBox(height: AppSpacing.xs),
          Text(
            'So xác suất phản hồi AI dự đoán với việc người hiến thật sự '
            'nhận lời, trên các lời gọi đã có kết quả.',
            style: AppText.bodySm.copyWith(color: AppColors.mute),
          ),
          const SizedBox(height: AppSpacing.lg),

          // Chon khoang thoi gian
          Wrap(
            spacing: AppSpacing.sm,
            children: [
              for (final int d in _periods)
                ChoiceChip(
                  label: Text(d == 365 ? '1 năm' : '$d ngày'),
                  selected: _days == d,
                  onSelected: (_) => setState(() => _days = d),
                ),
            ],
          ),
          const SizedBox(height: AppSpacing.xl),

          ...data.when<List<Widget>>(
            loading: () => const [
              Padding(
                padding: EdgeInsets.only(top: 64),
                child: Center(child: CircularProgressIndicator()),
              ),
            ],
            error: (Object e, StackTrace _) => [
              StateView(
                icon: Icons.cloud_off_outlined,
                message: e.toString().replaceFirst('Exception: ', ''),
                actionLabel: 'Thử lại',
                onAction: () => ref.invalidate(aiPerformanceProvider(_days)),
              ),
            ],
            data: (AiPerformance p) => p.estimators.isEmpty
                ? [
                    const StateView(
                      icon: Icons.insights_outlined,
                      message: 'Chưa có lời gọi nào có kết quả trong '
                          'khoảng thời gian này.',
                    ),
                  ]
                : [
                    for (final EstimatorPerformance e in p.estimators) ...[
                      _EstimatorCard(
                        perf: e,
                        minReliable: p.minReliableCalls,
                      ),
                      const SizedBox(height: AppSpacing.xl),
                    ],
                    const _Glossary(),
                  ],
          ),
        ],
      ),
    );
  }
}

String _pct(double? v) => v == null ? '–' : '${(v * 100).toStringAsFixed(0)}%';

// =====================================================================
class _EstimatorCard extends StatelessWidget {
  const _EstimatorCard({required this.perf, required this.minReliable});

  final EstimatorPerformance perf;
  final int minReliable;

  @override
  Widget build(BuildContext context) {
    final EstimatorPerformance e = perf;
    final bool reliable = e.callCount >= minReliable;

    // Mot cau ket luan de dieu phoi vien doc la hieu
    final String verdict;
    if (e.ratio == null) {
      verdict = 'Chưa có ai nhận lời nên chưa so được.';
    } else if (e.ratio! >= 0.8 && e.ratio! <= 1.25) {
      verdict = 'Dự đoán khớp với thực tế.';
    } else if (e.ratio! > 1.25) {
      verdict = 'Dự đoán cao hơn thực tế '
          '${e.ratio!.toStringAsFixed(1)} lần (lạc quan quá).';
    } else {
      verdict = 'Dự đoán thấp hơn thực tế (thận trọng quá).';
    }

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
        border: Border.all(
          color: e.isMachineLearning ? AppColors.ink : Colors.transparent,
          width: 1.5,
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(
                e.isMachineLearning ? Icons.auto_awesome : Icons.calculate_outlined,
                size: 20,
                color: AppColors.ink,
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(child: Text(e.displayName, style: AppText.headingMd)),
            ],
          ),
          const SizedBox(height: 2),
          Text(
            '${e.callCount} lời gọi có kết quả · ${e.acceptedCount} nhận lời',
            style: AppText.captionSm,
          ),
          const SizedBox(height: AppSpacing.lg),

          // Hai con so chinh
          Row(
            children: [
              Expanded(
                child: _BigNumber(
                  value: _pct(e.meanPredicted),
                  label: 'AI dự đoán trung bình',
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: _BigNumber(
                  value: _pct(e.actualRate),
                  label: 'Thực tế nhận lời',
                  highlight: true,
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.md),
          Text(verdict, style: AppText.bodyStrong),

          if (!reliable) ...[
            const SizedBox(height: AppSpacing.sm),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.info_outline, size: 16, color: AppColors.mute),
                const SizedBox(width: AppSpacing.xs),
                Expanded(
                  child: Text(
                    'Mới có ${e.callCount} lời gọi, cần ít nhất $minReliable '
                    'để kết luận. Số liệu dưới đây chỉ để tham khảo.',
                    style: AppText.captionSm,
                  ),
                ),
              ],
            ),
          ],

          const SizedBox(height: AppSpacing.lg),
          Text('Theo từng khoảng xác suất', style: AppText.bodySmStrong),
          const SizedBox(height: 2),
          Text(
            'Trong nhóm AI nói "20–30%", thực tế bao nhiêu người nhận lời?',
            style: AppText.captionSm,
          ),
          const SizedBox(height: AppSpacing.md),
          for (final CalibrationBin b in e.bins)
            if (b.count > 0) _BinRow(bin: b),

          const SizedBox(height: AppSpacing.md),
          Row(
            children: [
              _Legend(color: AppColors.ink, label: 'AI dự đoán'),
              const SizedBox(width: AppSpacing.lg),
              _Legend(color: AppColors.primary, label: 'Thực tế'),
            ],
          ),

          const Divider(height: AppSpacing.xxl),

          // Chi so ky thuat
          Row(
            children: [
              Expanded(
                child: _Metric(
                  label: 'AUC',
                  value: e.auc == null ? '–' : e.auc!.toStringAsFixed(2),
                ),
              ),
              Expanded(
                child: _Metric(label: 'ECE', value: e.ece.toStringAsFixed(3)),
              ),
              Expanded(
                child: _Metric(label: 'Brier', value: e.brier.toStringAsFixed(3)),
              ),
            ],
          ),
          if (e.arrivalRate != null) ...[
            const SizedBox(height: AppSpacing.md),
            Text(
              'Trong số người đã nhận lời và có kết quả cuối, '
              '${_pct(e.arrivalRate)} đến hiến thật.',
              style: AppText.captionSm,
            ),
          ],
        ],
      ),
    );
  }
}

class _BigNumber extends StatelessWidget {
  const _BigNumber({
    required this.value,
    required this.label,
    this.highlight = false,
  });

  final String value;
  final String label;
  final bool highlight;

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
          Text(
            value,
            style: AppText.headingXl.copyWith(
              color: highlight ? AppColors.primary : AppColors.ink,
            ),
          ),
          const SizedBox(height: 2),
          Text(label, style: AppText.captionSm),
        ],
      ),
    );
  }
}

/// Mot khoang xac suat: hai thanh ngang Du doan / Thuc te.
class _BinRow extends StatelessWidget {
  const _BinRow({required this.bin});

  final CalibrationBin bin;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.md),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 72,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(bin.label, style: AppText.bodySmStrong),
                Text('${bin.count} lời gọi', style: AppText.captionSm),
              ],
            ),
          ),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              children: [
                _Bar(value: bin.meanPredicted ?? 0, color: AppColors.ink),
                const SizedBox(height: 4),
                _Bar(value: bin.actualRate ?? 0, color: AppColors.primary),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _Bar extends StatelessWidget {
  const _Bar({required this.value, required this.color});

  final double value;
  final Color color;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: ClipRRect(
            borderRadius: AppRadius.rFull,
            child: LinearProgressIndicator(
              value: value.clamp(0.0, 1.0),
              minHeight: 8,
              backgroundColor: AppColors.canvas,
              valueColor: AlwaysStoppedAnimation<Color>(color),
            ),
          ),
        ),
        const SizedBox(width: AppSpacing.sm),
        SizedBox(
          width: 40,
          child: Text(
            _pct(value),
            textAlign: TextAlign.right,
            style: AppText.captionMd,
          ),
        ),
      ],
    );
  }
}

class _Legend extends StatelessWidget {
  const _Legend({required this.color, required this.label});

  final Color color;
  final String label;

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Container(
          width: 12,
          height: 12,
          decoration: BoxDecoration(color: color, shape: BoxShape.circle),
        ),
        const SizedBox(width: AppSpacing.xs),
        Text(label, style: AppText.captionSm),
      ],
    );
  }
}

class _Metric extends StatelessWidget {
  const _Metric({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(value, style: AppText.headingMd),
        Text(label, style: AppText.captionSm),
      ],
    );
  }
}

/// Giai thich ngan ba chi so ky thuat
class _Glossary extends StatelessWidget {
  const _Glossary();

  @override
  Widget build(BuildContext context) {
    Widget item(String term, String text) => Padding(
          padding: const EdgeInsets.only(bottom: AppSpacing.sm),
          child: RichText(
            text: TextSpan(
              style: AppText.captionMd.copyWith(color: AppColors.body),
              children: [
                TextSpan(
                  text: '$term: ',
                  style: const TextStyle(fontWeight: FontWeight.w700),
                ),
                TextSpan(text: text),
              ],
            ),
          ),
        );

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text('Đọc các chỉ số', style: AppText.bodySmStrong),
        const SizedBox(height: AppSpacing.sm),
        item('AUC',
            'khả năng xếp người sẽ nhận lời lên trước người không nhận. 0,5 là '
                'đoán mò, 1,0 là hoàn hảo.'),
        item('ECE',
            'độ lệch trung bình giữa xác suất dự đoán và tỉ lệ thực tế theo '
                'từng khoảng. Càng gần 0 càng tốt.'),
        item('Brier',
            'sai số bình phương trung bình của xác suất. Càng nhỏ càng tốt.'),
      ],
    );
  }
}