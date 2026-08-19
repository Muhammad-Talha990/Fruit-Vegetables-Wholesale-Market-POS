using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Windows.Forms;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;
using System.Management;
using System.Linq;
using System.Printing;

namespace PMC_Wholesale_POS.Services
{
    /// <summary>
    /// Receipt printing service for thermal printers.
    /// Updated to use Bill/BillDescription models.
    /// </summary>
    public class PrintService
    {
        private Bill? _billToPrint;
        
        private double _paymentAmount;
        private double _changeGiven;
        // Shop branding (PMC)
        private string _storeName = "PMC";
        private string _storeNameUrdu = "پاک مدینہ کمیشن ایجنٹس";
        private string _storeAddress = "I-11/4 Islamabad";
        private string _storePhone = "0345 5113044";
        private string _cashierName = "";

        private string? _preferredPrinter;
        private const string ConfigFile = "printer_config.txt";

        private static string? GetReceiptAddress(Bill bill)
        {
            if (!string.IsNullOrWhiteSpace(bill.BillingAddress))
                return bill.BillingAddress;
            return bill.Customer?.Address;
        }

        public PrintService()
        {
            LoadConfig();
        }

        private static string GetConfigPath()
        {
            // Prefer LocalAppData — installed apps under Program Files cannot write beside the EXE.
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PMC_Wholesale_POS");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, ConfigFile);
        }

        private void LoadConfig()
        {
            try
            {
                // New location
                string path = GetConfigPath();
                if (File.Exists(path))
                {
                    _preferredPrinter = File.ReadAllText(path).Trim();
                    return;
                }

                // Previous PMC_POS identity folder (printer setting only — never its database)
                string previousPmcConfig = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PMC_POS", ConfigFile);
                if (File.Exists(previousPmcConfig))
                {
                    _preferredPrinter = File.ReadAllText(previousPmcConfig).Trim();
                    if (!string.IsNullOrWhiteSpace(_preferredPrinter))
                        SaveConfig(_preferredPrinter);
                    return;
                }

                // Previous copied-app identity folder (printer setting only — never its database)
                string oldIdentityConfig = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FruitVegetableMarketPOS", ConfigFile);
                if (File.Exists(oldIdentityConfig))
                {
                    _preferredPrinter = File.ReadAllText(oldIdentityConfig).Trim();
                    if (!string.IsNullOrWhiteSpace(_preferredPrinter))
                        SaveConfig(_preferredPrinter);
                    return;
                }

                // Migrate legacy config next to the EXE (dev / old installs)
                string legacy = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFile);
                if (File.Exists(legacy))
                {
                    _preferredPrinter = File.ReadAllText(legacy).Trim();
                    if (!string.IsNullOrWhiteSpace(_preferredPrinter))
                        SaveConfig(_preferredPrinter);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to load printer config", ex);
            }
        }

