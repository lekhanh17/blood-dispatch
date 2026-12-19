import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/blood_component.dart';
import '../models/inventory.dart';
import '../providers/inventory_provider.dart';

// =====================================================================
// MAN HINH KHO MAU (dieu phoi vien) - muc 6.4
//
// Kho theo CHE PHAM (mau toan phan, hong cau, tieu cau, huyet tuong) va
// LO (han dung). Chon che pham o tren, 8 nhom mau ben duoi; cham mot nhom
// de xem cac lo, nhap lo moi hoac sua mot lo.
//
// He thong lay mau trong kho truoc khi goi nguoi hien (lo het han som lay
// truoc, lo qua han khong bao gio duoc lay), nen so lieu o day quyet dinh
// truc tiep so lan lam phien nguoi hien.
//
// Muc 6.8: moi nhom con hien "du ~N ngay" - so ngay cung ung tinh tu muc
// dung trung binh theo thu trong tuan, co tru lo se het han giua chung.
// =====================================================================

/// Chu mo ta han dung cua mot lo.
String lotExpiryLabel(InventoryLot lot) {
  final DateTime? d = lot.expiryDate;
  if (d == null) return 'Chưa nhập hạn dùng';
  final String date = DateFormat('dd/MM/yyyy').format(d);
  final int? left = lot.daysLeft;
  if (lot.expired) return 'Đã quá hạn ($date)';
  if (left == 0) return 'Hết hạn cuối hôm nay ($date)';
  return 'Hạn $date · còn $left ngày';
}

/// Dong phu cua mot nhom: uu tien canh bao qua han, roi sap het han.
String groupSubtitle(InventoryGroup g) {
  if (g.expiredUnits > 0) return '${g.expiredUnits} đơn vị đã quá hạn';
  if (g.expiringSoonUnits > 0) return '${g.expiringSoonUnits} đơn vị sắp hết hạn';
  if (g.unitsAvailable == 0) return 'Hết';
  final DateTime? d = g.nearestExpiry;
  return d == null
      ? 'Chưa nhập hạn dùng'
      : 'Hạn gần nhất ${DateFormat('dd/MM').format(d)}';
}

/// "1,5" - so thap phan kieu Viet, bo ",0".
String _num(double v) => v == v.roundToDouble()
    ? v.toStringAsFixed(0)
    : v.toStringAsFixed(1).replaceAll('.', ',');

/// Dong so ngay cung ung cua mot nhom (muc 6.8). Null khi khong co gi dang
/// noi: chua du du lieu (da co ghi chu o dau trang) hoac khong ai dung -
/// "khong dung" lap lai 8 lan chi gay nhieu.
String? supplyLine(InventoryGroup g) {
  final double? d = g.daysOfSupply;
  if (d == null) return null;
  if (g.supplyStatus != SupplyStatus.ok &&
      g.supplyStatus != SupplyStatus.watch &&
      g.supplyStatus != SupplyStatus.shortage) {
    return null;
  }
  final String use = 'dùng ${_num(g.avgDailyUse)}/ngày';
  final String days = d <= 0 ? 'Đã hết' : 'Đủ ${formatSupplyDays(d)}';
  final String prefix = g.supplyStatus == SupplyStatus.shortage
      ? 'Sắp thiếu · '
      : '';
  return '$prefix$days · $use';
}

/// Ghi chu cach tinh / ly do chua du bao, hien duoi ten che pham.
String forecastNote(Inventory inv, InventoryComponent c) {
  if (!inv.enoughHistory) {
    return 'Chưa dự báo số ngày cung ứng: cần ít nhất 14 ngày dữ liệu '
        '(hiện có ${inv.historyDays} ngày).';
  }
  return 'Số ngày cung ứng tính theo mức dùng ${inv.forecastWindowDays} ngày '
      'qua, từng thứ trong tuần. Dưới ${c.shortageDays} ngày là sắp thiếu, '
      'dưới ${c.watchDays} ngày cần theo dõi.';
}

class InventoryScreen extends ConsumerStatefulWidget {
  const InventoryScreen({super.key});

  @override
  ConsumerState<InventoryScreen> createState() => _InventoryScreenState();
}

class _InventoryScreenState extends ConsumerState<InventoryScreen> {
  /// Kho hien tai. Bang chon lo nghe bien nay de ve lai sau moi thao tac.
  final ValueNotifier<Inventory?> _inventory = ValueNotifier<Inventory?>(null);

