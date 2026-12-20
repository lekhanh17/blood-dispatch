import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../models/pre_screening.dart';
import '../providers/donor_provider.dart';

// =====================================================================
// PHIEU KHAI TRUOC TREN DUONG DEN (muc 6.9)
//
// Nguoi hien da nhan loi khai truoc vai muc ngan. Nhan vien quet ma QR la
// thay ngay, khong phai hoi lai tung cau -> rut ngan thoi gian kham.
//
//   - Bo cau hoi lay tu may chu; ung dung khong biet cau nao "can luu y".
//   - O dong y KHONG tich san: du lieu suc khoe chi gui khi nguoi hien tu
//     dong y ro rang.
//   - Cau nhieu lua chon bat buoc chon it nhat mot, ke ca "Khong co bieu
//     hien nao" - de phan biet "khong co" voi "bo qua".
//   - Mo lai lan sau thi dien san cau tra loi cu de sua.
//
// Tra ve PreScreeningResult khi gui thanh cong, null khi thoat ra.
// =====================================================================

/// Logic chon / bo chon, tach rieng de kiem thu khong can giao dien.
class PreScreeningAnswers {
  PreScreeningAnswers([Map<String, List<String>>? initial])
      : _picked = {
          for (final MapEntry<String, List<String>> e
              in (initial ?? const <String, List<String>>{}).entries)
            e.key: e.value.toSet(),
        };

  final Map<String, Set<String>> _picked;

  Set<String> of(String questionId) => _picked[questionId] ?? const <String>{};

  bool isPicked(String questionId, String code) =>
      of(questionId).contains(code);

  /// Bam vao mot lua chon.
  ///   - Chon mot: thay lua chon cu.
  ///   - Chon nhieu: bat / tat; chon "khong co" thi bo het cai khac, chon
  ///     cai khac thi bo "khong co".
  void tap(PreScreeningQuestion q, PreScreeningOption o) {
    final Set<String> current = {...of(q.id)};

    if (q.kind == PreScreeningKind.single) {
      _picked[q.id] = {o.code};
      return;
    }

    if (current.contains(o.code)) {
      current.remove(o.code);
    } else if (o.exclusive) {
      current
        ..clear()
        ..add(o.code);
    } else {
      final Set<String> exclusiveCodes = {
        for (final PreScreeningOption x in q.options)
          if (x.exclusive) x.code,
      };
      current
        ..removeAll(exclusiveCodes)
        ..add(o.code);
    }
    _picked[q.id] = current;
  }

  /// Moi cau da co it nhat mot lua chon HOP LE trong bo cau hoi hien tai
  /// (cau tra loi cu khong con trong bo cau hoi thi khong tinh).
  bool isComplete(List<PreScreeningQuestion> questions) =>
      questions.isNotEmpty &&
      questions.every((PreScreeningQuestion q) => q.options
          .any((PreScreeningOption o) => of(q.id).contains(o.code)));

  /// Chi gui ma co trong bo cau hoi hien tai, theo thu tu cua may chu.
  Map<String, List<String>> toJson(List<PreScreeningQuestion> questions) => {
        for (final PreScreeningQuestion q in questions)
          q.id: [
            for (final PreScreeningOption o in q.options)
              if (of(q.id).contains(o.code)) o.code,
          ],
      };
}

class PreScreeningScreen extends ConsumerStatefulWidget {
  const PreScreeningScreen({super.key, required this.call});

  final PendingCall call;

  @override
  ConsumerState<PreScreeningScreen> createState() => _PreScreeningScreenState();
}

class _PreScreeningScreenState extends ConsumerState<PreScreeningScreen> {
  PreScreeningAnswers _answers = PreScreeningAnswers();

  /// Luon bat dau la false, ke ca khi sua phieu cu: moi lan gui la mot lan
  /// dong y moi voi noi dung moi.
  bool _consent = false;

