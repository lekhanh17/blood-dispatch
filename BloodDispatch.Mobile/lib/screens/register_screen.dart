import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';
import 'package:latlong2/latlong.dart';

import '../core/design_tokens.dart';
import '../core/widgets.dart';
import '../providers/register_provider.dart';
import 'direct_contact_consent.dart';
import 'location_picker_screen.dart';

// =====================================================================
// DANG KY LAM NGUOI HIEN - hai buoc
//   Buoc 1  Tai khoan: ho ten, email, so dien thoai, mat khau
//   Buoc 2  Ho so hien mau: nhom mau, gioi tinh, ngay sinh, can nang,
//           vi tri nha
//
// Kiem tra tren app de bao loi som, nhung nguong lay DUNG theo
// AuthController (18-60 tuoi, nu >= 42 kg / nam >= 45 kg, toa do trong Viet Nam). May chu
// van kiem tra lai vi app co the bi qua mat.
//
// Dang ky xong tra ve email + mat khau qua Navigator.pop de man dang
// nhap tu dang nhap, AuthGate se dua vao man nguoi hien.
// =====================================================================

class RegisteredCredentials {
  const RegisteredCredentials(this.email, this.password);

  final String email;
  final String password;
}

class RegisterScreen extends ConsumerStatefulWidget {
  const RegisterScreen({super.key});

  @override
  ConsumerState<RegisterScreen> createState() => _RegisterScreenState();
}

class _RegisterScreenState extends ConsumerState<RegisterScreen> {
  int _step = 0;

  // Buoc 1
  final TextEditingController _name = TextEditingController();
  final TextEditingController _email = TextEditingController();
  final TextEditingController _phone = TextEditingController();
  final TextEditingController _password = TextEditingController();
  final TextEditingController _confirm = TextEditingController();
  bool _hidePassword = true;

  String? _nameError;
  String? _emailError;
  String? _phoneError;
  String? _passwordError;
  String? _confirmError;

  // Buoc 2
  String? _bloodGroup;
  String _rh = 'Positive';
  String? _gender;
  DateTime? _dob;
  final TextEditingController _weight = TextEditingController();
  final TextEditingController _address = TextEditingController();
  LatLng? _location;

  String? _profileError;
  String? _weightError;

  bool _busy = false;

  /// Dong y lien he truc tiep - mac dinh TAT, nguoi dung tu bat.
  bool _allowDirectContact = false;
  String? _error;

  static final RegExp _emailPattern = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');

  @override
  void dispose() {
    for (final TextEditingController c in [
      _name, _email, _phone, _password, _confirm, _weight, _address,
    ]) {
      c.dispose();
    }
    super.dispose();
  }

  // -------------------------------------------------------------------
  void _nextStep() {
    final String email = _email.text.trim();

    setState(() {
      _nameError = _name.text.trim().isEmpty ? 'Nhập họ và tên' : null;
      _emailError = _emailPattern.hasMatch(email) ? null : 'Email không hợp lệ';
      _phoneError = _phone.text.trim().length < 9 ? 'Số điện thoại không hợp lệ' : null;
      _passwordError =
          _password.text.length < 8 ? 'Mật khẩu tối thiểu 8 ký tự' : null;
      _confirmError =
          _confirm.text != _password.text ? 'Hai mật khẩu không khớp' : null;
    });

    if ([_nameError, _emailError, _phoneError, _passwordError, _confirmError]
        .every((String? e) => e == null)) {
      FocusScope.of(context).unfocus();
      setState(() => _step = 1);
    }
  }

  int _ageOf(DateTime dob) {
    final DateTime now = DateTime.now();
    int age = now.year - dob.year;
    if (DateTime(dob.year + age, dob.month, dob.day).isAfter(now)) age--;
    return age;
  }

