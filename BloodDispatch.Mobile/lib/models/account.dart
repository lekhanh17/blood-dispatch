// =====================================================================
// Ho so tai khoan dang dang nhap.
//
// Khac voi DonorProfileDto: ho so NGUOI HIEN mang thong tin y te doc tu
// bang Donors; ho so TAI KHOAN mang danh tinh dang nhap doc tu AspNetUsers.
// Mot dieu phoi vien thuan tuy khong he co ban ghi Donor nao.
// =====================================================================

class Account {
  final String userId;
  final String fullName;
  final String email;
  final String? phoneNumber;
  final String? avatarUrl;
  final String? hospitalId;
  final String? hospitalName;
  final List<String> roles;
  final DateTime createdAt;
  final bool hasDonorProfile;

  const Account({
    required this.userId,
    required this.fullName,
    required this.email,
    required this.phoneNumber,
    required this.avatarUrl,
    required this.hospitalId,
    required this.hospitalName,
    required this.roles,
    required this.createdAt,
    required this.hasDonorProfile,
  });

  bool get isDispatcher => roles.contains('Dispatcher') || roles.contains('Admin');

  /// Chu cai dau de hien thay anh khi chua dat anh dai dien.
  String get initial =>
      fullName.trim().isEmpty ? '?' : fullName.trim()[0].toUpperCase();

  String get roleText => roles
      .map((r) => switch (r) {
            'Dispatcher' => 'Điều phối viên',
            'Admin' => 'Quản trị viên',
            'Donor' => 'Người hiến máu',
            _ => r,
          })
      .join(' · ');

  factory Account.fromJson(Map<String, dynamic> j) => Account(
        userId: j['userId'] as String,
        fullName: (j['fullName'] ?? '') as String,
        email: (j['email'] ?? '') as String,
        phoneNumber: j['phoneNumber'] as String?,
        avatarUrl: j['avatarUrl'] as String?,
        hospitalId: j['hospitalId'] as String?,
        hospitalName: j['hospitalName'] as String?,
        roles: ((j['roles'] ?? []) as List).map((e) => e as String).toList(),
        createdAt:
            DateTime.tryParse((j['createdAt'] ?? '') as String) ?? DateTime.now(),
        hasDonorProfile: (j['hasDonorProfile'] ?? false) as bool,
      );
}