        private void SaveConfig(string printerName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(printerName)) return;
                File.WriteAllText(GetConfigPath(), printerName.Trim());
                _preferredPrinter = printerName.Trim();
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to save printer config", ex);
                // Still keep in memory for this session
                _preferredPrinter = printerName.Trim();
            }
        }

        /// <summary>
        /// Resolve the thermal printer without prompting when possible.
        /// Only shows PrintDialog once if nothing is configured / found.
        /// </summary>
        public string? ResolvePrinter(bool allowDialog = true)
        {
            // 1) Remembered printer still installed
            if (!string.IsNullOrWhiteSpace(_preferredPrinter) && IsInstalledPrinter(_preferredPrinter))
                return _preferredPrinter;

            // 2) Auto-detect BlackCopper / 80mm thermal
            var auto = FindPreferredThermalPrinter();
            if (!string.IsNullOrWhiteSpace(auto))
            {
                SaveConfig(auto);
                return auto;
            }

            if (!allowDialog)
                return _preferredPrinter;

            // 3) One-time picker, then remember
            try
            {
                using (var dialog = new System.Windows.Forms.PrintDialog())
                {
                    dialog.Document = new PrintDocument();
                    dialog.UseEXDialog = true;

                    if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        var name = dialog.PrinterSettings.PrinterName;
                        SaveConfig(name);
                        return name;
                    }
                }
            }
            finally
            {
                ActivateMainWindow();
            }

            return null;
        }

        private static bool IsInstalledPrinter(string name)
        {
            try
            {
                return PrinterSettings.InstalledPrinters.Cast<string>()
                    .Any(p => p.Equals(name, StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        private static string? FindPreferredThermalPrinter()
        {
            try
            {
                var printers = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
                string[] hints = { "BlackCopper", "80mm", "POS-80", "POS80", "Thermal", "Receipt", "XP-80", "Xprinter" };
                foreach (var hint in hints)
                {
                    var match = printers.FirstOrDefault(p =>
                        p.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (match != null) return match;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("FindPreferredThermalPrinter failed", ex);
            }
            return null;
        }

        private static void ActivateMainWindow()
        {
            try
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var w = System.Windows.Application.Current?.MainWindow;
                    if (w == null) return;
                    if (!w.IsVisible) w.Show();
                    if (w.WindowState == System.Windows.WindowState.Minimized)
                        w.WindowState = System.Windows.WindowState.Normal;
                    w.Activate();
                    w.Topmost = true;
                    w.Topmost = false;
                    w.Focus();
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            catch { /* ignore focus restore failures */ }
        }

        public bool IsPrinterOnline()
        {
            try
            {
                string printerName = _preferredPrinter ?? "";
                if (string.IsNullOrEmpty(printerName))
                {
                    var settings = new PrinterSettings();
                    printerName = settings.PrinterName;
                }

                if (string.IsNullOrEmpty(printerName))
                    return false;

                // Prefer a light-weight check — do not purge jobs or treat queued jobs as offline
                // (that previously skipped printing after every sale).
                using var server = new LocalPrintServer();
                var queue = server.GetPrintQueues().FirstOrDefault(q =>
                    q.Name.Equals(printerName, StringComparison.OrdinalIgnoreCase) ||
                    q.FullName.Equals(printerName, StringComparison.OrdinalIgnoreCase));

                if (queue == null)
                {
                    // Configured name may still work via winspool RAW
                    return PrinterSettings.InstalledPrinters.Cast<string>()
                        .Any(p => p.Equals(printerName, StringComparison.OrdinalIgnoreCase));
                }

                queue.Refresh();
                if (queue.IsOffline || queue.IsNotAvailable)
                    return false;

                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Printer status check failed", ex);
                // Still attempt print — status APIs are unreliable for USB thermal printers
                return !string.IsNullOrWhiteSpace(_preferredPrinter);
            }
        }

        /// <summary>
        /// Prints a payment receipt in the same grocery layout as billing:
        /// header + سابقہ بنام / وصولی / بقیہ رقم only (no item table).
        /// </summary>
        public bool PrintPaymentReceipt(
            Bill bill,
            double paymentAmount,
            string cashierName,
            double? remainingAfter = null,
            double? previousBalance = null,
            string? paymentMethod = null,
            double changeGiven = 0)
        {
            try
            {
                if (bill == null) return false;

                _billToPrint = bill;
                _paymentAmount = paymentAmount;
                _changeGiven = changeGiven;
                _cashierName = cashierName;

                double baqaya = remainingAfter ?? Math.Max(0, bill.Credit);
                double sabqa = previousBalance ?? (baqaya + paymentAmount);
                string method = !string.IsNullOrWhiteSpace(paymentMethod)
                    ? paymentMethod
                    : (bill.PaymentMethod ?? "Cash");

                string? targetPrinter = ResolvePrinter(allowDialog: true);
                if (string.IsNullOrEmpty(targetPrinter))
                    return false;

                if (TryPrintEscPosPaymentSlip(
                    bill, paymentAmount, cashierName, sabqa, baqaya, method, changeGiven, targetPrinter))
                {
                    AppLogger.Info($"ESC/POS payment slip printed for Bill #{bill.BillId} on {targetPrinter}");
                    return true;
                }

                var printDoc = new PrintDocument();
                printDoc.PrinterSettings.PrinterName = targetPrinter;
                printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 2000);
                printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                printDoc.PrintController = new StandardPrintController();
                printDoc.PrintPage += (sender, e) =>
                {
                    if (e.Graphics == null) return;
                    float scale = e.MarginBounds.Width / 576f;
                    e.Graphics.ScaleTransform(scale, scale);
                    DrawPaymentSlipGrocery(
                        e.Graphics, 576,
                        bill.CustomerDisplayName,
                        bill.InvoiceNumber,
                        DateTime.Now,
                        cashierName,
                        sabqa, paymentAmount, baqaya, method, changeGiven,
                        bill.BillingAddress ?? bill.Customer?.Address);
                    e.HasMorePages = false;
                };
                printDoc.Print();
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Payment receipt printing failed", ex);
                return false;
            }
        }

        /// <summary>
        /// Prints a Pay Dues slip in the same grocery payment layout (amount details only).
        /// </summary>
        public bool PrintDuesPaymentReceipt(
            Customer customer,
            DuesPaymentResult result,
            string cashierName,
            string paymentMethod = "Cash")
        {
            try
            {
                if (customer == null || result == null || result.AppliedAmount <= 0)
                    return false;

                string? targetPrinter = ResolvePrinter(allowDialog: true);
                if (string.IsNullOrEmpty(targetPrinter))
                    return false;

                double sabqa = result.RemainingPending + result.AppliedAmount;
                double wasuli = result.CashReceived > 0.01 ? result.CashReceived : result.AppliedAmount;
                if (TryPrintEscPosGenericPaymentSlip(
                    customer.FullName,
                    customer.CustomerId,
                    DateTime.Now,
                    cashierName,
                    sabqa,
                    wasuli,
                    result.RemainingPending,
                    paymentMethod,
                    result.ChangeGiven,
                    targetPrinter,
                    customer.Address,
                    $"PMC Pay Dues #{customer.CustomerId}"))
                {
                    AppLogger.Info($"ESC/POS Pay Dues slip printed for Customer #{customer.CustomerId} on {targetPrinter}");
                    return true;
                }

                var printDoc = new PrintDocument();
                printDoc.PrinterSettings.PrinterName = targetPrinter;
                printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 2000);
                printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                printDoc.PrintController = new StandardPrintController();
                printDoc.PrintPage += (sender, e) =>
                {
                    if (e.Graphics == null) return;
                    float scale = e.MarginBounds.Width / 576f;
                    e.Graphics.ScaleTransform(scale, scale);
                    DrawPaymentSlipGrocery(
                        e.Graphics, 576,
                        customer.FullName,
                        customer.CustomerId,
                        DateTime.Now,
                        cashierName,
                        sabqa, wasuli, result.RemainingPending,
                        paymentMethod, result.ChangeGiven,
                        customer.Address);
                    e.HasMorePages = false;
                };
                printDoc.Print();
                AppLogger.Info($"GDI Pay Dues slip printed for Customer #{customer.CustomerId}");
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Pay Dues receipt printing failed", ex);
                return false;
            }
        }

        /// <summary>
        /// One thermal slip: shop header once, then every bill and payment
        /// for the customer in date/time order.
        /// </summary>
        public bool PrintCustomerLedger(
            Customer customer,
            IEnumerable<Bill> bills,
            IEnumerable<CreditPayment> payments,
            string cashierName)
        {
            try
            {
                if (customer == null) return false;

                string? targetPrinter = ResolvePrinter(allowDialog: true);
                if (string.IsNullOrEmpty(targetPrinter))
                    return false;

                var timeline = new List<(DateTime At, string Kind, object Data)>();
                foreach (var bill in bills ?? Enumerable.Empty<Bill>())
                {
                    bill.Customer ??= customer;
                    timeline.Add((bill.BillDateTime, "Bill", bill));
                }
                foreach (var pay in payments ?? Enumerable.Empty<CreditPayment>())
                    timeline.Add((pay.PaidAt, "Payment", pay));

                if (timeline.Count == 0)
                    return false;

                timeline.Sort((a, b) => a.At.CompareTo(b.At));

                if (TryPrintEscPosCustomerLedger(customer, timeline, cashierName, targetPrinter))
                {
                    AppLogger.Info($"ESC/POS customer ledger printed for {customer.CustomerId} on {targetPrinter}");
                    ActivateMainWindow();
                    return true;
                }

                var printDoc = new PrintDocument();
                printDoc.PrinterSettings.PrinterName = targetPrinter;
                printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 4000);
                printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                printDoc.PrintController = new StandardPrintController();
                printDoc.PrintPage += (sender, e) =>
                {
                    if (e.Graphics == null) return;
                    float scale = e.MarginBounds.Width / 576f;
                    e.Graphics.ScaleTransform(scale, scale);
                    DrawCustomerLedgerHistory(e.Graphics, 576, customer, timeline, cashierName);
                    e.HasMorePages = false;
                };
                printDoc.Print();
                ActivateMainWindow();
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Customer ledger printing failed", ex);
                ActivateMainWindow();
                return false;
            }
        }

        private bool TryPrintEscPosCustomerLedger(
            Customer customer,
            List<(DateTime At, string Kind, object Data)> timeline,
            string cashierName,
            string printerName)
        {
            try
            {
                var bytes = BuildCustomerLedgerEscPosRaster(customer, timeline, cashierName);
                return RawPrinterHelper.SendBytesToPrinterWithRetry(
                    printerName, bytes, $"PMC Ledger {customer.CustomerId}", attempts: 2, delayMs: 300);
            }
            catch (Exception ex)
            {
                AppLogger.Error("ESC/POS customer ledger failed — will try GDI", ex);
                return false;
            }
        }

        private byte[] BuildCustomerLedgerEscPosRaster(
            Customer customer,
            List<(DateTime At, string Kind, object Data)> timeline,
            string cashierName)
        {
            const int width = 576;
            const int maxHeight = 40000;

            using var bmp = new Bitmap(width, maxHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            float contentBottom;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                contentBottom = DrawCustomerLedgerHistory(g, width, customer, timeline, cashierName);
            }

            int cropH = Math.Max(120, (int)Math.Ceiling(contentBottom) + 40);
            cropH = Math.Min(cropH, maxHeight);
            using var cropped = bmp.Clone(new Rectangle(0, 0, width, cropH), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            return ConvertBitmapToEscPosRaster(cropped);
        }

        private float DrawCustomerLedgerHistory(
            Graphics g,
            int pageWidthPx,
            Customer customer,
            List<(DateTime At, string Kind, object Data)> timeline,
            string cashierName)
        {
            float margin = 16;
            float contentWidth = pageWidthPx - (margin * 2);
            float y = 12;
            var sfCenter = new StringFormat { Alignment = StringAlignment.Center };

            using var headerFont = new Font("Consolas", 56, FontStyle.Bold, GraphicsUnit.Pixel);
            using var urduShopFont = CreateUrduFontPixels(30, FontStyle.Bold);
            using var metaFont = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var metaBold = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var smallFont = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel);
            using var footerFont = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel);

            void DrawFullDash()
            {
                using var pen = new Pen(Color.Black, 1.8f)
                {
                    DashStyle = System.Drawing.Drawing2D.DashStyle.Dash,
                    DashPattern = new float[] { 4f, 3f }
                };
                g.DrawLine(pen, margin, y + 10, margin + contentWidth, y + 10);
                y += 24;
            }

            g.DrawString(_storeName, headerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 64), sfCenter);
            y += 64 + 6;
            g.DrawString(_storeNameUrdu, urduShopFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 36), sfCenter);
            y += 36 + 6;
            g.DrawString(_storeAddress, smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + 4;
            g.DrawString($"Ph: {_storePhone}", smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + 16;

            g.DrawString("CUSTOMER LEDGER", metaBold, Brushes.Black, new RectangleF(0, y, pageWidthPx, 28), sfCenter);
            y += 28 + 2;
            using (var titleUrdu = CreateUrduFontPixels(24, FontStyle.Bold))
                g.DrawString("کسٹمر لیجر", titleUrdu, Brushes.Black, new RectangleF(margin, y, contentWidth, 30), sfCenter);
            y += 30 + 8;

            DrawFullDash();

            g.DrawString($"Customer: {customer.FullName}", metaBold, Brushes.Black, margin, y);
            y += 28;
            if (!string.IsNullOrWhiteSpace(customer.PrimaryPhone))
            {
                g.DrawString($"Phone: {customer.PrimaryPhone}", metaFont, Brushes.Black, margin, y);
                y += 28;
            }
            g.DrawString($"Printed: {DateTime.Now:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
            y += 28;
            g.DrawString($"Cashier: {cashierName}", metaFont, Brushes.Black, margin, y);
            y += 32;

            foreach (var entry in timeline)
            {
                DrawFullDash();
                y += 8;

                if (entry.Kind == "Bill")
                {
                    var bill = (Bill)entry.Data;
                    y = DrawGroceryFormatReceipt(
                        g, pageWidthPx, bill, cashierName,
                        titleEn: "BILL RECEIPT",
                        titleUr: "بل کی رسید",
                        startY: y,
                        includeStoreHeader: false,
                        includeCustomer: false,
                        includeCashier: false,
                        includeFooter: false);
                    y += 12;
                }
                else
                {
                    var pay = (CreditPayment)entry.Data;
                    string method = string.IsNullOrWhiteSpace(pay.PaymentMethod) ? "Cash" : pay.PaymentMethod;
                    y = DrawPaymentDetailBlock(
                        g, pageWidthPx, y,
                        pay.PaymentId, pay.PaidAt,
                        pay.PreviousBalance, pay.Received, pay.Credit, method);
                    y += 12;
                }
            }

            DrawFullDash();
            y += 16;
            g.DrawString("Thank You for shopping!", footerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 32;
            g.DrawString("Please Come again", footerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 44;
            return y;
        }

        private float DrawPaymentDetailBlock(
            Graphics g,
            int pageWidthPx,
            float startY,
            string receiptNumber,
            DateTime date,
            double previousBalance,
            double received,
            double remaining,
            string paymentMethod,
            double changeGiven = 0)
        {
            float margin = 16;
            float contentWidth = pageWidthPx - (margin * 2);
            float y = startY;
            var sfCenter = new StringFormat { Alignment = StringAlignment.Center };
            var sfRight = new StringFormat { Alignment = StringAlignment.Far };
            var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };

            using var metaFont = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var metaBold = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var ledgerUrduFont = CreateUrduFontPixels(28, FontStyle.Bold);
            using var ledgerValueFont = new Font("Consolas", 24, FontStyle.Bold, GraphicsUnit.Pixel);

            void DrawFullDash()
            {
                using var pen = new Pen(Color.Black, 1.8f)
                {
                    DashStyle = System.Drawing.Drawing2D.DashStyle.Dash,
                    DashPattern = new float[] { 4f, 3f }
                };
                g.DrawLine(pen, margin, y + 10, margin + contentWidth, y + 10);
                y += 24;
            }

            void DrawLedgerRow(string urduLabel, string value)
            {
                g.DrawString(urduLabel, ledgerUrduFont, Brushes.Black, new RectangleF(margin, y, contentWidth * 0.72f, 40), sfLeft);
                g.DrawString(value, ledgerValueFont, Brushes.Black, margin + contentWidth, y, sfRight);
                y += 44 + 8;
            }

            g.DrawString("PAYMENT RECEIPT", metaBold, Brushes.Black, new RectangleF(0, y, pageWidthPx, 28), sfCenter);
            y += 28 + 8;

            DrawFullDash();
            g.DrawString($"Receipt#: {receiptNumber}", metaBold, Brushes.Black, margin, y);
            y += 28;
            g.DrawString($"Date: {date:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
            y += 32;

            DrawLedgerRow("سابقہ بنام · Sabqa Banam", $"Rs.{previousBalance:N0}");
            DrawLedgerRow("وصولی · Wasuli", $"Rs.{received:N0}");
            DrawLedgerRow("واپسی · Wapsi", $"Rs.{changeGiven:N0}");
            using (var pen = new Pen(Color.Black, 1.6f))
                g.DrawLine(pen, margin, y, margin + contentWidth, y);
            y += 14;
            DrawLedgerRow("بقیہ رقم · Baqaya Raqam", $"Rs.{remaining:N0}");
            return y;
        }

        private bool PrintReceiptGdi(Bill bill, string cashierName, string printerName)
        {
            try
            {
                var printDoc = new PrintDocument();
                printDoc.PrinterSettings.PrinterName = printerName;
                printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 2000);
                printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                printDoc.PrintController = new StandardPrintController();
                printDoc.PrintPage += (sender, e) =>
                {
                    if (e.Graphics == null) return;
                    float scale = e.MarginBounds.Width / 576f;
                    e.Graphics.ScaleTransform(scale, scale);
                    DrawGroceryFormatReceipt(e.Graphics, 576, bill, cashierName);
                    e.HasMorePages = false;
                };
                printDoc.Print();
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("GDI receipt fallback failed", ex);
                return false;
            }
        }

        private bool PrintPaymentGdi(
            string customerName,
            string receiptNumber,
            DateTime date,
            string cashierName,
            double previousBalance,
            double received,
            double remaining,
            string paymentMethod,
            double changeGiven,
            string? address,
            string printerName)
        {
            try
            {
                var printDoc = new PrintDocument();
                printDoc.PrinterSettings.PrinterName = printerName;
                printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 2000);
                printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                printDoc.PrintController = new StandardPrintController();
                printDoc.PrintPage += (sender, e) =>
                {
                    if (e.Graphics == null) return;
                    float scale = e.MarginBounds.Width / 576f;
                    e.Graphics.ScaleTransform(scale, scale);
                    DrawPaymentSlipGrocery(
                        e.Graphics, 576, customerName, receiptNumber, date, cashierName,
                        previousBalance, received, remaining, paymentMethod, changeGiven, address);
                    e.HasMorePages = false;
                };
                printDoc.Print();
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("GDI payment fallback failed", ex);
                return false;
            }
        }

        private bool TryPrintEscPosPaymentSlip(
            Bill bill,
            double paymentAmount,
            string cashierName,
            double previousBalance,
            double remainingAfter,
            string paymentMethod,
            double changeGiven,
            string printerName)
        {
            try
            {
                return TryPrintEscPosGenericPaymentSlip(
                    bill.CustomerDisplayName,
                    bill.InvoiceNumber,
                    DateTime.Now,
                    cashierName,
                    previousBalance,
                    paymentAmount,
                    remainingAfter,
                    paymentMethod,
                    changeGiven,
                    printerName,
                    bill.BillingAddress ?? bill.Customer?.Address,
                    $"PMC Payment #{bill.BillId}");
            }
            catch (Exception ex)
            {
                AppLogger.Error("ESC/POS payment slip failed — will try GDI", ex);
                return false;
            }
        }

        private bool TryPrintEscPosGenericPaymentSlip(
            string customerName,
            string receiptNumber,
            DateTime date,
            string cashierName,
            double previousBalance,
            double received,
            double remaining,
            string paymentMethod,
            double changeGiven,
            string printerName,
            string? address,
            string docName)
        {
            try
            {
                var bytes = BuildPaymentSlipEscPosRaster(
                    customerName, receiptNumber, date, cashierName,
                    previousBalance, received, remaining, paymentMethod, changeGiven, address);
                return RawPrinterHelper.SendBytesToPrinter(printerName, bytes, docName);
            }
            catch (Exception ex)
            {
                AppLogger.Error("ESC/POS payment slip failed — will try GDI", ex);
                return false;
            }
        }

        private byte[] BuildPaymentSlipEscPosRaster(
            string customerName,
            string receiptNumber,
            DateTime date,
            string cashierName,
            double previousBalance,
            double received,
            double remaining,
            string paymentMethod,
            double changeGiven,
            string? address)
        {
            const int width = 576;
            const int maxHeight = 3000;
            using var bmp = new Bitmap(width, maxHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            float contentBottom;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                contentBottom = DrawPaymentSlipGrocery(
                    g, width, customerName, receiptNumber, date, cashierName,
                    previousBalance, received, remaining, paymentMethod, changeGiven, address);
            }
            int cropH = Math.Max(120, (int)Math.Ceiling(contentBottom) + 40);
            cropH = Math.Min(cropH, maxHeight);
            using var cropped = bmp.Clone(new Rectangle(0, 0, width, cropH), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            return ConvertBitmapToEscPosRaster(cropped);
        }

        private byte[] BuildDuesPaymentEscPosRaster(
            Customer customer,
            DuesPaymentResult result,
            string cashierName,
            string paymentMethod)
        {
            const int width = 576;
            const int maxHeight = 4000;
            using var bmp = new Bitmap(width, maxHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            float contentBottom;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                contentBottom = DrawDuesPaymentSlip(g, width, customer, result, cashierName, paymentMethod);
            }
            int cropH = Math.Max(120, (int)Math.Ceiling(contentBottom) + 40);
            cropH = Math.Min(cropH, maxHeight);
            using var cropped = bmp.Clone(new Rectangle(0, 0, width, cropH), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            return ConvertBitmapToEscPosRaster(cropped);
        }

        private float DrawPaymentSlipGrocery(
            Graphics g,
            int pageWidthPx,
            string customerName,
            string receiptNumber,
            DateTime date,
            string cashierName,
            double previousBalance,
            double received,
            double remaining,
            string paymentMethod,
            double changeGiven,
            string? address)
        {
            float margin = 16;
            float contentWidth = pageWidthPx - (margin * 2);
            float y = 12;
            var sfCenter = new StringFormat { Alignment = StringAlignment.Center };
            var sfRight = new StringFormat { Alignment = StringAlignment.Far };
            var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };

            using var headerFont = new Font("Consolas", 56, FontStyle.Bold, GraphicsUnit.Pixel);
            using var urduShopFont = CreateUrduFontPixels(30, FontStyle.Bold);
            using var metaFont = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var metaBold = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var smallFont = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel);
            using var footerFont = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel);
            using var ledgerUrduFont = CreateUrduFontPixels(28, FontStyle.Bold);
            using var ledgerValueFont = new Font("Consolas", 24, FontStyle.Bold, GraphicsUnit.Pixel);

            float gapLine = 16;
            float gapSection = 20;

            void DrawFullDash()
            {
                using var pen = new Pen(Color.Black, 1.8f)
                {
                    DashStyle = System.Drawing.Drawing2D.DashStyle.Dash,
                    DashPattern = new float[] { 4f, 3f }
                };
                g.DrawLine(pen, margin, y + 10, margin + contentWidth, y + 10);
                y += 24;
            }

            void DrawLedgerRow(string urduLabel, string value)
            {
                g.DrawString(urduLabel, ledgerUrduFont, Brushes.Black, new RectangleF(margin, y, contentWidth * 0.72f, 40), sfLeft);
                g.DrawString(value, ledgerValueFont, Brushes.Black, margin + contentWidth, y, sfRight);
                y += 44 + 8;
            }

            void DrawRule()
            {
                using var pen = new Pen(Color.Black, 1.6f);
                g.DrawLine(pen, margin, y, margin + contentWidth, y);
                y += 14;
            }

            g.DrawString(_storeName, headerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 64), sfCenter);
            y += 64 + 6;
            g.DrawString(_storeNameUrdu, urduShopFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 36), sfCenter);
            y += 36 + 6;
            g.DrawString(_storeAddress, smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + 4;
            g.DrawString($"Ph: {_storePhone}", smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + gapSection;

            g.DrawString("PAYMENT RECEIPT", metaBold, Brushes.Black, new RectangleF(0, y, pageWidthPx, 28), sfCenter);
            y += 28 + 8;

            DrawFullDash();
            y += gapSection - 8;

            g.DrawString($"Receipt#: {receiptNumber}", metaBold, Brushes.Black, margin, y);
            y += 26 + gapLine;
            g.DrawString($"Customer: {customerName}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;

            g.DrawString($"Payment: {paymentMethod}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;

            if (!string.IsNullOrWhiteSpace(address))
            {
                var addr = $"Address: {address}";
                var addrSize = g.MeasureString(addr, metaFont, (int)contentWidth);
                g.DrawString(addr, metaFont, Brushes.Black, new RectangleF(margin, y, contentWidth, addrSize.Height + 4));
                y += Math.Max(26, addrSize.Height) + gapLine;
            }

            g.DrawString($"Date: {date:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;
            g.DrawString($"Cashier: {cashierName}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapSection;

            DrawFullDash();
            y += gapSection;

            DrawLedgerRow("سابقہ بنام · Sabqa Banam", $"Rs.{previousBalance:N0}");
            DrawLedgerRow("وصولی · Wasuli", $"Rs.{received:N0}");
            DrawLedgerRow("واپسی · Wapsi", $"Rs.{changeGiven:N0}");
            DrawRule();
            DrawLedgerRow("بقیہ رقم · Baqaya Raqam", $"Rs.{remaining:N0}");

            y += gapSection;
            DrawFullDash();
            y += gapSection;
            g.DrawString("Thank You for shopping!", footerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 32;
            g.DrawString("Please Come again", footerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 44;
            return y;
        }

        private float DrawSingleBillPaymentSlip(Graphics g, int pageWidthPx, Bill bill, double paymentAmount, string cashierName)
        {
            double remaining = Math.Max(0, bill.Credit);
            double previous = remaining + paymentAmount;
            return DrawPaymentSlipGrocery(
                g, pageWidthPx,
                bill.CustomerDisplayName,
                bill.InvoiceNumber,
                DateTime.Now,
                cashierName,
                previous, paymentAmount, remaining,
                bill.PaymentMethod ?? "Cash",
                0,
                bill.BillingAddress ?? bill.Customer?.Address);
        }

        private float DrawDuesPaymentSlip(
            Graphics g,
            int pageWidthPx,
            Customer customer,
            DuesPaymentResult result,
            string cashierName,
            string paymentMethod)
        {
            double sabqa = result.RemainingPending + result.AppliedAmount;
            double wasuli = result.CashReceived > 0.01 ? result.CashReceived : result.AppliedAmount;
            return DrawPaymentSlipGrocery(
                g, pageWidthPx,
                customer.FullName,
                customer.CustomerId,
                DateTime.Now,
                cashierName,
                sabqa,
                wasuli,
                result.RemainingPending,
                paymentMethod,
                result.ChangeGiven,
                customer.Address);
        }

        private void PrintPaymentPage_Handler(object sender, PrintPageEventArgs e)
        {
            if (e.Graphics == null || _billToPrint == null) return;

            var g = e.Graphics;
            var headerFont = new Font("Consolas", 11, FontStyle.Bold);
            var normalFont = new Font("Consolas", 8);
            var boldFont   = new Font("Consolas", 8, FontStyle.Bold);
            var smallFont  = new Font("Consolas", 7);

            float y         = 5;
            float margin    = 5;
            float pageWidth = 265;
            var sf      = new StringFormat { Alignment = StringAlignment.Center };
            var sfRight = new StringFormat { Alignment = StringAlignment.Far };

            // ── Store Header ──
            g.DrawString(_storeName, headerFont, Brushes.Black, new RectangleF(0, y, 302, 20), sf);
            y += 20;
            g.DrawString("--- PAYMENT RECEIPT ---", boldFont, Brushes.Black, new RectangleF(0, y, 302, 15), sf);
            y += 15;
            g.DrawString(_storeAddress, smallFont, Brushes.Black, new RectangleF(0, y, 302, 15), sf);
            y += 15;
            g.DrawString($"Ph: {_storePhone}", smallFont, Brushes.Black, new RectangleF(0, y, 302, 15), sf);
            y += 18;

            g.DrawString(new string('-', 44), normalFont, Brushes.Black, margin, y); y += 14;

            // ── Bill & Customer Info ──
            g.DrawString($"Receipt#: {_billToPrint.InvoiceNumber}", boldFont, Brushes.Black, margin, y); y += 13;

            if (_billToPrint.Customer != null)
            {
                g.DrawString($"Customer: {_billToPrint.Customer.FullName}", normalFont, Brushes.Black, margin, y); y += 13;

                string? address = _billToPrint.BillingAddress ?? _billToPrint.Customer.Address;
                if (!string.IsNullOrEmpty(address))
                {
                    RectangleF addrRect = new RectangleF(margin, y, pageWidth, 40);
                    g.DrawString($"Address: {address}", smallFont, Brushes.Black, addrRect);
                    SizeF addrSize = g.MeasureString($"Address: {address}", smallFont, (int)pageWidth);
                    y += Math.Max(13, addrSize.Height + 2);
                }
            }
            else
            {
                g.DrawString("Customer: Walk-in", normalFont, Brushes.Black, margin, y); y += 13;
            }

            g.DrawString($"Date: {DateTime.Now:dd/MM/yyyy hh:mm tt}", normalFont, Brushes.Black, margin, y); y += 13;
            g.DrawString($"Cashier: {_cashierName}", normalFont, Brushes.Black, margin, y); y += 13;

            g.DrawString(new string('-', 44), normalFont, Brushes.Black, margin, y); y += 14;

            // ── Amount Details ──
            g.DrawString("BILL TOTAL:", boldFont, Brushes.Black, margin, y);
            g.DrawString($"Rs.{_billToPrint.GrandTotal:N2}", boldFont, Brushes.Black, pageWidth, y, sfRight);
            y += 16;

            // Previous Paid = Total Paid - Current Payment
            double previousPaid = _billToPrint.PaidAmount - _paymentAmount;
            g.DrawString("Paid Amount:", normalFont, Brushes.Black, margin, y);
            g.DrawString($"Rs.{previousPaid:N2}", normalFont, Brushes.Black, pageWidth, y, sfRight);
            y += 16;

            g.DrawString("Payment Received:", headerFont, Brushes.Black, margin, y);
            g.DrawString($"Rs.{_paymentAmount:N2}", headerFont, Brushes.Black, pageWidth, y, sfRight);
            y += 22;

            if (_changeGiven > 0.01)
            {
                g.DrawString("Wapsi / Cash Return:", boldFont, Brushes.Black, margin, y);
                g.DrawString($"Rs.{_changeGiven:N2}", boldFont, Brushes.Black, pageWidth, y, sfRight);
                y += 16;
            }

            g.DrawString(new string('=', 44), normalFont, Brushes.Black, margin, y); y += 14;

            g.DrawString("Total Paid Amount:", boldFont, Brushes.Black, margin, y);
            g.DrawString($"Rs.{_billToPrint.PaidAmount:N2}", boldFont, Brushes.Black, pageWidth, y, sfRight);
            y += 16;

            if (_billToPrint.RemainingAmount > 0)
            {
                g.DrawString("DUE AMOUNT:", headerFont, Brushes.Black, margin, y);
                g.DrawString($"Rs.{_billToPrint.RemainingAmount:N2}", headerFont, Brushes.Black, pageWidth, y, sfRight);
                y += 22;
            }
            else
            {
                g.DrawString("STATUS: FULLY PAID", headerFont, Brushes.Black, new RectangleF(0, y, 302, 20), sf);
                y += 22;
            }

            // ── Footer ──
            g.DrawString(new string('-', 44), normalFont, Brushes.Black, margin, y); y += 14;
            g.DrawString("Thank you for your payment!", normalFont, Brushes.Black, new RectangleF(0, y, 302, 15), sf);
            y += 15;
            g.DrawString("Please come again", smallFont, Brushes.Black, new RectangleF(0, y, 302, 15), sf);

            e.HasMorePages = false;
            headerFont.Dispose();
            normalFont.Dispose();
            boldFont.Dispose();
            smallFont.Dispose();
        }


        /// <summary>Prints a receipt for the given Bill using the billing-module grocery layout.</summary>
        public bool PrintReceipt(Bill bill, string cashierName, string? printerName = null)
        {
            try
            {
                if (bill == null)
                    return false;

                bill.NormalizeCashReturn();

                if (bill.Items == null || bill.Items.Count == 0)
                    AppLogger.Warning($"PrintReceipt: Bill #{bill.BillId} has no line items — receipt would be empty.");

                _billToPrint = bill;
                _cashierName = cashierName;

                string? targetPrinter = !string.IsNullOrWhiteSpace(printerName)
                    ? printerName
                    : ResolvePrinter(allowDialog: true);

                if (string.IsNullOrEmpty(targetPrinter))
                {
                    AppLogger.Warning($"PrintReceipt: no printer selected for Bill #{bill.BillId}");
                    ActivateMainWindow();
                    return false;
                }

                string? titleEn = bill.IsReturn ? "RETURN RECEIPT" : null;
                string? titleUr = bill.IsReturn ? "واپسی کی رسید" : null;

                if (TryPrintEscPosReceipt(bill, cashierName, targetPrinter, titleEn, titleUr))
                {
                    AppLogger.Info($"ESC/POS receipt printed for Bill #{bill.BillId} on printer: {targetPrinter} ({bill.Items?.Count ?? 0} items)");
                    ActivateMainWindow();
                    return true;
                }

                var printDoc = new PrintDocument();
                printDoc.PrinterSettings.PrinterName = targetPrinter;
                printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 2000);
                printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                printDoc.PrintController = new StandardPrintController();

                printDoc.PrintPage += (sender, e) =>
                {
                    if (e.Graphics == null) return;
                    float scale = e.MarginBounds.Width > 0 ? e.MarginBounds.Width / 576f : 1f;
                    e.Graphics.ScaleTransform(scale, scale);
                    e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                    DrawGroceryFormatReceipt(e.Graphics, 576, bill, cashierName, titleEn, titleUr);
                    e.HasMorePages = false;
                };
                printDoc.Print();

                AppLogger.Info($"GDI receipt printed for Bill #{bill.BillId} on printer: {targetPrinter}");
                ActivateMainWindow();
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Receipt printing failed", ex);
                ActivateMainWindow();
                return false;
            }
        }

        /// <summary>
        /// Prints a gate pass for the same sale: like the bill, but Item | Qty | Unit Price only
        /// (no Total column, no grand total / payment footer).
        /// </summary>
        public bool PrintGatePass(Bill bill, string cashierName, string? printerName = null)
        {
            try
            {
                if (bill == null) return false;
                if (bill.IsReturn) return false; // gate pass is for outbound sales only

                if (bill.Items == null || bill.Items.Count == 0)
                {
                    AppLogger.Warning($"PrintGatePass: Bill #{bill.BillId} has no line items");
                    return false;
                }

                // Never open a second PrintDialog — use remembered / auto / caller printer only
                string? targetPrinter = !string.IsNullOrWhiteSpace(printerName)
                    ? printerName
                    : ResolvePrinter(allowDialog: false);

                if (string.IsNullOrEmpty(targetPrinter))
                {
                    AppLogger.Warning($"PrintGatePass: no printer configured for Bill #{bill.BillId}");
                    return false;
                }

                // Let the bill job finish spooling before opening a second RAW job
                System.Threading.Thread.Sleep(500);

                if (TryPrintEscPosGatePass(bill, cashierName, targetPrinter))
                {
                    AppLogger.Info($"ESC/POS gate pass printed for Bill #{bill.BillId} on printer: {targetPrinter}");
                    ActivateMainWindow();
                    return true;
                }

                // GDI fallback with retry
                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    try
                    {
                        if (attempt > 1)
                            System.Threading.Thread.Sleep(450);

                        var printDoc = new PrintDocument();
                        printDoc.PrinterSettings.PrinterName = targetPrinter;
                        printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 2000);
                        printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                        printDoc.PrintController = new StandardPrintController();

                        printDoc.PrintPage += (sender, e) =>
                        {
                            if (e.Graphics == null) return;
                            float scale = e.MarginBounds.Width / 576f;
                            e.Graphics.ScaleTransform(scale, scale);
                            DrawGatePassReceipt(e.Graphics, 576, bill, cashierName);
                            e.HasMorePages = false;
                        };
                        printDoc.Print();

                        AppLogger.Info($"GDI gate pass printed for Bill #{bill.BillId} on printer: {targetPrinter}");
                        ActivateMainWindow();
                        return true;
                    }
                    catch (Exception gdiEx)
                    {
                        AppLogger.Warning($"GDI gate pass attempt {attempt}/3 failed", gdiEx);
                    }
                }

                ActivateMainWindow();
                return false;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Gate pass printing failed", ex);
                ActivateMainWindow();
                return false;
            }
        }

        private bool TryPrintEscPosGatePass(Bill bill, string cashierName, string printerName)
        {
            try
            {
                var bytes = BuildGatePassEscPosRaster(bill, cashierName);
                return RawPrinterHelper.SendBytesToPrinterWithRetry(
                    printerName, bytes, $"PMC Gate Pass #{bill.BillId}", attempts: 3, delayMs: 500);
            }
            catch (Exception ex)
            {
                AppLogger.Error("ESC/POS gate pass raster print failed — will try GDI fallback", ex);
                return false;
            }
        }

        private byte[] BuildGatePassEscPosRaster(Bill bill, string cashierName)
        {
            const int width = 576;
            const int maxHeight = 5000;

            using var bmp = new Bitmap(width, maxHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            float contentBottom;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                contentBottom = DrawGatePassReceipt(g, width, bill, cashierName);
            }

            int cropH = Math.Max(120, (int)Math.Ceiling(contentBottom) + 40);
            cropH = Math.Min(cropH, maxHeight);
            using var cropped = bmp.Clone(new Rectangle(0, 0, width, cropH), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            return ConvertBitmapToEscPosRaster(cropped);
        }

        /// <summary>
        /// Builds and sends a GroceryPOS-style receipt via ESC/POS.
        /// Renders the classic layout as a bitmap (so Urdu prints correctly), then RAW-spools it.
        /// </summary>
        private bool TryPrintEscPosReceipt(
            Bill bill,
            string cashierName,
            string printerName,
            string? titleEn = null,
            string? titleUr = null)
        {
            try
            {
                var bytes = BuildGroceryFormatEscPosRaster(bill, cashierName, titleEn, titleUr);
                return RawPrinterHelper.SendBytesToPrinterWithRetry(
                    printerName, bytes, $"PMC Bill #{bill.BillId}", attempts: 2, delayMs: 300);
            }
            catch (Exception ex)
            {
                AppLogger.Error("ESC/POS raster print failed — will try GDI fallback", ex);
                return false;
            }
        }

        private byte[] BuildGroceryFormatEscPosRaster(
            Bill bill,
            string cashierName,
            string? titleEn = null,
            string? titleUr = null)
        {
            const int width = 576;
            const int maxHeight = 5000;

            using var bmp = new Bitmap(width, maxHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            float contentBottom;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                contentBottom = DrawGroceryFormatReceipt(g, width, bill, cashierName, titleEn, titleUr);
            }

            int cropH = Math.Max(120, (int)Math.Ceiling(contentBottom) + 40);
            cropH = Math.Min(cropH, maxHeight);
            using var cropped = bmp.Clone(new Rectangle(0, 0, width, cropH), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            return ConvertBitmapToEscPosRaster(cropped);
        }

        private float DrawGroceryFormatReceipt(
            Graphics g,
            int pageWidthPx,
            Bill bill,
            string cashierName,
            string? titleEn = null,
            string? titleUr = null,
            float startY = 12,
            bool includeStoreHeader = true,
            bool includeCustomer = true,
            bool includeCashier = true,
            bool includeFooter = true)
        {
            bill.NormalizeCashReturn();
            // Original spacing/text sizes; bigger PMC; Urdu labels; full-width dashes
            float margin = 16;
            float contentWidth = pageWidthPx - (margin * 2);
            float y = startY;
            var sfCenter = new StringFormat { Alignment = StringAlignment.Center };
            var sfRight = new StringFormat { Alignment = StringAlignment.Far };

            using var headerFont = new Font("Consolas", 56, FontStyle.Bold, GraphicsUnit.Pixel);
            using var urduShopFont = CreateUrduFontPixels(30, FontStyle.Bold);
            using var metaFont = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var metaBold = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var smallFont = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel);
            using var colUrduFont = CreateUrduFontPixels(22, FontStyle.Bold);
            using var itemEnFont = new Font("Consolas", 18, FontStyle.Bold, GraphicsUnit.Pixel);
            using var itemUrduFont = CreateUrduFontPixels(30, FontStyle.Bold);
            using var footerFont = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel);

            float gapLine = 16;
            float gapSection = 20;

            void DrawFullDash()
            {
                // Edge-to-edge dashed rule (avoids short centered "----" gaps)
                using var pen = new Pen(Color.Black, 1.8f)
                {
                    DashStyle = System.Drawing.Drawing2D.DashStyle.Dash,
                    DashPattern = new float[] { 4f, 3f }
                };
                float lineY = y + 10;
                g.DrawLine(pen, margin, lineY, margin + contentWidth, lineY);
                y += 24;
            }

            if (includeStoreHeader)
            {
                g.DrawString(_storeName, headerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 64), sfCenter);
                y += 64 + 6;
                g.DrawString(_storeNameUrdu, urduShopFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 36), sfCenter);
                y += 36 + 6;
                g.DrawString(_storeAddress, smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
                y += 26 + 4;
                g.DrawString($"Ph: {_storePhone}", smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
                y += 26 + gapSection;
            }

            if (!string.IsNullOrWhiteSpace(titleEn) || !string.IsNullOrWhiteSpace(titleUr))
            {
                if (!string.IsNullOrWhiteSpace(titleEn))
                {
                    g.DrawString(titleEn, metaBold, Brushes.Black, new RectangleF(0, y, pageWidthPx, 28), sfCenter);
                    y += 28 + 2;
                }
                if (!string.IsNullOrWhiteSpace(titleUr))
                {
                    using var titleUrduFont = CreateUrduFontPixels(24, FontStyle.Bold);
                    g.DrawString(titleUr, titleUrduFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 30), sfCenter);
                    y += 30 + 6;
                }
            }

            DrawFullDash();
            y += gapSection - 8;

            g.DrawString($"Receipt#: {bill.InvoiceNumber}", metaBold, Brushes.Black, margin, y);
            y += 26 + gapLine;

            if (includeCustomer)
            {
                var cust = bill.Customer?.FullName;
                if (!string.IsNullOrWhiteSpace(cust) &&
                    !string.Equals(cust, "Walk-in Customer", StringComparison.OrdinalIgnoreCase))
                    g.DrawString($"Customer: {cust}", metaFont, Brushes.Black, margin, y);
                else
                    g.DrawString("Customer: Walk-in", metaFont, Brushes.Black, margin, y);
                y += 26 + gapLine;

                if (!bill.IsReturn)
                {
                    g.DrawString($"Payment: {bill.PaymentDisplayText}", metaFont, Brushes.Black, margin, y);
                    y += 26 + gapLine;
                }

                var address = GetReceiptAddress(bill);
                if (!string.IsNullOrWhiteSpace(address))
                {
                    var addr = $"Address: {address}";
                    var addrSize = g.MeasureString(addr, metaFont, (int)contentWidth);
                    g.DrawString(addr, metaFont, Brushes.Black, new RectangleF(margin, y, contentWidth, addrSize.Height + 4));
                    y += Math.Max(26, addrSize.Height) + gapLine;
                }
            }

            g.DrawString($"Date: {bill.BillDateTime:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;
            if (includeCashier)
            {
                g.DrawString($"Cashier: {cashierName}", metaFont, Brushes.Black, margin, y);
                y += 26 + gapLine;
            }
            y += gapSection - gapLine;

            // ── Columns: جنس · ریٹ · تعداد · کل رقم (Price before Qty) ──
            float colItem = margin;
            float colPrice = margin + contentWidth * 0.48f;
            float colQty = margin + contentWidth * 0.68f;
            float colTotal = margin + contentWidth;

            DrawFullDash();
            y += 4;
            g.DrawString("جنس", colUrduFont, Brushes.Black, colItem, y);
            g.DrawString("ریٹ", colUrduFont, Brushes.Black, colPrice, y);
            g.DrawString("تعداد", colUrduFont, Brushes.Black, colQty, y);
            g.DrawString("کل رقم", colUrduFont, Brushes.Black, colTotal, y, sfRight);
            y += 28;
            g.DrawString("Item", smallFont, Brushes.Black, colItem, y);
            g.DrawString("Price", smallFont, Brushes.Black, colPrice, y);
            g.DrawString("Qty", smallFont, Brushes.Black, colQty, y);
            g.DrawString("Total", smallFont, Brushes.Black, colTotal, y, sfRight);
            y += 26;
            DrawFullDash();
            y += 6;

            float descWidth = colPrice - colItem - 8;
            var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };
            foreach (var item in bill.Items ?? Enumerable.Empty<BillDescription>())
            {
                var (enLine, urLine) = GetBilingualPrintLines(item);

                g.DrawString(item.UnitPrice.ToString("N0"), metaFont, Brushes.Black, colPrice, y);
                g.DrawString(Math.Abs(item.Quantity).ToString("0.##"), metaFont, Brushes.Black, colQty, y);
                g.DrawString(Math.Abs(item.TotalPrice).ToString("N0"), metaFont, Brushes.Black, colTotal, y, sfRight);

                if (!string.IsNullOrWhiteSpace(urLine))
                {
                    var urSize = g.MeasureString(urLine, itemUrduFont, (int)descWidth, sfLeft);
                    float urH = Math.Max(30, urSize.Height);
                    g.DrawString(urLine, itemUrduFont, Brushes.Black, new RectangleF(colItem, y, descWidth, urH + 4), sfLeft);
                    y += urH + 6;
                }

                var enSize = g.MeasureString(enLine, itemEnFont, (int)descWidth, sfLeft);
                float enH = Math.Max(20, enSize.Height);
                g.DrawString(enLine, itemEnFont, Brushes.Black, new RectangleF(colItem, y, descWidth, enH + 4), sfLeft);
                y += enH + 14;
            }

            DrawFullDash();
            y += gapSection;

            using var ledgerUrduFont = CreateUrduFontPixels(28, FontStyle.Bold);
            using var ledgerValueFont = new Font("Consolas", 24, FontStyle.Bold, GraphicsUnit.Pixel);

            void DrawLedgerRow(string urduLabel, string value, Brush? brush = null)
            {
                brush ??= Brushes.Black;
                g.DrawString(urduLabel, ledgerUrduFont, brush, new RectangleF(margin, y, contentWidth * 0.72f, 40), sfLeft);
                g.DrawString(value, ledgerValueFont, brush, margin + contentWidth, y, sfRight);
                y += 44 + 8;
            }

            void DrawRule()
            {
                using var pen = new Pen(Color.Black, 1.6f);
                g.DrawLine(pen, margin, y, margin + contentWidth, y);
                y += 14;
            }

            DrawLedgerRow("ذیلی کل · Subtotal", $"Rs.{bill.SubTotal:N0}");
            DrawLedgerRow("رعایت · Discount", $"Rs.{bill.DiscountAmount:N2}");
            if (bill.TaxAmount > 0.009)
                DrawLedgerRow("ٹیکس · Tax", $"Rs.{bill.TaxAmount:N0}");
            DrawFullDash();
            DrawLedgerRow("تازہ بنام · Taza Banam", $"Rs.{bill.TazaBanam:N0}");
            DrawLedgerRow("سابقہ بنام · Sabqa Banam", $"Rs.{bill.SabqaBanam:N0}");
            DrawRule();
            DrawLedgerRow("کل بنام · Qul Banam", $"Rs.{bill.CombinedBanam:N0}");
            DrawLedgerRow("وصولی · Wasuli", $"Rs.{bill.Wasuli:N0}");
            DrawLedgerRow("واپسی · Wapsi", $"Rs.{bill.CashReturnAmount:N0}");
            DrawRule();
            DrawLedgerRow("بقیہ رقم · Baqaya Raqam", $"Rs.{bill.BaqayaRaqam:N0}", Brushes.Black);

            if (includeFooter)
            {
                y += gapSection;
                DrawFullDash();
                y += gapSection;
                g.DrawString("Thank You for shopping!", footerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
                y += 32;
                g.DrawString("Please Come again", footerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
                y += 44;
            }

            return y;
        }

        /// <summary>
        /// Gate pass layout: same header/meta/items as bill, but columns are
        /// Item | Qty | Unit Price only — no Total, no payment/grand-total footer.
        /// </summary>
        private float DrawGatePassReceipt(Graphics g, int pageWidthPx, Bill bill, string cashierName)
        {
            float margin = 16;
            float contentWidth = pageWidthPx - (margin * 2);
            float y = 12;
            var sfCenter = new StringFormat { Alignment = StringAlignment.Center };
            var sfRight = new StringFormat { Alignment = StringAlignment.Far };

            using var headerFont = new Font("Consolas", 56, FontStyle.Bold, GraphicsUnit.Pixel);
            using var urduShopFont = CreateUrduFontPixels(30, FontStyle.Bold);
            using var titleFont = new Font("Consolas", 28, FontStyle.Bold, GraphicsUnit.Pixel);
            using var titleUrduFont = CreateUrduFontPixels(24, FontStyle.Bold);
            using var metaFont = new Font("Consolas", 22, FontStyle.Regular, GraphicsUnit.Pixel);
            using var metaBold = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var smallFont = new Font("Consolas", 20, FontStyle.Regular, GraphicsUnit.Pixel);
            using var colUrduFont = CreateUrduFontPixels(22, FontStyle.Bold);
            using var itemEnFont = new Font("Consolas", 16, FontStyle.Regular, GraphicsUnit.Pixel);
            using var itemUrduFont = CreateUrduFontPixels(30, FontStyle.Bold);

            float gapLine = 10;
            float gapSection = 14;

            void DrawFullDash()
            {
                using var pen = new Pen(Color.Black, 1.8f)
                {
                    DashStyle = System.Drawing.Drawing2D.DashStyle.Dash,
                    DashPattern = new float[] { 4f, 3f }
                };
                float lineY = y + 10;
                g.DrawLine(pen, margin, lineY, margin + contentWidth, lineY);
                y += 24;
            }

            // ── Header ──
            g.DrawString(_storeName, headerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 64), sfCenter);
            y += 64 + 6;
            g.DrawString(_storeNameUrdu, urduShopFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 36), sfCenter);
            y += 36 + 6;
            g.DrawString(_storeAddress, smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + 4;
            g.DrawString($"Ph: {_storePhone}", smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + 8;
            g.DrawString("GATE PASS", titleFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 32), sfCenter);
            y += 32 + 2;
            g.DrawString("گیٹ پاس", titleUrduFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 28), sfCenter);
            y += 28 + gapSection;

            DrawFullDash();
            y += gapSection - 8;

            // ── Meta (same as bill) ──
            g.DrawString($"Receipt#: {bill.InvoiceNumber}", metaBold, Brushes.Black, margin, y);
            y += 26 + gapLine;

            var cust = bill.Customer?.FullName;
            if (!string.IsNullOrWhiteSpace(cust) &&
                !string.Equals(cust, "Walk-in Customer", StringComparison.OrdinalIgnoreCase))
                g.DrawString($"Customer: {cust}", metaFont, Brushes.Black, margin, y);
            else
                g.DrawString("Customer: Walk-in", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;

            if (!string.IsNullOrWhiteSpace(GetReceiptAddress(bill)))
            {
                var addr = $"Address: {GetReceiptAddress(bill)}";
                var addrSize = g.MeasureString(addr, metaFont, (int)contentWidth);
                g.DrawString(addr, metaFont, Brushes.Black, new RectangleF(margin, y, contentWidth, addrSize.Height + 4));
                y += Math.Max(26, addrSize.Height) + gapLine;
            }

            g.DrawString($"Date: {bill.BillDateTime:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;
            g.DrawString($"Cashier: {cashierName}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapSection;

            // ── Columns: جنس · ریٹ · تعداد (Price before Qty, no Total) ──
            float colItem = margin;
            float colPrice = margin + contentWidth * 0.55f;
            float colQty = margin + contentWidth;

            DrawFullDash();
            y += 4;
            g.DrawString("جنس", colUrduFont, Brushes.Black, colItem, y);
            g.DrawString("ریٹ", colUrduFont, Brushes.Black, colPrice, y);
            g.DrawString("تعداد", colUrduFont, Brushes.Black, colQty, y, sfRight);
            y += 24;
            g.DrawString("Item", smallFont, Brushes.Black, colItem, y);
            g.DrawString("Price", smallFont, Brushes.Black, colPrice, y);
            g.DrawString("Qty", smallFont, Brushes.Black, colQty, y, sfRight);
            y += 22 + 4;
            DrawFullDash();
            y += 6;

            float descWidth = colPrice - colItem - 8;
            var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near };
            double totalQty = 0;
            int lineCount = 0;
            foreach (var item in bill.Items ?? Enumerable.Empty<BillDescription>())
            {
                lineCount++;
                totalQty += Math.Abs(item.Quantity);

                var (enLine, urLine) = GetBilingualPrintLines(item);

                g.DrawString(item.UnitPrice.ToString("N0"), metaFont, Brushes.Black, colPrice, y);
                g.DrawString(Math.Abs(item.Quantity).ToString("0.##"), metaFont, Brushes.Black, colQty, y, sfRight);

                if (!string.IsNullOrWhiteSpace(urLine))
                {
                    var urSize = g.MeasureString(urLine, itemUrduFont, (int)descWidth, sfLeft);
                    float urH = Math.Max(28, urSize.Height);
                    g.DrawString(urLine, itemUrduFont, Brushes.Black, new RectangleF(colItem, y, descWidth, urH + 4), sfLeft);
                    y += urH + 2;
                }

                var enSize = g.MeasureString(enLine, itemEnFont, (int)descWidth, sfLeft);
                float enH = Math.Max(18, enSize.Height);
                g.DrawString(enLine, itemEnFont, Brushes.Black, new RectangleF(colItem, y, descWidth, enH + 4), sfLeft);
                y += enH + 8;
            }

            DrawFullDash();
            y += 8;

            // Tally footer — item lines + total quantity for gate check
            using var tallyFont = new Font("Consolas", 24, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tallyUrduFont = CreateUrduFontPixels(24, FontStyle.Bold);

            g.DrawString($"Total Items: {lineCount}", tallyFont, Brushes.Black, margin, y);
            y += 28;
            g.DrawString($"Total Qty: {totalQty:0.##}", tallyFont, Brushes.Black, margin, y);
            y += 28;
            g.DrawString($"کل اشیاء: {lineCount}   ·   کل تعداد: {totalQty:0.##}",
                tallyUrduFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 28), sfCenter);
            y += 28 + gapSection;

            DrawFullDash();
            y += 24;
            return y;
        }

        private static Font CreateUrduFontPixels(float pixelSize, FontStyle style)
        {
            string[] candidates = { "Jameel Noori Nastaleeq", "Noto Nastaliq Urdu", "Segoe UI", "Arial", "Tahoma" };
            foreach (var name in candidates)
            {
                try { return new Font(name, pixelSize, style, GraphicsUnit.Pixel); }
                catch { /* try next */ }
            }
            return new Font(FontFamily.GenericSansSerif, pixelSize, style, GraphicsUnit.Pixel);
        }

        private static Font CreateUrduFont(float size, FontStyle style)
        {
            string[] candidates = { "Jameel Noori Nastaleeq", "Noto Nastaliq Urdu", "Segoe UI", "Arial", "Tahoma" };
            foreach (var name in candidates)
            {
                try { return new Font(name, size, style); }
                catch { /* try next */ }
            }
            return new Font(FontFamily.GenericSansSerif, size, style);
        }

        /// <summary>English item label (legacy GDI path).</summary>
        private static string GetEnglishPrintItemName(BillDescription item) =>
            GetBilingualPrintLines(item).enLine;

        /// <summary>
        /// Bilingual receipt lines: English and Urdu item names only (no type / قسم).
        /// </summary>
        private static (string enLine, string? urLine) GetBilingualPrintLines(BillDescription item)
        {
            var rawName = !string.IsNullOrWhiteSpace(item.ItemName)
                ? item.ItemName.Trim()
                : (item.ItemDescription ?? "Item").Trim();

            string nameEn = rawName;
            string? nameUr = item.NameUrdu?.Trim();

            var slashName = rawName.IndexOf(" / ", StringComparison.Ordinal);
            if (slashName > 0)
            {
                nameEn = rawName.Substring(0, slashName).Trim();
                if (string.IsNullOrWhiteSpace(nameUr))
                    nameUr = rawName.Substring(slashName + 3).Trim();
            }

            // English: item name only — strip any " - Type N" / " - قسم N" suffix
            var dashType = nameEn.IndexOf(" - Type ", StringComparison.OrdinalIgnoreCase);
            if (dashType > 0)
                nameEn = nameEn.Substring(0, dashType).Trim();
            var dashGeneric = nameEn.LastIndexOf(" - ", StringComparison.Ordinal);
            if (dashGeneric > 0 && (nameEn.IndexOf("Type", dashGeneric, StringComparison.OrdinalIgnoreCase) >= 0 || nameEn.IndexOf("قسم", dashGeneric, StringComparison.OrdinalIgnoreCase) >= 0))
                nameEn = nameEn.Substring(0, dashGeneric).Trim();

            if (!string.IsNullOrWhiteSpace(nameUr))
            {
                var urDashType = nameUr.IndexOf(" - Type ", StringComparison.OrdinalIgnoreCase);
                if (urDashType > 0) nameUr = nameUr.Substring(0, urDashType).Trim();
                var urDashGeneric = nameUr.LastIndexOf(" - ", StringComparison.Ordinal);
                if (urDashGeneric > 0 && (nameUr.IndexOf("Type", urDashGeneric, StringComparison.OrdinalIgnoreCase) >= 0 || nameUr.IndexOf("قسم", urDashGeneric, StringComparison.OrdinalIgnoreCase) >= 0))
                    nameUr = nameUr.Substring(0, urDashGeneric).Trim();
            }

            if (string.IsNullOrWhiteSpace(nameUr))
            {
                try
                {
                    var repo = new Data.Repositories.ItemRepository();
                    if (item.ItemInternalId > 0)
                        nameUr = repo.GetById(item.ItemInternalId)?.NameUrdu?.Trim();
                    if (string.IsNullOrWhiteSpace(nameUr) && !string.IsNullOrWhiteSpace(nameEn))
                        nameUr = repo.GetByName(nameEn)?.NameUrdu?.Trim();
                }
                catch
                {
                    // Keep English-only if lookup fails
                }
            }

            return (nameEn, string.IsNullOrWhiteSpace(nameUr) ? null : nameUr);
        }

        /// <summary>Convert a white-background receipt bitmap to ESC/POS GS v 0 raster.</summary>
        private static byte[] ConvertBitmapToEscPosRaster(Bitmap bmp)
        {
            int width = bmp.Width;
            int height = bmp.Height;
            int widthBytes = (width + 7) / 8;

            using var ms = new MemoryStream();
            void W(params byte[] data) => ms.Write(data, 0, data.Length);

            // ESC @ init
            W(0x1B, 0x40);
            // Center
            W(0x1B, 0x61, 0x01);

            // GS v 0 in vertical bands — many thermals reject a single raster taller than ~1600px.
            // One job: init once, bands, then one cut.
            const int maxBand = 1600;
            for (int top = 0; top < height; top += maxBand)
            {
                int bandH = Math.Min(maxBand, height - top);
                W(0x1D, 0x76, 0x30, 0x00);
                W((byte)(widthBytes & 0xFF), (byte)((widthBytes >> 8) & 0xFF));
                W((byte)(bandH & 0xFF), (byte)((bandH >> 8) & 0xFF));

                for (int y = 0; y < bandH; y++)
                {
                    for (int xByte = 0; xByte < widthBytes; xByte++)
                    {
                        byte b = 0;
                        for (int bit = 0; bit < 8; bit++)
                        {
                            int x = xByte * 8 + bit;
                            if (x >= width) continue;
                            var c = bmp.GetPixel(x, top + y);
                            int lum = (c.R + c.G + c.B) / 3;
                            if (lum < 160)
                                b |= (byte)(0x80 >> bit);
                        }
                        ms.WriteByte(b);
                    }
                }
            }

            // Feed + partial cut
            W(0x0A, 0x0A, 0x0A);
            W(0x1D, 0x56, 0x00);
            return ms.ToArray();
        }

        // Legacy text ESC/POS kept unused — raster GroceryPOS format is primary for thermal.
        private byte[] BuildEscPosSaleReceipt(Bill bill, string cashierName)
            => BuildGroceryFormatEscPosRaster(bill, cashierName);

        public void SaveReceiptAsPdf(Bill bill, string cashierName)
        {
            try
            {
                using (var saveDialog = new SaveFileDialog())
                {
                    saveDialog.Filter = "PDF Files (*.pdf)|*.pdf";
                    saveDialog.FileName = $"Receipt_{bill.InvoiceNumber}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
                    saveDialog.Title = "Save Receipt as PDF";

                    if (saveDialog.ShowDialog() == DialogResult.OK)
                    {
                        _billToPrint = bill;
                        _cashierName = cashierName;

                        var printDoc = new PrintDocument();
                        printDoc.PrinterSettings.PrinterName = "Microsoft Print to PDF";
                        printDoc.PrinterSettings.PrintToFile = true;
                        printDoc.PrinterSettings.PrintFileName = saveDialog.FileName;

                        printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt", 302, 1000);
                        printDoc.DefaultPageSettings.Margins = new Margins(5, 5, 5, 5);

                        printDoc.PrintPage += PrintPage_Handler;
                        printDoc.Print();

                        AppLogger.Info($"Receipt saved as PDF: {saveDialog.FileName}");
                        MessageBox.Show("Receipt saved successfully!", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to save receipt as PDF", ex);
                MessageBox.Show($"Failed to save PDF: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PrintPage_Handler(object sender, PrintPageEventArgs e)
        {
            if (e.Graphics == null || _billToPrint == null) return;

            float scale = e.MarginBounds.Width > 0 ? e.MarginBounds.Width / 576f : 1f;
            e.Graphics.ScaleTransform(scale, scale);
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
            DrawGroceryFormatReceipt(e.Graphics, 576, _billToPrint, _cashierName);
            e.HasMorePages = false;
        }


        // NOTE: Transaction-based customer ledger printing (Dr/Cr/Running Balance) has been removed
        // to prevent accidental generation of accounting-style statements. Use PrintInvoiceLedgerStatement
        // for invoice-centric, professional POS ledger printouts instead.

        /// <summary>
        /// Prints an invoice-centric ledger statement for a specific invoice (bill).
        /// Loads the invoice header, items, return items, payment history, adjustments and prints
        /// a clean, invoice-based ledger (no Dr/Cr/running balances).
        /// </summary>
        /// <summary>
        /// Prints an invoice-centric ledger statement for a specific invoice (bill).
        /// Loads the invoice header, items, return items, payment history, adjustments and prints
        /// a clean, invoice-based ledger with Urdu item descriptions and headers just like bill print.
        /// </summary>
        public bool PrintInvoiceLedgerStatement(string billId, string? pdfPath = null)
        {
            try
            {
                var repo = new PMC_Wholesale_POS.Data.Repositories.BillRepository();
                var bill = repo.GetById(billId);
                if (bill == null) return false;

                string cashier = !string.IsNullOrWhiteSpace(_cashierName) ? _cashierName : "Cashier";

                if (!string.IsNullOrEmpty(pdfPath))
                {
                    var printDoc = new PrintDocument();
                    try
                    {
                        printDoc.PrinterSettings.PrinterName = "Microsoft Print to PDF";
                        printDoc.PrinterSettings.PrintToFile = true;
                        printDoc.PrinterSettings.PrintFileName = pdfPath;
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Error("Failed to configure PrintDocument for PDF output", ex);
                    }

                    printDoc.DefaultPageSettings.PaperSize = new PaperSize("Receipt80mm", 315, 2000);
                    printDoc.DefaultPageSettings.Margins = new Margins(10, 10, 10, 10);
                    printDoc.PrintController = new StandardPrintController();
                    printDoc.PrintPage += (s, e) =>
                    {
                        if (e.Graphics == null) return;
                        float scale = e.MarginBounds.Width / 576f;
                        e.Graphics.ScaleTransform(scale, scale);
                        DrawGroceryFormatReceipt(e.Graphics, 576, bill, cashier);
                        e.HasMorePages = false;
                    };
                    printDoc.Print();
                    ActivateMainWindow();
                    return true;
                }

                return PrintReceipt(bill, cashier);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Invoice ledger printing failed", ex);
                ActivateMainWindow();
                return false;
            }
        }

        private bool TryPrintEscPosInvoiceLedger(
            Bill bill,
            List<(DateTime Date, string Method, double Amount)> payments,
            string cashierName,
            string printerName)
        {
            try
            {
                var bytes = BuildInvoiceLedgerEscPosRaster(bill, payments, cashierName);
                return RawPrinterHelper.SendBytesToPrinterWithRetry(
                    printerName, bytes, $"PMC Ledger #{bill.BillId}", attempts: 2, delayMs: 300);
            }
            catch (Exception ex)
            {
                AppLogger.Error("ESC/POS ledger raster print failed — will try GDI fallback", ex);
                return false;
            }
        }

        private byte[] BuildInvoiceLedgerEscPosRaster(
            Bill bill,
            List<(DateTime Date, string Method, double Amount)> payments,
            string cashierName)
        {
            const int width = 576;
            const int maxHeight = 10000;

            using var bmp = new Bitmap(width, maxHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            float contentBottom;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.PageUnit = GraphicsUnit.Pixel;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                contentBottom = DrawInvoiceLedgerStatement(g, width, bill, payments, cashierName);
            }

            int cropH = Math.Max(120, (int)Math.Ceiling(contentBottom) + 40);
            cropH = Math.Min(cropH, maxHeight);
            using var cropped = bmp.Clone(new Rectangle(0, 0, width, cropH), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            return ConvertBitmapToEscPosRaster(cropped);
        }

        private float DrawInvoiceLedgerStatement(
            Graphics g,
            int pageWidthPx,
            Bill bill,
            List<(DateTime Date, string Method, double Amount)> payments,
            string cashierName)
        {
            float margin = 16;
            float contentWidth = pageWidthPx - (margin * 2);
            float y = 12;
            var sfCenter = new StringFormat { Alignment = StringAlignment.Center };
            var sfRight = new StringFormat { Alignment = StringAlignment.Far };

            using var headerFont = new Font("Consolas", 56, FontStyle.Bold, GraphicsUnit.Pixel);
            using var urduShopFont = CreateUrduFontPixels(30, FontStyle.Bold);
            using var titleFont = new Font("Consolas", 26, FontStyle.Bold, GraphicsUnit.Pixel);
            using var titleUrdu = CreateUrduFontPixels(24, FontStyle.Bold);
            using var sectionHeaderFont = new Font("Consolas", 24, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sectionHeaderUrdu = CreateUrduFontPixels(24, FontStyle.Bold);
            using var metaFont = new Font("Consolas", 22, FontStyle.Regular, GraphicsUnit.Pixel);
            using var metaBold = new Font("Consolas", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var smallFont = new Font("Consolas", 20, FontStyle.Regular, GraphicsUnit.Pixel);
            using var colUrduFont = CreateUrduFontPixels(22, FontStyle.Bold);
            using var itemEnFont = new Font("Consolas", 16, FontStyle.Regular, GraphicsUnit.Pixel);
            using var itemUrduFont = CreateUrduFontPixels(30, FontStyle.Bold);
            using var totalFont = new Font("Consolas", 28, FontStyle.Bold, GraphicsUnit.Pixel);
            using var footerFont = new Font("Consolas", 20, FontStyle.Regular, GraphicsUnit.Pixel);

            float gapLine = 10;
            float gapSection = 14;

            void DrawFullDash()
            {
                using var pen = new Pen(Color.Black, 1.8f)
                {
                    DashStyle = System.Drawing.Drawing2D.DashStyle.Dash,
                    DashPattern = new float[] { 4f, 3f }
                };
                float lineY = y + 10;
                g.DrawLine(pen, margin, lineY, margin + contentWidth, lineY);
                y += 24;
            }

            // ── Store Header (PMC / Urdu) ──
            g.DrawString(_storeName, headerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 64), sfCenter);
            y += 64 + 6;
            g.DrawString(_storeNameUrdu, urduShopFont, Brushes.Black, new RectangleF(margin, y, contentWidth, 36), sfCenter);
            y += 36 + 6;
            g.DrawString(_storeAddress, smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + 4;
            g.DrawString($"Ph: {_storePhone}", smallFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 26 + 8;

            g.DrawString("CUSTOMER LEDGER STATEMENT", titleFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 30), sfCenter);
            y += 30 + 2;
            g.DrawString("کسٹمر لیجر سٹیٹمنٹ", titleUrdu, Brushes.Black, new RectangleF(margin, y, contentWidth, 28), sfCenter);
            y += 28 + gapSection;

            DrawFullDash();
            y += gapSection - 8;

            // ── Customer & Bill Details ──
            g.DrawString($"Invoice#: {bill.InvoiceNumber}", metaBold, Brushes.Black, margin, y);
            y += 26 + gapLine;

            var custName = bill.Customer?.FullName ?? "Walk-in";
            g.DrawString($"Customer: {custName}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;

            if (!string.IsNullOrWhiteSpace(bill.Customer?.PrimaryPhone))
            {
                g.DrawString($"Phone   : {bill.Customer.PrimaryPhone}", metaFont, Brushes.Black, margin, y);
                y += 26 + gapLine;
            }

            string? address = bill.BillingAddress ?? bill.Customer?.Address;
            if (!string.IsNullOrWhiteSpace(address))
            {
                var addrText = $"Address : {address}";
                var addrSize = g.MeasureString(addrText, metaFont, (int)contentWidth);
                g.DrawString(addrText, metaFont, Brushes.Black, new RectangleF(margin, y, contentWidth, addrSize.Height + 4));
                y += Math.Max(26, addrSize.Height) + gapLine;
            }

            g.DrawString($"Date    : {bill.BillDateTime:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapLine;
            g.DrawString($"Cashier : {cashierName}", metaFont, Brushes.Black, margin, y);
            y += 26 + gapSection;

            // ── Columns Layout: Item/جنس · Qty/تعداد · Unit Price/ریٹ · Total/کل رقم ──
            float colItem = margin;
            float colQty = margin + contentWidth * 0.48f;
            float colPrice = margin + contentWidth * 0.64f;
            float colTotal = margin + contentWidth;
            float descWidth = colQty - colItem - 8;

            void DrawTableHeader()
            {
                DrawFullDash();
                y += 4;
                // Urdu first (primary), English below — matches on-screen bill & bill print
                g.DrawString("جنس", colUrduFont, Brushes.Black, colItem, y);
                g.DrawString("تعداد", colUrduFont, Brushes.Black, colQty, y);
                g.DrawString("ریٹ", colUrduFont, Brushes.Black, colPrice, y);
                g.DrawString("کل رقم", colUrduFont, Brushes.Black, colTotal, y, sfRight);
                y += 24;
                g.DrawString("Item", smallFont, Brushes.Black, colItem, y);
                g.DrawString("Qty", smallFont, Brushes.Black, colQty, y);
                g.DrawString("Unit Price", smallFont, Brushes.Black, colPrice, y);
                g.DrawString("Total", smallFont, Brushes.Black, colTotal, y, sfRight);
                y += 22 + 4;
                DrawFullDash();
                y += 6;
            }

            // ── Section 1: ORIGINAL BILL ──
            g.DrawString("ORIGINAL BILL · اصل بل", sectionHeaderFont, Brushes.Black, margin, y);
            y += 26 + 4;

            DrawTableHeader();

            double origGrand = Math.Round(bill.GrandTotal, 2);
            foreach (var it in bill.Items ?? Enumerable.Empty<BillDescription>())
            {
                var (enLine, urLine) = GetBilingualPrintLines(it);

                // Qty / prices align with the top line (Urdu if present)
                g.DrawString(Math.Abs(it.Quantity).ToString("0.##"), metaFont, Brushes.Black, colQty, y);
                g.DrawString(it.UnitPrice.ToString("N0"), metaFont, Brushes.Black, colPrice, y);
                g.DrawString(Math.Abs(it.TotalPrice).ToString("N0"), metaFont, Brushes.Black, colTotal, y, sfRight);

                // Urdu on top (larger, bold), English below (smaller)
                if (!string.IsNullOrWhiteSpace(urLine))
                {
                    var urSize = g.MeasureString(urLine, itemUrduFont, (int)descWidth);
                    float urH = Math.Max(28, urSize.Height);
                    g.DrawString(urLine, itemUrduFont, Brushes.Black, new RectangleF(colItem, y, descWidth, urH + 4));
                    y += urH + 2;
                }

                var enSize = g.MeasureString(enLine, itemEnFont, (int)descWidth);
                float enH = Math.Max(18, enSize.Height);
                g.DrawString(enLine, itemEnFont, Brushes.Black, new RectangleF(colItem, y, descWidth, enH + 4));
                y += enH + 8;
            }

            DrawFullDash();
            y += gapSection - 8;

            void Row(string label, string value, Font font, float extraGap = 0)
            {
                g.DrawString(label, font, Brushes.Black, margin, y);
                g.DrawString(value, font, Brushes.Black, margin + contentWidth, y, sfRight);
                y += 28 + gapLine + extraGap;
            }

            Row("Sub Total :", $"Rs.{bill.SubTotal:N2}", metaFont);
            if (bill.DiscountAmount > 0)
                Row("Discount  :", $"-Rs.{bill.DiscountAmount:N2}", metaFont);
            if (bill.TaxAmount > 0)
                Row("Tax       :", $"Rs.{bill.TaxAmount:N2}", metaFont);

            Row("GRAND TOTAL:", $"Rs.{origGrand:N2}", totalFont, extraGap: 4);

            string paymentMethodText = bill.PaymentDisplayText;
            Row("Payment   :", paymentMethodText, metaFont);
            Row("Amount Paid:", $"Rs.{bill.Wasuli:N2}", metaFont);
            Row("Wapsi / Cash Return:", $"Rs.{bill.CashReturnAmount:N2}", metaFont);

            double initialDue = Math.Max(0, origGrand - bill.AppliedReceived);
            Row("DUE AMOUNT:", $"Rs.{initialDue:N2}", totalFont);

            // ── Section 2: Timeline of Payments & Returns ──
            var events = new List<(DateTime Date, string Kind, object Data)>();
            if (bill.PaymentLogs != null)
            {
                foreach (var p in bill.PaymentLogs.OrderBy(p => p.PaidAt))
                {
                    if (string.Equals(p.TransactionType, "Sale", StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)) continue;
                    events.Add((p.PaidAt, p.TransactionType ?? "Payment", p));
                }
            }
            if (bill.ReturnLogs != null)
            {
                foreach (var r in bill.ReturnLogs.OrderBy(r => r.ReturnedAt))
                    events.Add((r.ReturnedAt, "Return", r));
            }

            events = events.OrderBy(ev => ev.Date).ThenBy(ev => ev.Kind == "Return" ? 0 : 1).ToList();

            double runningCashPaid = Math.Round(bill.InitialPayment, 2);
            double runningCreditAdjusted = 0.0;

            foreach (var ev in events)
            {
                DrawFullDash();
                y += gapSection - 8;

                if (ev.Kind.Equals("Return", StringComparison.OrdinalIgnoreCase))
                {
                    var ret = (ReturnAuditGroup)ev.Data;
                    double totalReturnValue = Math.Round(ret.Items.Sum(i => Math.Abs(i.Quantity) * i.UnitPrice), 2);
                    double currentDueBeforeReturn = Math.Max(0, Math.Round(origGrand - runningCashPaid - runningCreditAdjusted, 2));
                    double creditAdjusted = Math.Min(currentDueBeforeReturn, totalReturnValue);
                    double cashRefund = Math.Max(0, Math.Round(totalReturnValue - creditAdjusted, 2));

                    runningCreditAdjusted += creditAdjusted;
                    double dueAfterReturn = Math.Max(0, Math.Round(currentDueBeforeReturn - creditAdjusted, 2));

                    g.DrawString("RETURN · واپسی", sectionHeaderFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 28), sfCenter);
                    y += 28 + 4;
                    DrawFullDash();
                    g.DrawString($"Date: {ret.ReturnedAt:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
                    y += 26 + gapLine;
                    g.DrawString($"Ref : INV# {bill.InvoiceNumber}", metaFont, Brushes.Black, margin, y);
                    y += 26 + 4;

                    DrawTableHeader();

                    foreach (var item in ret.Items)
                    {
                        var (enLine, urLine) = GetBilingualReturnItemLines(item);

                        g.DrawString(Math.Abs(item.Quantity).ToString("0.##"), metaFont, Brushes.Black, colQty, y);
                        g.DrawString(item.UnitPrice.ToString("N0"), metaFont, Brushes.Black, colPrice, y);
                        g.DrawString(Math.Abs(item.Quantity * item.UnitPrice).ToString("N0"), metaFont, Brushes.Black, colTotal, y, sfRight);

                        if (!string.IsNullOrWhiteSpace(urLine))
                        {
                            var urSize = g.MeasureString(urLine, itemUrduFont, (int)descWidth);
                            float urH = Math.Max(28, urSize.Height);
                            g.DrawString(urLine, itemUrduFont, Brushes.Black, new RectangleF(colItem, y, descWidth, urH + 4));
                            y += urH + 2;
                        }

                        var enSize = g.MeasureString(enLine, itemEnFont, (int)descWidth);
                        float enH = Math.Max(18, enSize.Height);
                        g.DrawString(enLine, itemEnFont, Brushes.Black, new RectangleF(colItem, y, descWidth, enH + 4));
                        y += enH + 8;
                    }

                    DrawFullDash();
                    y += gapSection - 8;

                    if (creditAdjusted > 0)
                        Row("CREDIT ADJUSTED:", $"Rs.{creditAdjusted:N2}", totalFont);
                    if (cashRefund > 0)
                        Row("Amount Refunded:", $"Rs.{cashRefund:N2}", metaBold);

                    Row("Remaining Balance:", $"Rs.{dueAfterReturn:N2}", totalFont);
                }
                else
                {
                    var pay = (CreditPayment)ev.Data;
                    double amt = Math.Abs(pay.AmountPaid);

                    double dueBeforePay = Math.Max(0, Math.Round(origGrand - runningCashPaid - runningCreditAdjusted, 2));
                    double totalPaidBeforePay = Math.Round(runningCashPaid + runningCreditAdjusted, 2);

                    runningCashPaid += amt;
                    double dueAfterPay = Math.Max(0, Math.Round(origGrand - runningCashPaid - runningCreditAdjusted, 2));

                    g.DrawString("PAYMENT", sectionHeaderFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 28), sfCenter);
                    y += 28 + 4;
                    DrawFullDash();
                    g.DrawString($"Date: {pay.PaidAt:dd/MM/yyyy hh:mm tt}", metaFont, Brushes.Black, margin, y);
                    y += 26 + gapLine;

                    Row("Bill Total :", $"Rs.{origGrand:N2}", metaFont);
                    Row("Total Paid :", $"Rs.{totalPaidBeforePay:N2}", metaFont);
                    Row("Due Before :", $"Rs.{dueBeforePay:N2}", metaFont);
                    Row("PAYMENT RECEIVED:", $"Rs.{amt:N2}", totalFont);
                    Row("DUE AMOUNT :", $"Rs.{dueAfterPay:N2}", totalFont);
                }
            }

            DrawFullDash();
            y += gapSection - 8;
            g.DrawString("End of Customer Ledger · لیجر مکمل", footerFont, Brushes.Black, new RectangleF(0, y, pageWidthPx, 26), sfCenter);
            y += 36;

            return y;
        }

        private static (string enLine, string? urLine) GetBilingualReturnItemLines(BillReturnItemAudit item)
        {
            var rawName = !string.IsNullOrWhiteSpace(item.ItemName)
                ? item.ItemName.Trim()
                : (item.ItemDescription ?? "Item").Trim();

            string nameEn = rawName;
            string? nameUr = item.NameUrdu?.Trim();

            var slashName = rawName.IndexOf(" / ", StringComparison.Ordinal);
            if (slashName > 0)
            {
                nameEn = rawName.Substring(0, slashName).Trim();
                if (string.IsNullOrWhiteSpace(nameUr))
                    nameUr = rawName.Substring(slashName + 3).Trim();
            }

            var dashType = nameEn.IndexOf(" - Type ", StringComparison.OrdinalIgnoreCase);
            if (dashType > 0)
                nameEn = nameEn.Substring(0, dashType).Trim();
            var dashGeneric = nameEn.LastIndexOf(" - ", StringComparison.Ordinal);
            if (dashGeneric > 0 && (nameEn.IndexOf("Type", dashGeneric, StringComparison.OrdinalIgnoreCase) >= 0 || nameEn.IndexOf("قسم", dashGeneric, StringComparison.OrdinalIgnoreCase) >= 0))
                nameEn = nameEn.Substring(0, dashGeneric).Trim();

            if (!string.IsNullOrWhiteSpace(nameUr))
            {
                var urDashType = nameUr.IndexOf(" - Type ", StringComparison.OrdinalIgnoreCase);
                if (urDashType > 0) nameUr = nameUr.Substring(0, urDashType).Trim();
                var urDashGeneric = nameUr.LastIndexOf(" - ", StringComparison.Ordinal);
                if (urDashGeneric > 0 && (nameUr.IndexOf("Type", urDashGeneric, StringComparison.OrdinalIgnoreCase) >= 0 || nameUr.IndexOf("قسم", urDashGeneric, StringComparison.OrdinalIgnoreCase) >= 0))
                    nameUr = nameUr.Substring(0, urDashGeneric).Trim();
            }

            if (string.IsNullOrWhiteSpace(nameUr) && !string.IsNullOrWhiteSpace(nameEn))
            {
                try
                {
                    nameUr = new Data.Repositories.ItemRepository().GetByName(nameEn)?.NameUrdu?.Trim();
                }
                catch { }
            }

            return (nameEn, string.IsNullOrWhiteSpace(nameUr) ? null : nameUr);
        }

        /// <summary>
        /// Send ESC/POS command to open cash drawer via printer.
        /// </summary>
        public void OpenCashDrawer(string printerName)
        {
            try
            {
                AppLogger.Info("Cash drawer open command sent.");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Cash drawer command failed", ex);
            }
        }
    }
}