  String _component = BloodComponents.wholeBlood;
  Object? _loadError;
  bool _loading = true;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _inventory.dispose();
    super.dispose();
  }

  // -------------------------------------------------------------------
  Future<void> _load() async {
    setState(() {
      _loading = true;
      _loadError = null;
    });

    try {
      final Inventory inv = await ref.read(inventoryRepositoryProvider).fetch();
      if (!mounted) return;
      _inventory.value = inv;
      setState(() => _loading = false);
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _loadError = e;
        _loading = false;
      });
    }
  }

  /// Chay mot thao tac ghi; thanh cong thi thay kho moi. Tra ve true neu
  /// thanh cong. Kho vua doi -> bao va tai lai.
  Future<bool> _run(Future<Inventory> Function(InventoryRepository) action,
      String successMessage) async {
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    try {
      final Inventory inv = await action(ref.read(inventoryRepositoryProvider));
      if (!mounted) return false;
      _inventory.value = inv;
      messenger.showSnackBar(SnackBar(content: Text(successMessage)));
      return true;
    } on InventoryConflictException catch (e) {
      messenger.showSnackBar(SnackBar(content: Text(e.message)));
      await _load();
      return false;
    } catch (e) {
      messenger.showSnackBar(SnackBar(
          content: Text(e.toString().replaceFirst('Exception: ', ''))));
      return false;
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _discardExpired(int units) async {
    final bool? ok = await showDialog<bool>(
      context: context,
      builder: (BuildContext ctx) => AlertDialog(
        backgroundColor: AppColors.canvas,
        title: Text('Hủy $units đơn vị đã quá hạn?', style: AppText.headingMd),
        content: Text(
          'Các lô quá hạn sẽ về 0 và được ghi vào sổ kho. Thao tác này '
          'không hoàn tác được.',
          style: AppText.bodyMd,
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: Text('Để sau',
                style: AppText.buttonMd.copyWith(color: AppColors.mute)),
          ),
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: Text('Hủy các lô',
                style: AppText.buttonMd.copyWith(color: AppColors.error)),
          ),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    await _run((InventoryRepository r) => r.discardExpired(),
        'Đã hủy các lô quá hạn.');
  }

  void _openGroup(InventoryComponent component, InventoryGroup group) {
    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (_) => _LotSheet(
        inventory: _inventory,
        component: component.component,
        bloodGroup: group.bloodGroup,
        rhFactor: group.rhFactor,
        onAdd: (int units, DateTime expiry) => _run(
          (InventoryRepository r) => r.addLot(
            bloodGroup: group.bloodGroup,
            rhFactor: group.rhFactor,
            component: component.component,
            units: units,
            expiryDate: expiry,
          ),
          'Đã nhập $units đơn vị ${group.bloodGroupText}.',
        ),
        onAdjust: (InventoryLot lot, int units, String reason) => _run(
          (InventoryRepository r) => r.adjustLot(lot.id,
              units: units, expectedUnits: lot.units, reason: reason),
          'Đã cập nhật lô ${group.bloodGroupText}.',
        ),
      ),
    );
  }

  // -------------------------------------------------------------------
  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Kho máu'),
        actions: [
          CircleIconButton(
            icon: Icons.refresh,
            tooltip: 'Tải lại',
            onPressed: _busy ? () {} : _load,
          ),
          const SizedBox(width: AppSpacing.lg),
        ],
      ),
      body: ValueListenableBuilder<Inventory?>(
        valueListenable: _inventory,
        builder: (BuildContext context, Inventory? inv, _) => _buildBody(inv),
      ),
    );
  }

  Widget _buildBody(Inventory? inv) {
    if (_loading && inv == null) {
      return const Center(child: CircularProgressIndicator());
    }

    if (_loadError != null && inv == null) {
      return Center(
        child: StateView(
          icon: Icons.cloud_off_outlined,
          message: _loadError.toString().replaceFirst('Exception: ', ''),
          actionLabel: 'Thử lại',
          onAction: _load,
        ),
      );
    }

    final Inventory data = inv!;
    final InventoryComponent? comp = data.component(_component);

    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.lg,
        AppSpacing.xl,
        AppSpacing.lg,
        AppSpacing.xxl,
      ),
      children: [
        Row(
          children: [
            const Icon(Icons.local_hospital_outlined,
                size: 16, color: AppColors.mute),
            const SizedBox(width: AppSpacing.xs),
            Flexible(
              child: Text(
                data.hospitalName,
                overflow: TextOverflow.ellipsis,
                style: AppText.bodySm.copyWith(color: AppColors.mute),
              ),
            ),
          ],
        ),
        const SizedBox(height: AppSpacing.sm),
        Text('Tồn kho theo chế phẩm', style: AppText.headingXl),
        const SizedBox(height: AppSpacing.xs),
        Text(
          'Khi điều phối, hệ thống lấy máu đúng chế phẩm trong kho trước, '
          'lô hết hạn sớm lấy trước, lô quá hạn không bao giờ được lấy.',
          style: AppText.bodySm.copyWith(color: AppColors.mute),
        ),

        if (data.expiredUnits > 0) ...[
          const SizedBox(height: AppSpacing.lg),
          NoticeBox(
            tone: NoticeTone.error,
            title: '${data.expiredUnits} đơn vị đã quá hạn',
            message: 'Đang nằm trong kho nhưng không được dùng cho bệnh nhân.',
          ),
          const SizedBox(height: AppSpacing.sm),
          AppButton(
            label: 'Hủy các lô quá hạn',
            icon: Icons.delete_outline,
            variant: AppButtonVariant.secondary,
            expand: true,
            loading: _busy,
            onPressed: _busy ? null : () => _discardExpired(data.expiredUnits),
          ),
        ],

        const SizedBox(height: AppSpacing.xl),

        // ---- Chon che pham ----
        Wrap(
          spacing: AppSpacing.xs,
          runSpacing: AppSpacing.xs,
          children: [
            for (final String code in BloodComponents.all)
              AppChip(
                label: BloodComponents.shortLabel(code),
                selected: _component == code,
                onTap: () => setState(() => _component = code),
              ),
          ],
        ),
        const SizedBox(height: AppSpacing.md),

        if (comp == null)
          const NoticeBox(message: 'Máy chủ chưa trả dữ liệu chế phẩm này.')
        else ...[
          Text(comp.label, style: AppText.headingMd),
          const SizedBox(height: 2),
          Text(
            '${comp.unitsAvailable} đơn vị dùng được'
            '${comp.expiringSoonUnits > 0 ? ' · ${comp.expiringSoonUnits} sắp hết hạn (≤ ${comp.expiringSoonDays} ngày)' : ''}'
            ' · hạn gợi ý khi nhập: ${comp.shelfLifeDays} ngày',
            style: AppText.captionSm,
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(forecastNote(data, comp), style: AppText.captionSm),
          const SizedBox(height: AppSpacing.lg),
          for (final InventoryGroup g in comp.groups)
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.sm),
              child: _GroupRow(group: g, onTap: () => _openGroup(comp, g)),
            ),
        ],
      ],
    );
  }
}

