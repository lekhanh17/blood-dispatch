import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:latlong2/latlong.dart';

import '../core/api_client.dart';

// =====================================================================
// TIM DIA CHI -> TOA DO, goi GET /api/geocode/search?q=...
// Backend chuyen tiep sang Nominatim cua OpenStreetMap.
// =====================================================================

class GeocodeResult {
  const GeocodeResult({required this.displayName, required this.point});

  final String displayName;
  final LatLng point;

  factory GeocodeResult.fromJson(Map<String, dynamic> j) => GeocodeResult(
        displayName: (j['displayName'] ?? '') as String,
        point: LatLng(
          (j['latitude'] as num).toDouble(),
          (j['longitude'] as num).toDouble(),
        ),
      );
}

class GeocodeRepository {
  Dio get _dio => ApiClient.instance.dio;

  /// [near] la tam ban do dang xem: backend uu tien ket qua quanh do.
  Future<List<GeocodeResult>> search(String query, {LatLng? near}) async {
    final res = await _dio.get(
      '/geocode/search',
      queryParameters: {
        'q': query,
        if (near != null) 'lat': near.latitude,
        if (near != null) 'lng': near.longitude,
      },
    );

    if (res.statusCode != 200) {
      throw Exception(readErrorMessage(res, 'Không tìm được địa chỉ'));
    }

    return (res.data as List)
        .map((e) => GeocodeResult.fromJson(e as Map<String, dynamic>))
        .toList();
  }
}

final geocodeRepositoryProvider = Provider((ref) => GeocodeRepository());