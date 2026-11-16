import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../models/inventory.dart';
import '../providers/inventory_provider.dart';

// =====================================================================
// MAN HINH KHO MAU (dieu phoi vien)
//
// 8 dong, moi dong mot nhom mau: go so truc tiep hoac bam -/+.
// Dong nao da sua duoc danh dau, nut Luu chi bat khi co thay doi.
//
// He thong tu lay mau tu kho truoc khi goi nguoi hien, nen so lieu o day
// quyet dinh truc tiep so lan lam phien nguoi hien.
// =====================================================================

class InventoryScreen extends ConsumerStatefulWidget {
  const InventoryScreen({super.key});

  @override
  ConsumerState<InventoryScreen> createState() => _InventoryScreenState();
}

class _InventoryScreenState extends ConsumerState<InventoryScreen> {
  static const int _maxUnits = 9999;

  Inventory? _inventory;
  Object? _loadError;
  bool _loading = true;
  bool _saving = false;

  /// Moi nhom mot o nhap, khoa la "A+", "O-"...
  final Map<String, TextEditingController> _controllers = {};

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    for (final TextEditingController c in _controllers.values) {
      c.dispose();
    }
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
      _apply(inv);
      setState(() => _loading = false);
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _loadError = e;
        _loading = false;
      });
    }
  }

  /// Dua so lieu moi tu may chu vao man hinh, xoa moi thay doi chua luu.
  void _apply(Inventory inv) {
    _inventory = inv;
    for (final InventoryItem item in inv.items) {
      final TextEditingController c = _controllers.putIfAbsent(
          item.bloodGroupText, () => TextEditingController());
      c.text = item.unitsAvailable.toString();
    }
  }

  int _valueOf(InventoryItem item) {
    final String text = _controllers[item.bloodGroupText]?.text ?? '';
    return int.tryParse(text) ?? 0;
  }

  bool _isChanged(InventoryItem item) =>
      _valueOf(item) != item.unitsAvailable;

  List<InventoryChange> get _changes => (_inventory?.items ?? [])
      .where(_isChanged)
      .map((InventoryItem i) => InventoryChange(i, _valueOf(i)))
      .toList();

  void _step(InventoryItem item, int delta) {
    final int next = (_valueOf(item) + delta).clamp(0, _maxUnits);
    setState(() => _controllers[item.bloodGroupText]!.text = next.toString());
  }

  // -------------------------------------------------------------------
  Future<void> _save() async {
    final List<InventoryChange> changes = _changes;
    if (changes.isEmpty) return;

    setState(() => _saving = true);
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);

    try {
      final Inventory inv =
          await ref.read(inventoryRepositoryProvider).save(changes);
      if (!mounted) return;
      setState(() => _apply(inv));
      messenger.showSnackBar(
        SnackBar(content: Text('Đã lưu ${changes.length} nhóm máu')),
      );
    } on InventoryConflictException catch (e) {
      // He thong vua lay mau tu kho: tai lai so moi, nguoi dung nhap lai
      messenger.showSnackBar(SnackBar(content: Text(e.message)));
      await _load();
    } catch (e) {
      messenger.showSnackBar(
        SnackBar(content: Text(e.toString().replaceFirst('Exception: ', ''))),
      );
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<bool> _confirmDiscard() async {
    if (_changes.isEmpty) return true;

    final bool? ok = await showDialog<bool>(
      context: context,
      builder: (BuildContext ctx) => AlertDialog(
        title: const Text('Bỏ thay đổi?'),
        content: const Text('Các số vừa sửa chưa được lưu.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Ở lại'),
          ),
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Bỏ thay đổi'),
          ),
        ],
      ),
    );
    return ok ?? false;
  }

  // -------------------------------------------------------------------
  @override
  Widget build(BuildContext context) {
    final int changeCount = _changes.length;

    return PopScope(
      canPop: changeCount == 0,
      onPopInvokedWithResult: (bool didPop, Object? _) async {
        if (didPop) return;
        final NavigatorState nav = Navigator.of(context);
        if (await _confirmDiscard()) nav.pop();
      },
      child: Scaffold(
        appBar: AppBar(
          title: const Text('Kho máu'),
          actions: [
            CircleIconButton(
              icon: Icons.refresh,
              tooltip: 'Tải lại',
              onPressed: _saving
                  ? () {}
                  : () async {
                      if (await _confirmDiscard()) _load();
                    },
            ),
            const SizedBox(width: AppSpacing.lg),
          ],
        ),
        bottomNavigationBar: _inventory == null
            ? null
            : BottomActionBar(
                child: AppButton(
                  label: changeCount == 0
                      ? 'Chưa có thay đổi'
                      : 'Lưu $changeCount thay đổi',
                  onPressed: changeCount == 0 || _saving ? null : _save,
                  loading: _saving,
                  expand: true,
                ),
              ),
        body: _buildBody(),
      ),
    );
  }

  Widget _buildBody() {
    if (_loading && _inventory == null) {
      return const Center(child: CircularProgressIndicator());
    }

    if (_loadError != null && _inventory == null) {
      return Center(
        child: StateView(
          icon: Icons.cloud_off_outlined,
          message: _loadError.toString().replaceFirst('Exception: ', ''),
          actionLabel: 'Thử lại',
          onAction: _load,
        ),
      );
    }

    final Inventory inv = _inventory!;
    final DateTime? last = inv.lastUpdated;
    final DateFormat fmt = DateFormat('HH:mm dd/MM/yyyy');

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
                inv.hospitalName,
                overflow: TextOverflow.ellipsis,
                style: AppText.bodySm.copyWith(color: AppColors.mute),
              ),
            ),
          ],
        ),
        const SizedBox(height: AppSpacing.sm),
        Text('Tồn kho theo nhóm máu', style: AppText.headingXl),
        const SizedBox(height: AppSpacing.xs),
        Text(
          last == null
              ? 'Chưa có số liệu. Nhập số đơn vị hiện có rồi bấm Lưu.'
              : 'Cập nhật lần cuối ${fmt.format(last.toLocal())}',
          style: AppText.captionSm,
        ),
        const SizedBox(height: AppSpacing.sm),
        Text(
          'Khi điều phối, hệ thống lấy máu trong kho trước và chỉ gọi người '
          'hiến cho phần còn thiếu. Số liệu càng đúng, càng ít làm phiền '
          'người hiến.',
          style: AppText.bodySm.copyWith(color: AppColors.mute),
        ),
        const SizedBox(height: AppSpacing.xl),
        for (final InventoryItem item in inv.items)
          Padding(
            padding: const EdgeInsets.only(bottom: AppSpacing.sm),
            child: _row(item),
          ),
      ],
    );
  }

  Widget _row(InventoryItem item) {
    final bool changed = _isChanged(item);
    final TextEditingController c = _controllers[item.bloodGroupText]!;

    return Container(
      padding: const EdgeInsets.symmetric(
        horizontal: AppSpacing.lg,
        vertical: AppSpacing.md,
      ),
      decoration: BoxDecoration(
        color: AppColors.surfaceCard,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(
          color: changed ? AppColors.ink : Colors.transparent,
          width: 1.5,
        ),
      ),
      child: Row(
        children: [
          BloodBadge(item.bloodGroupText),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text('${item.unitsAvailable} đơn vị',
                    style: AppText.bodySmStrong),
                const SizedBox(height: 2),
                Text(
                  changed
                      ? 'Sẽ đổi thành ${_valueOf(item)}'
                      : (item.unitsAvailable == 0 ? 'Hết' : 'Hiện có'),
                  style: AppText.captionSm.copyWith(
                    color: changed
                        ? AppColors.ink
                        : (item.unitsAvailable == 0
                            ? AppColors.error
                            : AppColors.mute),
                    fontWeight: changed ? FontWeight.w700 : null,
                  ),
                ),
              ],
            ),
          ),
          IconButton(
            icon: const Icon(Icons.remove_circle_outline),
            tooltip: 'Bớt 1',
            onPressed: _saving || _valueOf(item) == 0
                ? null
                : () => _step(item, -1),
          ),
          SizedBox(
            width: 64,
            child: TextField(
              controller: c,
              enabled: !_saving,
              textAlign: TextAlign.center,
              keyboardType: TextInputType.number,
              inputFormatters: [
                FilteringTextInputFormatter.digitsOnly,
                LengthLimitingTextInputFormatter(4),
              ],
              style: AppText.headingMd,
              decoration: const InputDecoration(
                isDense: true,
                contentPadding: EdgeInsets.symmetric(vertical: 8),
              ),
              onChanged: (_) => setState(() {}),
            ),
          ),
          IconButton(
            icon: const Icon(Icons.add_circle_outline),
            tooltip: 'Thêm 1',
            onPressed: _saving || _valueOf(item) >= _maxUnits
                ? null
                : () => _step(item, 1),
          ),
        ],
      ),
    );
  }
}