// =====================================================================
class _GroupRow extends StatelessWidget {
  const _GroupRow({required this.group, required this.onTap});

  final InventoryGroup group;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final InventoryGroup g = group;
    final bool warnExpired = g.expiredUnits > 0;
    final bool warnSoon = !warnExpired && g.expiringSoonUnits > 0;
    final String? supply = supplyLine(g);
    final bool short = g.supplyStatus == SupplyStatus.shortage;
    final bool watch = g.supplyStatus == SupplyStatus.watch;

    return Semantics(
      button: true,
      label: '${g.bloodGroupText}: ${g.unitsAvailable} đơn vị. ${groupSubtitle(g)}'
          '${supply == null ? '' : '. $supply'}',
      excludeSemantics: true,
      onTap: onTap,
      child: Pressable(
        onTap: onTap,
        padding: const EdgeInsets.symmetric(
          horizontal: AppSpacing.lg,
          vertical: AppSpacing.md,
        ),
        child: Row(
          children: [
            BloodBadge(g.bloodGroupText),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text('${g.unitsAvailable} đơn vị', style: AppText.bodySmStrong),
                  const SizedBox(height: 2),
                  Row(
                    children: [
                      if (warnExpired || warnSoon) ...[
                        Icon(
                          warnExpired
                              ? Icons.error_outline
                              : Icons.schedule,
                          size: 14,
                          color: warnExpired ? AppColors.error : AppColors.ink,
                        ),
                        const SizedBox(width: AppSpacing.xxs),
                      ],
                      Flexible(
                        child: Text(
                          groupSubtitle(g),
                          style: AppText.captionSm.copyWith(
                            color: warnExpired
                                ? AppColors.error
                                : (warnSoon ? AppColors.ink : AppColors.mute),
                            fontWeight:
                                warnExpired || warnSoon ? FontWeight.w700 : null,
                          ),
                        ),
                      ),
                    ],
                  ),
                  if (supply != null) ...[
                    const SizedBox(height: 2),
                    Row(
                      children: [
                        // Chi danh dau khi can chu y; muc on de mau nhat cho
                        // mat khong bi keo vao 8 dong cung luc.
                        if (short || watch) ...[
                          Icon(
                            Icons.trending_down,
                            size: 14,
                            color: short ? AppColors.error : AppColors.ink,
                          ),
                          const SizedBox(width: AppSpacing.xxs),
                        ],
                        Flexible(
                          child: Text(
                            supply,
                            style: AppText.captionSm.copyWith(
                              color: short
                                  ? AppColors.error
                                  : (watch ? AppColors.ink : AppColors.mute),
                              fontWeight:
                                  short || watch ? FontWeight.w700 : null,
                            ),
                          ),
                        ),
                      ],
                    ),
                  ],
                ],
              ),
            ),
            const Icon(Icons.chevron_right, color: AppColors.mute),
          ],
        ),
      ),
    );
  }
}

