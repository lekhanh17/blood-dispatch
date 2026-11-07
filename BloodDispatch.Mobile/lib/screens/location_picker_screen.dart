import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:latlong2/latlong.dart';

import '../core/app_config.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../providers/geocode_provider.dart';

// =====================================================================
// CHON VI TRI TREN BAN DO
//
// Hai cach dat ghim:
//   1. Go dia chi vao o tim kiem -> chon ket qua -> ban do bay toi do
//   2. Keo ban do: ghim co dinh o giua man hinh, keo de dat ghim vao
//      dung nha minh (dung de tinh chinh sau khi tim)
//
// Gui kem tam ban do de backend uu tien ket qua o gan (go "Dien Bien
// Phu" khi dang xem TP.HCM se ra con duong, khong ra tinh Dien Bien).
//
// Chi tim khi bam nut / Enter, KHONG tim theo tung phim go: Nominatim
// cam goi lien tuc kieu goi y tu dong (toi da 1 yeu cau moi giay).
//
// Khong dung GPS: GPS cua may ao mac dinh o My, demo se sai vi tri.
// Tra ve LatLng qua Navigator.pop.
// =====================================================================

class LocationPickerScreen extends ConsumerStatefulWidget {
  const LocationPickerScreen({super.key, this.initial});

  final LatLng? initial;

  @override
  ConsumerState<LocationPickerScreen> createState() =>
      _LocationPickerScreenState();
}

class _LocationPickerScreenState extends ConsumerState<LocationPickerScreen> {
  /// Trung tam TP. Ho Chi Minh, dung khi chua chon lan nao
  static const LatLng _defaultCenter = LatLng(10.7769, 106.7009);

  static const double _minZoom = 8;
  static const double _maxZoom = 18;

  final MapController _map = MapController();
  final TextEditingController _query = TextEditingController();

  bool _searching = false;
  List<GeocodeResult>? _results;
  String? _searchError;

  @override
  void dispose() {
    _map.dispose();
    _query.dispose();
    super.dispose();
  }

  void _zoom(double delta) {
    final double z = (_map.camera.zoom + delta).clamp(_minZoom, _maxZoom);
    _map.move(_map.camera.center, z);
  }

  Future<void> _search() async {
    final String q = _query.text.trim();
    if (q.length < 3) {
      setState(() {
        _results = null;
        _searchError = 'Nhập ít nhất 3 ký tự để tìm';
      });
      return;
    }

    FocusScope.of(context).unfocus();
    setState(() {
      _searching = true;
      _searchError = null;
      _results = null;
    });

    try {
      final List<GeocodeResult> found =
          await ref
              .read(geocodeRepositoryProvider)
              .search(q, near: _map.camera.center);

      if (!mounted) return;
      setState(() {
        _searching = false;
        _results = found;
        if (found.isEmpty) {
          _searchError = 'Không tìm thấy. Thử ghi rõ hơn, '
              'ví dụ thêm tên quận hoặc thành phố.';
        }
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _searching = false;
        _searchError = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  void _choose(GeocodeResult r) {
    _map.move(r.point, 17);
    setState(() {
      _results = null;
      _searchError = null;
    });
  }

  void _clear() {
    _query.clear();
    setState(() {
      _results = null;
      _searchError = null;
    });
  }

  @override
  Widget build(BuildContext context) {
    final List<GeocodeResult>? results = _results;
    final bool showPanel =
        (results != null && results.isNotEmpty) || _searchError != null;

    return Scaffold(
      appBar: AppBar(title: const Text('Chọn vị trí nhà')),

      bottomNavigationBar: BottomActionBar(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Text(
              'Kéo bản đồ để chỉnh ghim vào đúng nhà bạn',
              style: AppText.captionSm,
            ),
            const SizedBox(height: AppSpacing.sm),
            AppButton(
              label: 'Dùng vị trí này',
              expand: true,
              onPressed: () => Navigator.of(context).pop(_map.camera.center),
            ),
          ],
        ),
      ),

      body: Stack(
        children: [
          FlutterMap(
            mapController: _map,
            options: MapOptions(
              initialCenter: widget.initial ?? _defaultCenter,
              initialZoom: 15,
              minZoom: _minZoom,
              maxZoom: _maxZoom,
              // Cham vao ban do thi dong danh sach ket qua
              onTap: (_, __) {
                if (showPanel) {
                  setState(() {
                    _results = null;
                    _searchError = null;
                  });
                }
              },
            ),
            children: [
              TileLayer(
                urlTemplate: '${AppConfig.serverOrigin}/tiles/{z}/{x}/{y}.png',
                userAgentPackageName: 'vn.blooddispatch.app',
                maxNativeZoom: 19,
              ),
            ],
          ),

          // Ghim co dinh o tam. Dich len nua chieu cao de mui ghim
          // cham dung tam ban do.
          const IgnorePointer(
            child: Center(
              child: Padding(
                padding: EdgeInsets.only(bottom: 44),
                child: Icon(Icons.location_on, size: 44, color: AppColors.primary),
              ),
            ),
          ),

          // ---- O tim kiem + danh sach ket qua ----
          Positioned(
            top: AppSpacing.lg,
            left: AppSpacing.lg,
            right: AppSpacing.lg,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                _SearchBar(
                  controller: _query,
                  searching: _searching,
                  onSearch: _search,
                  onClear: _clear,
                ),
                if (showPanel) ...[
                  const SizedBox(height: AppSpacing.sm),
                  _ResultPanel(
                    results: results ?? const [],
                    error: _searchError,
                    onChoose: _choose,
                  ),
                ],
              ],
            ),
          ),

          // ---- Nut phong to / thu nho (an khi dang hien ket qua) ----
          if (!showPanel)
            Positioned(
              top: 84,
              right: AppSpacing.lg,
              child: Column(
                children: [
                  CircleIconButton(
                    icon: Icons.add,
                    tooltip: 'Phóng to',
                    onPressed: () => _zoom(1),
                  ),
                  const SizedBox(height: AppSpacing.sm),
                  CircleIconButton(
                    icon: Icons.remove,
                    tooltip: 'Thu nhỏ',
                    onPressed: () => _zoom(-1),
                  ),
                ],
              ),
            ),

          Positioned(
            right: AppSpacing.sm,
            bottom: AppSpacing.sm,
            child: Text('© OpenStreetMap contributors', style: AppText.captionSm),
          ),
        ],
      ),
    );
  }
}

