// Program.cs
using System;
using System.Threading.Tasks;

namespace POSPrintService
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("🚀 Starting POS Print Service (Native C#)");
            Console.WriteLine($"📂 Working Directory: {AppDomain.CurrentDomain.BaseDirectory}");
            Console.WriteLine($"💻 OS: {Environment.OSVersion}");
            Console.WriteLine($"🧵 Process: {Environment.ProcessId}");
            Console.WriteLine();

            var server = new HttpServer(3001);

            // Handle shutdown
            Console.CancelKeyPress += (sender, e) =>
            {
                Console.WriteLine("\n⚠️ Shutting down...");
                server.Stop();
                Environment.Exit(0);
            };

            try
            {
                await server.StartAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Fatal error: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                Environment.Exit(1);
            }
        }
    }
}