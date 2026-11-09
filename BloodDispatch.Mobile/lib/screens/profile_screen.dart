import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';
import 'package:intl/intl.dart';

import '../core/app_config.dart';
import '../core/design_tokens.dart';
import '../core/push_service.dart';
import '../core/widgets.dart';
import '../models/account.dart';
import '../providers/account_provider.dart';
import '../providers/auth_provider.dart';
import 'change_password_screen.dart';
import 'donor_home_screen.dart';

// =====================================================================
// HO SO TAI KHOAN
// Anh dai dien, thong tin ca nhan, doi mat khau, dang xuat.
// =====================================================================

class ProfileScreen extends ConsumerStatefulWidget {
  const ProfileScreen({super.key});

  @override
  ConsumerState<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends ConsumerState<ProfileScreen> {
  bool _uploading = false;
  String? _error;

  // -------------------------------------------------------------------
  Future<void> _pickAvatar() async {
    final picker = ImagePicker();

    final XFile? picked = await picker.pickImage(
      source: ImageSource.gallery,
      // Thu nho ngay tren dien thoai truoc khi gui. Anh goc tu may anh
      // co the nang 5 MB, vuot gioi han 2 MB cua may chu.
      maxWidth: 800,
      maxHeight: 800,
      imageQuality: 85,
    );

    if (picked == null) return;

    setState(() {
      _uploading = true;
      _error = null;
    });

    try {
      await ref.read(accountRepositoryProvider).uploadAvatar(picked.path);
      ref.invalidate(accountProvider);
    } catch (e) {
      setState(() => _error = e.toString().replaceFirst('Exception: ', ''));
    } finally {
      if (mounted) setState(() => _uploading = false);
    }
  }

  // -------------------------------------------------------------------
  Future<void> _removeAvatar() async {
    setState(() {
      _uploading = true;
      _error = null;
    });

    try {
      await ref.read(accountRepositoryProvider).deleteAvatar();
      ref.invalidate(accountProvider);
    } catch (e) {
      setState(() => _error = e.toString().replaceFirst('Exception: ', ''));
    } finally {
      if (mounted) setState(() => _uploading = false);
    }
  }

  // -------------------------------------------------------------------
  @override
  Widget build(BuildContext context) {
    final AsyncValue<Account> account = ref.watch(accountProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Hồ sơ')),
      body: account.when(
        loading: () => const Center(child: CircularProgressIndicator()),
        error: (Object e, StackTrace _) => Center(
          child: StateView(
            icon: Icons.person_off_outlined,
            message: e.toString().replaceFirst('Exception: ', ''),
            actionLabel: 'Thử lại',
            onAction: () => ref.invalidate(accountProvider),
          ),
        ),
        data: (Account a) => ListView(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            AppSpacing.xl,
            AppSpacing.lg,
            AppSpacing.xxl,
          ),
          children: [
            _AvatarBlock(
              account: a,
              uploading: _uploading,
              onPick: _pickAvatar,
              onRemove: a.avatarUrl == null ? null : _removeAvatar,
            ),

            if (_error != null) ...[
              const SizedBox(height: AppSpacing.lg),
              NoticeBox(tone: NoticeTone.error, message: _error!),
            ],

            const SizedBox(height: AppSpacing.xxl),

            _InfoCard(account: a),

            const SizedBox(height: AppSpacing.xxl),

            _ActionTile(
              icon: Icons.edit_outlined,
              title: 'Sửa thông tin',
              subtitle: 'Họ tên, số điện thoại',
              onTap: () => _openEditSheet(a),
            ),
            const SizedBox(height: AppSpacing.sm),
            _ActionTile(
              icon: Icons.lock_outline,
              title: 'Đổi mật khẩu',
              subtitle: 'Các thiết bị khác sẽ phải đăng nhập lại',
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  builder: (_) => const ChangePasswordScreen(),
                ),
              ),
            ),

            // Dieu phoi vien dong thoi la nguoi hien: cho mo giao dien
            // nguoi hien de xem va tra loi loi goi cua chinh minh.
            if (a.isDispatcher && a.hasDonorProfile) ...[
              const SizedBox(height: AppSpacing.sm),
              _ActionTile(
                icon: Icons.bloodtype_outlined,
                title: 'Xem với vai trò người hiến',
                subtitle: 'Lời gọi, lịch sử hiến máu của bạn',
                onTap: () => Navigator.of(context).push(
                  MaterialPageRoute<void>(
                    builder: (_) => const DonorHomeScreen(),
                  ),
                ),
              ),
            ],
            const SizedBox(height: AppSpacing.sm),
            _ActionTile(
              icon: Icons.logout,
              title: 'Đăng xuất',
              destructive: true,
              onTap: () async {
                // Huy dang ky thong bao TRUOC khi dang xuat (luc token con
                // hieu luc), de may nay khong nhan loi goi cua tai khoan cu.
                await PushService.instance.unregisterDevice();
                if (!context.mounted) return;

                // Dong het cac man hinh da mo bang push truoc khi dang
                // xuat, neu khong man hinh nay van nam de len trang dang nhap.
                Navigator.of(context).popUntil((Route<dynamic> r) => r.isFirst);
                ref.read(authProvider.notifier).logout();
              },
            ),
          ],
        ),
      ),
    );
  }

  // -------------------------------------------------------------------
  Future<void> _openEditSheet(Account a) async {
    final nameController = TextEditingController(text: a.fullName);
    final phoneController = TextEditingController(text: a.phoneNumber ?? '');

    final bool? saved = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (ctx) => _EditSheet(
        nameController: nameController,
        phoneController: phoneController,
        onSave: () async {
          await ref.read(accountRepositoryProvider).update(
                fullName: nameController.text.trim(),
                phoneNumber: phoneController.text.trim(),
              );
        },
      ),
    );

    nameController.dispose();
    phoneController.dispose();

    if (saved == true) ref.invalidate(accountProvider);
  }
}

