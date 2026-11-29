using System.ComponentModel.DataAnnotations;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.ViewModels;

public class InstitutionRequestViewModel
{
    [Required(ErrorMessage = "Kurum adını girin."), StringLength(150, MinimumLength = 3), Display(Name = "Kurum adı")]
    public string Name { get; set; } = string.Empty;
    [EnumDataType(typeof(InstitutionType)), Display(Name = "Kurum türü")]
    public InstitutionType Type { get; set; } = InstitutionType.Dormitory;
    [Required, StringLength(300), Display(Name = "Açık adres")]
    public string Address { get; set; } = string.Empty;
    [Required, StringLength(80), Display(Name = "İl")]
    public string City { get; set; } = string.Empty;
    [Required, StringLength(80), Display(Name = "İlçe")]
    public string District { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 3), Display(Name = "Yetkili adı soyadı")]
    public string ContactName { get; set; } = string.Empty;
    [Required, RegularExpression(Validation.PhonePattern, ErrorMessage = Validation.PhoneMessage), Display(Name = "Yetkili cep telefonu")]
    public string ContactPhone { get; set; } = string.Empty;
    [EmailAddress, StringLength(254), Display(Name = "E-posta (isteğe bağlı)")]
    public string? ContactEmail { get; set; }
    [StringLength(1000), Display(Name = "Ek bilgi (isteğe bağlı)")]
    public string? Note { get; set; }
    [Range(typeof(bool), "true", "true", ErrorMessage = "Başvuru için aydınlatma metnini onaylayın.")]
    public bool Consent { get; set; }
}
