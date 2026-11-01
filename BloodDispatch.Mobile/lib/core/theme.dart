import 'package:flutter/material.dart';
import 'package:google_fonts/google_fonts.dart';

import 'design_tokens.dart';

// =====================================================================
// THEME TOAN UNG DUNG - dung tu design_tokens.dart
//
// Hai diem tat ca Material 3 mac dinh lam sai so voi he thiet ke:
//   - surfaceTint: M3 to hong nen AppBar khi cuon. Tat di.
//   - Hieu ung gon song (ripple): he thiet ke dung doi mau nen khi nhan,
//     khong dung song lan. Tat bang NoSplash.
// =====================================================================

class AppTheme {
  AppTheme._();

  static OutlineInputBorder _outline(Color color, double width) =>
      OutlineInputBorder(
        borderRadius: AppRadius.rMd,
        borderSide: BorderSide(color: color, width: width),
      );

  static ThemeData build() {
    final ColorScheme scheme =
        ColorScheme.fromSeed(seedColor: AppColors.primary).copyWith(
      primary: AppColors.primary,
      onPrimary: AppColors.onPrimary,
      secondary: AppColors.ink,
      onSecondary: AppColors.onDark,
      surface: AppColors.canvas,
      onSurface: AppColors.ink,
      onSurfaceVariant: AppColors.mute,
      error: AppColors.error,
      onError: AppColors.onPrimary,
      outline: AppColors.ash,
      outlineVariant: AppColors.hairline,
      surfaceTint: Colors.transparent,
    );

    final TextTheme textTheme = GoogleFonts.interTextTheme().apply(
      bodyColor: AppColors.body,
      displayColor: AppColors.ink,
    );

    return ThemeData(
      useMaterial3: true,
      colorScheme: scheme,
      textTheme: textTheme,
      scaffoldBackgroundColor: AppColors.canvas,

      splashFactory: NoSplash.splashFactory,
      highlightColor: Colors.transparent,
      hoverColor: Colors.transparent,

      iconTheme: const IconThemeData(color: AppColors.ink),

      dividerTheme: const DividerThemeData(
        color: AppColors.hairline,
        thickness: 1,
        space: 1,
      ),

      // primary-nav: nen trang, chu den, cao 64, mot duong ke mong phia duoi
      appBarTheme: AppBarTheme(
        backgroundColor: AppColors.canvas,
        foregroundColor: AppColors.ink,
        elevation: 0,
        scrolledUnderElevation: 0,
        surfaceTintColor: Colors.transparent,
        centerTitle: false,
        toolbarHeight: 64,
        titleTextStyle: AppText.headingMd,
        shape: const Border(bottom: BorderSide(color: AppColors.hairline)),
      ),

      // text-input: nen trang, vien 1px mau ash, bo goc 16, cao ~44
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: AppColors.canvas,
        isDense: true,
        contentPadding:
            const EdgeInsets.symmetric(horizontal: 15, vertical: 11),
        hintStyle: AppText.bodyMd.copyWith(color: AppColors.ash),
        border: _outline(AppColors.ash, 1),
        enabledBorder: _outline(AppColors.ash, 1),
        focusedBorder: _outline(AppColors.ink, 2),
        errorBorder: _outline(AppColors.error, 1),
        focusedErrorBorder: _outline(AppColors.error, 2),
        prefixIconColor: AppColors.mute,
        suffixIconColor: AppColors.mute,
      ),

      // Thanh truot dung mau muc, khong dung do - do khong phai la hanh dong
      sliderTheme: SliderThemeData(
        trackHeight: 4,
        activeTrackColor: AppColors.ink,
        inactiveTrackColor: AppColors.secondaryBg,
        thumbColor: AppColors.ink,
        overlayColor: AppColors.ink.withValues(alpha: 0.08),
        activeTickMarkColor: Colors.transparent,
        inactiveTickMarkColor: Colors.transparent,
        valueIndicatorColor: AppColors.ink,
        valueIndicatorTextStyle:
            AppText.buttonSm.copyWith(color: AppColors.onDark),
      ),

      progressIndicatorTheme: const ProgressIndicatorThemeData(
        color: AppColors.ink,
        linearTrackColor: AppColors.secondaryBg,
        circularTrackColor: Colors.transparent,
      ),

      // Nut noi la nut hanh dong chinh cua man hinh -> mau do, khong bong
      floatingActionButtonTheme: FloatingActionButtonThemeData(
        backgroundColor: AppColors.primary,
        foregroundColor: AppColors.onPrimary,
        elevation: 0,
        focusElevation: 0,
        hoverElevation: 0,
        highlightElevation: 0,
        disabledElevation: 0,
        shape: const RoundedRectangleBorder(borderRadius: AppRadius.rMd),
        extendedTextStyle: AppText.buttonMd,
      ),

      snackBarTheme: SnackBarThemeData(
        backgroundColor: AppColors.surfaceDark,
        contentTextStyle: AppText.bodySm.copyWith(color: AppColors.onDark),
        shape: const RoundedRectangleBorder(borderRadius: AppRadius.rMd),
        behavior: SnackBarBehavior.floating,
        elevation: 0,
      ),

      tooltipTheme: TooltipThemeData(
        decoration: const BoxDecoration(
          color: AppColors.surfaceDark,
          borderRadius: AppRadius.rSm,
        ),
        textStyle: AppText.captionMd.copyWith(color: AppColors.onDark),
      ),

      textSelectionTheme: TextSelectionThemeData(
        cursorColor: AppColors.ink,
        selectionColor: AppColors.focusOuter.withValues(alpha: 0.25),
        selectionHandleColor: AppColors.ink,
      ),
    );
  }
}