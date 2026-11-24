import 'package:flutter/material.dart';

import '../core/design_tokens.dart';
import 'dispatcher_dashboard_screen.dart';
import 'profile_screen.dart';
import 'request_list_screen.dart';

// =====================================================================
// KHUNG CHINH CUA DIEU PHOI VIEN
//
// Ba the o thanh duoi: Trang chu / Yeu cau / Tai khoan.
// IndexedStack giu nguyen trang thai tung the khi chuyen qua lai (vi tri
// cuon, du lieu da tai), giong khung cua nguoi hien.
// =====================================================================

class DispatcherHomeScreen extends StatefulWidget {
  const DispatcherHomeScreen({super.key});

  @override
  State<DispatcherHomeScreen> createState() => _DispatcherHomeScreenState();
}

class _DispatcherHomeScreenState extends State<DispatcherHomeScreen> {
  static const int _tabHome = 0;
  static const int _tabRequests = 1;

  int _tab = _tabHome;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: IndexedStack(
        index: _tab,
        children: [
          DispatcherDashboardScreen(
            onOpenRequests: () => setState(() => _tab = _tabRequests),
          ),
          const RequestListScreen(),
          const ProfileScreen(),
        ],
      ),
      bottomNavigationBar: DecoratedBox(
        decoration: const BoxDecoration(
          border: Border(top: BorderSide(color: AppColors.hairline)),
        ),
        child: NavigationBar(
          selectedIndex: _tab,
          onDestinationSelected: (int i) => setState(() => _tab = i),
          backgroundColor: AppColors.canvas,
          surfaceTintColor: Colors.transparent,
          elevation: 0,
          indicatorColor: AppColors.surfaceCard,
          height: 68,
          destinations: const [
            NavigationDestination(
              icon: Icon(Icons.home_outlined),
              selectedIcon: Icon(Icons.home),
              label: 'Trang chủ',
            ),
            NavigationDestination(
              icon: Icon(Icons.list_alt_outlined),
              selectedIcon: Icon(Icons.list_alt),
              label: 'Yêu cầu',
            ),
            NavigationDestination(
              icon: Icon(Icons.person_outline),
              selectedIcon: Icon(Icons.person),
              label: 'Tài khoản',
            ),
          ],
        ),
      ),
    );
  }
}