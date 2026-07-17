// PrinterManager.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace POSPrintService
{
    public class PrinterManager
    {
        private readonly string _configPath;
        private PrinterConfig _config;

        public PrinterManager()
        {
            _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "printer-config.json");
            _config = LoadConfig();
        }

        public PrinterConfig LoadConfig()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    var json = File.ReadAllText(_configPath);
                    return JsonSerializer.Deserialize<PrinterConfig>(json) ?? new PrinterConfig();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ Config load error: {ex.Message}");
            }
            return new PrinterConfig();
        }

        public void SaveConfig(PrinterConfig config)
        {
            try
            {
                _config = config;
                var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_configPath, json);
                Console.WriteLine($"✅ Config saved: {config.DefaultPrinter}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Config save error: {ex.Message}");
            }
        }

        public string GetDefaultPrinter() => _config?.DefaultPrinter;

        public List<PrinterInfo> GetPrinters()
        {
            var printers = new List<PrinterInfo>();
            try
            {
                foreach (string printer in PrinterSettings.InstalledPrinters)
                {
                    try
                    {
                        var settings = new PrinterSettings { PrinterName = printer };
                        printers.Add(new PrinterInfo
                        {
                            Name = printer,
                            IsDefault = settings.IsDefaultPrinter,
                            Status = GetPrinterStatus(printer),
                            Port = GetPrinterPort(printer),
                            Driver = GetPrinterDriver(printer)
                        });
                    }
                    catch { /* skip problematic printers */ }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error getting printers: {ex.Message}");
            }
            return printers.OrderByDescending(p => p.IsDefault).ToList();
        }

        private string GetPrinterStatus(string printerName)
        {
            try
            {
                var settings = new PrinterSettings { PrinterName = printerName };
                if (settings.IsValid) return "Ready";
                return "Unknown";
            }
            catch { return "Unknown"; }
        }

        private string GetPrinterPort(string printerName)
        {
            try
            {
                var searcher = new System.Management.ManagementObjectSearcher(
                    $"SELECT * FROM Win32_Printer WHERE Name = '{printerName.Replace("\\", "\\\\")}'");
                foreach (var printer in searcher.Get())
                    return printer["PortName"]?.ToString() ?? "Unknown";
            }
            catch { }
            return "Unknown";
        }

        private string GetPrinterDriver(string printerName)
        {
            try
            {
                var searcher = new System.Management.ManagementObjectSearcher(
                    $"SELECT * FROM Win32_Printer WHERE Name = '{printerName.Replace("\\", "\\\\")}'");
                foreach (var printer in searcher.Get())
                    return printer["DriverName"]?.ToString() ?? "Unknown";
            }
            catch { }
            return "Unknown";
        }

        public PrintResponse PrintText(string text, string printerName = null, PrinterConfig config = null)
        {
            try
            {
                var printConfig = config ?? _config;
                var targetPrinter = printerName ?? printConfig.DefaultPrinter;

                Console.WriteLine($"🖨️ Printing to: {targetPrinter ?? "default"}");
                Console.WriteLine($"📝 Text length: {text.Length} characters");

                var printDocument = new PrintDocument();

                if (!string.IsNullOrEmpty(targetPrinter))
                    printDocument.PrinterSettings.PrinterName = targetPrinter;

                // Validate printer exists
                if (!string.IsNullOrEmpty(targetPrinter))
                {
                    bool found = false;
                    foreach (string printer in PrinterSettings.InstalledPrinters)
                    {
                        if (printer == targetPrinter) { found = true; break; }
                    }
                    if (!found)
                        return new PrintResponse { Success = false, Error = $"Printer '{targetPrinter}' not found" };
                }

                if (string.IsNullOrEmpty(targetPrinter) && PrinterSettings.InstalledPrinters.Count > 0)
                    printDocument.PrinterSettings.PrinterName = PrinterSettings.InstalledPrinters[0];

                // --- Setup font with bold support ---
                var fontStyle = printConfig.Bold ? FontStyle.Bold : FontStyle.Regular;
                var font = new Font(printConfig.FontFamily, printConfig.FontSize, fontStyle);

                // --- Load logo image from Base64 ---
                Image logoImage = null;
                if (!string.IsNullOrEmpty(printConfig.LogoBase64))
                {
                    try
                    {
                        byte[] imageBytes = Convert.FromBase64String(printConfig.LogoBase64);
                        using var ms = new MemoryStream(imageBytes);
                        logoImage = Image.FromStream(ms);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"⚠️ Failed to load logo: {ex.Message}");
                    }
                }

                // --- Load payment QR image from Base64 ---
                Image paymentQRImage = null;
                if (!string.IsNullOrEmpty(printConfig.PaymentQRBase64))
                {
                    try
                    {
                        byte[] imageBytes = Convert.FromBase64String(printConfig.PaymentQRBase64);
                        using var ms = new MemoryStream(imageBytes);
                        paymentQRImage = Image.FromStream(ms);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"⚠️ Failed to load payment QR: {ex.Message}");
                    }
                }

                // --- Page settings ---
                printDocument.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
                float pageWidth = printConfig.PageSize == "58mm" ? 60 : 80;
                float pageWidthInHundredths = pageWidth * 3.937f;
                printDocument.DefaultPageSettings.PaperSize = new PaperSize("Custom",
                    (int)pageWidthInHundredths, 2000);

                bool printComplete = false;
                Exception printError = null;

                // Check if this is a kitchen order
                bool isKitchenOrder = text.Contains("KITCHEN ORDER", StringComparison.OrdinalIgnoreCase);

                printDocument.PrintPage += (sender, e) =>
                {
                    try
                    {
                        float y = 10;
                        float leftMargin = 2;

                        // 1. Draw logo at the top
                        if (logoImage != null)
                        {
                            float maxWidth = 200;
                            float ratio = Math.Min(maxWidth / logoImage.Width, 1);
                            int width = (int)(logoImage.Width * ratio);
                            int height = (int)(logoImage.Height * ratio);
                            e.Graphics.DrawImage(logoImage, leftMargin, y, width, height);
                            y += height + 10;
                        }

                        // 2. Draw the receipt text
                        var lines = text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                        foreach (var line in lines)
                        {
                            var trimmedLine = line.Trim();
                            if (string.IsNullOrEmpty(trimmedLine))
                            {
                                y += font.GetHeight(e.Graphics) + 2;
                                continue;
                            }

                            e.Graphics.DrawString(trimmedLine, font, Brushes.Black, leftMargin, y);
                            y += font.GetHeight(e.Graphics) + 2;

                            if (y > e.MarginBounds.Bottom - 20)
                            {
                                e.HasMorePages = true;
                                return;
                            }
                        }

                        // 3. Draw payment QR image (centered)
                        if (paymentQRImage != null)
                        {
                            y += 10; // spacing before QR

                            // Scale image to fit width (max 250px, but keep within page width)
                            float maxWidth = Math.Min(250, e.PageBounds.Width - 4);
                            float ratio = Math.Min(maxWidth / paymentQRImage.Width, 1);
                            int width = (int)(paymentQRImage.Width * ratio);
                            int height = (int)(paymentQRImage.Height * ratio);

                            // Center horizontally: left = (pageWidth - imageWidth) / 2
                            float centerX = (e.PageBounds.Width - width) / 2f;
                            if (centerX < 0) centerX = 0;

                            e.Graphics.DrawImage(paymentQRImage, centerX, y, width, height);
                            y += height + 10;

                            // 4. Add "Thank You" text (centered, only for sales)
                            if (!isKitchenOrder)
                            {
                                string thankYouText = "Thank You!";
                                float textWidth = e.Graphics.MeasureString(thankYouText, font).Width;
                                float textCenterX = (e.PageBounds.Width - textWidth) / 2f;
                                if (textCenterX < 0) textCenterX = 0;

                                e.Graphics.DrawString(thankYouText, font, Brushes.Black, textCenterX, y);
                                y += font.GetHeight(e.Graphics) + 10;
                            }

                            // Add extra blank lines to push paper before cut (5 lines)
                            for (int i = 0; i < 5; i++)
                            {
                                y += font.GetHeight(e.Graphics) + 2;
                            }
                        }

                        e.HasMorePages = false;
                    }
                    catch (Exception ex)
                    {
                        printError = ex;
                        e.HasMorePages = false;
                    }
                };

                printDocument.EndPrint += (sender, e) => printComplete = true;

                try
                {
                    printDocument.Print();

                    int timeout = 30000;
                    int elapsed = 0;
                    while (!printComplete && elapsed < timeout)
                    {
                        System.Threading.Thread.Sleep(100);
                        elapsed += 100;
                        System.Windows.Forms.Application.DoEvents();
                    }

                    if (printError != null)
                        return new PrintResponse { Success = false, Error = printError.Message };
                    if (!printComplete)
                        return new PrintResponse { Success = false, Error = "Print timeout" };

                    return new PrintResponse
                    {
                        Success = true,
                        PrinterUsed = targetPrinter ?? "default",
                        Method = "Native Windows Print"
                    };
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"⚠️ PrintDocument failed, trying RAW: {ex.Message}");
                    return PrintRaw(text, targetPrinter);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Print error: {ex.Message}");
                return new PrintResponse { Success = false, Error = ex.Message };
            }
        }

        private PrintResponse PrintRaw(string text, string printerName)
        {
            try
            {
                var printer = printerName ?? GetDefaultPrinter();
                if (string.IsNullOrEmpty(printer))
                    return new PrintResponse { Success = false, Error = "No printer specified" };

                IntPtr hPrinter;
                if (!Win32Print.OpenPrinter(printer, out hPrinter, IntPtr.Zero))
                    return new PrintResponse { Success = false, Error = $"Failed to open printer: {printer}" };

                try
                {
                    Win32Print.DOC_INFO_1 docInfo = new Win32Print.DOC_INFO_1
                    {
                        pDocName = "POS Print Job",
                        pOutputFile = null,
                        pDatatype = "RAW"
                    };

                    if (!Win32Print.StartDocPrinter(hPrinter, 1, ref docInfo))
                        return new PrintResponse { Success = false, Error = "Failed to start document" };

                    if (!Win32Print.StartPagePrinter(hPrinter))
                    {
                        Win32Print.EndDocPrinter(hPrinter);
                        return new PrintResponse { Success = false, Error = "Failed to start page" };
                    }

                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    IntPtr pBytes = Marshal.AllocHGlobal(bytes.Length);
                    try
                    {
                        Marshal.Copy(bytes, 0, pBytes, bytes.Length);
                        int written;
                        if (!Win32Print.WritePrinter(hPrinter, pBytes, bytes.Length, out written))
                            return new PrintResponse { Success = false, Error = "Failed to write to printer" };
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pBytes);
                    }

                    Win32Print.EndPagePrinter(hPrinter);
                    Win32Print.EndDocPrinter(hPrinter);
                    return new PrintResponse { Success = true, PrinterUsed = printer, Method = "RAW Print" };
                }
                finally
                {
                    Win32Print.ClosePrinter(hPrinter);
                }
            }
            catch (Exception ex)
            {
                return new PrintResponse { Success = false, Error = $"RAW print failed: {ex.Message}" };
            }
        }
    }

    // Win32 API P/Invoke (unchanged)
    public static class Win32Print
    {
        [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool OpenPrinter(string pPrinterName, out IntPtr hPrinter, IntPtr pDefault);

        [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool ClosePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool StartDocPrinter(IntPtr hPrinter, int level, [In] ref DOC_INFO_1 pDocInfo);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndDocPrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool StartPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBytes, int dwCount, out int dwWritten);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct DOC_INFO_1
        {
            public string pDocName;
            public string pOutputFile;
            public string pDatatype;
        }
    }
}