// =====================================================================
/// Bang cac lo cua mot nhom / che pham. Nghe [inventory] de ve lai ngay
/// sau moi lan nhap / sua.
class _LotSheet extends StatelessWidget {
  const _LotSheet({
    required this.inventory,
    required this.component,
    required this.bloodGroup,
    required this.rhFactor,
    required this.onAdd,
    required this.onAdjust,
  });

  final ValueNotifier<Inventory?> inventory;
  final String component;
  final String bloodGroup;
  final String rhFactor;
  final Future<bool> Function(int units, DateTime expiry) onAdd;
  final Future<bool> Function(InventoryLot lot, int units, String reason) onAdjust;

  InventoryGroup? _find(Inventory? inv) {
    final InventoryComponent? c = inv?.component(component);
    if (c == null) return null;
    for (final InventoryGroup g in c.groups) {
      if (g.bloodGroup == bloodGroup && g.rhFactor == rhFactor) return g;
    }
    return null;
  }

  @override
  Widget build(BuildContext context) {
    return ValueListenableBuilder<Inventory?>(
      valueListenable: inventory,
      builder: (BuildContext context, Inventory? inv, _) {
        final InventoryComponent? comp = inv?.component(component);
        final InventoryGroup? g = _find(inv);
        if (comp == null || g == null) return const SizedBox.shrink();

        return Container(
          constraints: BoxConstraints(
            maxHeight: MediaQuery.of(context).size.height * 0.85,
          ),
          decoration: const BoxDecoration(
            color: AppColors.canvas,
            borderRadius: BorderRadius.vertical(top: Radius.circular(AppRadius.lg)),
          ),
          padding: EdgeInsets.fromLTRB(
            AppSpacing.lg,
            AppSpacing.lg,
            AppSpacing.lg,
            AppSpacing.lg + MediaQuery.of(context).padding.bottom,
          ),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  BloodBadge(g.bloodGroupText),
                  const SizedBox(width: AppSpacing.md),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(comp.label, style: AppText.headingMd),
                        Text('${g.unitsAvailable} đơn vị dùng được',
                            style: AppText.captionSm),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: AppSpacing.lg),
              if (g.lots.isEmpty)
                const NoticeBox(message: 'Chưa có lô nào. Bấm "Nhập lô mới".')
              else
                Flexible(
                  child: ListView.separated(
                    shrinkWrap: true,
                    itemCount: g.lots.length,
                    separatorBuilder: (BuildContext context, int index) =>
                        const Divider(height: 1, color: AppColors.hairline),
                    itemBuilder: (BuildContext context, int i) {
                      final InventoryLot lot = g.lots[i];
                      return _LotRow(
                        lot: lot,
                        onEdit: () async {
                          final _Adjustment? a = await showDialog<_Adjustment>(
                            context: context,
                            builder: (_) => _AdjustDialog(lot: lot),
                          );
                          if (a != null) await onAdjust(lot, a.units, a.reason);
                        },
                      );
                    },
                  ),
                ),
              const SizedBox(height: AppSpacing.lg),
              AppButton(
                label: 'Nhập lô mới',
                icon: Icons.add,
                expand: true,
                onPressed: () async {
                  final _NewLot? lot = await showDialog<_NewLot>(
                    context: context,
                    builder: (_) => _AddLotDialog(
                      title: '${g.bloodGroupText} · ${comp.label}',
                      shelfLifeDays: comp.shelfLifeDays,
                    ),
                  );
                  if (lot != null) await onAdd(lot.units, lot.expiry);
                },
              ),
            ],
          ),
        );
      },
    );
  }
}