  bool _loadingPrevious = true;
  bool _submitting = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _loadPrevious();
  }

  /// Dien san phieu cu neu da khai. Loi khi tai thi bo qua - nguoi hien
  /// van khai moi duoc, khong chan ho lai.
  Future<void> _loadPrevious() async {
    if (!widget.call.hasPreScreening) {
      setState(() => _loadingPrevious = false);
      return;
    }
    try {
      final MyPreScreening? mine = await ref
          .read(donorRepositoryProvider)
          .fetchMyPreScreening(widget.call.id);
      if (!mounted) return;
      setState(() {
        if (mine != null) _answers = PreScreeningAnswers(mine.answers);
        _loadingPrevious = false;
      });
    } catch (_) {
      if (mounted) setState(() => _loadingPrevious = false);
    }
  }

  Future<void> _submit(PreScreeningFormDef form) async {
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      final PreScreeningResult result =
          await ref.read(donorRepositoryProvider).submitPreScreening(
                widget.call.id,
                _answers.toJson(form.questions),
                consent: _consent,
              );
      if (!mounted) return;
      Navigator.of(context).pop(result);
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _error = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final AsyncValue<PreScreeningFormDef> formAsync =
        ref.watch(preScreeningFormProvider);

    final PreScreeningFormDef? form = formAsync.maybeWhen(
      data: (PreScreeningFormDef f) => f,
      orElse: () => null,
    );
    final bool complete = form != null && _answers.isComplete(form.questions);
    final bool canSubmit = complete && _consent && !_submitting;

    return Scaffold(
      appBar: AppBar(title: const Text('Khai trước phiếu sức khỏe')),
      bottomNavigationBar: form == null || _loadingPrevious
          ? null
          : BottomActionBar(
              child: AppButton(
                label: !complete
                    ? 'Trả lời hết các câu để gửi'
                    : !_consent
                        ? 'Tích ô xác nhận để gửi'
                        : widget.call.hasPreScreening
                            ? 'Gửi lại phiếu'
                            : 'Gửi phiếu',
                loading: _submitting,
                expand: true,
                onPressed: canSubmit ? () => _submit(form) : null,
              ),
            ),
      body: formAsync.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (Object e, StackTrace _) => Center(
          child: StateView(
            icon: Icons.cloud_off_outlined,
            message: e.toString().replaceFirst('Exception: ', ''),
            actionLabel: 'Thử lại',
            onAction: () => ref.invalidate(preScreeningFormProvider),
          ),
        ),
        data: (PreScreeningFormDef f) => _loadingPrevious
            ? const Center(child: CircularProgressIndicator())
            : _buildForm(f),
      ),
    );
  }

  Widget _buildForm(PreScreeningFormDef f) {
    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.lg,
        AppSpacing.xl,
        AppSpacing.lg,
        AppSpacing.xxl,
      ),
      children: [
        // An toan giao thong dat len dau: phieu nay dien tren duong di.
        const NoticeBox(
          title: 'Chỉ điền khi bạn không lái xe',
          message: 'Dừng xe hẳn, hoặc điền trước khi xuất phát. '
              'Mất khoảng 1 phút.',
        ),
        const SizedBox(height: AppSpacing.lg),
        Text(
          'Nhân viên ${widget.call.hospitalName} sẽ xem phiếu này khi quét '
          'thẻ của bạn, đỡ phải hỏi lại từng câu lúc đến nơi.',
          style: AppText.bodyMd,
        ),
        const SizedBox(height: AppSpacing.xl),

        for (int i = 0; i < f.questions.length; i++)
          Padding(
            padding: const EdgeInsets.only(bottom: AppSpacing.lg),
            child: _QuestionBlock(
              index: i + 1,
              question: f.questions[i],
              answers: _answers,
              onTap: (PreScreeningOption o) =>
                  setState(() => _answers.tap(f.questions[i], o)),
            ),
          ),

        if (f.officialCommitments.isNotEmpty) ...[
          Text('Khi đến nơi, bạn sẽ ký cam đoan', style: AppText.bodyStrong),
          const SizedBox(height: AppSpacing.xs),
          for (final String c in f.officialCommitments)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.xxs),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Padding(
                    padding: EdgeInsets.only(top: 3),
                    child: Icon(Icons.check, size: 16, color: AppColors.mute),
                  ),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(child: Text(c, style: AppText.bodySm)),
                ],
              ),
            ),
          const SizedBox(height: AppSpacing.lg),
        ],

        _ConsentTile(
          text: f.consentText,
          value: _consent,
          onChanged: (bool v) => setState(() => _consent = v),
        ),

        if (_error != null) ...[
          const SizedBox(height: AppSpacing.md),
          NoticeBox(tone: NoticeTone.error, message: _error!),
        ],

        const SizedBox(height: AppSpacing.lg),
        Text(f.source, style: AppText.captionSm),
      ],
    );
  }
}

