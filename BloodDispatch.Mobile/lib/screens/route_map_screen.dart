import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:latlong2/latlong.dart';

import '../core/app_config.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';

// =====================================================================
// MAN CHI DUONG - tu nha nguoi hien den benh vien.
//
// Tuyen duong lay tu OSRM qua backend (GET /api/routes). Man nay CHI
// hien thi: khong doi khoang cach, thoi gian ma bo giai da dung de chon
// nguoi. Thoi gian cua OSRM chua tinh ket xe nen chi de tham khao.
//
// Anh nen ban do dung chung duong /tiles/... cua backend nhu man ban do
// nguoi hien. OSRM loi hoac mat mang thi van hien hai diem va bao loi,
// nguoi dung bam "Thu lai".
// =====================================================================

class RouteMapScreen extends ConsumerStatefulWidget {
  const RouteMapScreen({
    super.key,
    required this.call,
    required this.fromLatitude,
    required this.fromLongitude,
  });

  /// Loi goi dang xem. Bat buoc co toa do benh vien (hasHospitalLocation).
  final PendingCall call;

  /// Toa do nha nguoi hien, lay tu ho so.
  final double fromLatitude;
  final double fromLongitude;

  @override
  ConsumerState<RouteMapScreen> createState() => _RouteMapScreenState();
}

class _RouteMapScreenState extends ConsumerState<RouteMapScreen> {
  static const double _minZoom = 8;
  static const double _maxZoom = 18;

  final MapController _map = MapController();

  bool _mapReady = false;
  bool _loading = true;
  RouteInfo? _route;
  String? _error;

  LatLng get _home => LatLng(widget.fromLatitude, widget.fromLongitude);

  LatLng get _hospital => LatLng(
        widget.call.hospitalLatitude!,
        widget.call.hospitalLongitude!,
      );

