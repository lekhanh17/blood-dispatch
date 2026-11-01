import 'package:flutter/material.dart';

import 'design_tokens.dart';

// =====================================================================
// CAC THANH PHAN GIAO DIEN DUNG CHUNG
// Moi lop tuong ung mot "component" trong tai lieu thiet ke.
// =====================================================================

/// Thoi gian con lai dang ngan gon: "2g 15p", "40p", hoac "Quá hạn".
String formatRemaining(int minutes) {
  if (minutes <= 0) return 'Quá hạn';
  final int h = minutes ~/ 60;
  final int m = minutes % 60;
  return h > 0 ? '${h}g ${m}p' : '${m}p';
}

// ---------------------------------------------------------------------
/// Be mat bam duoc. He thiet ke khong dung hieu ung gon song: khi nhan,
/// nen chi chuyen sang mau dam hon mot bac (vd surfaceCard -> secondaryBg).
class Pressable extends StatefulWidget {
  const Pressable({
    super.key,
    required this.child,
    this.onTap,
    this.color = AppColors.surfaceCard,
    this.pressedColor = AppColors.secondaryBg,
    this.borderRadius = AppRadius.rMd,
    this.padding = EdgeInsets.zero,
  });

  final Widget child;
  final VoidCallback? onTap;
  final Color color;
  final Color pressedColor;
  final BorderRadius borderRadius;
  final EdgeInsetsGeometry padding;

  @override
  State<Pressable> createState() => _PressableState();
}

class _PressableState extends State<Pressable> {
  bool _down = false;

  void _setDown(bool value) {
    if (widget.onTap == null || _down == value) return;
    setState(() => _down = value);
  }

  @override
  Widget build(BuildContext context) {
    return Semantics(
      button: widget.onTap != null,
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTapDown: (_) => _setDown(true),
        onTapUp: (_) => _setDown(false),
        onTapCancel: () => _setDown(false),
        onTap: widget.onTap,
        child: AnimatedContainer(
          duration: const Duration(milliseconds: 90),
          padding: widget.padding,
          decoration: BoxDecoration(
            color: _down ? widget.pressedColor : widget.color,
            borderRadius: widget.borderRadius,
          ),
          child: widget.child,
        ),
      ),
    );
  }
}

// ---------------------------------------------------------------------
enum AppButtonVariant { primary, secondary }

