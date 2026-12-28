import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/contact_launcher.dart';
import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/models.dart';
import '../models/round.dart';
import '../providers/detail_provider.dart';

// =====================================================================
// THANH LIEN HE TRUC TIEP cua mot loi goi (man chi tiet yeu cau).
//
// Goi / SMS / Zalo mo ung dung co san tren may. Moi lan bam deu di qua
// may chu truoc (lay so + ghi lai ai lien he luc nao): so cua nguoi chua
// nhan loi khong nam san trong man hinh, va dieu phoi vien khac thay ngay
// "Da lien he qua ... luc ..." de khong goi chong len.
// =====================================================================

final DateFormat _hm = DateFormat('HH:mm');

/// "Đã liên hệ qua Zalo lúc 10:21 · Nguyễn An" - null neu chua lien he.
String? lastContactLine(CallItem c) {
  final DateTime? at = c.lastContactAt;
  if (at == null) return null;
  final String channel = ContactChannels.label(c.lastContactChannel ?? '');
  final String by = (c.lastContactByName ?? '').trim();
  final String verb = c.lastContactChannel == ContactChannels.phone
      ? 'Đã gọi'
      : 'Đã nhắn $channel';
  return '$verb lúc ${_hm.format(at.toLocal())}${by.isEmpty ? '' : ' · $by'}';
}

/// Ly do chua lien he duoc (null khi lien he duoc hoac khong lien quan).
String? contactHint(CallItem c) => switch (c.contactState) {
      ContactStates.waiting => c.contactAvailableAt == null
          ? 'Chờ thông báo trong app thêm vài phút trước khi gọi trực tiếp.'
          : 'Gọi, nhắn trực tiếp được từ '
              '${_hm.format(c.contactAvailableAt!.toLocal())} '
              '— để thông báo trong app đến trước.',
      ContactStates.noConsent =>
        'Người hiến chưa cho phép gọi, nhắn trực tiếp — chờ họ trả lời trong app.',
      ContactStates.noPhone => 'Tài khoản này chưa có số điện thoại.',
      _ => null,
    };

class DirectContactBar extends ConsumerStatefulWidget {
  const DirectContactBar({
    super.key,
    required this.requestId,
    required this.request,
    required this.call,
    this.onRefresh,
  });

  final String requestId;
  final BloodRequestModel request;
  final CallItem call;

  /// Goi sau moi lan bam, ke ca khi may chu tu choi (409: nguoi hien vua
  /// tra loi, vua rut dong y...) - de man chi tiet tai lai trang thai moi.
  final VoidCallback? onRefresh;

  @override
  ConsumerState<DirectContactBar> createState() => _DirectContactBarState();
}

class _DirectContactBarState extends ConsumerState<DirectContactBar> {
  String? _busy;

  Future<void> _contact(String channel) async {
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = channel);
    try {
      final ContactReveal who = await ref
          .read(contactRepositoryProvider)
          .logContact(widget.requestId, widget.call.id, channel);

      final Uri uri = contactUri(
        channel,
        who.phone,
        smsBody: directContactSms(
          hospitalName: widget.request.hospitalName,
          bloodGroupText: widget.request.bloodGroupText,
          deadline: widget.request.deadline,
        ),
      );

      final bool opened = await ref.read(contactLauncherProvider).open(uri);
      if (!opened) {
        messenger.showSnackBar(SnackBar(
          content: Text(channel == ContactChannels.zalo
              ? 'Không mở được Zalo. Số của người hiến: ${who.phone}'
              : 'Máy không mở được ứng dụng. Số của người hiến: ${who.phone}'),
        ));
      }
    } catch (e) {
      messenger.showSnackBar(SnackBar(
        content: Text(e.toString().replaceFirst('Exception: ', '')),
      ));
    } finally {
      // Da roi man hinh thi khong dung toi ref cua man cha nua.
      if (mounted) {
        setState(() => _busy = null);
        widget.onRefresh?.call();
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final CallItem c = widget.call;
    final String? last = lastContactLine(c);
    final String? hint = contactHint(c);

    if (!c.canContact && hint == null && last == null) {
      return const SizedBox.shrink();
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (c.canContact)
          Row(
            children: [
              for (final (String ch, IconData icon) in const [
                (ContactChannels.phone, Icons.call_outlined),
                (ContactChannels.sms, Icons.sms_outlined),
                (ContactChannels.zalo, Icons.chat_bubble_outline),
              ]) ...[
                if (ch != ContactChannels.phone)
                  const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: Semantics(
                    label: '${ContactChannels.label(ch)} ${c.nameToShow}',
                    button: true,
                    excludeSemantics: true,
                    child: AppButton(
                      label: ContactChannels.label(ch),
                      icon: icon,
                      variant: AppButtonVariant.secondary,
                      expand: true,
                      loading: _busy == ch,
                      onPressed: _busy != null ? null : () => _contact(ch),
                    ),
                  ),
                ),
              ],
            ],
          )
        else if (hint != null)
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Padding(
                padding: EdgeInsets.only(top: 1),
                child: Icon(Icons.info_outline, size: 16, color: AppColors.mute),
              ),
              const SizedBox(width: AppSpacing.xs),
              Expanded(child: Text(hint, style: AppText.captionSm)),
            ],
          ),
        if (last != null) ...[
          const SizedBox(height: AppSpacing.xs),
          Text(
            last,
            style: AppText.captionSm.copyWith(
              color: AppColors.ink,
              fontWeight: FontWeight.w600,
            ),
          ),
        ],
      ],
    );
  }
}