// =====================================================================
class _SearchBar extends StatelessWidget {
  const _SearchBar({
    required this.controller,
    required this.searching,
    required this.onSearch,
    required this.onClear,
  });

  final TextEditingController controller;
  final bool searching;
  final VoidCallback onSearch;
  final VoidCallback onClear;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.only(left: AppSpacing.lg, right: AppSpacing.xxs),
        decoration: BoxDecoration(
          color: AppColors.canvas,
          borderRadius: AppRadius.rFull,
          border: Border.all(color: AppColors.hairline),
        ),
        child: Row(
          children: [
            Expanded(
              child: TextField(
                controller: controller,
                style: AppText.bodyMd,
                textInputAction: TextInputAction.search,
                onSubmitted: (_) => onSearch(),
                decoration: InputDecoration(
                  hintText: 'Tìm địa chỉ, vd. 568 Lê Văn Việt',
                  hintStyle: AppText.bodyMd.copyWith(color: AppColors.ash),
                  border: InputBorder.none,
                  enabledBorder: InputBorder.none,
                  focusedBorder: InputBorder.none,
                  filled: false,
                  isDense: true,
                  contentPadding:
                      const EdgeInsets.symmetric(vertical: AppSpacing.md),
                ),
              ),
            ),
            ValueListenableBuilder<TextEditingValue>(
              valueListenable: controller,
              builder: (_, TextEditingValue v, __) => v.text.isEmpty
                  ? const SizedBox.shrink()
                  : IconButton(
                      tooltip: 'Xoá',
                      icon: const Icon(Icons.close, size: 20, color: AppColors.mute),
                      onPressed: onClear,
                    ),
            ),
            searching
                ? const Padding(
                    padding: EdgeInsets.all(AppSpacing.md),
                    child: SizedBox(
                      width: 20,
                      height: 20,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: AppColors.ink,
                      ),
                    ),
                  )
                : IconButton(
                    tooltip: 'Tìm',
                    icon: const Icon(Icons.search, size: 22, color: AppColors.ink),
                    onPressed: onSearch,
                  ),
          ],
        ),
      );
}

class _ResultPanel extends StatelessWidget {
  const _ResultPanel({
    required this.results,
    required this.error,
    required this.onChoose,
  });

  final List<GeocodeResult> results;
  final String? error;
  final ValueChanged<GeocodeResult> onChoose;

  @override
  Widget build(BuildContext context) => Container(
        constraints: const BoxConstraints(maxHeight: 320),
        decoration: BoxDecoration(
          color: AppColors.canvas,
          borderRadius: AppRadius.rMd,
          border: Border.all(color: AppColors.hairline),
        ),
        child: error != null
            ? Padding(
                padding: const EdgeInsets.all(AppSpacing.lg),
                child: Text(error!, style: AppText.bodySm),
              )
            : ListView.separated(
                shrinkWrap: true,
                padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs),
                itemCount: results.length,
                separatorBuilder: (_, __) => const Divider(
                  height: 1,
                  indent: AppSpacing.lg,
                  endIndent: AppSpacing.lg,
                ),
                itemBuilder: (_, int i) {
                  final GeocodeResult r = results[i];
                  return InkWell(
                    onTap: () => onChoose(r),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: AppSpacing.lg,
                        vertical: AppSpacing.md,
                      ),
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          const Padding(
                            padding: EdgeInsets.only(top: 2),
                            child: Icon(Icons.place_outlined,
                                size: 18, color: AppColors.mute),
                          ),
                          const SizedBox(width: AppSpacing.md),
                          Expanded(
                            child: Text(
                              r.displayName,
                              style: AppText.bodySm,
                              maxLines: 3,
                              overflow: TextOverflow.ellipsis,
                            ),
                          ),
                        ],
                      ),
                    ),
                  );
                },
              ),
      );
}