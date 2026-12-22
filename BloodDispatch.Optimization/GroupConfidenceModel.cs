namespace BloodDispatch.Optimization;

/// <summary>
/// g_i - do tin cay cua nhom mau nguoi hien (tinh nang B).
///
/// Da xac minh bang xet nghiem cua benh vien: 1,0. Con tu khai: UnverifiedRate.
/// Moc 0,9 la GIA DINH dua tren nghien cuu doi chieu tu khai voi xet nghiem:
/// nhan vien y te My khai dung ABO khoang 91% (Nurses' Health Study), sinh
/// vien khoi suc khoe Saudi khai dung ca ABO lan Rh 75,5% (J Blood Med 2021).
/// Khai sai khong phai luc nao cung la khong truyen duoc, nen chon 0,9 chu
/// khong lay ti le sai lam he so. Hieu chinh lai khi he thong co du lieu that:
/// ti le Donation co TestedBloodGroup khac DeclaredBloodGroup.
/// </summary>
public sealed record GroupConfidenceModel
{
    public double UnverifiedRate { get; }

    public GroupConfidenceModel(double unverifiedRate)
    {
        // 0 se lam moi nguoi chua xac minh co ky vong 0: bo giai khong bao gio
        // chon ho - he thong moi chay thi chua ai duoc xac minh. Chan ngay luc
        // khoi dong thay vi de dieu phoi am tham that bai.
        if (unverifiedRate is <= 0 or > 1 || double.IsNaN(unverifiedRate))
            throw new ArgumentOutOfRangeException(nameof(unverifiedRate), "Ti le phai trong khoang (0; 1].");

        UnverifiedRate = unverifiedRate;
    }

    public double For(bool bloodGroupVerified) => bloodGroupVerified ? 1.0 : UnverifiedRate;
}
