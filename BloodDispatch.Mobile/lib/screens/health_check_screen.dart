import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/health_question.dart';
import '../providers/donor_provider.dart';

// =====================================================================
// TU KHAI SUC KHOE NHANH (hien sau khi nguoi hien bam "Dong y")
//
// Moi cau tra loi Co / Khong, phai tra loi het moi gui duoc.
// Tra ve danh sach ma cac cau "Co" (rong = dat). Bam quay lai = huy,
// tra ve null va loi goi van o trang thai cho.
//
// Cau hoi va thoi gian tam hoan lay tu may chu (Thong tu 26/2013/TT-BYT).
// Day chi la buoc loc so bo, kham sang loc tai benh vien van bat buoc.
// =====================================================================

class HealthCheckScreen extends ConsumerStatefulWidget {
  const HealthCheckScreen({super.key, required this.hospitalName});

  final String hospitalName;

  @override
  ConsumerState<HealthCheckScreen> createState() => _HealthCheckScreenState();
}

class _HealthCheckScreenState extends ConsumerState<HealthCheckScreen> {
  /// Ma cau hoi -> true (Co) / false (Khong). Chua tra loi thi khong co khoa.
  final Map<String, bool> _answers = {};

  void _submit(List<HealthQuestion> questions) {
    final List<String> yes = [
      for (final HealthQuestion q in questions)
        if (_answers[q.id] == true) q.id,
    ];
    Navigator.of(context).pop(yes);
  }

  @override
  Widget build(BuildContext context) {
    final AsyncValue<List<HealthQuestion>> questions =
        ref.watch(healthQuestionsProvider);

    final List<HealthQuestion> list = questions.maybeWhen(
      data: (List<HealthQuestion> l) => l,
      orElse: () => const <HealthQuestion>[],
    );
    final bool allAnswered =
        list.isNotEmpty && list.every((HealthQuestion q) => _answers.containsKey(q.id));
    final bool anyYes = _answers.values.any((bool v) => v);

    return Scaffold(
      appBar: AppBar(title: const Text('Khai báo sức khỏe nhanh')),
      bottomNavigationBar: list.isEmpty
          ? null
          : BottomActionBar(
              child: AppButton(
                label: !allAnswered
                    ? 'Trả lời hết ${list.length} câu để tiếp tục'
                    : anyYes
                        ? 'Gửi khai báo'
                        : 'Xác nhận đến hiến máu',
                onPressed: allAnswered ? () => _submit(list) : null,
                expand: true,
              ),
            ),
      body: questions.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (Object e, StackTrace _) => Center(
          child: StateView(
            icon: Icons.cloud_off_outlined,
            message: e.toString().replaceFirst('Exception: ', ''),
            actionLabel: 'Thử lại',
            onAction: () => ref.invalidate(healthQuestionsProvider),
          ),
        ),
        data: (List<HealthQuestion> qs) => ListView(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            AppSpacing.xl,
            AppSpacing.lg,
            AppSpacing.xxl,
          ),
          children: [
            Text(
              'Trước khi đến ${widget.hospitalName}, bạn trả lời nhanh '
              '${qs.length} câu dưới đây để tránh đi một chuyến mà không '
              'hiến được.',
              style: AppText.bodyMd,
            ),
            const SizedBox(height: AppSpacing.xl),
            for (int i = 0; i < qs.length; i++)
              Padding(
                padding: const EdgeInsets.only(bottom: AppSpacing.md),
                child: _QuestionCard(
                  index: i + 1,
                  question: qs[i],
                  answer: _answers[qs[i].id],
                  onAnswer: (bool v) => setState(() => _answers[qs[i].id] = v),
                ),
              ),
            if (anyYes)
              Container(
                padding: const EdgeInsets.all(AppSpacing.md),
                margin: const EdgeInsets.only(bottom: AppSpacing.md),
                decoration: const BoxDecoration(
                  color: AppColors.secondaryBg,
                  borderRadius: AppRadius.rMd,
                ),
                child: Text(
                  'Theo khai báo, lần này bạn chưa nên đi hiến. Hệ thống sẽ '
                  'chuyển lời gọi cho người khác và tạm không gọi bạn trong '
                  'thời gian cần hoãn. Cảm ơn bạn đã khai báo trung thực.',
                  style: AppText.bodySm,
                ),
              ),
            Text(
              'Đây chỉ là bước kiểm tra sơ bộ theo Thông tư 26/2013/TT-BYT. '
              'Tại bệnh viện bạn vẫn sẽ được khám sàng lọc trước khi hiến.',
              style: AppText.captionSm,
            ),
          ],
        ),
      ),
    );
  }
}

class _QuestionCard extends StatelessWidget {
  const _QuestionCard({
    required this.index,
    required this.question,
    required this.answer,
    required this.onAnswer,
  });

  final int index;
  final HealthQuestion question;
  final bool? answer;
  final ValueChanged<bool> onAnswer;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
        border: Border.all(
          color: answer == true ? AppColors.primary : Colors.transparent,
          width: 1.5,
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text('Câu $index', style: AppText.captionMd),
          const SizedBox(height: AppSpacing.xs),
          Text(question.text, style: AppText.bodyMd),
          const SizedBox(height: 2),
          Text(question.legalReference, style: AppText.captionSm),
          const SizedBox(height: AppSpacing.md),
          Row(
            children: [
              Expanded(
                child: _Choice(
                  label: 'Không',
                  selected: answer == false,
                  onTap: () => onAnswer(false),
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: _Choice(
                  label: 'Có',
                  selected: answer == true,
                  danger: true,
                  onTap: () => onAnswer(true),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _Choice extends StatelessWidget {
  const _Choice({
    required this.label,
    required this.selected,
    required this.onTap,
    this.danger = false,
  });

  final String label;
  final bool selected;
  final bool danger;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final Color active = danger ? AppColors.primary : AppColors.ink;

    return Material(
      color: selected ? active : AppColors.canvas,
      borderRadius: BorderRadius.circular(12),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: AppSpacing.md),
          child: Center(
            child: Text(
              label,
              style: AppText.bodySmStrong.copyWith(
                color: selected ? Colors.white : AppColors.ink,
              ),
            ),
          ),
        ),
      ),
    );
  }
}