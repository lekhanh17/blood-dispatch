import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../providers/password_reset_provider.dart';

// =====================================================================
// QUEN MAT KHAU - hai buoc
//   Buoc 1  Nhap email -> may chu gui ma 6 so vao email
//   Buoc 2  Nhap ma + mat khau moi
//
// Xong tra ve email qua Navigator.pop de man dang nhap dien san.
// Nut "Gui lai ma" khoa 60 giay, khop gioi han phia may chu.
// =====================================================================

class ForgotPasswordScreen extends ConsumerStatefulWidget {
  const ForgotPasswordScreen({super.key, this.initialEmail});

  final String? initialEmail;

  @override
  ConsumerState<ForgotPasswordScreen> createState() =>
      _ForgotPasswordScreenState();
}

class _ForgotPasswordScreenState extends ConsumerState<ForgotPasswordScreen> {
  static const int _cooldownSeconds = 60;

  late final TextEditingController _email =
      TextEditingController(text: widget.initialEmail ?? '');
  final TextEditingController _code = TextEditingController();
  final TextEditingController _password = TextEditingController();
  final TextEditingController _confirm = TextEditingController();

  int _step = 0;
  bool _busy = false;
  bool _hidePassword = true;
  String? _error;

  String? _emailError;
  String? _codeError;
  String? _passwordError;
  String? _confirmError;

  Timer? _timer;
  int _secondsLeft = 0;

  static final RegExp _emailPattern = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');

  @override
  void dispose() {
    _timer?.cancel();
    for (final TextEditingController c in [_email, _code, _password, _confirm]) {
      c.dispose();
    }
    super.dispose();
  }

  void _startCooldown() {
    _timer?.cancel();
    setState(() => _secondsLeft = _cooldownSeconds);
    _timer = Timer.periodic(const Duration(seconds: 1), (Timer t) {
      if (!mounted) return t.cancel();
      setState(() => _secondsLeft--);
      if (_secondsLeft <= 0) t.cancel();
    });
  }

  // -------------------------------------------------------------------
  Future<void> _sendCode() async {
    final String email = _email.text.trim();
    setState(() {
      _emailError = _emailPattern.hasMatch(email) ? null : 'Email không hợp lệ';
      _error = null;
    });
    if (_emailError != null) return;

    FocusScope.of(context).unfocus();
    setState(() => _busy = true);

    try {
      await ref.read(passwordResetRepositoryProvider).requestCode(email);
      if (!mounted) return;
      setState(() {
        _busy = false;
        _step = 1;
      });
      _startCooldown();
    } catch (e) {
      setState(() {
        _busy = false;
        _error = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  Future<void> _reset() async {
    final String code = _code.text.trim();

    setState(() {
      _codeError = RegExp(r'^\d{6}$').hasMatch(code) ? null : 'Mã gồm 6 chữ số';
      _passwordError =
          _password.text.length < 8 ? 'Mật khẩu tối thiểu 8 ký tự' : null;
      _confirmError =
          _confirm.text != _password.text ? 'Hai mật khẩu không khớp' : null;
      _error = null;
    });
    if (_codeError != null || _passwordError != null || _confirmError != null) {
      return;
    }

    FocusScope.of(context).unfocus();
    setState(() => _busy = true);

    try {
      await ref.read(passwordResetRepositoryProvider).resetPassword(
            email: _email.text.trim(),
            code: code,
            newPassword: _password.text,
          );
      if (!mounted) return;
      Navigator.of(context).pop(_email.text.trim());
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
    return PopScope(
      // O buoc 2, nut quay lai dua ve buoc nhap email
      canPop: _step == 0,
      onPopInvokedWithResult: (bool didPop, Object? _) {
        if (!didPop) setState(() => _step = 0);
      },
      child: Scaffold(
        appBar: AppBar(title: const Text('Quên mật khẩu')),
        bottomNavigationBar: BottomActionBar(
          child: AppButton(
            label: _step == 0 ? 'Gửi mã xác nhận' : 'Đặt lại mật khẩu',
            onPressed: _step == 0 ? _sendCode : _reset,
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
            ...(_step == 0 ? _emailStep() : _resetStep()),
            if (_error != null) ...[
              const SizedBox(height: AppSpacing.lg),
              NoticeBox(tone: NoticeTone.error, message: _error!),
            ],
          ],
        ),
      ),
    );
  }

  List<Widget> _emailStep() => [
        Text(
          'Nhập email đã đăng ký. Chúng tôi sẽ gửi mã gồm 6 chữ số để bạn '
          'đặt lại mật khẩu.',
          style: AppText.bodyMd.copyWith(color: AppColors.mute),
        ),
        const SizedBox(height: AppSpacing.xl),
        AppTextField(
          controller: _email,
          label: 'Email',
          hint: 'ten@gmail.com',
          keyboardType: TextInputType.emailAddress,
          autocorrect: false,
          errorText: _emailError,
          textInputAction: TextInputAction.done,
          onSubmitted: (_) => _sendCode(),
        ),
      ];

  List<Widget> _resetStep() => [
        NoticeBox(
          tone: NoticeTone.success,
          message: 'Nếu ${_email.text.trim()} đã đăng ký, mã xác nhận đã được '
              'gửi tới hộp thư. Kiểm tra cả mục Spam nếu không thấy.',
        ),
        const SizedBox(height: AppSpacing.xl),
        AppTextField(
          controller: _code,
          label: 'Mã xác nhận',
          hint: '6 chữ số',
          keyboardType: TextInputType.number,
          errorText: _codeError,
          textInputAction: TextInputAction.next,
        ),
        Align(
          alignment: Alignment.centerRight,
          child: TextButton(
            onPressed: _secondsLeft > 0 || _busy ? null : _sendCode,
            child: Text(
              _secondsLeft > 0 ? 'Gửi lại mã sau ${_secondsLeft}s' : 'Gửi lại mã',
              style: AppText.bodySmStrong.copyWith(
                color: _secondsLeft > 0 ? AppColors.ash : AppColors.ink,
              ),
            ),
          ),
        ),
        const SizedBox(height: AppSpacing.sm),
        AppTextField(
          controller: _password,
          label: 'Mật khẩu mới',
          hint: 'Tối thiểu 8 ký tự, có chữ số',
          obscureText: _hidePassword,
          errorText: _passwordError,
          textInputAction: TextInputAction.next,
          suffix: IconButton(
            icon: Icon(
              _hidePassword
                  ? Icons.visibility_outlined
                  : Icons.visibility_off_outlined,
              size: 20,
              color: AppColors.mute,
            ),
            onPressed: () => setState(() => _hidePassword = !_hidePassword),
          ),
        ),
        const SizedBox(height: AppSpacing.lg),
        AppTextField(
          controller: _confirm,
          label: 'Nhập lại mật khẩu mới',
          obscureText: _hidePassword,
          errorText: _confirmError,
          textInputAction: TextInputAction.done,
          onSubmitted: (_) => _reset(),
        ),
        const SizedBox(height: AppSpacing.xl),
        const NoticeBox(
          message: 'Sau khi đặt lại, mọi thiết bị đang đăng nhập bằng mật khẩu '
              'cũ sẽ bị đăng xuất. Nhập sai mã 5 lần, tài khoản bị khoá 15 phút.',
        ),
      ];
}