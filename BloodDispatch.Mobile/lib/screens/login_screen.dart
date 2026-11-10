import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../providers/auth_provider.dart';
import 'forgot_password_screen.dart';
import 'register_screen.dart';

// =====================================================================
// DANG NHAP
//
// Theo mau modal-card cua he thiet ke o dang di dong: phan tren la nen
// kem nhat voi logo, phan duoi la tam trang bo goc 32 chi o hai goc tren,
// nut hanh dong neo o cuoi tam.
//
// Nut "Dang ky lam nguoi hien" mo RegisterScreen. Dang ky xong man do
// tra ve email + mat khau, man nay dien san roi tu dang nhap - AuthGate
// thay tai khoan chi co vai tro Donor nen dua thang vao man nguoi hien.
//
// "Quen mat khau?" mo ForgotPasswordScreen. Dat lai xong man do tra ve
// email, man nay dien san email va xoa o mat khau cu.
// =====================================================================

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final TextEditingController _email = TextEditingController();
  final TextEditingController _password = TextEditingController();

  bool _hidePassword = true;
  String? _emailError;
  String? _passwordError;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final String email = _email.text.trim();
    final String password = _password.text;

    setState(() {
      _emailError = email.contains('@') ? null : 'Email không hợp lệ';
      _passwordError =
          password.length >= 6 ? null : 'Mật khẩu tối thiểu 6 ký tự';
    });

    if (_emailError != null || _passwordError != null) return;

    FocusScope.of(context).unfocus();
    await ref.read(authProvider.notifier).login(email, password);
  }

  Future<void> _openRegister() async {
    FocusScope.of(context).unfocus();

    final RegisteredCredentials? created =
        await Navigator.of(context).push<RegisteredCredentials>(
      MaterialPageRoute<RegisteredCredentials>(
        builder: (_) => const RegisterScreen(),
      ),
    );

    // Nguoi dung bam quay lai giua chung thi khong lam gi
    if (created == null || !mounted) return;

    _email.text = created.email;
    _password.text = created.password;

    ScaffoldMessenger.of(context).showSnackBar(
      const SnackBar(content: Text('Đăng ký thành công. Đang đăng nhập...')),
    );

    await _submit();
  }

  Future<void> _openForgotPassword() async {
    FocusScope.of(context).unfocus();

    final String? email = await Navigator.of(context).push<String>(
      MaterialPageRoute<String>(
        builder: (_) => ForgotPasswordScreen(
          initialEmail: _email.text.trim().isEmpty ? null : _email.text.trim(),
        ),
      ),
    );

    if (email == null || !mounted) return;

    _email.text = email;
    _password.clear();
    ScaffoldMessenger.of(context).showSnackBar(
      const SnackBar(
        content: Text('Đã đặt lại mật khẩu. Hãy đăng nhập bằng mật khẩu mới.'),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final AuthState auth = ref.watch(authProvider);
    final double bottomInset = MediaQuery.paddingOf(context).bottom;

    return Scaffold(
      backgroundColor: AppColors.surfaceSoft,
      body: SafeArea(
        bottom: false,
        child: CustomScrollView(
          slivers: [
            SliverFillRemaining(
              hasScrollBody: false,
              child: Column(
                children: [
                  // ---- Logo ----
                  Expanded(
                    child: Center(
                      child: Padding(
                        padding: const EdgeInsets.all(AppSpacing.xxl),
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            const Icon(
                              Icons.bloodtype,
                              size: 56,
                              color: AppColors.primary,
                            ),
                            const SizedBox(height: AppSpacing.lg),
                            // Logo chu duoc phep dung mau do thuong hieu
                            Text(
                              'BloodDispatch',
                              style: AppText.headingXl
                                  .copyWith(color: AppColors.primary),
                            ),
                            const SizedBox(height: AppSpacing.sm),
                            Text(
                              'Điều phối hiến máu khẩn cấp',
                              textAlign: TextAlign.center,
                              style: AppText.bodyMd
                                  .copyWith(color: AppColors.mute),
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),

                  // ---- Tam dang nhap ----
                  Container(
                    width: double.infinity,
                    padding: EdgeInsets.fromLTRB(
                      AppSpacing.xl,
                      AppSpacing.xxl,
                      AppSpacing.xl,
                      AppSpacing.xl + bottomInset,
                    ),
                    decoration: const BoxDecoration(
                      color: AppColors.canvas,
                      borderRadius: BorderRadius.vertical(
                        top: Radius.circular(AppRadius.lg),
                      ),
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text('Chào mừng trở lại', style: AppText.headingLg),
                        const SizedBox(height: AppSpacing.xxs),
                        Text(
                          'Đăng nhập để tiếp tục',
                          style:
                              AppText.bodyMd.copyWith(color: AppColors.mute),
                        ),
                        const SizedBox(height: AppSpacing.xl),

                        AppTextField(
                          controller: _email,
                          label: 'Email',
                          hint: 'ten@benhvien.vn',
                          keyboardType: TextInputType.emailAddress,
                          autocorrect: false,
                          textInputAction: TextInputAction.next,
                          errorText: _emailError,
                        ),
                        const SizedBox(height: AppSpacing.lg),

                        AppTextField(
                          controller: _password,
                          label: 'Mật khẩu',
                          hint: 'Tối thiểu 6 ký tự',
                          obscureText: _hidePassword,
                          textInputAction: TextInputAction.done,
                          onSubmitted: (_) => _submit(),
                          errorText: _passwordError,
                          suffix: IconButton(
                            icon: Icon(
                              _hidePassword
                                  ? Icons.visibility_outlined
                                  : Icons.visibility_off_outlined,
                              size: 20,
                              color: AppColors.mute,
                            ),
                            onPressed: () => setState(
                                () => _hidePassword = !_hidePassword),
                          ),
                        ),

                        Align(
                          alignment: Alignment.centerRight,
                          child: TextButton(
                            onPressed: auth.busy ? null : _openForgotPassword,
                            child: Text(
                              'Quên mật khẩu?',
                              style: AppText.bodySmStrong
                                  .copyWith(color: AppColors.ink),
                            ),
                          ),
                        ),

                        if (auth.error != null) ...[
                          const SizedBox(height: AppSpacing.lg),
                          NoticeBox(
                            tone: NoticeTone.error,
                            message: auth.error!,
                          ),
                        ],

                        const SizedBox(height: AppSpacing.xl),
                        AppButton(
                          label: 'Đăng nhập',
                          onPressed: _submit,
                          loading: auth.busy,
                          expand: true,
                        ),

                        const SizedBox(height: AppSpacing.sm),
                        AppButton(
                          label: 'Đăng ký làm người hiến',
                          variant: AppButtonVariant.secondary,
                          onPressed: auth.busy ? null : _openRegister,
                          expand: true,
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}