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
// RequestClosed  = da nhan loi nhung yeu cau da dong (qua han chot, bi huy,
//                  hoac du mau tu lau) ma chua ai xac nhan Da hien / Khong
//                  den. Tac vu nen tu chuyen sang trang thai nay de nguoi
//                  hien khong bi "treo" o trang thai dang den mai mai (chi
//                  muc duy nhat UX_Calls_Donor_Live se chan moi loi goi moi).
// Them gia tri o cuoi, KHONG doi so cu: cot ResponseStatus luu dang so.
public enum CallResponseStatus { Pending = 1, Accepted = 2, Declined = 3, Snoozed = 4, Expired = 5, Donated = 6, NoShow = 7, HealthDeferred = 8, CancelledByDonor = 9, RequestClosed = 10 }

public enum NotificationChannel { Fcm = 1, Sms = 2, Zalo = 3 }

// Kenh dieu phoi vien TU lien he nguoi hien bang app co san tren may
// (muc lien he truc tiep). Khac NotificationChannel: day la nguoi goi tay,
// khong phai he thong gui. Luu dang so - chi THEM o cuoi.
public enum ContactChannel { Phone = 1, Sms = 2, Zalo = 3 }

// Tinh nang C - nguoi hien chu dong dang ky hien tai mot benh vien.
// Pending   = cho benh vien xac nhan
// Accepted  = benh vien da nhan, co gio hen (ScheduledAt)
// Declined  = benh vien tu choi (co ly do) hoac huy lich da hen
// Cancelled = nguoi hien tu huy
// Completed = da den va da hien (tao Donation)
// NoShow    = da hen nhung khong den
// Expired   = het khung gio ma benh vien chua xu ly (Pending), hoac lich da hen
//             qua 12 gio ma khong ai danh dau Da hien / Khong den
public enum OfferStatus { Pending = 1, Accepted = 2, Declined = 3, Cancelled = 4, Completed = 5, NoShow = 6, Expired = 7 }

// Khung gio tiep nhan hien mau trong ngay (xem OfferRules).
public enum OfferSlot { Morning = 1, Afternoon = 2 }

// Che pham mau (muc 6.4). Yeu cau mau ghi ro can che pham nao; kho dem
// theo che pham. Platelets / Plasma: nguoi hien hien bang GAN TACH.
// Luu dang so - chi THEM o cuoi, khong doi so cu.
public enum BloodComponent { WholeBlood = 1, RedCells = 2, Platelets = 3, Plasma = 4 }

// Ly do mot lan thay doi ton kho (so cai kho - muc 6.4, la dau vao cua
// canh bao sap thieu mau muc 6.8). Luu dang so - chi THEM o cuoi.
//   Received = nhap kho (lo moi)
//   Issued   = xuat cho mot yeu cau mau (he thong tu lay khi dieu phoi, hoac
//              dieu phoi vien ghi da phat)
//   Adjusted = dieu chinh sau kiem ke
//   Expired  = huy vi qua han dung
public enum InventoryMovementReason { Received = 1, Issued = 2, Adjusted = 3, Expired = 4 }