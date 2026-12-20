namespace BloodDispatch.Optimization;

/// <summary>
/// q_i - kha nang nguoi hien DAT kham sang loc khi da den noi (muc 6.9).
///
/// Ban dau chi phan biet nguoi chua tung hien va nguoi da hien: nguoi hien
/// lan dau thuong bi loai khi kham nhieu hon. Hai ti le la GIA DINH dat
/// trong appsettings.json, chua hieu chinh tu du lieu that - he thong hien
/// chua ghi nhan "den noi nhung khong dat kham" thanh trang thai rieng.
/// Vi vay mac dinh TAT (Dispatch:ScreeningPass:Enabled = false): bo giai
/// va ket qua mo phong giu nguyen nhu bao cao.
/// </summary>
public sealed record ScreeningPassModel
{
    public double FirstTimeRate { get; }
    public double RepeatRate { get; }

    public ScreeningPassModel(double firstTimeRate, double repeatRate)
    {
        // Ti le 0 se lam p*q = 0, bo giai khong bao gio chon ai: chan ngay
        // luc khoi dong thay vi de dieu phoi am tham that bai.
        if (firstTimeRate is <= 0 or > 1 || double.IsNaN(firstTimeRate))
            throw new ArgumentOutOfRangeException(nameof(firstTimeRate), "Ti le phai trong khoang (0; 1].");
        if (repeatRate is <= 0 or > 1 || double.IsNaN(repeatRate))
            throw new ArgumentOutOfRangeException(nameof(repeatRate), "Ti le phai trong khoang (0; 1].");

        FirstTimeRate = firstTimeRate;
        RepeatRate = repeatRate;
    }

    /// <summary>q_i theo so tuan tu lan hien truoc (int.MaxValue = chua tung hien).</summary>
    public double For(int weeksSinceLastDonation)
        => weeksSinceLastDonation == int.MaxValue ? FirstTimeRate : RepeatRate;
}
