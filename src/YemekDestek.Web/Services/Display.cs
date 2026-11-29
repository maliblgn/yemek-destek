using YemekDestek.Web.Domain;

namespace YemekDestek.Web.Services;

/// <summary>Turkish labels and badge styles for enums, shared by views and exports.</summary>
public static class Display
{
    public static string Capacity(int capacity) => capacity > 0 ? capacity.ToString() : "Belirleniyor";
    public static string Status(ApplicationStatus s) => s switch
    {
        ApplicationStatus.Pending => "Sırada",
        ApplicationStatus.Approved => "Onaylandı",
        ApplicationStatus.Waitlisted => "Bekleme Listesi",
        ApplicationStatus.Delivered => "Teslim Edildi",
        ApplicationStatus.NoShow => "Gelmedi",
        ApplicationStatus.Withdrawn => "Geri Çekildi",
        ApplicationStatus.Cancelled => "İptal",
        _ => s.ToString()
    };

    public static string Badge(ApplicationStatus s) => s switch
    {
        ApplicationStatus.Pending => "badge-soft-blue",
        ApplicationStatus.Approved => "badge-soft-green",
        ApplicationStatus.Waitlisted => "badge-soft-yellow",
        ApplicationStatus.Delivered => "badge-soft-teal",
        ApplicationStatus.NoShow => "badge-soft-red",
        _ => "badge-soft-gray"
    };

    public static string Status(DistributionStatus s) => s switch
    {
        DistributionStatus.Scheduled => "Planlandı",
        DistributionStatus.Allocated => "Sıralandı",
        DistributionStatus.Completed => "Tamamlandı",
        DistributionStatus.Cancelled => "İptal",
        _ => s.ToString()
    };

    public static string Phase(DistributionPhase p) => p switch
    {
        DistributionPhase.Upcoming => "Başvuru bekleniyor",
        DistributionPhase.Accepting => "Başvuruya açık",
        DistributionPhase.AwaitingAllocation => "Sıralanıyor",
        DistributionPhase.AwaitingCapacity => "Porsiyon bilgisi bekleniyor",
        DistributionPhase.Allocated => "Sıralandı, teslim bekleniyor",
        DistributionPhase.Pickup => "Teslim sürüyor",
        DistributionPhase.Completed => "Tamamlandı",
        DistributionPhase.Cancelled => "İptal edildi",
        _ => p.ToString()
    };

    public static string Badge(DistributionPhase p) => p switch
    {
        DistributionPhase.Upcoming => "badge-soft-gray",
        DistributionPhase.Accepting => "badge-soft-green",
        DistributionPhase.AwaitingAllocation => "badge-soft-yellow",
        DistributionPhase.Allocated => "badge-soft-blue",
        DistributionPhase.Pickup => "badge-soft-purple",
        DistributionPhase.Completed => "badge-soft-teal",
        DistributionPhase.Cancelled => "badge-soft-red",
        _ => "badge-soft-gray"
    };

    public static string Type(InstitutionType t) => t switch
    {
        InstitutionType.Dormitory => "Yurt",
        InstitutionType.Cafeteria => "Yemekhane",
        InstitutionType.Restaurant => "Restoran",
        InstitutionType.Hospital => "Hastane",
        _ => "Diğer"
    };
}
