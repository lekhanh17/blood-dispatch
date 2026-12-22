import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/design_tokens.dart';
import '../models/donor.dart';
import '../providers/donor_provider.dart';

// =====================================================================
// DONG Y CHO BENH VIEN LIEN HE TRUC TIEP (goi / SMS / Zalo)
//
// Mac dinh TAT. Bat len thi: khi nguoi hien chua tra loi loi goi trong
// app sau vai phut, dieu phoi vien cua benh vien do duoc goi, nhan SMS
// hoac Zalo toi so cua ho. Tat la co hieu luc ngay.
// =====================================================================

const String directContactConsentTitle = 'Cho phép bệnh viện gọi, nhắn trực tiếp';

const String directContactConsentText =
    'Khi bạn chưa trả lời lời gọi khẩn cấp trong app sau vài phút, điều phối '
    'viên của bệnh viện đó có thể gọi điện, nhắn SMS hoặc Zalo tới số điện '
    'thoại của bạn. Tắt bất cứ lúc nào trong Hồ sơ.';

/// Mot dong co cong tac - dung o form dang ky va trong Ho so.
class DirectContactConsentTile extends StatelessWidget {
  const DirectContactConsentTile({
    super.key,
    required this.value,
    required this.onChanged,
    this.busy = false,
  });

  final bool value;
  final ValueChanged<bool> onChanged;
  final bool busy;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: const BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(directContactConsentTitle, style: AppText.bodyStrong),
                const SizedBox(height: 2),
                Text(directContactConsentText, style: AppText.captionSm),
              ],
            ),
          ),
          const SizedBox(width: AppSpacing.md),
          Switch(
            value: value,
            onChanged: busy ? null : onChanged,
            thumbColor: const WidgetStatePropertyAll<Color>(AppColors.canvas),
            trackColor: WidgetStateProperty.resolveWith<Color>(
              (Set<WidgetState> s) => s.contains(WidgetState.selected)
                  ? AppColors.ink
                  // mute thay stone: ranh gioi khi TAT dat 5.7:1 tren nen the
                  // (WCAG 1.4.11 can >= 3:1), stone chi 1.55:1.
                  : AppColors.mute,
            ),
            trackOutlineColor:
                const WidgetStatePropertyAll<Color>(Colors.transparent),
          ),
        ],
      ),
    );
  }
}

/// Ban trong Ho so: doi la goi may chu ngay.
class DirectContactConsentCard extends ConsumerStatefulWidget {
  const DirectContactConsentCard({super.key, required this.profile});

  final DonorProfile profile;

  @override
  ConsumerState<DirectContactConsentCard> createState() =>
      _DirectContactConsentCardState();
}

class _DirectContactConsentCardState
    extends ConsumerState<DirectContactConsentCard> {
  bool _busy = false;

  Future<void> _toggle(bool value) async {
    setState(() => _busy = true);
    try {
      await ref.read(donorRepositoryProvider).setDirectContact(value);
      ref.invalidate(donorProfileProvider);
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(
          content: Text(e.toString().replaceFirst('Exception: ', '')),
        ));
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => DirectContactConsentTile(
        value: widget.profile.allowDirectContact,
        onChanged: _toggle,
        busy: _busy,
      );
}
