import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/models.dart';
import '../core/app_config.dart';

// =====================================================================
// BAN DO NGUOI HIEN
//
// Hien thi benh vien o tam, vong tron la ban kinh tim kiem cua bac leo
// thang da dung, va cac diem la nhung nguoi thuat toan da chon goi.
// Diem duoc danh so theo dung thu tu trong danh sach de doi chieu.
//
// Dung OpenStreetMap chu khong phai Google Maps: khong can khoa API,
// khong can the tin dung, khong gioi han so luot xem. Doi lai la khong
// co du lieu giao thong thoi gian thuc - chap nhan duoc vi thoi gian
// di chuyen da duoc uoc luong o phia may chu.
// =====================================================================

class DonorMapScreen extends StatefulWidget {
  const DonorMapScreen({
    super.key,
    required this.result,
    required this.hospitalName,
  });

  final DispatchResult result;
  final String hospitalName;

  @override
  State<DonorMapScreen> createState() => _DonorMapScreenState();
}

class _DonorMapScreenState extends State<DonorMapScreen> {
  int? _selectedIndex;

  LatLng get _hospital => LatLng(
        widget.result.hospitalLatitude,
        widget.result.hospitalLongitude,
      );

  /// Chon muc phong sao cho vong ban kinh vua khit man hinh.
  /// Moi lan tang mot muc phong thi ty le thu nho mot nua, nen ban kinh
  /// gap doi thi giam di mot muc.
  double get _zoom {
    final double km = widget.result.searchRadiusMeters / 1000;
    if (km <= 5) return 13;
    if (km <= 12) return 12;
    if (km <= 30) return 11;
    return 10;
  }

  @override
  Widget build(BuildContext context) {
    final List<SelectedDonor> donors = widget.result.selected;

    return Scaffold(
      appBar: AppBar(title: const Text('Bản đồ người hiến')),
      body: Stack(
        children: [
          FlutterMap(
            options: MapOptions(
              initialCenter: _hospital,
              initialZoom: _zoom,
              minZoom: 8,
              maxZoom: 18,
              // Bam ra vung trong thi bo chon diem dang xem
              onTap: (_, __) => setState(() => _selectedIndex = null),
            ),
            children: [
              TileLayer(
                urlTemplate: '${AppConfig.serverOrigin}/tiles/{z}/{x}/{y}.png',
  userAgentPackageName: 'vn.blooddispatch.app',
  maxNativeZoom: 19,
              ),

              // Vong ban kinh tim kiem cua bac leo thang
              CircleLayer(
                circles: [
                  CircleMarker(
                    point: _hospital,
                    radius: widget.result.searchRadiusMeters,
                    useRadiusInMeter: true,
                    color: AppColors.primary.withValues(alpha: 0.06),
                    borderColor: AppColors.primary.withValues(alpha: 0.35),
                    borderStrokeWidth: 1.5,
                  ),
                ],
              ),

              MarkerLayer(
                markers: [
                  // Nguoi hien - ve truoc de nam duoi diem benh vien
                  for (int i = 0; i < donors.length; i++)
                    Marker(
                      point: LatLng(donors[i].latitude, donors[i].longitude),
                      width: 34,
                      height: 34,
                      child: _DonorPin(
                        index: i + 1,
                        selected: _selectedIndex == i,
                        onTap: () => setState(() => _selectedIndex = i),
                      ),
                    ),

                  Marker(
                    point: _hospital,
                    width: 44,
                    height: 44,
                    child: const _HospitalPin(),
                  ),
                ],
              ),
            ],
          ),

          // Chu thich o goc tren
          Positioned(
            top: AppSpacing.md,
            left: AppSpacing.lg,
            right: AppSpacing.lg,
            child: _Legend(
              hospitalName: widget.hospitalName,
              donorCount: donors.length,
              radiusKm: widget.result.searchRadiusMeters / 1000,
              escalationText: widget.result.escalationText,
            ),
          ),

          // The thong tin khi bam vao mot diem
          if (_selectedIndex != null)
            Positioned(
              left: AppSpacing.lg,
              right: AppSpacing.lg,
              bottom: AppSpacing.lg,
              child: _DonorSheet(
                index: _selectedIndex! + 1,
                donor: donors[_selectedIndex!],
                onClose: () => setState(() => _selectedIndex = null),
              ),
            ),
        ],
      ),
    );
  }
}