/// button-primary (do) va button-secondary (xam kem).
/// Cao 40, bo goc 16, chu 14 dam. Bi vo hieu thi nen kem, chu mau ash.
class AppButton extends StatelessWidget {
  const AppButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.icon,
    this.variant = AppButtonVariant.primary,
    this.loading = false,
    this.expand = false,
  });

  final String label;
  final VoidCallback? onPressed;
  final IconData? icon;
  final AppButtonVariant variant;
  final bool loading;
  final bool expand;

  @override
  Widget build(BuildContext context) {
    final (Color bg, Color bgPressed, Color fg) = switch (variant) {
      AppButtonVariant.primary =>
        (AppColors.primary, AppColors.primaryPressed, AppColors.onPrimary),
      AppButtonVariant.secondary =>
        (AppColors.secondaryBg, AppColors.secondaryPressed, AppColors.ink),
    };

    final ButtonStyle style = ButtonStyle(
      backgroundColor: WidgetStateProperty.resolveWith<Color>((states) {
        if (states.contains(WidgetState.disabled)) return AppColors.surfaceCard;
        if (states.contains(WidgetState.pressed)) return bgPressed;
        return bg;
      }),
      foregroundColor: WidgetStateProperty.resolveWith<Color>(
        (states) => states.contains(WidgetState.disabled) ? AppColors.ash : fg,
      ),
      // Phai dat rieng: mac dinh FilledButton to bieu tuong mau onPrimary
      // (trang), se lam bieu tuong bien mat tren nut phu nen xam.
      iconColor: WidgetStateProperty.resolveWith<Color>(
        (states) => states.contains(WidgetState.disabled) ? AppColors.ash : fg,
      ),
      overlayColor: const WidgetStatePropertyAll<Color>(Colors.transparent),
      elevation: const WidgetStatePropertyAll<double>(0),
      shadowColor: const WidgetStatePropertyAll<Color>(Colors.transparent),
      minimumSize: const WidgetStatePropertyAll<Size>(Size(64, 40)),
      padding: const WidgetStatePropertyAll<EdgeInsetsGeometry>(
        EdgeInsets.symmetric(horizontal: 14, vertical: 6),
      ),
      shape: const WidgetStatePropertyAll<OutlinedBorder>(
        RoundedRectangleBorder(borderRadius: AppRadius.rMd),
      ),
      textStyle: WidgetStatePropertyAll<TextStyle>(AppText.buttonMd),
      splashFactory: NoSplash.splashFactory,
    );

    final Widget child = loading
        ? SizedBox(
            height: 18,
            width: 18,
            child: CircularProgressIndicator(strokeWidth: 2, color: fg),
          )
        : Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (icon != null) ...[
                Icon(icon, size: 18),
                const SizedBox(width: AppSpacing.sm),
              ],
              Flexible(child: Text(label, overflow: TextOverflow.ellipsis)),
            ],
          );

    // Dang tai thi chan bam nhung GIU mau nut, khong de nut chuyen sang
    // mau vo hieu - nguoi dung can thay nut van la nut ho vua bam.
    final Widget button = IgnorePointer(
      ignoring: loading,
      child: FilledButton(
        onPressed: loading ? () {} : onPressed,
        style: style,
        child: child,
      ),
    );

    return expand ? SizedBox(width: double.infinity, child: button) : button;
  }
}

// ---------------------------------------------------------------------
/// button-icon-circular: nut tron 40px, nen kem, bieu tuong den.
class CircleIconButton extends StatelessWidget {
  const CircleIconButton({
    super.key,
    required this.icon,
    required this.onPressed,
    this.tooltip,
  });

  final IconData icon;
  final VoidCallback? onPressed;
  final String? tooltip;

  @override
  Widget build(BuildContext context) {
    final Widget button = Pressable(
      onTap: onPressed,
      borderRadius: AppRadius.rFull,
      child: SizedBox(
        width: 40,
        height: 40,
        child: Center(child: Icon(icon, size: 20, color: AppColors.ink)),
      ),
    );

    return tooltip == null ? button : Tooltip(message: tooltip!, child: button);
  }
}

// ---------------------------------------------------------------------
/// filter-chip: mac dinh nen kem chu den; khi chon thi DAO NGUOC
/// thanh nen den chu trang.
class AppChip extends StatelessWidget {
  const AppChip({
    super.key,
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Pressable(
      onTap: onTap,
      color: selected ? AppColors.ink : AppColors.surfaceCard,
      pressedColor: selected ? AppColors.charcoal : AppColors.secondaryBg,
      borderRadius: AppRadius.rFull,
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
      child: Text(
        label,
        style: AppText.buttonMd.copyWith(
          color: selected ? AppColors.onDark : AppColors.ink,
        ),
      ),
    );
  }
}

// ---------------------------------------------------------------------
/// pin-overlay-pill: vien thuoc nho bo tron, nen trang, chu 12 dam.
/// Dat tren be mat kem thi noi bat ma khong can mau.
class Pill extends StatelessWidget {
  const Pill({
    super.key,
    required this.text,
    this.icon,
    this.background = AppColors.canvas,
    this.foreground = AppColors.ink,
  });

  final String text;
  final IconData? icon;
  final Color background;
  final Color foreground;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
      decoration: BoxDecoration(
        color: background,
        borderRadius: AppRadius.rFull,
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (icon != null) ...[
            Icon(icon, size: 13, color: foreground),
            const SizedBox(width: AppSpacing.xxs),
          ],
          Text(text, style: AppText.buttonSm.copyWith(color: foreground)),
        ],
      ),
    );
  }
}

