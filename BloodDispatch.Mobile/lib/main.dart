import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'core/design_tokens.dart';
import 'core/theme.dart';
import 'providers/auth_provider.dart';
import 'screens/login_screen.dart';
import 'screens/request_list_screen.dart';

void main() {
  runApp(const ProviderScope(child: BloodDispatchApp()));
}

class BloodDispatchApp extends StatelessWidget {
  const BloodDispatchApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'BloodDispatch',
      debugShowCheckedModeBanner: false,
      theme: AppTheme.build(),
      home: const AuthGate(),
    );
  }
}

// =====================================================================
// Cong vao: chua dang nhap thi ra man dang nhap, da dang nhap thi vao
// thang danh sach yeu cau.
//
// Chua dung go_router o giai doan nay. Voi bon man hinh va dieu huong
// tuyen tinh, Navigator la du va it diem hong hon. go_router se duoc
// them vao khi lam thong bao day - luc do moi that su can dieu huong
// sau: bam vao thong bao phai nhay thang den mot loi goi cu the.
// =====================================================================

class AuthGate extends ConsumerWidget {
  const AuthGate({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final AuthStatus status = ref.watch(authProvider).status;

    return switch (status) {
      AuthStatus.unknown => const _SplashScreen(),
      AuthStatus.signedOut => const LoginScreen(),
      AuthStatus.signedIn => const RequestListScreen(),
    };
  }
}

class _SplashScreen extends StatelessWidget {
  const _SplashScreen();

  @override
  Widget build(BuildContext context) => const Scaffold(
        backgroundColor: AppColors.surfaceSoft,
        body: Center(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(Icons.bloodtype, size: 64, color: AppColors.primary),
              SizedBox(height: AppSpacing.xl),
              SizedBox(
                height: 22,
                width: 22,
                child: CircularProgressIndicator(
                  strokeWidth: 2,
                  color: AppColors.ink,
                ),
              ),
            ],
          ),
        ),
      );
}