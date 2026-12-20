using System.ComponentModel.DataAnnotations;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Services;

namespace YemekDestek.Web.ViewModels;

public class DayFormViewModel
{
    public int? Id { get; set; }

    [Display(Name = "Tarih")]
    [DataType(DataType.Date)]
    public DateOnly Date { get; set; }

    [Range(1, DistributionService.MaxCapacity, ErrorMessage = "Kontenjan 1 ile 5000 arasında olmalıdır.")]
    [Display(Name = "Porsiyon sayısı (henüz belli değilse boş bırakın)")]
    public int? Capacity { get; set; }

    [Display(Name = "Başvuru başlangıcı")]
    public TimeOnly ApplicationOpens { get; set; }

    [Display(Name = "Başvuru bitişi")]
    public TimeOnly ApplicationCloses { get; set; }

    [Display(Name = "Teslim başlangıcı")]
    public TimeOnly PickupStarts { get; set; }

    [Display(Name = "Teslim bitişi")]
    public TimeOnly PickupEnds { get; set; }

    [StringLength(300, ErrorMessage = "Menü notu en fazla 300 karakter olabilir.")]
    [Display(Name = "Menü / not")]
    public string? MenuNote { get; set; }

    public bool DateLocked { get; set; }

    public DayInput ToInput() => new(Date, Capacity, ApplicationOpens, ApplicationCloses, PickupStarts, PickupEnds, MenuNote);
}

public record DayListItem(int Id, DateOnly Date, int Capacity, DistributionPhase Phase, int Applications, int Delivered, int Waitlisted);

public record ApplicationRow(
    int Id,
    int? Position,
    string FullName,
    string MaskedPhone,
    DateTime CreatedAt,
    bool HasPriority,
    ApplicationStatus Status,
    int NoShowCount,
    bool ByStaff,
    DateTime? DeliveredAt);

public class DayDetailsViewModel
{
    public required DistributionDay Day { get; init; }
    public required DistributionPhase Phase { get; init; }
    public required IReadOnlyList<ApplicationRow> Rows { get; init; }
    public int NoShowThreshold { get; init; }
    public int Active => Rows.Count(r => r.Status is not (ApplicationStatus.Withdrawn or ApplicationStatus.Cancelled));
    public int Delivered => Rows.Count(r => r.Status == ApplicationStatus.Delivered);
    public int Approved => Rows.Count(r => r.Status is ApplicationStatus.Approved or ApplicationStatus.Delivered or ApplicationStatus.NoShow);
    public int Waitlisted => Rows.Count(r => r.Status == ApplicationStatus.Waitlisted);
}

public class StaffDashboardViewModel
{
    public string InstitutionName { get; init; } = string.Empty;
    public DateOnly Today { get; init; }
    public InstitutionStatusRow? TodayStatus { get; init; }
    public IReadOnlyList<DayListItem> Upcoming { get; init; } = [];
    public IReadOnlyList<DailyPoint> Last14Days { get; init; } = [];
}

public class DeliveryViewModel
{
    public DistributionDay? Today { get; init; }
    public DistributionPhase? Phase { get; init; }
    public int Delivered { get; init; }
    public int Approved { get; init; }
    public DeliveryCandidate? Candidate { get; init; }
    public string? Error { get; init; }
}

public class CounterRegisterViewModel
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Ad soyad 3 ile 100 karakter arasında olmalıdır.")]
    [Display(Name = "Ad soyad")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Telefon numarası zorunludur.")]
    [RegularExpression(Validation.PhonePattern, ErrorMessage = Validation.PhoneMessage)]
    [Display(Name = "Telefon numarası")]
    public string Phone { get; set; } = string.Empty;

    [Range(typeof(bool), "true", "true", ErrorMessage = "Kişiye aydınlatma metni okunmalı ve onayı alınmalıdır.")]
    public bool ConsentConfirmed { get; set; }
}

public record CounterPerson(string Id, string FullName, string Phone, bool IsSuspended, MealApplication? TodayApplication, int NoShowCount);

public class CounterViewModel
{
    public string? Phone { get; init; }
    public bool Searched { get; init; }
    public bool IsPersonnel { get; init; }
    public CounterPerson? Person { get; init; }
    public DistributionDay? Today { get; init; }
    public DistributionPhase? Phase { get; init; }
    public CounterRegisterViewModel Register { get; init; } = new();
}
