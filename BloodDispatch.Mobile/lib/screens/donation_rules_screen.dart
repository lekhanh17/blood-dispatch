import 'package:flutter/material.dart';

import '../core/design_tokens.dart';

// =====================================================================
// THONG TIN DIEU KIEN HIEN MAU
//
// Mo tu banner o trang chu nguoi hien. Ba muc:
//   - conditions : tieu chuan nguoi hien (tuoi, can nang, luong mau)
//   - interval   : khoang cach giua hai lan hien
//   - deferral   : cac truong hop tam hoan hien mau
//
// NGUON: Thong tu 26/2013/TT-BYT huong dan hoat dong truyen mau
//   Dieu 4 - tieu chuan nguoi hien mau
//   Dieu 5 - tri hoan hien mau
//   Dieu 6 - khoang cach giua hai lan hien
// Dieu 4 va Dieu 6 trich gan nguyen van; Dieu 5 dien dat lai cho gon.
// Moi thay doi noi dung phai doi chieu lai voi van ban goc.
// =====================================================================

enum RulesSection { conditions, interval, deferral }

class DonationRulesScreen extends StatefulWidget {
  const DonationRulesScreen({
    super.key,
    this.initial = RulesSection.conditions,
  });

  /// Muc can cuon toi khi mo man hinh
  final RulesSection initial;

  @override
  State<DonationRulesScreen> createState() => _DonationRulesScreenState();
}

class _DonationRulesScreenState extends State<DonationRulesScreen> {
  final Map<RulesSection, GlobalKey> _keys = {
    for (final RulesSection s in RulesSection.values) s: GlobalKey(),
  };

