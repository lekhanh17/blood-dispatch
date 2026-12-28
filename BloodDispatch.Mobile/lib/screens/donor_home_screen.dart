import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/push_service.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';
import '../providers/offer_provider.dart';
import 'donor_calls_tab.dart';
import 'donor_dashboard_tab.dart';
import 'donor_history_tab.dart';
import 'donor_profile_tab.dart';

// =====================================================================
// MAN HINH CHINH CUA NGUOI HIEN
//
// Bon the duoi day: Trang chu, Loi goi, Lich su, Ho so. Dung IndexedStack
// de chuyen the khong mat vi tri cuon va khong tai lai du lieu.
//
// Thong bao day: vao man nay la dang ky may nhan thong bao.
//   - App dang mo, co loi goi moi -> tai lai danh sach + thanh bao "Xem"
//   - Bam vao thong bao (app chay nen hoac dang tat) -> mo the Loi goi
// =====================================================================

class DonorHomeScreen extends ConsumerStatefulWidget {
  const DonorHomeScreen({super.key});

  @override
  ConsumerState<DonorHomeScreen> createState() => _DonorHomeScreenState();
}

class _DonorHomeScreenState extends ConsumerState<DonorHomeScreen> {
  // Thu tu cac the o thanh duoi
  static const int _tabHome = 0;
  static const int _tabCalls = 1;
  static const int _tabHistory = 2;

  int _tab = _tabHome;

  StreamSubscription<RemoteMessage>? _foregroundSub;
  StreamSubscription<RemoteMessage>? _openedSub;

  @override
  void initState() {
    super.initState();

    final PushService push = PushService.instance;
    push.registerDevice();

    _foregroundSub = push.onForeground.listen(_onForegroundMessage);
    _openedSub = push.onOpened.listen(_onMessageOpened);

    // App duoc mo tu trang thai tat han bang cach bam thong bao
    push.initialMessage().then((RemoteMessage? m) {
      if (m != null && mounted) _onMessageOpened(m);
    });
  }

  @override
  void dispose() {
    _foregroundSub?.cancel();
    _openedSub?.cancel();
    super.dispose();
  }

  bool _isCall(RemoteMessage m) => m.data['type'] == 'call';

  /// Tinh nang C: benh vien vua nhan / tu choi / huy lich hien.
  bool _isOffer(RemoteMessage m) => m.data['type'] == 'offer';

  void _onForegroundMessage(RemoteMessage m) {
    if (_isOffer(m) && mounted) {
      ref.invalidate(myOffersProvider);
      ref.invalidate(offerEligibilityProvider);
      final String title = m.notification?.title ?? 'Cập nhật lịch hiến máu';
      final String body = m.notification?.body ?? '';
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(body.isEmpty ? title : '$title\n$body'),
        duration: const Duration(seconds: 8),
      ));
      return;
    }
    if (!_isCall(m) || !mounted) return;

    ref.invalidate(pendingCallsProvider);
    ref.invalidate(callHistoryProvider);

    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(m.notification?.title ?? 'Có lời gọi hiến máu mới'),
        duration: const Duration(seconds: 6),
        action: SnackBarAction(label: 'Xem', onPressed: _goToCalls),
      ),
    );
  }

  void _onMessageOpened(RemoteMessage m) {
    if (_isCall(m)) _goToCalls();
    if (_isOffer(m)) {
      // The "Dang ky hien cua ban" nam o trang chu
      ref.invalidate(myOffersProvider);
      ref.invalidate(offerEligibilityProvider);
    }
  }

  /// Dong cac man dang mo de len (vd. Tai khoan) roi chuyen ve the Loi goi.
  /// Chi pop toi CHINH man nay, khong pop het: dieu phoi vien mo man nguoi
  /// hien tu Tai khoan thi man nay khong phai man dau tien.
  void _goToCalls() {
    if (!mounted) return;

    final ModalRoute<Object?>? self = ModalRoute.of(context);
    if (self != null) {
      Navigator.of(context).popUntil((Route<dynamic> r) => r == self);
    }

    setState(() => _tab = _tabCalls);
    ref.invalidate(pendingCallsProvider);
  }

  void _refreshAll() {
    ref.invalidate(pendingCallsProvider);
    ref.invalidate(callHistoryProvider);
    ref.invalidate(donorProfileProvider);
    ref.invalidate(donorHomeProvider);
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
        children: [
          DonorDashboardTab(
            onOpenCalls: () => setState(() => _tab = _tabCalls),
            onOpenHistory: () => setState(() => _tab = _tabHistory),
          ),
          const DonorCallsTab(),
          const DonorHistoryTab(),
          const DonorProfileTab(),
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
            const NavigationDestination(
              icon: Icon(Icons.home_outlined),
              selectedIcon: Icon(Icons.home),
              label: 'Trang chủ',
            ),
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