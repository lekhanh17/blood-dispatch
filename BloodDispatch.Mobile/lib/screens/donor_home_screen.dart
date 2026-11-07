import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';
import 'donor_calls_tab.dart';
import 'donor_history_tab.dart';
import 'donor_profile_tab.dart';

// =====================================================================
// MAN HINH CHINH CUA NGUOI HIEN
//
// Ba the duoi day: Loi goi, Lich su, Ho so. Dung IndexedStack de chuyen
// the khong mat vi tri cuon va khong tai lai du lieu.
// =====================================================================

class DonorHomeScreen extends ConsumerStatefulWidget {
  const DonorHomeScreen({super.key});

  @override
  ConsumerState<DonorHomeScreen> createState() => _DonorHomeScreenState();
}

class _DonorHomeScreenState extends ConsumerState<DonorHomeScreen> {
  int _tab = 0;

  void _refreshAll() {
    ref.invalidate(pendingCallsProvider);
    ref.invalidate(callHistoryProvider);
    ref.invalidate(donorProfileProvider);
  }

  @override
  Widget build(BuildContext context) {
    // So loi goi dang cho, hien thanh huy hieu do tren the "Loi goi"
    final int pending = ref.watch(pendingCallsProvider).maybeWhen(
          data: (List<PendingCall> list) => list.length,
          orElse: () => 0,
        );

    return Scaffold(
      appBar: AppBar(
        titleSpacing: AppSpacing.lg,
        title: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            const Icon(Icons.bloodtype, color: AppColors.primary, size: 28),
            const SizedBox(width: AppSpacing.sm),
            Text('BloodDispatch', style: AppText.headingMd),
          ],
        ),
        actions: [
          CircleIconButton(
            icon: Icons.refresh,
            tooltip: 'Tải lại',
            onPressed: _refreshAll,
          ),
          const SizedBox(width: AppSpacing.lg),
        ],
      ),

      body: IndexedStack(
        index: _tab,
        children: const [
          DonorCallsTab(),
          DonorHistoryTab(),
          DonorProfileTab(),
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
          destinations: [
            NavigationDestination(
              icon: Badge(
                isLabelVisible: pending > 0,
                label: Text('$pending'),
                backgroundColor: AppColors.primary,
                child: const Icon(Icons.notifications_none),
              ),
              selectedIcon: Badge(
                isLabelVisible: pending > 0,
                label: Text('$pending'),
                backgroundColor: AppColors.primary,
                child: const Icon(Icons.notifications),
              ),
              label: 'Lời gọi',
            ),
            const NavigationDestination(
              icon: Icon(Icons.history),
              selectedIcon: Icon(Icons.history_toggle_off),
              label: 'Lịch sử',
            ),
            const NavigationDestination(
              icon: Icon(Icons.person_outline),
              selectedIcon: Icon(Icons.person),
              label: 'Hồ sơ',
            ),
          ],
        ),
      ),
    );
  }
}