// ---------------------------------------------------------------------
/// O nhom mau: nen do nhat, chu do dam.
/// Chu dung primaryPressed (#cc001f) thay vi primary de du tuong phan
/// toi thieu 4.5:1 tren nen do nhat theo chuan WCAG AA.
class BloodBadge extends StatelessWidget {
  const BloodBadge(this.text, {super.key, this.size = 52});

  final String text;
  final double size;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: size,
      height: size,
      alignment: Alignment.center,
      decoration: const BoxDecoration(
        color: AppColors.primaryTint,
        borderRadius: AppRadius.rMd,
      ),
      child: Text(
        text,
        style: AppText.headingMd.copyWith(
          color: AppColors.primaryPressed,
          fontWeight: FontWeight.w700,
          fontSize: size * 0.34,
          letterSpacing: -0.5,
        ),
      ),
    );
  }
}

// ---------------------------------------------------------------------
enum NoticeTone { neutral, success, error }

/// Khoi thong bao. Thanh cong dung cap mau success-pale / success-deep;
/// loi dung nen kem voi tieu de mau error - he thiet ke khong co mau
/// nen do nhat cho loi.
class NoticeBox extends StatelessWidget {
  const NoticeBox({
    super.key,
    required this.message,
    this.title,
    this.tone = NoticeTone.neutral,
  });

  final String message;
  final String? title;
  final NoticeTone tone;