// =====================================================================
class _HospitalPin extends StatelessWidget {
  const _HospitalPin();

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: AppColors.primary,
        shape: BoxShape.circle,
        border: Border.all(color: AppColors.canvas, width: 3),
      ),
      child: const Icon(
        Icons.local_hospital,
        color: AppColors.onPrimary,
        size: 20,
      ),
    );
  }
}

// =====================================================================
class _DonorPin extends StatelessWidget {
  const _DonorPin({
    required this.index,
    required this.selected,
    required this.onTap,
  });

  final int index;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: onTap,
      child: Container(
        alignment: Alignment.center,
        decoration: BoxDecoration(
          color: selected ? AppColors.ink : AppColors.canvas,
          shape: BoxShape.circle,
          border: Border.all(
            color: selected ? AppColors.ink : AppColors.charcoal,
            width: 2,
          ),
        ),
        child: Text(
          '$index',
          style: AppText.buttonSm.copyWith(
            color: selected ? AppColors.onDark : AppColors.ink,
          ),
        ),
      ),
    );
  }
}

// =====================================================================
class _Legend extends StatelessWidget {
  const _Legend({
    required this.hospitalName,
    required this.donorCount,
    required this.radiusKm,
    required this.escalationText,
  });

  final String hospitalName;
  final int donorCount;
  final double radiusKm;
  final String escalationText;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        color: AppColors.canvas.withValues(alpha: 0.95),
        borderRadius: AppRadius.rMd,
        border: Border.all(color: AppColors.hairline),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              const Icon(Icons.local_hospital,
                  size: 16, color: AppColors.primary),
              const SizedBox(width: AppSpacing.xs),
              Expanded(
                child: Text(
                  hospitalName,
                  overflow: TextOverflow.ellipsis,
                  style: AppText.bodySmStrong,
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(
            '$donorCount người được chọn · bán kính '
            '${radiusKm.toStringAsFixed(0)} km',
            style: AppText.captionMd,
          ),
          Text(escalationText, style: AppText.captionSm),
        ],
      ),
    );
  }
}

// =====================================================================
class _DonorSheet extends StatelessWidget {
  const _DonorSheet({
    required this.index,
    required this.donor,
    required this.onClose,
  });

  final int index;
  final SelectedDonor donor;
  final VoidCallback onClose;

  @override
  Widget build(BuildContext context) {
    final int percent = (donor.predictedProbability * 100).round();
    final bool likely = percent >= 70;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(
        color: AppColors.canvas,
        borderRadius: AppRadius.rLg,
        border: Border.all(color: AppColors.hairline),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        mainAxisSize: MainAxisSize.min,
        children: [
          Row(
            children: [
              Container(
                width: 32,
                height: 32,
                alignment: Alignment.center,
                decoration: const BoxDecoration(
                  color: AppColors.ink,
                  shape: BoxShape.circle,
                ),
                child: Text(
                  '$index',
                  style: AppText.buttonSm.copyWith(color: AppColors.onDark),
                ),
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Text(donor.displayName, style: AppText.bodyStrong),
              ),
              Pill(text: donor.bloodGroupText,
                  background: AppColors.surfaceCard),
              const SizedBox(width: AppSpacing.xs),
              CircleIconButton(icon: Icons.close, onPressed: onClose),
            ],
          ),
          const SizedBox(height: AppSpacing.md),
          Text(donor.reason, style: AppText.bodySm),
          const SizedBox(height: AppSpacing.md),
          Wrap(
            spacing: AppSpacing.xs,
            runSpacing: AppSpacing.xs,
            children: [
              Pill(
                icon: Icons.place_outlined,
                text: '${donor.distanceKm.toStringAsFixed(1)} km',
                background: AppColors.surfaceCard,
              ),
              Pill(
                icon: Icons.directions_bike_outlined,
                text: '${donor.travelTimeMinutes} phút',
                background: AppColors.surfaceCard,
              ),
              Pill(
                icon: Icons.insights_outlined,
                text: '$percent%',
                background:
                    likely ? AppColors.successPale : AppColors.surfaceCard,
                foreground: likely ? AppColors.successDeep : AppColors.ink,
              ),
            ],
          ),
        ],
      ),
    );
  }
}