using System.ComponentModel.DataAnnotations;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.ViewModels;

public record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}

public class InstitutionFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Kurum adı zorunludur.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Kurum adı 3 ile 150 karakter arasında olmalıdır.")]
    [Display(Name = "Kurum adı")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Kurum türü")]
    public InstitutionType Type { get; set; } = InstitutionType.Dormitory;

    [Required(ErrorMessage = "Adres zorunludur.")]
    [StringLength(300, ErrorMessage = "Adres en fazla 300 karakter olabilir.")]
    [Display(Name = "Adres")]
    public string Address { get; set; } = string.Empty;

    [Required(ErrorMessage = "İlçe zorunludur.")]
    [StringLength(80)]
    [Display(Name = "İlçe")]
    public string District { get; set; } = string.Empty;

    [Required(ErrorMessage = "İl zorunludur.")]
    [StringLength(80)]
    [Display(Name = "İl")]
    public string City { get; set; } = "Konya";

    [StringLength(20)]
    [Display(Name = "İletişim telefonu")]
    public string? ContactPhone { get; set; }

    [Display(Name = "Aktif")]
    public bool IsActive { get; set; } = true;

    [Range(1, 5000, ErrorMessage = "Kontenjan 1 ile 5000 arasında olmalıdır.")]
    [Display(Name = "Varsayılan kontenjan")]
    public int DefaultCapacity { get; set; } = 30;

    [Display(Name = "Başvuru başlangıcı")]
    public TimeOnly DefaultApplicationOpens { get; set; } = new(17, 0);

    [Display(Name = "Başvuru bitişi")]
    public TimeOnly DefaultApplicationCloses { get; set; } = new(18, 0);

    [Display(Name = "Teslim başlangıcı")]
    public TimeOnly DefaultPickupStarts { get; set; } = new(19, 0);

    [Display(Name = "Teslim bitişi")]
    public TimeOnly DefaultPickupEnds { get; set; } = new(20, 0);
}

public record InstitutionListItem(int Id, string Name, InstitutionType Type, string District, string City, bool IsActive, int StaffCount, int DayCount);

public class StaffFormViewModel
{
    public string? Id { get; set; }

    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Ad soyad 3 ile 100 karakter arasında olmalıdır.")]
    [Display(Name = "Ad soyad")]
    public string FullName { get; set; } = string.Empty;

    [RegularExpression(Validation.PhonePattern, ErrorMessage = Validation.PhoneMessage)]
    [Display(Name = "Telefon numarası")]
    public string? Phone { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Kurum seçilmelidir.")]
    [Display(Name = "Kurum")]
    public int InstitutionId { get; set; }
}

public record StaffListItem(string Id, string FullName, string? Phone, string? Institution, bool IsSuspended, DateTime? LastLoginAt);

public record UserListItem(string Id, string FullName, string? Phone, DateTime CreatedAt, bool IsSuspended, int Applications, int Delivered, int NoShow);

public record TemporaryPasswordViewModel(string FullName, string Phone, string Password, string ReturnUrl, string ReturnLabel);

public class UserDetailViewModel
{
    public required ApplicationUser User { get; init; }
    public required IReadOnlyList<MealApplication> Applications { get; init; }
    public int NoShowCount { get; init; }
    public int NoShowThreshold { get; init; }
    public bool CreatedAtCounter { get; init; }
}

public class SettingsViewModel
{
    [Range(0, 120, ErrorMessage = "0 ile 120 ay arasında bir değer girin (0 = otomatik silme kapalı).")]
    [Display(Name = "Veri saklama süresi (ay)")]
    public int DataRetentionMonths { get; set; }

    [Range(1, 50, ErrorMessage = "1 ile 50 arasında bir değer girin.")]
    [Display(Name = "Gelmeme uyarı eşiği")]
    public int NoShowWarningThreshold { get; set; }

    [Display(Name = "SMS bildirimleri")]
    public bool SmsEnabled { get; set; }
}

public class AnnouncementFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Başlık zorunludur.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Başlık 3 ile 150 karakter arasında olmalıdır.")]
    [Display(Name = "Başlık")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Duyuru metni zorunludur.")]
    [StringLength(2000, ErrorMessage = "Duyuru en fazla 2000 karakter olabilir.")]
    [Display(Name = "Duyuru metni")]
    public string Body { get; set; } = string.Empty;

    [Display(Name = "Kurum")]
    public int? InstitutionId { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Yayından kalkış tarihi")]
    public DateOnly? ExpiresOn { get; set; }
}

public class ReportFilterViewModel
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public int? InstitutionId { get; set; }
}