  @override
  void initState() {
    super.initState();
    // Doi khung hinh dau tien ve xong moi cuon duoc
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final BuildContext? ctx = _keys[widget.initial]?.currentContext;
      if (ctx != null && widget.initial != RulesSection.conditions) {
        Scrollable.ensureVisible(
          ctx,
          duration: const Duration(milliseconds: 350),
          curve: Curves.easeOut,
        );
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Điều kiện hiến máu')),
      body: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.xl,
          AppSpacing.lg,
          AppSpacing.xxl,
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Theo Thông tư 26/2013/TT-BYT của Bộ Y tế hướng dẫn hoạt động '
              'truyền máu.',
              style: AppText.bodySm.copyWith(color: AppColors.mute),
            ),
            const SizedBox(height: AppSpacing.xl),

            // ---------------------------------------------------------
            _Section(
              key: _keys[RulesSection.conditions],
              icon: Icons.fact_check_outlined,
              title: 'Ai được hiến máu',
              reference: 'Điều 4',
              children: const [
                _Rule(
                  label: 'Tuổi',
                  text: 'Từ đủ 18 tuổi đến 60 tuổi.',
                ),
                _Rule(
                  label: 'Cân nặng – hiến máu toàn phần',
                  text: 'Ít nhất 42 kg đối với phụ nữ, 45 kg đối với nam giới.',
                ),
                _Rule(
                  label: 'Lượng máu mỗi lần',
                  text: 'Người từ 45 kg trở lên hiến không quá 9 ml/kg cân '
                      'nặng và không quá 500 ml mỗi lần.',
                ),
                _Rule(
                  label: 'Hiến thành phần máu bằng gạn tách',
                  text: 'Cân nặng ít nhất 50 kg.',
                ),
                _Rule(
                  label: 'Phụ nữ',
                  text: 'Không mang thai vào thời điểm đăng ký hiến máu.',
                ),
              ],
            ),

            // ---------------------------------------------------------
            _Section(
              key: _keys[RulesSection.interval],
              icon: Icons.hourglass_bottom,
              title: 'Khoảng cách giữa hai lần hiến',
              reference: 'Điều 6',
              children: const [
                _Rule(
                  label: 'Máu toàn phần hoặc khối hồng cầu',
                  text: 'Tối thiểu 12 tuần giữa hai lần liên tiếp.',
                ),
                _Rule(
                  label: 'Huyết tương hoặc tiểu cầu (gạn tách)',
                  text: 'Tối thiểu 2 tuần giữa hai lần liên tiếp.',
                ),
              ],
              note: 'BloodDispatch điều phối hiến máu toàn phần nên áp dụng '
                  'mốc 12 tuần (84 ngày): trong thời gian này bạn sẽ không '
                  'nhận lời gọi.',
            ),

            // ---------------------------------------------------------
            _Section(
              key: _keys[RulesSection.deferral],
              icon: Icons.pause_circle_outline,
              title: 'Khi nào cần tạm hoãn',
              reference: 'Điều 5 (diễn đạt lại)',
              children: const [
                _Rule(
                  label: '12 tháng',
                  text: 'Sau khi khỏi phẫu thuật, khỏi sốt rét, giang mai, '
                      'lao, uốn ván, viêm não, viêm màng não, tiêm phòng dại '
                      'sau khi bị động vật cắn, được truyền máu hoặc chế phẩm '
                      'máu, sinh con hoặc chấm dứt thai nghén.',
                ),
                _Rule(
                  label: '6 tháng',
                  text: 'Sau khi xăm trên da, xỏ lỗ, tiếp xúc với máu '
                      'của người có nguy cơ hoặc mắc bệnh lây qua đường máu, '
                      'khỏi thương hàn, nhiễm trùng huyết, rắn cắn, viêm tắc '
                      'động mạch hoặc tĩnh mạch, viêm tủy xương, viêm tụy.',
                ),
                _Rule(
                  label: '4 tuần',
                  text: 'Sau khi khỏi viêm dạ dày ruột, viêm đường tiết niệu, '
                      'viêm da nhiễm trùng, viêm phế quản, viêm phổi, sởi, '
                      'ho gà, quai bị, sốt xuất huyết, kiết lỵ, rubella, tả; '
                      'sau khi tiêm vắc xin rubella, sởi, thương hàn, tả, '
                      'quai bị, thủy đậu, BCG.',
                ),
                _Rule(
                  label: '7 ngày',
                  text: 'Sau khi khỏi cúm, cảm lạnh, viêm họng, đau nửa đầu, '
                      'sau khi tiêm các loại vắc xin khác.',
                ),
              ],
              note: 'Khi bấm "Đồng ý" một lời gọi, ứng dụng hỏi nhanh các mục '
                  'này. Nếu cần tạm hoãn, hệ thống tự ngừng gọi bạn đến hết '
                  'thời gian hoãn.',
            ),

            const SizedBox(height: AppSpacing.sm),
            Container(
              padding: const EdgeInsets.all(AppSpacing.md),
              decoration: const BoxDecoration(
                color: AppColors.surfaceCard,
                borderRadius: AppRadius.rMd,
              ),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Icon(Icons.local_hospital_outlined,
                      size: 18, color: AppColors.mute),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(
                    child: Text(
                      'Thông tin trên giúp bạn tự kiểm tra trước. Tại bệnh '
                      'viện bạn vẫn được khám sàng lọc, bác sĩ là người quyết '
                      'định cuối cùng.',
                      style: AppText.bodySm,
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

// =====================================================================
class _Section extends StatelessWidget {
  const _Section({
    super.key,
    required this.icon,
    required this.title,
    required this.reference,
    required this.children,
    this.note,
  });

  final IconData icon;
  final String title;
  final String reference;
  final List<Widget> children;
  final String? note;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.xxl),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(icon, color: AppColors.primary),
              const SizedBox(width: AppSpacing.sm),
              Expanded(child: Text(title, style: AppText.headingLg)),
            ],
          ),
          const SizedBox(height: 2),
          Text(reference, style: AppText.captionSm),
          const SizedBox(height: AppSpacing.md),
          Container(
            padding: const EdgeInsets.all(AppSpacing.md),
            decoration: const BoxDecoration(
              color: AppColors.surfaceCard,
              borderRadius: AppRadius.rMd,
            ),
            child: Column(
              children: [
                for (int i = 0; i < children.length; i++) ...[
                  if (i > 0) const Divider(height: AppSpacing.xl),
                  children[i],
                ],
              ],
            ),
          ),
          if (note != null) ...[
            const SizedBox(height: AppSpacing.sm),
            Text(note!, style: AppText.captionMd),
          ],
        ],
      ),
    );
  }
}

class _Rule extends StatelessWidget {
  const _Rule({required this.label, required this.text});

  final String label;
  final String text;

  @override
  Widget build(BuildContext context) {
    return Align(
      alignment: Alignment.centerLeft,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label, style: AppText.bodySmStrong),
          const SizedBox(height: 2),
          Text(text, style: AppText.bodyMd),
        ],
      ),
    );
  }
}