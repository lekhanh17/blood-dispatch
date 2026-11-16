using System.ComponentModel.DataAnnotations;
using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cua man hinh Kho mau.
//
// Luon tra du 8 nhom (A+, A-, B+, B-, AB+, AB-, O+, O-), ke ca nhom
// chua co dong nao trong co so du lieu (tra 0). Ung dung khong phai tu
// biet co nhung nhom nao.
// =====================================================================

public sealed class InventoryDto
{
    public Guid HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;
    public List<InventoryItemDto> Items { get; set; } = new();
}

public sealed class InventoryItemDto
{
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }

    /// <summary>Dang hien thi san, vd. "A+", "O-".</summary>
    public string BloodGroupText { get; set; } = string.Empty;

    public int UnitsAvailable { get; set; }

    /// <summary>Lan cap nhat gan nhat. Null = chua tung co so lieu.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class UpdateInventoryDto
{
    /// <summary>
    /// Chi Admin can gui. Dieu phoi vien luon sua kho cua benh vien minh,
    /// gia tri gui len (neu co) bi bo qua.
    /// </summary>
    public Guid? HospitalId { get; set; }

    [MinLength(1)]
    public List<UpdateInventoryItemDto> Items { get; set; } = new();
}

public sealed class UpdateInventoryItemDto
{
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }

    /// <summary>So don vi moi.</summary>
    [Range(0, 9999)]
    public int UnitsAvailable { get; set; }

    /// <summary>
    /// So don vi ung dung THAY luc mo man hinh. Neu trong luc dieu phoi
    /// vien dang sua ma he thong vua lay mau tu kho cho mot yeu cau, so
    /// trong co so du lieu se khac so nay -> tu choi luu (409) de khong
    /// ghi de mat lan lay mau do.
    /// </summary>
    public int ExpectedUnits { get; set; }
}