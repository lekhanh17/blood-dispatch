import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/blood_component.dart';
import '../providers/auth_provider.dart';
import '../providers/request_provider.dart';

// =====================================================================
// TAO YEU CAU MAU KHAN CAP
//
// Khong co o chon benh vien: dieu phoi vien chi tao duoc yeu cau cho
// benh vien minh truc thuoc. Backend cung chan lan nua - kiem o ung dung
// chi de tranh nham lan, con chan that su phai o may chu.
//
// Lua chon dung filter-chip (dao nguoc den/trang khi chon). Muc uu tien
// dung the kem cung co che dao nguoc. Nut tao neo o day man hinh.
// =====================================================================

class CreateRequestScreen extends ConsumerStatefulWidget {
  const CreateRequestScreen({super.key});

  @override
  ConsumerState<CreateRequestScreen> createState() =>
      _CreateRequestScreenState();
}

class _CreateRequestScreenState extends ConsumerState<CreateRequestScreen> {
  String _bloodGroup = 'O';
  String _rhFactor = 'Positive';
  String _component = BloodComponents.wholeBlood;
  int _units = 2;
  int _hoursToDeadline = 4;
  String _priority = 'Urgent';

  bool _busy = false;
  String? _error;

  Future<void> _submit() async {
    final user = ref.read(authProvider).user;

    if (user?.hospitalId == null) {
      setState(() => _error =
          'Tài khoản chưa được gán bệnh viện. Hãy đăng xuất rồi đăng nhập lại, '
              'hoặc liên hệ quản trị viên.');
      return;
    }

    setState(() {
      _busy = true;
      _error = null;
    });

    try {
      await ref.read(requestRepositoryProvider).create(
            hospitalId: user!.hospitalId!,
            bloodGroup: _bloodGroup,
            rhFactor: _rhFactor,
            component: _component,
            unitsNeeded: _units,
            deadline: DateTime.now().add(Duration(hours: _hoursToDeadline)),
            priority: _priority,
          );

      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      setState(() {
        _busy = false;
        _error = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final String? hospitalName = ref.watch(authProvider).user?.hospitalName;

    return Scaffold(
      appBar: AppBar(title: const Text('Tạo yêu cầu máu')),

      bottomNavigationBar: BottomActionBar(
        child: AppButton(
          label: 'Tạo yêu cầu',
          icon: Icons.send_rounded,
          onPressed: _submit,
          loading: _busy,
          expand: true,
        ),
      ),

      body: ListView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.lg,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        children: [
          if (hospitalName != null) ...[
            Container(
              padding: const EdgeInsets.all(AppSpacing.lg),
              decoration: const BoxDecoration(
                color: AppColors.surfaceCard,
                borderRadius: AppRadius.rMd,
              ),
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
                        Text(hospitalName, style: AppText.bodyStrong),
                        Text('Bệnh viện trực thuộc', style: AppText.captionSm),
                      ],
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: AppSpacing.xxl),
          ],

          // ---- Nhom mau ----
          _Section(
            label: 'Nhóm máu cần',
            child: Wrap(
              spacing: AppSpacing.sm,
              runSpacing: AppSpacing.sm,
              children: ['A', 'B', 'AB', 'O'].map<Widget>((String g) {
                return AppChip(
                  label: g,
                  selected: _bloodGroup == g,
                  onTap: () => setState(() => _bloodGroup = g),
                );
              }).toList(),
            ),
          ),
          const SizedBox(height: AppSpacing.lg),

          Wrap(
            spacing: AppSpacing.sm,
            runSpacing: AppSpacing.sm,
            children: [
              AppChip(
                label: 'Rh dương (+)',
                selected: _rhFactor == 'Positive',
                onTap: () => setState(() => _rhFactor = 'Positive'),
              ),
              AppChip(
                label: 'Rh âm (−)',
                selected: _rhFactor == 'Negative',
                onTap: () => setState(() => _rhFactor = 'Negative'),
              ),
            ],
          ),

          if (_rhFactor == 'Negative') ...[
            const SizedBox(height: AppSpacing.md),
            const NoticeBox(
              message: 'Nhóm Rh âm chỉ chiếm khoảng 0,1% dân số. Hệ thống có '
                  'thể báo không khả thi và đề nghị điều phối liên viện.',
            ),
          ],

          const SizedBox(height: AppSpacing.xxl),

          // ---- Che pham (muc 6.4) ----
          _Section(
            label: 'Chế phẩm cần',
            child: Wrap(
              spacing: AppSpacing.sm,
              runSpacing: AppSpacing.sm,
              children: [
                for (final String code in BloodComponents.all)
                  AppChip(
                    label: BloodComponents.shortLabel(code),
                    selected: _component == code,
                    onTap: () => setState(() => _component = code),
                  ),
              ],
            ),
          ),
          if (BloodComponents.isApheresis(_component)) ...[
            const SizedBox(height: AppSpacing.md),
            NoticeBox(
              message: _component == BloodComponents.plasma
                  ? 'Huyết tương: người cho nhóm AB dùng được cho mọi nhóm, '
                      'nhóm O chỉ cho nhóm O. Người hiến sẽ hiến bằng gạn tách.'
                  : 'Tiểu cầu: người hiến hiến bằng gạn tách (lâu hơn hiến máu '
                      'thường). Hệ thống chọn người có nhóm phù hợp với huyết '
                      'tương của bệnh nhân.',
            ),
          ],

          const SizedBox(height: AppSpacing.xxl),

          // ---- So don vi ----
          _Section(
            label: 'Số đơn vị cần',
            trailing: Pill(
              text: '$_units đơn vị',
              background: AppColors.surfaceCard,
            ),
            child: Slider(
              value: _units.toDouble(),
              min: 1,
              max: 20,
              divisions: 19,
              label: '$_units',
              onChanged: (double v) => setState(() => _units = v.round()),
            ),
          ),
          const SizedBox(height: AppSpacing.lg),

          // ---- Han chot ----
          _Section(
            label: 'Hạn chót',
            trailing: Pill(
              text: 'Sau $_hoursToDeadline giờ',
              background: AppColors.surfaceCard,
            ),
            child: Slider(
              value: _hoursToDeadline.toDouble(),
              min: 1,
              max: 12,
              divisions: 11,
              label: '$_hoursToDeadline giờ',
              onChanged: (double v) =>
                  setState(() => _hoursToDeadline = v.round()),
            ),
          ),
          const SizedBox(height: AppSpacing.xxl),

          // ---- Muc uu tien ----
          _Section(
            label: 'Mức độ ưu tiên',
            child: Column(
              children: ['Critical', 'Urgent', 'Normal'].map<Widget>((String p) {
                return Padding(
                  padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                  child: _PriorityTile(
                    priority: p,
                    selected: _priority == p,
                    onTap: () => setState(() => _priority = p),
                  ),
                );
              }).toList(),
            ),
          ),

          if (_error != null) ...[
            const SizedBox(height: AppSpacing.lg),
            NoticeBox(tone: NoticeTone.error, message: _error!),
          ],
        ],
      ),
    );
  }
}

// =====================================================================
class _Section extends StatelessWidget {
  const _Section({required this.label, required this.child, this.trailing});

