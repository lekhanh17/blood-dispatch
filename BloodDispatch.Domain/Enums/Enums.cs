namespace BloodDispatch.Domain.Enums;

public enum BloodGroup { A = 1, B = 2, AB = 3, O = 4 }
public enum RhFactor { Positive = 1, Negative = 2 }
public enum Gender { Male = 1, Female = 2, Other = 3 }
public enum RequestPriority { Normal = 1, Urgent = 2, Critical = 3 }
public enum RequestStatus { Open = 1, Fulfilled = 2, Failed = 3, Cancelled = 4 }

// Accepted = da nhan loi, DANG TREN DUONG DEN (chua tinh mau)
// Donated  = dieu phoi vien xac nhan da den va da hien (tinh vao UnitsFulfilled)
// NoShow   = da nhan loi nhung khong den
// HealthDeferred = bam Dong y nhung tu khai suc khoe khong dat -> khong den,
//                  nguoi hien duoc tam hoan (Donor.DeferredUntil)
// CancelledByDonor = da nhan loi roi tu huy co bao truoc (ket viec, khong
//                  khoe, khong kip). Khac NoShow: nguoi hien chu dong bao,
//                  dieu phoi vien biet ngay de goi nguoi thay, khong phai
//                  doi het gio moi danh dau Khong den.
// Them gia tri o cuoi, KHONG doi so cu: cot ResponseStatus luu dang so.
public enum CallResponseStatus { Pending = 1, Accepted = 2, Declined = 3, Snoozed = 4, Expired = 5, Donated = 6, NoShow = 7, HealthDeferred = 8, CancelledByDonor = 9 }

public enum NotificationChannel { Fcm = 1, Sms = 2, Zalo = 3 }