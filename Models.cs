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