  Future<void> _pickDob() async {
    final DateTime now = DateTime.now();
    final DateTime? picked = await showDatePicker(
      context: context,
      initialDate: _dob ?? DateTime(now.year - 25, 1, 1),
      firstDate: DateTime(now.year - 61, 1, 1),
      lastDate: now,
      helpText: 'Chọn ngày sinh',
    );
    if (picked != null) setState(() => _dob = picked);
  }

  Future<void> _pickLocation() async {
    final LatLng? picked = await Navigator.of(context).push<LatLng>(
      MaterialPageRoute<LatLng>(
        builder: (_) => LocationPickerScreen(initial: _location),
      ),
    );
    if (picked != null) setState(() => _location = picked);
  }

  // -------------------------------------------------------------------
  Future<void> _submit() async {
    final double? weight =
        double.tryParse(_weight.text.trim().replaceAll(',', '.'));

    String? problem;
    if (_bloodGroup == null) {
      problem = 'Chọn nhóm máu';
    } else if (_gender == null) {
      problem = 'Chọn giới tính';
    } else if (_dob == null) {
      problem = 'Chọn ngày sinh';
    } else if (_ageOf(_dob!) < 18 || _ageOf(_dob!) > 60) {
      problem = 'Người hiến máu phải từ 18 đến 60 tuổi';
    } else if (_location == null) {
      problem = 'Chọn vị trí nhà trên bản đồ';
    } else if (_location!.latitude < 8 ||
        _location!.latitude > 24 ||
        _location!.longitude < 102 ||
        _location!.longitude > 110) {
      problem = 'Vị trí phải nằm trong lãnh thổ Việt Nam';
    }

    // TT 26/2013/TT-BYT: nu it nhat 42 kg, nam (va Khac) it nhat 45 kg.
    final double minWeight = _gender == 'Female' ? 42 : 45;

    setState(() {
      _weightError = weight == null
          ? 'Nhập cân nặng'
          : (weight < minWeight
              ? 'Cân nặng tối thiểu là ${minWeight.toStringAsFixed(0)} kg'
              : null);
      _profileError = problem;
      _error = null;
    });

    if (problem != null || _weightError != null) return;

    FocusScope.of(context).unfocus();
    setState(() => _busy = true);

    final String email = _email.text.trim();

    try {
      await ref.read(registerRepositoryProvider).register(
            RegisterRequest(
              fullName: _name.text.trim(),
              email: email,
              phoneNumber: _phone.text.trim(),
              password: _password.text,
              bloodGroup: _bloodGroup!,
              rhFactor: _rh,
              gender: _gender!,
              dateOfBirth: _dob!,
              weightKg: weight!,
              latitude: _location!.latitude,
              longitude: _location!.longitude,
              addressText: _address.text.trim(),
              allowDirectContact: _allowDirectContact,
            ),
          );

      if (!mounted) return;
      Navigator.of(context).pop(RegisteredCredentials(email, _password.text));
    } catch (e) {
      setState(() {
        _busy = false;
        _error = e.toString().replaceFirst('Exception: ', '');
      });
    }
  }

