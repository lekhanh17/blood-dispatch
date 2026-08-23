namespace BloodDispatch.Domain.Enums;

public enum BloodGroup { A = 1, B = 2, AB = 3, O = 4 }
public enum RhFactor { Positive = 1, Negative = 2 }
public enum Gender { Male = 1, Female = 2, Other = 3 }
public enum RequestPriority { Normal = 1, Urgent = 2, Critical = 3 }
public enum RequestStatus { Open = 1, Fulfilled = 2, Failed = 3, Cancelled = 4 }
public enum CallResponseStatus { Pending = 1, Accepted = 2, Declined = 3, Snoozed = 4, Expired = 5 }
public enum NotificationChannel { Fcm = 1, Sms = 2, Zalo = 3 }