class _LotRow extends StatelessWidget {
  const _LotRow({required this.lot, required this.onEdit});

  final InventoryLot lot;
  final VoidCallback onEdit;

  @override
  Widget build(BuildContext context) {
    final bool expired = lot.expired;

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text('${lot.units} đơn vị', style: AppText.bodySmStrong),
                const SizedBox(height: 2),
                Text(
                  lotExpiryLabel(lot),
                  style: AppText.captionSm.copyWith(
                    color: expired ? AppColors.error : AppColors.mute,
                    fontWeight: expired ? FontWeight.w700 : null,
                  ),
                ),
              ],
            ),
          ),
          TextButton(
            onPressed: onEdit,
            child: Text('Sửa',
                style: AppText.buttonMd.copyWith(color: AppColors.ink)),
          ),
        ],
      ),
    );
  }
}

// =====================================================================
// Hop thoai nhap lo / sua lo
// =====================================================================

class _NewLot {
  final int units;
  final DateTime expiry;
  const _NewLot(this.units, this.expiry);
}

class _Adjustment {
  final int units;
  final String reason;
  const _Adjustment(this.units, this.reason);
}

/// Nhap lo moi: so don vi + han dung (mac dinh hom nay + thoi gian bao quan,
/// chi chon duoc trong khoang may chu chap nhan).
class _AddLotDialog extends StatefulWidget {
  const _AddLotDialog({required this.title, required this.shelfLifeDays});

  final String title;
  final int shelfLifeDays;

  @override
  State<_AddLotDialog> createState() => _AddLotDialogState();
}

class _AddLotDialogState extends State<_AddLotDialog> {
  final TextEditingController _units = TextEditingController(text: '1');
  late DateTime _today;
  late DateTime _expiry;

  @override
  void initState() {
    super.initState();
    final DateTime now = DateTime.now();
    _today = DateTime(now.year, now.month, now.day);
    _expiry = _today.add(Duration(days: widget.shelfLifeDays));
  }

  @override
  void dispose() {
    _units.dispose();
    super.dispose();
  }

  int get _value => int.tryParse(_units.text) ?? 0;
  bool get _valid => _value >= 1 && _value <= 500;

  Future<void> _pickDate() async {
    final DateTime? d = await showDatePicker(
      context: context,
      initialDate: _expiry,
      firstDate: _today,
      lastDate: _today.add(Duration(days: widget.shelfLifeDays)),
      helpText: 'Hạn dùng in trên nhãn túi máu',
    );
    if (d != null) setState(() => _expiry = d);
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      backgroundColor: AppColors.canvas,
      title: Text('Nhập lô mới', style: AppText.headingMd),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(widget.title, style: AppText.captionSm),
          const SizedBox(height: AppSpacing.md),
          TextField(
            key: const ValueKey<String>('lot-units'),
            controller: _units,
            keyboardType: TextInputType.number,
            inputFormatters: [
              FilteringTextInputFormatter.digitsOnly,
              LengthLimitingTextInputFormatter(3),
            ],
            decoration: const InputDecoration(
              labelText: 'Số đơn vị (1 - 500)',
            ),
            onChanged: (_) => setState(() {}),
          ),
          const SizedBox(height: AppSpacing.md),
          Text('Hạn dùng', style: AppText.captionMd),
          const SizedBox(height: AppSpacing.xxs),
          OutlinedButton.icon(
            onPressed: _pickDate,
            icon: const Icon(Icons.event_outlined, size: 18),
            label: Text(DateFormat('dd/MM/yyyy').format(_expiry)),
          ),
          const SizedBox(height: AppSpacing.xxs),
          Text(
            'Mặc định hôm nay + ${widget.shelfLifeDays} ngày. Sửa theo hạn in trên nhãn.',
            style: AppText.captionSm,
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: Text('Hủy', style: AppText.buttonMd.copyWith(color: AppColors.mute)),
        ),
        TextButton(
          onPressed: _valid
              ? () => Navigator.of(context).pop(_NewLot(_value, _expiry))
              : null,
          child: Text('Nhập kho',
              style: AppText.buttonMd.copyWith(
                  color: _valid ? AppColors.ink : AppColors.ash)),
        ),
      ],
    );
  }
}

