// HttpServer.cs
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace POSPrintService
{
    public class HttpServer
    {
        private readonly HttpListener _listener;
        private readonly PrinterManager _printerManager;
        private readonly int _port;
        private bool _isRunning;

        public HttpServer(int port = 3001)
        {
            _port = port;
            _printerManager = new PrinterManager();
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{_port}/");
            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
        }

        public async Task StartAsync()
        {
            try
            {
                _listener.Start();
                _isRunning = true;
                Console.WriteLine($"✅ HTTP Server running on http://localhost:{_port}");
                while (_isRunning)
                {
                    var context = await _listener.GetContextAsync();
                    _ = Task.Run(() => ProcessRequest(context));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Server error: {ex.Message}");
                throw;
            }
        }

        public void Stop()
        {
            _isRunning = false;
            _listener.Stop();
            _listener.Close();
        }

        private async Task ProcessRequest(HttpListenerContext context)
        {
            var request = context.Request;
            var response = context.Response;

            try
            {
                response.Headers.Add("Access-Control-Allow-Origin", "*");
                response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS, PUT, DELETE");
                response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Authorization");

                if (request.HttpMethod == "OPTIONS")
                {
                    response.StatusCode = 200;
                    response.Close();
                    return;
                }

                Console.WriteLine($"📨 {request.HttpMethod} {request.Url.LocalPath}");

                var path = request.Url.LocalPath.ToLower();

                switch (path)
                {
                    case "/api/health":
                        await HandleHealthCheck(response);
                        break;
                    case "/api/printers":
                        await HandleGetPrinters(response);
                        break;
                    case "/api/print":
                        if (request.HttpMethod == "POST")
                            await HandlePrint(response, request);
                        else
                            await SendError(response, 405, "Method not allowed");
                        break;
                    case "/api/print-text":
                        if (request.HttpMethod == "POST")
                            await HandlePrintText(response, request);
                        else
                            await SendError(response, 405, "Method not allowed");
                        break;
                    case "/api/printer/default":
                        if (request.HttpMethod == "POST")
                            await HandleSetDefaultPrinter(response, request);
                        else
                            await SendError(response, 405, "Method not allowed");
                        break;
                    default:
                        await SendError(response, 404, "Not found");
                        break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Request error: {ex.Message}");
                await SendError(response, 500, ex.Message);
            }
        }

        private async Task HandleHealthCheck(HttpListenerResponse response)
        {
            var data = new
            {
                status = "healthy",
                service = "POS Print Service",
                version = "2.0.0",
                platform = Environment.OSVersion.Platform.ToString(),
                timestamp = DateTime.UtcNow.ToString("o")
            };
            await SendJson(response, 200, data);
        }

        private async Task HandleGetPrinters(HttpListenerResponse response)
        {
            var printers = _printerManager.GetPrinters();
            var defaultPrinter = _printerManager.GetDefaultPrinter();
            await SendJson(response, 200, new { printers, defaultPrinter, count = printers.Count });
        }

        private async Task HandlePrint(HttpListenerResponse response, HttpListenerRequest request)
        {
            try
            {
                var body = await ReadRequestBody(request);
                var json = JsonDocument.Parse(body);
                var root = json.RootElement;

                string printerName = null;
                PrinterConfig config = null;
                object printData = null;

                if (root.TryGetProperty("data", out var dataElement))
                    printData = dataElement;

                if (root.TryGetProperty("printerName", out var printerElement))
                    printerName = printerElement.GetString();

                // Extract config (only the fields that remain)
                if (root.TryGetProperty("config", out var configElement))
                {
                    config = new PrinterConfig();
                    if (configElement.TryGetProperty("fontSize", out var fp)) config.FontSize = fp.GetInt32();
                    if (configElement.TryGetProperty("pageSize", out var pp)) config.PageSize = pp.GetString();
                    if (configElement.TryGetProperty("fontFamily", out var ffp)) config.FontFamily = ffp.GetString();
                    if (configElement.TryGetProperty("bold", out var bp)) config.Bold = bp.GetBoolean();
                    if (configElement.TryGetProperty("logoBase64", out var lp)) config.LogoBase64 = lp.GetString();
                    if (configElement.TryGetProperty("paymentQRBase64", out var qrp)) config.PaymentQRBase64 = qrp.GetString(); // NEW
                }

                string textToPrint = ExtractText(printData);
                if (string.IsNullOrEmpty(textToPrint))
                {
                    await SendError(response, 400, "No text to print");
                    return;
                }

                if (config == null)
                    config = _printerManager.LoadConfig();

                // Call the updated PrintText (no barcode parameter)
                var result = _printerManager.PrintText(textToPrint, printerName, config);
                await SendJson(response, result.Success ? 200 : 500, result);
            }
            catch (Exception ex)
            {
                await SendError(response, 500, ex.Message);
            }
        }

        private async Task HandlePrintText(HttpListenerResponse response, HttpListenerRequest request)
        {
            try
            {
                var body = await ReadRequestBody(request);
                var json = JsonDocument.Parse(body);
                var root = json.RootElement;

                string text = null, printerName = null;
                if (root.TryGetProperty("text", out var te)) text = te.GetString();
                if (root.TryGetProperty("printerName", out var pe)) printerName = pe.GetString();

                if (string.IsNullOrEmpty(text))
                {
                    await SendError(response, 400, "No text provided");
                    return;
                }

                var result = _printerManager.PrintText(text, printerName);
                await SendJson(response, result.Success ? 200 : 500, result);
            }
            catch (JsonException) { await SendError(response, 400, "Invalid JSON"); }
            catch (Exception ex) { await SendError(response, 500, ex.Message); }
        }

        private async Task HandleSetDefaultPrinter(HttpListenerResponse response, HttpListenerRequest request)
        {
            try
            {
                var body = await ReadRequestBody(request);
                var json = JsonDocument.Parse(body);
                var root = json.RootElement;

                if (!root.TryGetProperty("printerName", out var pe))
                {
                    await SendError(response, 400, "Printer name required");
                    return;
                }
                var printerName = pe.GetString();
                if (string.IsNullOrEmpty(printerName))
                {
                    await SendError(response, 400, "Printer name required");
                    return;
                }

                var config = _printerManager.LoadConfig();
                config.DefaultPrinter = printerName;
                _printerManager.SaveConfig(config);

                await SendJson(response, 200, new { success = true, defaultPrinter = printerName });
            }
            catch (JsonException) { await SendError(response, 400, "Invalid JSON"); }
            catch (Exception ex) { await SendError(response, 500, ex.Message); }
        }

        private string ExtractText(object printData)
        {
            try
            {
                if (printData is JsonElement element)
                {
                    if (element.ValueKind == JsonValueKind.String) return element.GetString();
                    if (element.ValueKind == JsonValueKind.Array)
                    {
                        var sb = new StringBuilder();
                        foreach (var item in element.EnumerateArray())
                        {
                            if (item.TryGetProperty("value", out var v)) sb.AppendLine(v.GetString());
                            else if (item.TryGetProperty("text", out var t)) sb.AppendLine(t.GetString());
                            else sb.AppendLine(item.ToString());
                        }
                        return sb.ToString();
                    }
                    return element.ToString();
                }
                return printData?.ToString() ?? "";
            }
            catch { return printData?.ToString() ?? ""; }
        }

        private async Task<string> ReadRequestBody(HttpListenerRequest request)
        {
            using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
            return await reader.ReadToEndAsync();
        }

        private async Task SendJson(HttpListenerResponse response, int statusCode, object data)
        {
            response.StatusCode = statusCode;
            response.ContentType = "application/json";
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            var buffer = Encoding.UTF8.GetBytes(json);
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            response.Close();
        }

        private async Task SendError(HttpListenerResponse response, int statusCode, string message)
        {
            await SendJson(response, statusCode, new { success = false, error = message });
        }
    }
}