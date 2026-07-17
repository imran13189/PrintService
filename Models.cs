// Models.cs
using System.Text.Json.Serialization;

namespace POSPrintService
{
    public class PrintRequest
    {
        [JsonPropertyName("data")]
        public object Data { get; set; }

        [JsonPropertyName("printerName")]
        public string PrinterName { get; set; }
    }

    public class PrintResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("error")]
        public string Error { get; set; }

        [JsonPropertyName("printerUsed")]
        public string PrinterUsed { get; set; }

        [JsonPropertyName("method")]
        public string Method { get; set; }
    }

    public class PrinterConfig
    {
        [JsonPropertyName("defaultPrinter")]
        public string DefaultPrinter { get; set; }

        [JsonPropertyName("pageSize")]
        public string PageSize { get; set; } = "58mm";

        [JsonPropertyName("fontSize")]
        public int FontSize { get; set; } = 10;

        [JsonPropertyName("fontFamily")]
        public string FontFamily { get; set; } = "Courier New";

        [JsonPropertyName("bold")]
        public bool Bold { get; set; } = true;

        [JsonPropertyName("logoBase64")]
        public string LogoBase64 { get; set; }

        // ----- STATIC PAYMENT QR / IMAGE -----
        [JsonPropertyName("paymentQRBase64")]
        public string PaymentQRBase64 { get; set; } // static image for payment QR
    }

    public class PrinterInfo
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("isDefault")]
        public bool IsDefault { get; set; }

        [JsonPropertyName("status")]
        public string Status { get; set; }

        [JsonPropertyName("port")]
        public string Port { get; set; }

        [JsonPropertyName("driver")]
        public string Driver { get; set; }
    }
}