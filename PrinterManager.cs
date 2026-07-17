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

        public string GetDefaultPrinter()
        {
            return _config?.DefaultPrinter;
        }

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
                    catch
                    {
                        // Skip problematic printers
                    }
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
                if (settings.IsValid)
                {
                    // Check if printer is ready
                    using (var printDoc = new PrintDocument())
                    {
                        printDoc.PrinterSettings.PrinterName = printerName;
                        // Try to get printer status
                        return "Ready";
                    }
                }
                return "Unknown";
            }
            catch
            {
                return "Unknown";
            }
        }

        private string GetPrinterPort(string printerName)
        {
            try
            {
                // Use WMI to get port
                var searcher = new System.Management.ManagementObjectSearcher(
                    $"SELECT * FROM Win32_Printer WHERE Name = '{printerName.Replace("\\", "\\\\")}'");

                foreach (var printer in searcher.Get())
                {
                    return printer["PortName"]?.ToString() ?? "Unknown";
                }
            }
            catch
            {
                // Fallback
            }
            return "Unknown";
        }

        private string GetPrinterDriver(string printerName)
        {
            try
            {
                var searcher = new System.Management.ManagementObjectSearcher(
                    $"SELECT * FROM Win32_Printer WHERE Name = '{printerName.Replace("\\", "\\\\")}'");

                foreach (var printer in searcher.Get())
                {
                    return printer["DriverName"]?.ToString() ?? "Unknown";
                }
            }
            catch
            {
                // Fallback
            }
            return "Unknown";
        }

        public PrintResponse PrintText(string text, string printerName = null, PrinterConfig config = null)
        {
            try
            {
                // Use provided config or load from file
                var printConfig = config ?? _config;
                var targetPrinter = printerName ?? printConfig.DefaultPrinter;

                Console.WriteLine($"🖨️ Printing to: {targetPrinter ?? "default"}");
                Console.WriteLine($"📝 Text length: {text.Length} characters");
                Console.WriteLine($"📄 Preview: {text.Substring(0, Math.Min(100, text.Length))}...");

                // Create print document
                var printDocument = new PrintDocument();

                if (!string.IsNullOrEmpty(targetPrinter))
                {
                    printDocument.PrinterSettings.PrinterName = targetPrinter;
                }

                // Validate printer exists
                if (!string.IsNullOrEmpty(targetPrinter))
                {
                    bool found = false;
                    foreach (string printer in PrinterSettings.InstalledPrinters)
                    {
                        if (printer == targetPrinter)
                        {
                            found = true;
                            break;
                        }
                    }
                    if (!found)
                    {
                        return new PrintResponse
                        {
                            Success = false,
                            Error = $"Printer '{targetPrinter}' not found"
                        };
                    }
                }

                // If using default printer and no printer set, use first available
                if (string.IsNullOrEmpty(targetPrinter) && PrinterSettings.InstalledPrinters.Count > 0)
                {
                    printDocument.PrinterSettings.PrinterName = PrinterSettings.InstalledPrinters[0];
                }

                // Setup print event
                var font = new Font(printConfig.FontFamily, printConfig.FontSize, FontStyle.Regular);
                //var font = new Font("Courier New", 8); // was 10
                var stringFormat = new StringFormat
                {
                    Alignment = StringAlignment.Near,
                    LineAlignment = StringAlignment.Near
                };

                printDocument.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
                // Handle different page sizes
                float pageWidth = 60; // Default 80mm
                if (printConfig.PageSize == "58mm")
                {
                    pageWidth = 60;
                }

                // Convert mm to 1/100 inch
                float pageWidthInHundredths = pageWidth * 3.937f;

                printDocument.DefaultPageSettings.PaperSize = new PaperSize("Custom",
                    (int)pageWidthInHundredths, 1000);

                bool printComplete = false;
                Exception printError = null;

                printDocument.PrintPage += (sender, e) =>
                {
                    try
                    {
                        var lines = text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                        float y = 10;
                        float leftMargin = 2;

                        foreach (var line in lines)
                        {
                            var trimmedLine = line.Trim();
                            if (string.IsNullOrEmpty(trimmedLine))
                            {
                                y += font.GetHeight(e.Graphics) + 2;
                                continue;
                            }

                            // Draw text
                            e.Graphics.DrawString(trimmedLine, font, Brushes.Black, leftMargin, y);
                            y += font.GetHeight(e.Graphics) + 2;

                            // Check if we need a new page
                            if (y > e.MarginBounds.Bottom - 20)
                            {
                                e.HasMorePages = true;
                                return;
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

                // Handle print completion
                printDocument.EndPrint += (sender, e) =>
                {
                    printComplete = true;
                };

                // Execute print
                try
                {
                    printDocument.Print();

                    // Wait for print to complete (with timeout)
                    int timeout = 30000; // 30 seconds
                    int elapsed = 0;
                    while (!printComplete && elapsed < timeout)
                    {
                        System.Threading.Thread.Sleep(100);
                        elapsed += 100;
                        System.Windows.Forms.Application.DoEvents();
                    }

                    if (printError != null)
                    {
                        return new PrintResponse
                        {
                            Success = false,
                            Error = printError.Message
                        };
                    }

                    if (!printComplete)
                    {
                        return new PrintResponse
                        {
                            Success = false,
                            Error = "Print timeout"
                        };
                    }

                    return new PrintResponse
                    {
                        Success = true,
                        PrinterUsed = targetPrinter ?? "default",
                        Method = "Native Windows Print"
                    };
                }
                catch (Exception ex)
                {
                    // Fallback: Try RAW printing
                    Console.WriteLine($"⚠️ PrintDocument failed, trying RAW: {ex.Message}");
                    return PrintRaw(text, targetPrinter);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Print error: {ex.Message}");
                return new PrintResponse
                {
                    Success = false,
                    Error = ex.Message
                };
            }
        }

        private PrintResponse PrintRaw(string text, string printerName)
        {
            try
            {
                // Use Win32 API for RAW printing
                var printer = printerName ?? GetDefaultPrinter();
                if (string.IsNullOrEmpty(printer))
                {
                    return new PrintResponse
                    {
                        Success = false,
                        Error = "No printer specified"
                    };
                }

                // Use Windows print spooler API via P/Invoke
                IntPtr hPrinter;
                if (!Win32Print.OpenPrinter(printer, out hPrinter, IntPtr.Zero))
                {
                    return new PrintResponse
                    {
                        Success = false,
                        Error = $"Failed to open printer: {printer}"
                    };
                }

                try
                {
                    Win32Print.DOC_INFO_1 docInfo = new Win32Print.DOC_INFO_1
                    {
                        pDocName = "POS Print Job",
                        pOutputFile = null,
                        pDatatype = "RAW"
                    };

                    if (!Win32Print.StartDocPrinter(hPrinter, 1, ref docInfo))
                    {
                        return new PrintResponse
                        {
                            Success = false,
                            Error = "Failed to start document"
                        };
                    }

                    if (!Win32Print.StartPagePrinter(hPrinter))
                    {
                        Win32Print.EndDocPrinter(hPrinter);
                        return new PrintResponse
                        {
                            Success = false,
                            Error = "Failed to start page"
                        };
                    }

                    // Write the text as bytes
                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    IntPtr pBytes = Marshal.AllocHGlobal(bytes.Length);
                    try
                    {
                        Marshal.Copy(bytes, 0, pBytes, bytes.Length);
                        int written = 0;
                        if (!Win32Print.WritePrinter(hPrinter, pBytes, bytes.Length, out written))
                        {
                            return new PrintResponse
                            {
                                Success = false,
                                Error = "Failed to write to printer"
                            };
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pBytes);
                    }

                    Win32Print.EndPagePrinter(hPrinter);
                    Win32Print.EndDocPrinter(hPrinter);

                    return new PrintResponse
                    {
                        Success = true,
                        PrinterUsed = printer,
                        Method = "RAW Print"
                    };
                }
                finally
                {
                    Win32Print.ClosePrinter(hPrinter);
                }
            }
            catch (Exception ex)
            {
                return new PrintResponse
                {
                    Success = false,
                    Error = $"RAW print failed: {ex.Message}"
                };
            }
        }
    }

    // Win32 API P/Invoke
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