// ---------------------------------------------------------------------
class _QuestionBlock extends StatelessWidget {
  const _QuestionBlock({
    required this.index,
    required this.question,
    required this.answers,
    required this.onTap,
  });

  final int index;
  final PreScreeningQuestion question;
  final PreScreeningAnswers answers;
  final ValueChanged<PreScreeningOption> onTap;

  @override
  Widget build(BuildContext context) {
    final bool multiple = question.kind == PreScreeningKind.multiple;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text('Câu $index', style: AppText.captionMd),
        const SizedBox(height: AppSpacing.xxs),
        Text(question.text, style: AppText.bodyStrong),
        if (multiple) ...[
          const SizedBox(height: 2),
          Text('Chọn tất cả ý đúng với bạn', style: AppText.captionSm),
        ],
        const SizedBox(height: AppSpacing.sm),
        for (final PreScreeningOption o in question.options)
          _OptionTile(
            text: o.text,
            multiple: multiple,
            selected: answers.isPicked(question.id, o.code),
            onTap: () => onTap(o),
          ),
      ],
    );
  }
}

/// Mot lua chon: nut tron (chon mot) hoac o vuong (chon nhieu).
/// Duong vien dam khi duoc chon de khong chi dua vao mau.
class _OptionTile extends StatelessWidget {
  const _OptionTile({
    required this.text,
    required this.multiple,
    required this.selected,
    required this.onTap,
  });

  final String text;
  final bool multiple;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final IconData icon = multiple
        ? (selected ? Icons.check_box : Icons.check_box_outline_blank)
        : (selected ? Icons.radio_button_checked : Icons.radio_button_unchecked);

    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.xs),
      child: Semantics(
        selected: selected,
        checked: multiple ? selected : null,
        inMutuallyExclusiveGroup: !multiple,
        button: true,
        child: Material(
          color: selected ? AppColors.surfaceCard : AppColors.canvas,
          shape: RoundedRectangleBorder(
            borderRadius: AppRadius.rMd,
            side: BorderSide(
              color: selected ? AppColors.ink : AppColors.hairline,
              width: selected ? 1.5 : 1,
            ),
          ),
          child: InkWell(
            borderRadius: AppRadius.rMd,
            onTap: onTap,
            child: ConstrainedBox(
              // Vung cham toi thieu 48 theo khuyen nghi Material / WCAG.
              constraints: const BoxConstraints(minHeight: 48),
              child: Padding(
                padding: const EdgeInsets.symmetric(
                  horizontal: AppSpacing.lg,
                  vertical: AppSpacing.md,
                ),
                child: Row(
                  children: [
                    ExcludeSemantics(
                      child: Icon(
                        icon,
                        size: 20,
                        color: selected ? AppColors.ink : AppColors.mute,
                      ),
                    ),
                    const SizedBox(width: AppSpacing.md),
                    Expanded(child: Text(text, style: AppText.bodyMd)),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// O dong y - khong tich san.
class _ConsentTile extends StatelessWidget {
  const _ConsentTile({
    required this.text,
    required this.value,
    required this.onChanged,
  });

  final String text;
  final bool value;
  final ValueChanged<bool> onChanged;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      checked: value,
      button: true,
      child: Material(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
        child: InkWell(
          borderRadius: AppRadius.rMd,
          onTap: () => onChanged(!value),
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                ExcludeSemantics(
                  child: Icon(
                    value ? Icons.check_box : Icons.check_box_outline_blank,
                    size: 22,
                    color: value ? AppColors.ink : AppColors.mute,
                  ),
                ),
                const SizedBox(width: AppSpacing.md),
                Expanded(child: Text(text, style: AppText.bodySm)),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
