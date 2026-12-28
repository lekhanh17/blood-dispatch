import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:qr_flutter/qr_flutter.dart';

import '../core/design_tokens.dart';
import '../models/donor.dart';
import '../models/donor_home.dart';
import '../providers/donor_provider.dart';

// =====================================================================
// THE NGUOI HIEN MAU - MA QR
//
// Den benh vien, nguoi hien mo man nay va dua cho nhan vien quet: dang
// toi theo loi goi, co lich hen, hay tu den deu dung mot ma.
//
// Tinh nang D: ma la "BD1...." do may chu KY va het han sau vai phut
// (truoc day la "BLOODDISPATCH:DONOR:<id>" co dinh). Man nay tu lay ma moi
// khi con duoi 1 phut, nen anh chup man hinh cu khong dung lai duoc.
// Nen trang, ma lon: de may quet doc duoc ca khi man hinh toi.
// =====================================================================

/// "9:05" - thoi gian con lai cua ma.
String qrCountdownText(Duration left) {
  final int s = left.isNegative ? 0 : left.inSeconds;
  return '${s ~/ 60}:${(s % 60).toString().padLeft(2, '0')}';
}

class DonorCardScreen extends ConsumerStatefulWidget {
  const DonorCardScreen({
    super.key,
    required this.profile,
    required this.qrPayload,
    this.qrExpiresAt,
    this.clock,
  });

  final DonorProfile profile;
  final String qrPayload;

  /// Null = chua biet (may chu cu): lay ma moi ngay khi mo the.
  final DateTime? qrExpiresAt;

  /// Dong ho - chi de kiem thu, mac dinh DateTime.now.
  final DateTime Function()? clock;

  @override
  ConsumerState<DonorCardScreen> createState() => _DonorCardScreenState();
}

class _DonorCardScreenState extends ConsumerState<DonorCardScreen> {
  /// Con duoi chung nay thi lay ma moi (du thoi gian de nhan vien quet xong).
  static const Duration refreshBefore = Duration(seconds: 60);

  /// Loi mang thi doi chung nay moi thu lai, khong goi lien tuc.
  static const Duration retryAfter = Duration(seconds: 15);

  late String _payload = widget.qrPayload;
  late DateTime? _expiresAt = widget.qrExpiresAt;
  bool _refreshing = false;
  bool _failed = false;
  DateTime? _lastAttempt;
  Timer? _timer;

  DateTime _now() => (widget.clock ?? DateTime.now)();

  @override
  void initState() {
    super.initState();
    // Du lieu trang chu co the da cu tu luc tai: kiem tra ngay sau khung
    // hinh dau (setState trong initState khong duoc phep).
    WidgetsBinding.instance.addPostFrameCallback((_) => _tick());
    _timer = Timer.periodic(const Duration(seconds: 1), (_) => _tick());
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  void _tick() {
    if (!mounted) return;
    final DateTime now = _now();
    final bool due = _expiresAt == null ||
        _payload.isEmpty ||
        _expiresAt!.difference(now) <= refreshBefore;
    final bool waitRetry =
        _failed && _lastAttempt != null && now.difference(_lastAttempt!) < retryAfter;

    if (due && !_refreshing && !waitRetry) {
      _refresh();
    } else {
      setState(() {}); // cap nhat dong dem nguoc
    }
  }

  Future<void> _refresh() async {
    setState(() {
      _refreshing = true;
      _lastAttempt = _now();
    });
    try {
      final DonorQr qr = await ref.read(donorRepositoryProvider).fetchQr();
      if (!mounted) return;
      setState(() {
        _payload = qr.payload;
        _expiresAt = qr.expiresAt;
        _failed = false;
      });
    } catch (_) {
      if (mounted) setState(() => _failed = true);
    } finally {
      if (mounted) setState(() => _refreshing = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final DonorProfile p = widget.profile;
    final String shortId = p.donorId.length >= 8
        ? 'ND-${p.donorId.substring(0, 8).toUpperCase()}'
        : p.donorId;

    final DateTime now = _now();
    final bool expired = _payload.isEmpty ||
        (_expiresAt != null && !_expiresAt!.isAfter(now));
    final Duration left =
        _expiresAt == null ? Duration.zero : _expiresAt!.difference(now);

    return Scaffold(
      appBar: AppBar(title: const Text('Thẻ người hiến máu')),
      body: ListView(
        padding: const EdgeInsets.all(AppSpacing.lg),
        children: [
          Container(
            padding: const EdgeInsets.all(AppSpacing.xl),
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: AppRadius.rMd,
              border: Border.all(color: AppColors.hairline),
            ),
            child: Column(
              children: [
                Row(
                  children: [
                    const Icon(Icons.bloodtype,
                        color: AppColors.primary, size: 28),
                    const SizedBox(width: AppSpacing.sm),
                    Text('BloodDispatch', style: AppText.headingMd),
                    const Spacer(),
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: AppSpacing.md,
                        vertical: AppSpacing.xs,
                      ),
                      decoration: BoxDecoration(
                        color: AppColors.primary,
                        borderRadius: BorderRadius.circular(12),
                      ),
                      child: Text(
                        p.bloodGroupText,
                        style: AppText.headingMd.copyWith(color: Colors.white),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: AppSpacing.xl),
                SizedBox(
                  width: 240,
                  height: 240,
                  // Ma het han thi khong hien: tranh nhan vien quet roi bao loi.
                  child: expired
                      ? Center(
                          child: _refreshing
                              ? const CircularProgressIndicator()
                              : Text(
                                  'Mã đã hết hạn',
                                  style: AppText.bodyStrong,
                                ),
                        )
                      : Semantics(
                          label: 'Mã QR người hiến, còn hiệu lực '
                              '${qrCountdownText(left)} phút',
                          child: QrImageView(
                            // Doi ma la ve lai tu dau (va de kiem thu biet ma nao dang hien).
                            key: ValueKey<String>(_payload),
                            data: _payload,
                            size: 240,
                            backgroundColor: Colors.white,
                          ),
                        ),
                ),
                const SizedBox(height: AppSpacing.sm),
                if (!expired && _expiresAt != null)
                  Text('Mã tự đổi sau ${qrCountdownText(left - refreshBefore)}',
                      style: AppText.captionMd),
                if (_failed) ...[
                  const SizedBox(height: AppSpacing.xs),
                  Text(
                    'Không làm mới được mã. Kiểm tra kết nối mạng — '
                    'ứng dụng sẽ tự thử lại.',
                    textAlign: TextAlign.center,
                    style: AppText.captionMd.copyWith(color: AppColors.error),
                  ),
                ],
                const SizedBox(height: AppSpacing.lg),
                Text(
                  p.fullName.toUpperCase(),
                  textAlign: TextAlign.center,
                  style: AppText.headingLg,
                ),
                const SizedBox(height: 2),
                Text(shortId, style: AppText.captionMd),
              ],
            ),
          ),
          const SizedBox(height: AppSpacing.lg),
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.info_outline, size: 18, color: AppColors.mute),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text(
                  'Khi đến bệnh viện, đưa mã này cho nhân viên điều phối. Mã '
                  'tự đổi vài phút một lần nên ảnh chụp màn hình sẽ không dùng '
                  'được — luôn mở thẻ trong ứng dụng. Tăng độ sáng màn hình '
                  'nếu máy quét khó đọc.',
                  style: AppText.bodySm.copyWith(color: AppColors.mute),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}