// =====================================================================
class _AvatarBlock extends StatelessWidget {
  const _AvatarBlock({
    required this.account,
    required this.uploading,
    required this.onPick,
    required this.onRemove,
  });

  final Account account;
  final bool uploading;
  final VoidCallback onPick;
  final VoidCallback? onRemove;

  @override
  Widget build(BuildContext context) {
    return Column(
      children: [
        Stack(
          children: [
            AccountAvatar(account: account, size: 104),
            if (uploading)
              Positioned.fill(
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    color: AppColors.canvas.withValues(alpha: 0.7),
                    shape: BoxShape.circle,
                  ),
                  child: const Center(
                    child: SizedBox(
                      height: 24,
                      width: 24,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    ),
                  ),
                ),
              ),
          ],
        ),

        const SizedBox(height: AppSpacing.lg),
        Text(account.fullName, style: AppText.headingLg),
        const SizedBox(height: 2),
        Text(account.roleText, style: AppText.captionMd),

        const SizedBox(height: AppSpacing.lg),
        Wrap(
          spacing: AppSpacing.sm,
          alignment: WrapAlignment.center,
          children: [
            AppButton(
              label: account.avatarUrl == null ? 'Chọn ảnh' : 'Đổi ảnh',
              icon: Icons.photo_library_outlined,
              variant: AppButtonVariant.secondary,
              onPressed: uploading ? null : onPick,
            ),
            if (onRemove != null)
              AppButton(
                label: 'Xoá ảnh',
                variant: AppButtonVariant.secondary,
                onPressed: uploading ? null : onRemove,
              ),
          ],
        ),
      ],
    );
  }
}

// =====================================================================
/// Anh dai dien. Chua dat anh thi hien chu cai dau cua ho ten.
class AccountAvatar extends StatelessWidget {
  const AccountAvatar({super.key, required this.account, this.size = 40});

  final Account account;
  final double size;

  @override
  Widget build(BuildContext context) {
    final String? url = AppConfig.absoluteUrl(account.avatarUrl);

    return Container(
      width: size,
      height: size,
      clipBehavior: Clip.antiAlias,
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        shape: BoxShape.circle,
      ),
      child: url == null
          ? _Initial(letter: account.initial, size: size)
          : Image.network(
              url,
              fit: BoxFit.cover,
              // Mat mang hoac anh hong thi quay ve chu cai dau,
              // khong de o anh vo thanh bieu tuong loi.
              errorBuilder: (_, __, ___) =>
                  _Initial(letter: account.initial, size: size),
            ),
    );
  }
}

class _Initial extends StatelessWidget {
  const _Initial({required this.letter, required this.size});

  final String letter;
  final double size;

  @override
  Widget build(BuildContext context) => Center(
        child: Text(
          letter,
          style: AppText.headingLg.copyWith(
            fontSize: size * 0.38,
            color: AppColors.mute,
          ),
        ),
      );
}

// =====================================================================
class _InfoCard extends StatelessWidget {
  const _InfoCard({required this.account});

  final Account account;

