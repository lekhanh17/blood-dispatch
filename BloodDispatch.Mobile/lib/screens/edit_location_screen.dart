import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:latlong2/latlong.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';
import 'location_picker_screen.dart';

// =====================================================================
// DOI DIA CHI NGUOI HIEN
//
// Gom hai phan: dia chi dang chu (chi de hien thi) va vi tri tren ban do
// (thuat toan dung de tinh khoang cach). Bat buoc chon lai ghim, vi chi
// sua chu ma khong doi toa do thi thuat toan van tinh theo cho cu.
// =====================================================================

class EditLocationScreen extends ConsumerStatefulWidget {
  const EditLocationScreen({super.key, required this.profile});

  final DonorProfile profile;

  @override
  ConsumerState<EditLocationScreen> createState() => _EditLocationScreenState();
}

class _EditLocationScreenState extends ConsumerState<EditLocationScreen> {
  late final TextEditingController _address =
      TextEditingController(text: widget.profile.addressText);

  LatLng? _location;
  bool _busy = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    final DonorProfile p = widget.profile;
    if (p.latitude != null && p.longitude != null) {
      _location = LatLng(p.latitude!, p.longitude!);
    }
  }

  @override
  void dispose() {
    _address.dispose();
    super.dispose();
  }

  Future<void> _pick() async {
    final LatLng? picked = await Navigator.of(context).push<LatLng>(
      MaterialPageRoute<LatLng>(
        builder: (_) => LocationPickerScreen(initial: _location),
      ),
    );
    if (picked != null) setState(() => _location = picked);
  }

  Future<void> _save() async {
    final LatLng? loc = _location;

    String? problem;
    if (loc == null) {
      problem = 'Chọn vị trí nhà trên bản đồ';
    } else if (loc.latitude < 8 ||
        loc.latitude > 24 ||
        loc.longitude < 102 ||
        loc.longitude > 110) {
      problem = 'Vị trí phải nằm trong lãnh thổ Việt Nam';
    }

    setState(() => _error = problem);
    if (problem != null) return;

    FocusScope.of(context).unfocus();
    setState(() => _busy = true);

    try {
      await ref.read(donorRepositoryProvider).updateLocation(
            latitude: loc!.latitude,
            longitude: loc.longitude,
            addressText: _address.text.trim(),
          );

      ref.invalidate(donorProfileProvider);

      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Đã cập nhật địa chỉ')),
      );
      Navigator.of(context).pop();
    } catch (e) {
      setState(() {
        _busy = false;
        _error = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final LatLng? loc = _location;

    return Scaffold(
      appBar: AppBar(title: const Text('Đổi địa chỉ')),

      bottomNavigationBar: BottomActionBar(
        child: AppButton(
          label: 'Lưu',
          onPressed: _save,
          loading: _busy,
          expand: true,
        ),
      ),

      body: ListView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.xl,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        children: [
          AppTextField(
            controller: _address,
            label: 'Địa chỉ',
            hint: 'Số nhà, đường, phường, quận',
            textInputAction: TextInputAction.done,
          ),

          const SizedBox(height: AppSpacing.lg),

          Material(
            color: AppColors.surfaceCard,
            borderRadius: AppRadius.rMd,
            child: InkWell(
              borderRadius: AppRadius.rMd,
              onTap: _pick,
              child: Padding(
                padding: const EdgeInsets.all(AppSpacing.lg),
                child: Row(
                  children: [
                    const Icon(Icons.location_on_outlined,
                        size: 20, color: AppColors.mute),
                    const SizedBox(width: AppSpacing.md),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text('Vị trí trên bản đồ', style: AppText.captionSm),
                          const SizedBox(height: 1),
                          Text(
                            loc == null
                                ? 'Chạm để chọn trên bản đồ'
                                : '${loc.latitude.toStringAsFixed(5)}, '
                                    '${loc.longitude.toStringAsFixed(5)}',
                            style: AppText.bodyStrong,
                          ),
                        ],
                      ),
                    ),
                    const Icon(Icons.chevron_right,
                        size: 20, color: AppColors.ash),
                  ],
                ),
              ),
            ),
          ),

          if (_error != null) ...[
            const SizedBox(height: AppSpacing.lg),
            NoticeBox(tone: NoticeTone.error, message: _error!),
          ],

          const SizedBox(height: AppSpacing.xl),
          const NoticeBox(
            message: 'Hệ thống dùng vị trí trên bản đồ để tính khoảng cách '
                'đến bệnh viện. Nhớ đặt lại ghim khi đổi địa chỉ, chỉ sửa '
                'chữ thì vị trí vẫn như cũ.',
          ),
        ],
      ),
    );
  }
}