  final String label;
  final Widget child;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(child: Text(label, style: AppText.bodyStrong)),
            if (trailing != null) trailing!,
          ],
        ),
        const SizedBox(height: AppSpacing.md),
        child,
      ],
    );
  }
}

// =====================================================================
/// The muc uu tien. Chon thi dao nguoc thanh nen den chu trang - cung
/// co che voi filter-chip-active, khong dung nut radio.
class _PriorityTile extends StatelessWidget {
  const _PriorityTile({
    required this.priority,
    required this.selected,
    required this.onTap,
  });

  final String priority;
  final bool selected;
  final VoidCallback onTap;

  /// Muc uu tien anh huong truc tiep den tham so cua bo giai:
  /// he so an toan Alpha va tran so loi goi moi dot.
  static String _hint(String p) => switch (p) {
        'Critical' => 'Tối đa 50 lời gọi mỗi đợt',
        'Urgent' => 'Tối đa 40 lời gọi mỗi đợt',
        _ => 'Tối đa 30 lời gọi mỗi đợt',
      };

  @override
  Widget build(BuildContext context) {
    final Color titleColor = selected
        ? AppColors.onDark
        : (priority == 'Critical' ? AppColors.error : AppColors.ink);

    return Pressable(
      onTap: onTap,
      color: selected ? AppColors.ink : AppColors.surfaceCard,
      pressedColor: selected ? AppColors.charcoal : AppColors.secondaryBg,
      padding: const EdgeInsets.all(AppSpacing.lg),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  PriorityStyle.label(priority),
                  style: AppText.bodyStrong.copyWith(color: titleColor),
                ),
                const SizedBox(height: 2),
                Text(
                  _hint(priority),
                  style: AppText.captionMd.copyWith(
                    color: selected ? AppColors.onDarkMute : AppColors.mute,
                  ),
                ),
              ],
            ),
          ),
          if (selected)
            const Icon(Icons.check_circle, color: AppColors.onDark, size: 22),
        ],
      ),
    );
  }
}