  @override
  Widget build(BuildContext context) {
    final DateFormat df = DateFormat('dd/MM/yyyy');

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Column(
        children: [
          _Row(icon: Icons.mail_outline, label: 'Email', value: account.email),
          const Divider(height: AppSpacing.xl),
          _Row(
            icon: Icons.phone_outlined,
            label: 'Số điện thoại',
            value: account.phoneNumber?.isNotEmpty == true
                ? account.phoneNumber!
                : 'Chưa cập nhật',
          ),
          if (account.hospitalName != null) ...[
            const Divider(height: AppSpacing.xl),
            _Row(
              icon: Icons.local_hospital_outlined,
              label: 'Bệnh viện trực thuộc',
              value: account.hospitalName!,
            ),
          ],
          const Divider(height: AppSpacing.xl),
          _Row(
            icon: Icons.event_outlined,
            label: 'Ngày tạo tài khoản',
            value: df.format(account.createdAt.toLocal()),
          ),
        ],
      ),
    );
  }
}

class _Row extends StatelessWidget {
  const _Row({required this.icon, required this.label, required this.value});

  final IconData icon;
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => Row(
        children: [
          Icon(icon, size: 20, color: AppColors.mute),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(label, style: AppText.captionSm),
                const SizedBox(height: 1),
                Text(value, style: AppText.bodyStrong),
              ],
            ),
          ),
        ],
      );
}

// =====================================================================
class _ActionTile extends StatelessWidget {
  const _ActionTile({
    required this.icon,
    required this.title,
    required this.onTap,
    this.subtitle,
    this.destructive = false,
  });

  final IconData icon;
  final String title;
  final String? subtitle;
  final VoidCallback onTap;
  final bool destructive;

  @override
  Widget build(BuildContext context) {
    final Color color = destructive ? AppColors.error : AppColors.ink;

    return Pressable(
      onTap: onTap,
      padding: const EdgeInsets.all(AppSpacing.lg),
      child: Row(
        children: [
          Icon(icon, size: 20, color: color),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(title, style: AppText.bodyStrong.copyWith(color: color)),
                if (subtitle != null) ...[
                  const SizedBox(height: 1),
                  Text(subtitle!, style: AppText.captionSm),
                ],
              ],
            ),
          ),
          const Icon(Icons.chevron_right, size: 20, color: AppColors.ash),
        ],
      ),
    );
  }
}

// =====================================================================
class _EditSheet extends StatefulWidget {
  const _EditSheet({
    required this.nameController,
    required this.phoneController,
    required this.onSave,
  });

  final TextEditingController nameController;
  final TextEditingController phoneController;
  final Future<void> Function() onSave;

  @override
  State<_EditSheet> createState() => _EditSheetState();
}

class _EditSheetState extends State<_EditSheet> {
  bool _busy = false;
  String? _error;

  Future<void> _save() async {
    if (widget.nameController.text.trim().length < 2) {
      setState(() => _error = 'Họ tên phải từ 2 ký tự');
      return;
    }

    setState(() {
      _busy = true;
      _error = null;
    });

    try {
      await widget.onSave();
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
    return Padding(
      padding: EdgeInsets.only(
        bottom: MediaQuery.viewInsetsOf(context).bottom,
      ),
      child: Container(
        padding: const EdgeInsets.all(AppSpacing.xl),
        decoration: const BoxDecoration(
          color: AppColors.canvas,
          borderRadius: BorderRadius.vertical(
            top: Radius.circular(AppRadius.lg),
          ),
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Sửa thông tin', style: AppText.headingLg),
            const SizedBox(height: AppSpacing.xl),

            AppTextField(
              controller: widget.nameController,
              label: 'Họ và tên',
              textInputAction: TextInputAction.next,
            ),
            const SizedBox(height: AppSpacing.lg),

            AppTextField(
              controller: widget.phoneController,
              label: 'Số điện thoại',
              hint: '09xxxxxxxx',
              keyboardType: TextInputType.phone,
              textInputAction: TextInputAction.done,
              onSubmitted: (_) => _save(),
            ),

            if (_error != null) ...[
              const SizedBox(height: AppSpacing.lg),
              NoticeBox(tone: NoticeTone.error, message: _error!),
            ],

            const SizedBox(height: AppSpacing.xl),
            AppButton(
              label: 'Lưu',
              onPressed: _save,
              loading: _busy,
              expand: true,
            ),
            const SizedBox(height: AppSpacing.sm),
          ],
        ),
      ),
    );
  }
}