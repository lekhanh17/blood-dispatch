import 'package:flutter/material.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

import '../core/design_tokens.dart';

// =====================================================================
// QUET MA QR NGUOI HIEN (dieu phoi vien)
//
// Mo camera, doc ma tren "The nguoi hien mau". Tinh nang D: ma ky so co
// han "BD1....". Doc duoc thi dong man hinh va tra ve NGUYEN ma - may chu
// kiem chu ky va han. Ma cu "BLOODDISPATCH:DONOR:<id>" van tra ve de may
// chu bao ro "ma cu, cap nhat ung dung". Ma la (QR khac) bi bo qua.
// =====================================================================

class QrScanScreen extends StatefulWidget {
  const QrScanScreen({super.key});

  static const String prefix = 'BD1.';
  static const String legacyPrefix = 'BLOODDISPATCH:DONOR:';

  /// Ma cua the nguoi hien (moi hoac cu) hay khong.
  static bool isDonorCode(String raw) =>
      raw.startsWith(prefix) || raw.startsWith(legacyPrefix);

  @override
  State<QrScanScreen> createState() => _QrScanScreenState();
}

class _QrScanScreenState extends State<QrScanScreen> {
  /// Chan doc hai lan: camera bao cung mot ma nhieu lan moi giay
  bool _handled = false;

  void _onDetect(BarcodeCapture capture) {
    if (_handled) return;

    for (final Barcode b in capture.barcodes) {
      final String? raw = b.rawValue;
      if (raw == null || !QrScanScreen.isDonorCode(raw.trim())) continue;

      _handled = true;
      Navigator.of(context).pop(raw.trim());
      return;
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Quét mã người hiến')),
      body: Stack(
        children: [
          MobileScanner(onDetect: _onDetect),

          // Khung ngam o giua
          Center(
            child: Container(
              width: 260,
              height: 260,
              decoration: BoxDecoration(
                border: Border.all(color: Colors.white, width: 3),
                borderRadius: BorderRadius.circular(20),
              ),
            ),
          ),

          Positioned(
            left: AppSpacing.lg,
            right: AppSpacing.lg,
            bottom: AppSpacing.xxl,
            child: Container(
              padding: const EdgeInsets.all(AppSpacing.md),
              decoration: BoxDecoration(
                color: Colors.black54,
                borderRadius: BorderRadius.circular(12),
              ),
              child: Text(
                'Đưa mã QR trên "Thẻ người hiến máu" vào khung',
                textAlign: TextAlign.center,
                style: AppText.bodySm.copyWith(color: Colors.white),
              ),
            ),
          ),
        ],
      ),
    );
  }
}