  // -------------------------------------------------------------------
  @override
  Widget build(BuildContext context) {
    return PopScope(
      // O buoc 2, nut quay lai cua he thong dua ve buoc 1 thay vi thoat
      canPop: _step == 0,
      onPopInvokedWithResult: (bool didPop, Object? _) {
        if (!didPop) setState(() => _step = 0);
      },
      child: Scaffold(
        appBar: AppBar(
          title: Text(_step == 0 ? 'Tạo tài khoản' : 'Hồ sơ hiến máu'),
        ),

        bottomNavigationBar: BottomActionBar(
          child: AppButton(
            label: _step == 0 ? 'Tiếp tục' : 'Đăng ký',
            onPressed: _step == 0 ? _nextStep : _submit,
            loading: _busy,
            expand: true,
          ),
        ),

        body: ListView(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            AppSpacing.lg,
            AppSpacing.lg,
            AppSpacing.xxl,
          ),
          children: [
            _StepBar(step: _step),
            const SizedBox(height: AppSpacing.xl),
            ...(_step == 0 ? _accountStep() : _profileStep()),
          ],
        ),
      ),
    );
  }

  // -------------------------------------------------------------------
  List<Widget> _accountStep() => [
        AppTextField(
          controller: _name,
          label: 'Họ và tên',
          errorText: _nameError,
          textInputAction: TextInputAction.next,
        ),
        const SizedBox(height: AppSpacing.lg),
        AppTextField(
          controller: _email,
          label: 'Email',
          hint: 'ten@gmail.com',
          keyboardType: TextInputType.emailAddress,
          errorText: _emailError,
          textInputAction: TextInputAction.next,
        ),
        const SizedBox(height: AppSpacing.lg),
        AppTextField(
          controller: _phone,
          label: 'Số điện thoại',
          hint: '09xxxxxxxx',
          keyboardType: TextInputType.phone,
          errorText: _phoneError,
          textInputAction: TextInputAction.next,
        ),
        const SizedBox(height: AppSpacing.lg),
        AppTextField(
          controller: _password,
          label: 'Mật khẩu',
          hint: 'Tối thiểu 8 ký tự',
          obscureText: _hidePassword,
          errorText: _passwordError,
          textInputAction: TextInputAction.next,
          suffix: IconButton(
            icon: Icon(
              _hidePassword
                  ? Icons.visibility_outlined
                  : Icons.visibility_off_outlined,
              size: 20,
              color: AppColors.mute,
            ),
            onPressed: () => setState(() => _hidePassword = !_hidePassword),
          ),
        ),
        const SizedBox(height: AppSpacing.lg),
        AppTextField(
          controller: _confirm,
          label: 'Nhập lại mật khẩu',
          obscureText: _hidePassword,
          errorText: _confirmError,
          textInputAction: TextInputAction.done,
          onSubmitted: (_) => _nextStep(),
        ),
      ];

  // -------------------------------------------------------------------
  List<Widget> _profileStep() {
    final DateFormat df = DateFormat('dd/MM/yyyy');

    return [
      Text('Nhóm máu', style: AppText.bodySmStrong),
      const SizedBox(height: AppSpacing.sm),
      Wrap(
        spacing: AppSpacing.sm,
        runSpacing: AppSpacing.sm,
        children: [
          for (final String g in const ['A', 'B', 'AB', 'O'])
            _Choice(
              label: g,
              selected: _bloodGroup == g,
              onTap: () => setState(() => _bloodGroup = g),
            ),
        ],
      ),
      const SizedBox(height: AppSpacing.md),
      Wrap(
        spacing: AppSpacing.sm,
        children: [
          _Choice(
            label: 'Rh+',
            selected: _rh == 'Positive',
            onTap: () => setState(() => _rh = 'Positive'),
          ),
          _Choice(
            label: 'Rh−',
            selected: _rh == 'Negative',
            onTap: () => setState(() => _rh = 'Negative'),
          ),
        ],
      ),

      const SizedBox(height: AppSpacing.xl),
      Text('Giới tính', style: AppText.bodySmStrong),
      const SizedBox(height: AppSpacing.sm),
      Wrap(
        spacing: AppSpacing.sm,
        children: [
          _Choice(
            label: 'Nam',
            selected: _gender == 'Male',
            onTap: () => setState(() => _gender = 'Male'),
          ),
          _Choice(
            label: 'Nữ',
            selected: _gender == 'Female',
            onTap: () => setState(() => _gender = 'Female'),
          ),
          _Choice(
            label: 'Khác',
            selected: _gender == 'Other',
            onTap: () => setState(() => _gender = 'Other'),
          ),
        ],
      ),

      const SizedBox(height: AppSpacing.xl),
      _PickerTile(
        icon: Icons.cake_outlined,
        label: 'Ngày sinh',
        value: _dob == null
            ? 'Chưa chọn'
            : '${df.format(_dob!)}  ·  ${_ageOf(_dob!)} tuổi',
        onTap: _pickDob,
      ),
      const SizedBox(height: AppSpacing.sm),
      _PickerTile(
        icon: Icons.location_on_outlined,
        label: 'Vị trí nhà',
        value: _location == null
            ? 'Chạm để chọn trên bản đồ'
            : '${_location!.latitude.toStringAsFixed(5)}, '
                '${_location!.longitude.toStringAsFixed(5)}',
        onTap: _pickLocation,
      ),

      const SizedBox(height: AppSpacing.xl),
      AppTextField(
        controller: _weight,
        label: 'Cân nặng (kg)',
        hint: _gender == 'Female' ? 'Tối thiểu 42' : 'Tối thiểu 45',
        keyboardType: const TextInputType.numberWithOptions(decimal: true),
        errorText: _weightError,
        textInputAction: TextInputAction.next,
      ),
      const SizedBox(height: AppSpacing.lg),
      AppTextField(
        controller: _address,
        label: 'Địa chỉ (không bắt buộc)',
        hint: 'Số nhà, đường, phường, quận',
        textInputAction: TextInputAction.done,
      ),
      const SizedBox(height: AppSpacing.lg),
      DirectContactConsentTile(
        value: _allowDirectContact,
        onChanged: (bool v) => setState(() => _allowDirectContact = v),
      ),

      if (_profileError != null) ...[
        const SizedBox(height: AppSpacing.lg),
        NoticeBox(tone: NoticeTone.error, message: _profileError!),
      ],
      if (_error != null) ...[
        const SizedBox(height: AppSpacing.lg),
        NoticeBox(tone: NoticeTone.error, message: _error!),
      ],

      const SizedBox(height: AppSpacing.xl),
      const NoticeBox(
        message: 'Vị trí chỉ dùng để tính khoảng cách đến bệnh viện. '
            'Điều phối viên không thấy tên bạn cho tới khi bạn đồng ý hiến.',
      ),
    ];
  }
}