  List<LatLng> get _routePoints => _route == null
      ? const <LatLng>[]
      : _route!.points.map((p) => LatLng(p[0], p[1])).toList();

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _map.dispose();
    super.dispose();
  }

  // -------------------------------------------------------------------
  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });

    try {
      final RouteInfo route = await ref.read(donorRepositoryProvider).fetchRoute(
            fromLat: widget.fromLatitude,
            fromLng: widget.fromLongitude,
            toLat: _hospital.latitude,
            toLng: _hospital.longitude,
          );
      if (!mounted) return;
      setState(() {
        _route = route;
        _loading = false;
      });
      _fitAll();
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e.toString().replaceFirst('Exception: ', '');
        _loading = false;
      });
    }
  }

  /// Dua ca tuyen duong (hoac hai diem neu chua co tuyen) vao man hinh.
  void _fitAll() {
    if (!_mapReady) return;
    final List<LatLng> pts = <LatLng>[_home, _hospital, ..._routePoints];
    _map.fitCamera(CameraFit.coordinates(
      coordinates: pts,
      padding: const EdgeInsets.fromLTRB(48, 48, 48, 200),
      maxZoom: 16,
    ));
  }

  void _zoomBy(double delta) {
    final MapCamera camera = _map.camera;
    final double next = (camera.zoom + delta).clamp(_minZoom, _maxZoom);
    _map.move(camera.center, next);
  }

  // -------------------------------------------------------------------
  @override
  Widget build(BuildContext context) {
    final List<LatLng> routePoints = _routePoints;

    return Scaffold(
      appBar: AppBar(title: const Text('Chỉ đường')),
      body: Stack(
        children: [
          FlutterMap(
            mapController: _map,
            options: MapOptions(
              initialCameraFit: CameraFit.coordinates(
                coordinates: <LatLng>[_home, _hospital],
                padding: const EdgeInsets.fromLTRB(48, 48, 48, 200),
                maxZoom: 16,
              ),
              minZoom: _minZoom,
              maxZoom: _maxZoom,
              onMapReady: () {
                _mapReady = true;
                if (_route != null) _fitAll();
              },
            ),
            children: [
              TileLayer(
                urlTemplate: '${AppConfig.serverOrigin}/tiles/{z}/{x}/{y}.png',
                userAgentPackageName: 'vn.blooddispatch.app',
                maxNativeZoom: 19,
              ),

              if (routePoints.length >= 2)
                PolylineLayer(
                  polylines: [
                    Polyline(
                      points: routePoints,
                      strokeWidth: 5,
                      color: AppColors.primary,
                      borderStrokeWidth: 2,
                      borderColor: AppColors.canvas,
                    ),
                  ],
                ),

              MarkerLayer(
                markers: [
                  Marker(
                    point: _home,
                    width: 40,
                    height: 40,
                    child: const _HomePin(),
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

          // Nut phong to, thu nho, xem toan tuyen
          Positioned(
            top: AppSpacing.md,
            right: AppSpacing.lg,
            child: Column(
              children: [
                _MapButton(
                  icon: Icons.add,
                  tooltip: 'Phóng to',
                  onTap: () => _zoomBy(1),
                ),
                const SizedBox(height: AppSpacing.sm),
                _MapButton(
                  icon: Icons.remove,
                  tooltip: 'Thu nhỏ',
                  onTap: () => _zoomBy(-1),
                ),
                const SizedBox(height: AppSpacing.lg),
                _MapButton(
                  icon: Icons.fit_screen_outlined,
                  tooltip: 'Xem toàn tuyến',
                  onTap: _fitAll,
                ),
              ],
            ),
          ),

          // Ghi nguon - giay phep ODbL cua OpenStreetMap bat buoc phai co
          const Positioned(
            left: AppSpacing.sm,
            top: AppSpacing.sm,
            child: _Attribution(),
          ),

          // The thong tin tuyen duong o duoi
          Positioned(
            left: AppSpacing.lg,
            right: AppSpacing.lg,
            bottom: AppSpacing.lg,
            child: _RouteSheet(
              call: widget.call,
              loading: _loading,
              route: _route,
              error: _error,
              onRetry: _load,
            ),
          ),
        ],
      ),
    );
  }
}

// =====================================================================
class _RouteSheet extends StatelessWidget {
  const _RouteSheet({
    required this.call,
    required this.loading,
    required this.route,
    required this.error,
    required this.onRetry,
  });

  final PendingCall call;
  final bool loading;
  final RouteInfo? route;
  final String? error;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final RouteInfo? r = route;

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
              const Icon(Icons.local_hospital,
                  size: 18, color: AppColors.primary),
              const SizedBox(width: AppSpacing.xs),
              Expanded(
                child: Text(
                  call.hospitalName,
                  overflow: TextOverflow.ellipsis,
                  style: AppText.bodyStrong,
                ),
              ),
            ],
          ),
          if (call.hospitalAddress.isNotEmpty) ...[
            const SizedBox(height: 2),
            Text(call.hospitalAddress, style: AppText.captionSm),
          ],
          const SizedBox(height: AppSpacing.md),

          if (loading)
            Row(
              children: [
                const SizedBox(
                  width: 16,
                  height: 16,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
                const SizedBox(width: AppSpacing.sm),
                Text('Đang tìm tuyến đường...', style: AppText.captionMd),
              ],
            )
          else if (r != null) ...[
            Wrap(
              spacing: AppSpacing.xs,
              runSpacing: AppSpacing.xs,
              children: [
                Pill(
                  icon: Icons.route_outlined,
                  text: '${r.distanceKm.toStringAsFixed(1)} km',
                  background: AppColors.surfaceCard,
                ),
                Pill(
                  icon: Icons.schedule,
                  text: 'khoảng ${r.durationMinutes} phút',
                  background: AppColors.surfaceCard,
                ),
              ],
            ),
            const SizedBox(height: AppSpacing.xs),
            Text(
              'Thời gian chưa tính kẹt xe, chỉ để tham khảo.',
              style: AppText.captionSm,
            ),
          ] else ...[
            Text(
              error ?? 'Không lấy được tuyến đường',
              style: AppText.captionMd.copyWith(color: AppColors.error),
            ),
            const SizedBox(height: AppSpacing.sm),
            AppButton(
              label: 'Thử lại',
              variant: AppButtonVariant.secondary,
              onPressed: onRetry,
            ),
          ],
        ],
      ),
    );
  }
}

// =====================================================================
/// Nut tron nen trang vien mong - noi ro tren nen ban do nhieu mau.
class _MapButton extends StatelessWidget {
  const _MapButton({
    required this.icon,
    required this.tooltip,
    required this.onTap,
  });

  final IconData icon;
  final String tooltip;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Tooltip(
      message: tooltip,
      child: DecoratedBox(
        decoration: BoxDecoration(
          shape: BoxShape.circle,
          border: Border.all(color: AppColors.hairline),
        ),
        child: Pressable(
          onTap: onTap,
          color: AppColors.canvas,
          pressedColor: AppColors.surfaceCard,
          borderRadius: AppRadius.rFull,
          child: SizedBox(
            width: 44,
            height: 44,
            child: Center(child: Icon(icon, size: 22, color: AppColors.ink)),
          ),
        ),
      ),
    );
  }
}

// =====================================================================
class _Attribution extends StatelessWidget {
  const _Attribution();

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
      decoration: BoxDecoration(
        color: AppColors.canvas.withValues(alpha: 0.85),
        borderRadius: AppRadius.rSm,
      ),
      child: Text(
        '© OpenStreetMap contributors · OSRM',
        style: AppText.captionSm.copyWith(fontSize: 10),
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
class _HomePin extends StatelessWidget {
  const _HomePin();

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: AppColors.ink,
        shape: BoxShape.circle,
        border: Border.all(color: AppColors.canvas, width: 3),
      ),
      child: const Icon(
        Icons.home_outlined,
        color: AppColors.onDark,
        size: 18,
      ),
    );
  }
}