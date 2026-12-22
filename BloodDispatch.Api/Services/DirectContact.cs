using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Services;

// =====================================================================
// LIEN HE TRUC TIEP NGUOI HIEN (goi dien / SMS / Zalo)
//
// Ban do sau khi dieu phoi da cho thay ai duoc chon. Muc nay them duong
// lui khi nguoi hien chua mo thong bao: dieu phoi vien bam Goi / SMS /
// Zalo, app mo ung dung co san tren may (deep link) - khong can Zalo OA,
// khong can tong dai SMS.
//
// Ba nguyen tac:
//   1. CHI nguoi da duoc thuat toan chon (co loi goi) - khong mo danh ba
//      ca vung: goi tay hang loat pha phan chong lam phien cua thuat toan
//      va lo vi tri, so dien thoai nguoi hien.
//   2. Nguoi CHUA nhan loi: chi khi ho da dong y truoc (DirectContactConsentAt)
//      va loi goi da cho du lau (mac dinh 5 phut) de thong bao day co co hoi
//      truoc. So dien thoai cua ho KHONG nam trong man chi tiet, chi tra ve
//      khi dieu phoi vien bam lien he - va lan bam do duoc ghi lai.
//   3. Nguoi DA nhan loi: lo ten + so nhu truoc (can de don tiep, hoi gio den).
// =====================================================================

public sealed class DirectContactOptions
{
    public const string Section = "Dispatch:DirectContact";

    /// <summary>Loi goi Pending phai cho bay nhieu phut moi duoc lien he truc tiep.</summary>
    public int PendingDelayMinutes { get; set; } = 5;

    public TimeSpan PendingDelay => TimeSpan.FromMinutes(Math.Clamp(PendingDelayMinutes, 0, 60));
}

/// <summary>Trang thai lien he truc tiep cua mot loi goi, nhin tu man dieu phoi vien.</summary>
public enum ContactState
{
    /// <summary>Khong lien he truc tiep (tu choi, het han, ca da dong...).</summary>
    None,

    /// <summary>Da nhan loi / da hien / khong den: ten + so nam san trong man chi tiet.</summary>
    Visible,

    /// <summary>Chua tra loi, da dong y, da cho du lau: so tra ve khi bam lien he (co ghi nhat ky).</summary>
    Available,

    /// <summary>Chua tra loi, da dong y nhung vua gui: con cho toi ContactAvailableAt.</summary>
    Waiting,

    /// <summary>Chua tra loi va chua dong y lien he truc tiep.</summary>
    NoConsent,

    /// <summary>Duoc phep nhung tai khoan khong co so dien thoai.</summary>
    NoPhone
}

public readonly record struct ContactDecision(ContactState State, DateTimeOffset? AvailableAt)
{
    /// <summary>Duoc bam Goi / SMS / Zalo ngay bay gio.</summary>
    public bool CanContact => State is ContactState.Visible or ContactState.Available;
}

public static class DirectContactPolicy
{
    private static readonly CallResponseStatus[] VisibleStatuses =
    {
        CallResponseStatus.Accepted, CallResponseStatus.Donated, CallResponseStatus.NoShow
    };

    public static bool IsVisibleStatus(CallResponseStatus s) => VisibleStatuses.Contains(s);

    /// <summary>
    /// Quyet dinh lien he cho mot loi goi. Thuan tuy (khong doc CSDL) de
    /// man chi tiet va endpoint lien he dung CHUNG mot luat.
    /// </summary>
    public static ContactDecision Decide(
        CallResponseStatus status,
        bool requestOpen,
        DateTimeOffset sentAt,
        DateTimeOffset expiresAt,
        DateTimeOffset? consentAt,
        string? phone,
        DateTimeOffset now,
        TimeSpan pendingDelay)
    {
        bool hasPhone = !string.IsNullOrWhiteSpace(phone);

        if (IsVisibleStatus(status))
            return new(hasPhone ? ContactState.Visible : ContactState.NoPhone, null);

        if (status != CallResponseStatus.Pending) return new(ContactState.None, null);

        // Loi goi da het han hoac ca da dong: khong con ly do lam phien ho.
        if (!requestOpen || expiresAt <= now) return new(ContactState.None, null);

        // Rut lai dong y = null -> an ngay, ke ca lan truoc da lien he.
        if (consentAt is null) return new(ContactState.NoConsent, null);
        if (!hasPhone) return new(ContactState.NoPhone, null);

        var availableAt = sentAt + pendingDelay;
        // Het han truoc khi toi gio duoc lien he: coi nhu khong lien he.
        if (availableAt >= expiresAt) return new(ContactState.None, null);

        return now < availableAt
            ? new(ContactState.Waiting, availableAt)
            : new(ContactState.Available, null);
    }
}
