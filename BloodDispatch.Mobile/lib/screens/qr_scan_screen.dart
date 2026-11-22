import 'package:flutter/material.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

import '../core/design_tokens.dart';

// =====================================================================
// QUET MA QR NGUOI HIEN (dieu phoi vien)
//
// Mo camera, doc ma tren "The nguoi hien mau". Ma hop le co dang
//   BLOODDISPATCH:DONOR:<donorId>
// Doc duoc thi dong man hinh va tra ve donorId. Ma la (ma QR khac) bi
// bo qua, camera tiep tuc quet.
// =====================================================================

class QrScanScreen extends StatefulWidget {
  const QrScanScreen({super.key});

  static const String prefix = 'BLOODDISPATCH:DONOR:';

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
      if (raw == null || !raw.startsWith(QrScanScreen.prefix)) continue;

      _handled = true;
      Navigator.of(context).pop(raw.substring(QrScanScreen.prefix.length));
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