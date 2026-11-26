namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO man "Hieu qua AI": so xac suat du doan voi ket qua THAT trong bang
// Calls. Tach theo cach uoc luong (mo hinh hoc may / cong thuc tay) doc
// tu ban ghi quyet dinh cua tung dot goi.
// =====================================================================

public sealed class AiPerformanceDto
{
    public string HospitalName { get; set; } = string.Empty;

    /// <summary>So ngay gan nhat duoc tinh.</summary>
    public int Days { get; set; }

    /// <summary>Duoi nguong nay ung dung canh bao "chua du du lieu".</summary>
    public int MinReliableCalls { get; set; }

    public List<EstimatorPerformanceDto> Estimators { get; set; } = new();
}

public sealed class EstimatorPerformanceDto
{
    /// <summary>"FastTree" hoac "Cong thuc tay" - ten ghi trong DecisionLogs.</summary>
    public string Estimator { get; set; } = string.Empty;

    /// <summary>So loi goi da co ket qua (nhan loi / tu choi / het han).</summary>
    public int CallCount { get; set; }

    /// <summary>So loi goi nguoi hien nhan loi (gom ca da hien va khong den).</summary>
    public int AcceptedCount { get; set; }

    /// <summary>Xac suat du doan trung binh.</summary>
    public double MeanPredicted { get; set; }

    /// <summary>Ty le nhan loi thuc te.</summary>
    public double ActualRate { get; set; }

    /// <summary>Du doan / thuc te. 1 = khop; 2 = du doan cao gap doi.</summary>
    public double? Ratio { get; set; }

    /// <summary>Brier score: trung binh (p - y)^2. Cang nho cang tot.</summary>
    public double Brier { get; set; }

    /// <summary>Sai so hieu chinh ECE: lech trung binh giua du doan va thuc te theo tung khoang.</summary>
    public double Ece { get; set; }

    /// <summary>AUC: kha nang xep nguoi se nhan loi len truoc. 0,5 = doan mo. Null neu thieu mot trong hai lop.</summary>
    public double? Auc { get; set; }

    /// <summary>Trong so nguoi nhan loi va da co ket qua cuoi: ty le den hien that.</summary>
    public double? ArrivalRate { get; set; }

    public List<CalibrationBinDto> Bins { get; set; } = new();
}

public sealed class CalibrationBinDto
{
    /// <summary>Vd. "20-30%".</summary>
    public string Label { get; set; } = string.Empty;
    public double From { get; set; }
    public double To { get; set; }

    public int Count { get; set; }

    /// <summary>Null neu khoang nay khong co loi goi nao.</summary>
    public double? MeanPredicted { get; set; }
    public double? ActualRate { get; set; }
}