  @override
  Widget build(BuildContext context) {
    final (Color bg, Color fg, IconData icon) = switch (tone) {
      NoticeTone.success => (
          AppColors.successPale,
          AppColors.successDeep,
          Icons.check_circle_outline,
        ),
      NoticeTone.error => (
          AppColors.surfaceCard,
          AppColors.error,
          Icons.error_outline,
        ),
      NoticeTone.neutral => (
          AppColors.surfaceCard,
          AppColors.body,
          Icons.info_outline,
        ),
    };

    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(color: bg, borderRadius: AppRadius.rMd),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(icon, color: fg, size: 20),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (title != null) ...[
                  Text(title!, style: AppText.bodyStrong.copyWith(color: fg)),
                  const SizedBox(height: 2),
                ],
                Text(
                  message,
                  style: AppText.bodySm.copyWith(
                    color: tone == NoticeTone.success
                        ? AppColors.successDeep
                        : AppColors.body,
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

// ---------------------------------------------------------------------
/// text-input co nhan phia tren va VONG FOCUS KEP dac trung cua he thiet ke:
/// vien trong 2px mau den + mot khe trang + vong ngoai mau xanh focus.
///
/// Thong bao loi ve RIENG ben duoi, nam ngoai vong focus. Neu dung
/// validator mac dinh cua TextFormField thi vong ngoai se bao ca dong loi.
class AppTextField extends StatefulWidget {
  const AppTextField({
    super.key,
    required this.controller,
    this.label,
    this.hint,
    this.errorText,
    this.obscureText = false,
    this.autocorrect = true,
    this.keyboardType,
    this.textInputAction,
    this.onSubmitted,
    this.suffix,
  });

  final TextEditingController controller;
  final String? label;
  final String? hint;
  final String? errorText;
  final bool obscureText;
  final bool autocorrect;
  final TextInputType? keyboardType;
  final TextInputAction? textInputAction;
  final ValueChanged<String>? onSubmitted;
  final Widget? suffix;

  @override
  State<AppTextField> createState() => _AppTextFieldState();
}

class _AppTextFieldState extends State<AppTextField> {
  final FocusNode _focus = FocusNode();
  bool _focused = false;

  @override
  void initState() {
    super.initState();
    _focus.addListener(() {
      if (mounted) setState(() => _focused = _focus.hasFocus);
    });
  }

  @override
  void dispose() {
    _focus.dispose();
    super.dispose();
  }

  OutlineInputBorder _border(Color color, double width) => OutlineInputBorder(
        borderRadius: AppRadius.rMd,
        borderSide: BorderSide(color: color, width: width),
      );

  @override
  Widget build(BuildContext context) {
    final bool hasError = widget.errorText != null;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      mainAxisSize: MainAxisSize.min,
      children: [
        if (widget.label != null) ...[
          Text(widget.label!, style: AppText.bodyStrong),
          const SizedBox(height: AppSpacing.sm),
        ],
        Stack(
          clipBehavior: Clip.none,
          children: [
            TextField(
              controller: widget.controller,
              focusNode: _focus,
              obscureText: widget.obscureText,
              autocorrect: widget.autocorrect,
              keyboardType: widget.keyboardType,
              textInputAction: widget.textInputAction,
              onSubmitted: widget.onSubmitted,
              style: AppText.bodyMd.copyWith(color: AppColors.ink),
              cursorColor: AppColors.ink,
              decoration: InputDecoration(
                hintText: widget.hint,
                suffixIcon: widget.suffix,
                suffixIconConstraints:
                    const BoxConstraints(minWidth: 44, minHeight: 44),
                enabledBorder:
                    _border(hasError ? AppColors.error : AppColors.ash, 1),
                focusedBorder:
                    _border(hasError ? AppColors.error : AppColors.ink, 2),
              ),
            ),
            if (_focused && !hasError)
              Positioned(
                left: -4,
                top: -4,
                right: -4,
                bottom: -4,
                child: IgnorePointer(
                  child: DecoratedBox(
                    decoration: BoxDecoration(
                      borderRadius:
                          BorderRadius.circular(AppRadius.md + 4),
                      border: Border.all(
                        color: AppColors.focusOuter,
                        width: 2,
                      ),
                    ),
                  ),
                ),
              ),
          ],
        ),
        if (hasError) ...[
          const SizedBox(height: AppSpacing.xs),
          Text(
            widget.errorText!,
            style: AppText.captionMd.copyWith(color: AppColors.error),
          ),
        ],
      ],
    );
  }
}

// ---------------------------------------------------------------------
/// Thanh hanh dong neo o day man hinh - mau "bottom-anchored CTA" cua
/// he thiet ke tren di dong. Ke mong phia tren, nen trang.
class BottomActionBar extends StatelessWidget {
  const BottomActionBar({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      decoration: const BoxDecoration(
        color: AppColors.canvas,
        border: Border(top: BorderSide(color: AppColors.hairline)),
      ),
      child: SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            AppSpacing.md,
            AppSpacing.lg,
            AppSpacing.md,
          ),
          child: child,
        ),
      ),
    );
  }
}

// ---------------------------------------------------------------------
/// Trang thai rong hoac loi: bieu tuong trong vong tron kem, cau thong bao,
/// nut phu tuy chon.
class StateView extends StatelessWidget {
  const StateView({
    super.key,
    required this.icon,
    required this.message,
    this.actionLabel,
    this.onAction,
  });

  final IconData icon;
  final String message;
  final String? actionLabel;
  final VoidCallback? onAction;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 32, vertical: 48),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            width: 64,
            height: 64,
            decoration: const BoxDecoration(
              color: AppColors.surfaceCard,
              shape: BoxShape.circle,
            ),
            child: Icon(icon, size: 28, color: AppColors.mute),
          ),
          const SizedBox(height: AppSpacing.lg),
          Text(
            message,
            textAlign: TextAlign.center,
            style: AppText.bodyMd.copyWith(color: AppColors.mute),
          ),
          if (actionLabel != null && onAction != null) ...[
            const SizedBox(height: AppSpacing.xl),
            AppButton(
              label: actionLabel!,
              onPressed: onAction,
              variant: AppButtonVariant.secondary,
            ),
          ],
        ],
      ),
    );
  }
}