// ==================================================================
class _StepBar extends StatelessWidget {
  const _StepBar({required this.step});

  final int step;

  @override
  Widget build(BuildContext context) => Row(
        children: [
          for (int i = 0; i < 2; i++) ...[
            if (i > 0) const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: Container(
                height: 4,
                decoration: BoxDecoration(
                  color: i <= step ? AppColors.ink : AppColors.secondaryBg,
                  borderRadius: AppRadius.rFull,
                ),
              ),
            ),
          ],
        ],
      );
}

class _Choice extends StatelessWidget {
  const _Choice({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Material(
        color: selected ? AppColors.ink : AppColors.secondaryBg,
        borderRadius: AppRadius.rFull,
        child: InkWell(
          borderRadius: AppRadius.rFull,
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.symmetric(
              horizontal: AppSpacing.xl,
              vertical: AppSpacing.md,
            ),
            child: Text(
              label,
              style: AppText.bodySmStrong.copyWith(
                color: selected ? AppColors.onDark : AppColors.ink,
              ),
            ),
          ),
        ),
      );
}

class _PickerTile extends StatelessWidget {
  const _PickerTile({
    required this.icon,
    required this.label,
    required this.value,
    required this.onTap,
  });

  final IconData icon;
  final String label;
  final String value;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Material(
        color: AppColors.surfaceCard,
        borderRadius: AppRadius.rMd,
        child: InkWell(
          borderRadius: AppRadius.rMd,
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.lg),
            child: Row(
              children: [
                Icon(icon, size: 20, color: AppColors.mute),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(label, style: AppText.captionSm),
                      const SizedBox(height: 1),
                      Text(value, style: AppText.bodyStrong),
                    ],
                  ),
                ),
                const Icon(Icons.chevron_right, size: 20, color: AppColors.ash),
              ],
            ),
          ),
        ),
      );
}