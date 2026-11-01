import 'package:flutter/material.dart';
import 'package:google_fonts/google_fonts.dart';

// =====================================================================
// DESIGN TOKENS
//
// Chuyen nguyen van tu tai lieu thiet ke sang Dart. Moi man hinh chi lay
// mau, bo goc, khoang cach, kieu chu tu day - khong viet so tay.
//
// Ba nguyen tac cot loi cua he thiet ke:
//   1. Mau do CHI danh cho nut hanh dong chinh va logo. Khong trang tri.
//   2. Ba gia tri bo goc: 16 (hau het), 32 (khoi lon), tron (chip, nut tron).
//   3. Khong do bong tren the. Phan cap bang co chu va do dam, khong bang mau.
// =====================================================================

class AppColors {
  AppColors._();

  // --- Thuong hieu: chi cho nut chinh va logo ---
  static const Color primary = Color(0xFFE60023);
  static const Color primaryPressed = Color(0xFFCC001F);
  static const Color onPrimary = Color(0xFFFFFFFF);

  /// Do thuong hieu pha 10% tren nen trang. Dung cho o nhom mau:
  /// van goi lien tuong toi mau nhung khong phai khoi do dac, nen
  /// khong tranh vai tro voi nut hanh dong chinh.
  static const Color primaryTint = Color(0xFFFCE6E9);

  // --- Chu ---
  static const Color ink = Color(0xFF000000);
  static const Color body = Color(0xFF33332E);
  static const Color charcoal = Color(0xFF262622);
  static const Color mute = Color(0xFF62625B);
  static const Color ash = Color(0xFF91918C);
  static const Color stone = Color(0xFFC8C8C1);

  // --- Be mat ---
  static const Color canvas = Color(0xFFFFFFFF);
  static const Color surfaceSoft = Color(0xFFFBFBF9);
  static const Color surfaceCard = Color(0xFFF6F6F3);
  static const Color secondaryBg = Color(0xFFE5E5E0);
  static const Color secondaryPressed = Color(0xFFC8C8C1);
  static const Color surfaceDark = Color(0xFF262622);
  static const Color hairline = Color(0xFFDADAD3);
  static const Color onDark = Color(0xFFFFFFFF);
  static const Color onDarkMute = Color(0xB3FFFFFF); // trang 70%

  // --- Ngu nghia ---
  static const Color error = Color(0xFF9E0A0A);
  static const Color successDeep = Color(0xFF103C25);
  static const Color successPale = Color(0xFFC7F0DA);
  static const Color focusOuter = Color(0xFF435EE5);
}

class AppRadius {
  AppRadius._();

  static const double sm = 8; // chi dung cho tooltip
  static const double md = 16;
  static const double lg = 32;
  static const double full = 9999;

  static const BorderRadius rSm = BorderRadius.all(Radius.circular(sm));
  static const BorderRadius rMd = BorderRadius.all(Radius.circular(md));
  static const BorderRadius rLg = BorderRadius.all(Radius.circular(lg));
  static const BorderRadius rFull = BorderRadius.all(Radius.circular(full));
}

class AppSpacing {
  AppSpacing._();

  static const double xxs = 4;
  static const double xs = 6;
  static const double sm = 8; // khoang cach giua cac the trong danh sach
  static const double md = 12;
  static const double lg = 16;
  static const double xl = 24;
  static const double xxl = 32; // khoang cach giua cac khoi tren di dong
}

// =====================================================================
// KIEU CHU
// Pin Sans la font doc quyen. Tai lieu de xuat Inter lam ban thay the
// gan nhat (sai lech duoi 3% o co chu than bai). Inter ho tro day du
// dau tieng Viet.
// =====================================================================

class AppText {
  AppText._();

  static TextStyle _inter(
    double size,
    FontWeight weight,
    double height, {
    double letterSpacing = 0,
    Color color = AppColors.ink,
  }) =>
      GoogleFonts.inter(
        fontSize: size,
        fontWeight: weight,
        height: height,
        letterSpacing: letterSpacing,
        color: color,
      );

  // Tieu de: chu dam, gian chu am o co lon la mot phan giong thuong hieu
  static final TextStyle headingXl =
      _inter(28, FontWeight.w700, 1.2, letterSpacing: -1.2);
  static final TextStyle headingLg = _inter(22, FontWeight.w600, 1.25);
  static final TextStyle headingMd = _inter(18, FontWeight.w600, 1.3);

  // Than bai
  static final TextStyle bodyMd =
      _inter(16, FontWeight.w400, 1.4, color: AppColors.body);
  static final TextStyle bodyStrong = _inter(16, FontWeight.w600, 1.4);
  static final TextStyle bodySm =
      _inter(14, FontWeight.w400, 1.4, color: AppColors.body);
  static final TextStyle bodySmStrong = _inter(14, FontWeight.w700, 1.4);

  // Chu thich
  static final TextStyle captionMd =
      _inter(12, FontWeight.w500, 1.5, color: AppColors.mute);
  static final TextStyle captionSm =
      _inter(12, FontWeight.w400, 1.4, color: AppColors.mute);

  // Nut
  static final TextStyle buttonMd = _inter(14, FontWeight.w700, 1.0);
  static final TextStyle buttonSm = _inter(12, FontWeight.w700, 1.0);
}

// =====================================================================
// MUC DO UU TIEN
//
// He thiet ke cam dung mau de trang tri. Chi muc "Nguy kich" dung mau
// loi (error) vi do la canh bao that su; hai muc con lai phan biet bang
// do dam cua chu den.
// =====================================================================

class PriorityStyle {
  PriorityStyle._();

  static String label(String priority) => switch (priority) {
        'Critical' => 'Nguy kịch',
        'Urgent' => 'Khẩn cấp',
        _ => 'Thường',
      };

  static Color color(String priority) => switch (priority) {
        'Critical' => AppColors.error,
        'Urgent' => AppColors.ink,
        _ => AppColors.mute,
      };
}