import 'dart:async';

import 'package:flutter/widgets.dart';

// =====================================================================
// TU DONG TAI LAI THEO CHU KY
//
// Boc quanh mot man hinh de goi onTick moi `interval` giay. Dung cho man
// hinh dieu phoi vien: nguoi hien bam Dong y tren dien thoai cua ho thi
// man hinh dieu phoi vien tu hien ra, khong phai bam nut tai lai.
//
// Chi tai lai khi THAT SU can:
//   - ung dung dang mo tren man hinh (khong chay ngam)
//   - man hinh nay dang o tren cung (khong bi man khac de len)
// Khi ung dung duoc mo lai tu nen thi tai lai ngay mot lan.
// =====================================================================

class AutoRefresh extends StatefulWidget {
  const AutoRefresh({
    super.key,
    required this.onTick,
    required this.child,
    this.interval = const Duration(seconds: 10),
  });

  final VoidCallback onTick;
  final Widget child;
  final Duration interval;

  @override
  State<AutoRefresh> createState() => _AutoRefreshState();
}

class _AutoRefreshState extends State<AutoRefresh> with WidgetsBindingObserver {
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _timer = Timer.periodic(widget.interval, (_) => _tick());
  }

  @override
  void dispose() {
    _timer?.cancel();
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    // Vua mo lai ung dung: tai ngay, khong doi toi nhip tiep theo
    if (state == AppLifecycleState.resumed) _tick();
  }

  void _tick() {
    if (!mounted) return;

    final AppLifecycleState? app = WidgetsBinding.instance.lifecycleState;
    if (app != null && app != AppLifecycleState.resumed) return;

    // Man hinh dang bi man khac de len (vd. dang xem ket qua dieu phoi)
    if (ModalRoute.of(context)?.isCurrent == false) return;

    widget.onTick();
  }

  @override
  Widget build(BuildContext context) => widget.child;
}