/// Sua so don vi mot lo. "Da phat" va "Huy" chi giam; tang thi chon "Kiem ke".
class _AdjustDialog extends StatefulWidget {
  const _AdjustDialog({required this.lot});

  final InventoryLot lot;

  @override
  State<_AdjustDialog> createState() => _AdjustDialogState();
}

class _AdjustDialogState extends State<_AdjustDialog> {
  late final TextEditingController _units =
      TextEditingController(text: widget.lot.units.toString());
  String _reason = LotAdjustReason.issued;

  @override
  void dispose() {
    _units.dispose();
    super.dispose();
  }

  int? get _value => int.tryParse(_units.text);

  /// Hop le khi: la so 0-9999, khac so cu, va neu tang thi phai la kiem ke.
  String? get _problem {
    final int? v = _value;
    if (v == null || v < 0 || v > 9999) return 'Nhập số từ 0 đến 9999.';
    if (v == widget.lot.units) return 'Số mới đang bằng số cũ.';
    if (v > widget.lot.units && _reason != LotAdjustReason.adjusted) {
      return 'Muốn tăng số đơn vị hãy chọn "Kiểm kê" hoặc nhập lô mới.';
    }
    return null;
  }

  @override
  Widget build(BuildContext context) {
    final String? problem = _problem;

    return AlertDialog(
      backgroundColor: AppColors.canvas,
      title: Text('Sửa lô', style: AppText.headingMd),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            '${widget.lot.units} đơn vị · ${lotExpiryLabel(widget.lot)}',
            style: AppText.captionSm,
          ),
          const SizedBox(height: AppSpacing.md),
          TextField(
            key: const ValueKey<String>('lot-new-units'),
            controller: _units,
            keyboardType: TextInputType.number,
            inputFormatters: [
              FilteringTextInputFormatter.digitsOnly,
              LengthLimitingTextInputFormatter(4),
            ],
            decoration: const InputDecoration(labelText: 'Số đơn vị còn lại'),
            onChanged: (_) => setState(() {}),
          ),
          const SizedBox(height: AppSpacing.md),
          Text('Lý do', style: AppText.captionMd),
          const SizedBox(height: AppSpacing.xxs),
          Wrap(
            spacing: AppSpacing.xs,
            runSpacing: AppSpacing.xs,
            children: [
              AppChip(
                label: 'Đã phát',
                selected: _reason == LotAdjustReason.issued,
                onTap: () => setState(() => _reason = LotAdjustReason.issued),
              ),
              AppChip(
                label: 'Hủy',
                selected: _reason == LotAdjustReason.expired,
                onTap: () => setState(() => _reason = LotAdjustReason.expired),
              ),
              AppChip(
                label: 'Kiểm kê',
                selected: _reason == LotAdjustReason.adjusted,
                onTap: () => setState(() => _reason = LotAdjustReason.adjusted),
              ),
            ],
          ),
          if (problem != null) ...[
            const SizedBox(height: AppSpacing.sm),
            Text(problem, style: AppText.captionSm.copyWith(color: AppColors.mute)),
          ],
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: Text('Hủy bỏ', style: AppText.buttonMd.copyWith(color: AppColors.mute)),
        ),
        TextButton(
          onPressed: problem == null
              ? () => Navigator.of(context).pop(_Adjustment(_value!, _reason))
              : null,
          child: Text('Lưu',
              style: AppText.buttonMd.copyWith(
                  color: problem == null ? AppColors.ink : AppColors.ash)),
        ),
      ],
    );
  }
}
