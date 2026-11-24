import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'core/design_tokens.dart';
import 'core/push_service.dart';
import 'core/theme.dart';
import 'providers/auth_provider.dart';
import 'screens/dispatcher_home_screen.dart';
import 'screens/donor_home_screen.dart';
import 'screens/login_screen.dart';

Future<void> main() async {
  // Bat buoc truoc moi lenh goi plugin (Firebase) khi main la ham async
  WidgetsFlutterBinding.ensureInitialized();

  // Khoi tao Firebase. Loi (vd. thieu google-services.json) chi tat thong
  // bao day, app van chay binh thuong.
  await PushService.instance.init();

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
// Cong vao: chua dang nhap thi ra man dang nhap, da dang nhap thi chia
// theo vai tro:
//   - Dispatcher / Admin -> trang chu dieu phoi vien (3 the)
//   - chi co vai tro Donor -> man hinh nguoi hien
// Dieu phoi vien dong thoi la nguoi hien van mo duoc giao dien nguoi
// hien tu man Tai khoan ("Xem voi vai tro nguoi hien").
//
// Chua dung go_router o giai doan nay. Voi so man hinh hien tai va dieu
// huong tuyen tinh, Navigator la du va it diem hong hon. go_router se
// duoc them vao khi lam thong bao day - luc do moi that su can dieu huong
// sau: bam vao thong bao phai nhay thang den mot loi goi cu the.
// =====================================================================

class AuthGate extends ConsumerWidget {
  const AuthGate({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final AuthState auth = ref.watch(authProvider);

    return switch (auth.status) {
      AuthStatus.unknown => const _SplashScreen(),
      AuthStatus.signedOut => const LoginScreen(),
      AuthStatus.signedIn => (auth.user?.isDispatcher ?? true)
          ? const DispatcherHomeScreen()
          : const DonorHomeScreen(),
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