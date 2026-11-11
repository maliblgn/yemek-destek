using QRCoder;

namespace YemekDestek.Web.Services;

public class QrCodeService
{
    /// <summary>Returns an inline SVG for the pickup token. The payload carries only a random token, never personal data.</summary>
    public string RenderSvg(string qrToken)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(SecureCodes.QrPrefix + qrToken, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(data);
        return svg.GetGraphic(new System.Drawing.Size(240, 240), "#111827", "#FFFFFF", drawQuietZones: true,
            sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}
