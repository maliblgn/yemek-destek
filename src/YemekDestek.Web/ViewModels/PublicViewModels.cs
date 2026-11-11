using System.ComponentModel.DataAnnotations;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.ViewModels;

public record InstitutionTodayItem(
    string Name,
    InstitutionType Type,
    string District,
    string City,
    DistributionDay? Today,
    DistributionPhase? Phase,
    int Applications);

public class HomeViewModel
{
    public IReadOnlyList<InstitutionTodayItem> Institutions { get; init; } = [];
    public int TotalDelivered { get; init; }
    public int InstitutionCount { get; init; }
    public DateOnly Today { get; init; }
}

public class FeedbackViewModel
{
    [Range(1, 5, ErrorMessage = "Lütfen 1 ile 5 arasında bir puan seçin.")]
    [Display(Name = "Puanınız")]
    public int Rating { get; set; }

    [Required(ErrorMessage = "Lütfen görüşünüzü yazın.")]
    [StringLength(1000, MinimumLength = 5, ErrorMessage = "Mesaj 5 ile 1000 karakter arasında olmalıdır.")]
    [Display(Name = "Görüşünüz")]
    public string Message { get; set; } = string.Empty;
}

public class StatusViewModel
{
    public int Code { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
