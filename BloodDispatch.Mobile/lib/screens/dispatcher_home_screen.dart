import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../core/push_service.dart';
import '../providers/detail_provider.dart';
import '../providers/dispatcher_home_provider.dart';
import '../providers/offer_provider.dart';
import '../providers/request_provider.dart';
import 'dispatcher_dashboard_screen.dart';
import 'offers_inbox_screen.dart';
import 'profile_screen.dart';
import 'request_detail_screen.dart';
import 'request_list_screen.dart';

// =====================================================================
// KHUNG CHINH CUA DIEU PHOI VIEN
//
// Ba the o thanh duoi: Trang chu / Yeu cau / Tai khoan.
// IndexedStack giu nguyen trang thai tung the khi chuyen qua lai (vi tri
// cuon, du lieu da tai), giong khung cua nguoi hien.
//
// Thong bao day kieu "dispatcher" (vd. nguoi hien vua bao huy): app dang
// mo thi Android khong tu hien len khay, nen hien SnackBar va tai lai du
// lieu; bam vao thong bao luc app chay nen thi mo thang yeu cau do.
// =====================================================================

class DispatcherHomeScreen extends ConsumerStatefulWidget {
  const DispatcherHomeScreen({super.key});

  @override
  ConsumerState<DispatcherHomeScreen> createState() =>
      _DispatcherHomeScreenState();
}

class _DispatcherHomeScreenState extends ConsumerState<DispatcherHomeScreen> {
  static const int _tabHome = 0;
  static const int _tabRequests = 1;

  int _tab = _tabHome;

  StreamSubscription<RemoteMessage>? _foregroundSub;
  StreamSubscription<RemoteMessage>? _openedSub;

  @override
  void initState() {
    super.initState();
    final PushService push = PushService.instance;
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

  bool _isDispatcherMessage(RemoteMessage m) =>
      m.data['type'] == 'dispatcher' && m.data['requestId'] is String;

  /// Tinh nang C: nguoi hien vua dang ky / huy lich hien.
  bool _isOfferMessage(RemoteMessage m) => m.data['type'] == 'offer';

  void _openOffers() {
    if (!mounted) return;
    Navigator.of(context).push(
      MaterialPageRoute<void>(builder: (_) => const OffersInboxScreen()),
    );
  }

  /// Tai lai moi noi dang hien so lieu cua yeu cau nay.
  void _refreshFor(String requestId) {
    ref.invalidate(dispatcherHomeProvider);
    ref.invalidate(openRequestsProvider);
    ref.invalidate(requestDetailProvider(requestId));
  }

  void _onForegroundMessage(RemoteMessage m) {
    if (_isOfferMessage(m) && mounted) {
      ref.invalidate(dispatcherHomeProvider);
      ref.invalidate(offersInboxProvider);
      final String title = m.notification?.title ?? 'Có đăng ký hiến máu mới';
      final String body = m.notification?.body ?? '';
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(body.isEmpty ? title : '$title\n$body'),
          duration: const Duration(seconds: 8),
          action: SnackBarAction(label: 'Xem', onPressed: _openOffers),
        ),
      );
      return;
    }
    if (!_isDispatcherMessage(m) || !mounted) return;
    final String requestId = m.data['requestId'] as String;

    _refreshFor(requestId);

    final String title = m.notification?.title ?? 'Có cập nhật yêu cầu máu';
    final String body = m.notification?.body ?? '';

    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(body.isEmpty ? title : '$title\n$body'),
        duration: const Duration(seconds: 8),
        action: SnackBarAction(
          label: 'Xem',
          onPressed: () => _openRequest(requestId),
        ),
      ),
    );
  }

  void _onMessageOpened(RemoteMessage m) {
    if (_isOfferMessage(m)) {
      ref.invalidate(dispatcherHomeProvider);
      ref.invalidate(offersInboxProvider);
      _openOffers();
      return;
    }
    if (!_isDispatcherMessage(m)) return;
    final String requestId = m.data['requestId'] as String;
    _refreshFor(requestId);
    _openRequest(requestId);
  }

  void _openRequest(String requestId) {
    if (!mounted) return;
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => RequestDetailScreen(requestId: requestId),
      ),
    );
  }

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