import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../providers/account_provider.dart';

// =====================================================================
// DOI MAT KHAU
//
// Bat buoc nhap mat khau hien tai. Neu khong, ai cam duoc dien thoai
// dang mo san cung doi duoc mat khau cua chu may.
//
// Doi xong, may chu huy refresh token nen cac thiet bi khac phai dang
// nhap lai. Phien hien tai van giu duoc vi access token chua het han.
// =====================================================================

class ChangePasswordScreen extends ConsumerStatefulWidget {
  const ChangePasswordScreen({super.key});

  @override
  ConsumerState<ChangePasswordScreen> createState() =>
      _ChangePasswordScreenState();
}

class _ChangePasswordScreenState extends ConsumerState<ChangePasswordScreen> {
  final TextEditingController _current = TextEditingController();
  final TextEditingController _next = TextEditingController();
  final TextEditingController _confirm = TextEditingController();

  bool _hideCurrent = true;
  bool _hideNext = true;

  bool _busy = false;
  String? _error;
  bool _done = false;

  String? _currentError;
  String? _nextError;
  String? _confirmError;

  @override
  void dispose() {
    _current.dispose();
    _next.dispose();
    _confirm.dispose();
    super.dispose();
  }

  // -------------------------------------------------------------------
  Future<void> _submit() async {
    final String current = _current.text;
    final String next = _next.text;
    final String confirm = _confirm.text;

    setState(() {
      _currentError = current.isEmpty ? 'Nhập mật khẩu hiện tại' : null;
      _nextError = next.length < 8 ? 'Mật khẩu mới tối thiểu 8 ký tự' : null;
      _confirmError = confirm != next ? 'Hai mật khẩu không khớp' : null;
      _error = null;
    });

    if (_currentError != null || _nextError != null || _confirmError != null) {
      return;
    }

    if (next == current) {
      setState(() => _nextError = 'Mật khẩu mới phải khác mật khẩu cũ');
      return;
    }

    FocusScope.of(context).unfocus();
    setState(() => _busy = true);

    try {
      await ref.read(accountRepositoryProvider).changePassword(
            currentPassword: current,
            newPassword: next,
          );

      setState(() {
        _busy = false;
        _done = true;
      });
    } catch (e) {
      setState(() {
        _busy = false;
        _error = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  // -------------------------------------------------------------------
  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Đổi mật khẩu')),

      bottomNavigationBar: _done
          ? null
          : BottomActionBar(
              child: AppButton(
                label: 'Đổi mật khẩu',
                onPressed: _submit,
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
        children: _done ? _successView() : _formView(),
      ),
    );
  }

  // -------------------------------------------------------------------
  List<Widget> _successView() => [
        const NoticeBox(
          tone: NoticeTone.success,
          title: 'Đã đổi mật khẩu',
          message: 'Các thiết bị khác sẽ phải đăng nhập lại bằng mật khẩu mới.',
        ),
        const SizedBox(height: AppSpacing.xl),
        AppButton(
          label: 'Quay lại hồ sơ',
          onPressed: () => Navigator.of(context).pop(),
          expand: true,
        ),
      ];

  // -------------------------------------------------------------------
  List<Widget> _formView() => [
        AppTextField(
          controller: _current,
          label: 'Mật khẩu hiện tại',
          obscureText: _hideCurrent,
          errorText: _currentError,
          textInputAction: TextInputAction.next,
          suffix: _eye(
            hidden: _hideCurrent,
            onTap: () => setState(() => _hideCurrent = !_hideCurrent),
          ),
        ),

        const SizedBox(height: AppSpacing.xl),

        AppTextField(
          controller: _next,
          label: 'Mật khẩu mới',
          hint: 'Tối thiểu 8 ký tự',
          obscureText: _hideNext,
          errorText: _nextError,
          textInputAction: TextInputAction.next,
          suffix: _eye(
            hidden: _hideNext,
            onTap: () => setState(() => _hideNext = !_hideNext),
          ),
        ),

        const SizedBox(height: AppSpacing.lg),

        AppTextField(
          controller: _confirm,
          label: 'Nhập lại mật khẩu mới',
          obscureText: _hideNext,
          errorText: _confirmError,
          textInputAction: TextInputAction.done,
          onSubmitted: (_) => _submit(),
        ),

        if (_error != null) ...[
          const SizedBox(height: AppSpacing.lg),
          NoticeBox(tone: NoticeTone.error, message: _error!),
        ],

        const SizedBox(height: AppSpacing.xl),
        const NoticeBox(
          message: 'Sau khi đổi, các thiết bị khác đang đăng nhập sẽ bị đăng '
              'xuất. Thiết bị này vẫn giữ nguyên phiên hiện tại.',
        ),
      ];

  Widget _eye({required bool hidden, required VoidCallback onTap}) =>
      IconButton(
        icon: Icon(
          hidden ? Icons.visibility_outlined : Icons.visibility_off_outlined,
          size: 20,
          color: AppColors.mute,
        ),
        onPressed: onTap,
      );
}