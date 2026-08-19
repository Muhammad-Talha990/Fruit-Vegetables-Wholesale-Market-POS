using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Data;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    /// <summary>Product-wise row used by older report views.</summary>
    public class ReportItem
    {
        public string ItemDescription { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
        public string? TypeName { get; set; }
        public string? CategoryName { get; set; }
        public double UnitPrice { get; set; }
        public double QuantitySold { get; set; }
        public double TotalRevenue { get; set; }
        public string QuantityDisplay => QuantitySold.ToString("0.###");
        public double Sale => QuantitySold;
        public string SaleDisplay => QuantityDisplay;
        public string UnitPriceDisplay => $"Rs.{UnitPrice:N0}";
        public double Amount => Math.Round(TotalRevenue, 2);
        public string AmountDisplay => $"Rs.{Amount:N0}";
    }

    /// <summary>
    /// Read-only analytics over Bills / Bill_items / Bill_Payments.
    /// Does not change billing, payment, or account business rules.
    /// Line revenue = Quantity × Price stored on each historical line.
    /// Bill net sales = SubTotal − DiscountAmount + TaxAmount (existing bill math).
    /// Opening-balance bills are excluded from sales analytics.
    /// </summary>
    public class ReportService
    {
        private readonly BillRepository _billRepo;
        private readonly CreditPaymentRepository _creditRepo = new();
        private readonly CustomerRepository _customerRepo = new();

        public ReportService(BillRepository billRepo)
        {
            _billRepo = billRepo;
        }

        public List<Bill> GetByDateRange(DateTime from, DateTime to) => _billRepo.GetByDateRange(from, to);

        public List<Bill> GetSaleBills(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null, string? customerId = null)
        {
            var list = new List<Bill>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            var customerFilter = "";
            if (customerId == "")
                customerFilter = " AND (b.c_id IS NULL OR TRIM(b.c_id) = '')";
            else if (!string.IsNullOrWhiteSpace(customerId))
                customerFilter = " AND b.c_id = @cid";
            cmd.CommandText = $@"
                SELECT b.Bill_id, b.c_id, b.DateTime, b.TotalAmount, b.PreviousBalance, b.SubTotal,
                       b.Received, b.Credit, COALESCE(b.DiscountAmount, 0) AS DiscountAmount,
                       COALESCE(b.TaxAmount, 0) AS TaxAmount, b.PaymentMethod, b.OnlinePaymentMethod,
                       b.AccountId, COALESCE(b.IsOpeningBalance, 0) AS IsOpeningBalance,
                       COALESCE(b.ChangeGiven, 0) AS ChangeGiven, COALESCE(b.CashTendered, 0) AS CashTendered,
                       c.c_name, c.phone_1, c.phone_2, a.AccountTitle, a.AccountType, a.BankName
                FROM Bills b
                LEFT JOIN Customers c ON c.c_id = b.c_id
                LEFT JOIN Accounts a ON a.Id = b.AccountId
                WHERE {SaleWhere("b", paymentMethod, accountId)}{customerFilter}
                ORDER BY b.DateTime DESC;";
            AddRangeParams(cmd, from, to, paymentMethod, accountId);
            if (!string.IsNullOrWhiteSpace(customerId))
                cmd.Parameters.AddWithValue("@cid", customerId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(MapSaleBill(r));
            return list;
        }

        public ReportKpis GetKpis(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            var kpis = new ReportKpis();
            using var conn = DatabaseHelper.GetConnection();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT
                        COUNT(*) AS Bills,
                        COALESCE(SUM(b.SubTotal), 0) AS Gross,
                        COALESCE(SUM(COALESCE(b.DiscountAmount, 0)), 0) AS Disc,
                        COALESCE(SUM(b.SubTotal - COALESCE(b.DiscountAmount, 0) + COALESCE(b.TaxAmount, 0)), 0) AS Net
                    FROM Bills b
                    WHERE {SaleWhere("b", paymentMethod, accountId)}";
                AddRangeParams(cmd, from, to, paymentMethod, accountId);
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    kpis.BillCount = Convert.ToInt32(r["Bills"]);
                    kpis.GrossSales = Math.Round(Convert.ToDouble(r["Gross"]), 2);
                    kpis.Discounts = Math.Round(Convert.ToDouble(r["Disc"]), 2);
                    kpis.NetSales = Math.Round(Convert.ToDouble(r["Net"]), 2);
                }
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT COALESCE(SUM(bi.Quantity), 0)
                    FROM Bill_items bi
                    INNER JOIN Bills b ON b.Bill_id = bi.Bill_id
                    WHERE {SaleWhere("b", paymentMethod, accountId)}";
                AddRangeParams(cmd, from, to, paymentMethod, accountId);
                kpis.QuantitySold = Convert.ToDouble(cmd.ExecuteScalar());
            }

            kpis.AverageBillValue = kpis.BillCount > 0 ? Math.Round(kpis.NetSales / kpis.BillCount, 2) : 0;
            ApplyReceivedKpis(kpis, from, to, paymentMethod, accountId);
            kpis.OutstandingCredit = GetOutstandingCreditTotal();
            return kpis;
        }

        public List<(DateTime Date, double Revenue, double Quantity, int Bills)> GetDailySeries(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            var list = new List<(DateTime, double, double, int)>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
                SELECT date(b.DateTime) AS D,
                       COALESCE(SUM(b.SubTotal - COALESCE(b.DiscountAmount, 0) + COALESCE(b.TaxAmount, 0)), 0) AS Rev,
                       COUNT(*) AS Bills
                FROM Bills b
                WHERE {SaleWhere("b", paymentMethod, accountId)}
                GROUP BY date(b.DateTime)
                ORDER BY D;";
            AddRangeParams(cmd, from, to, paymentMethod, accountId);
            var days = new Dictionary<string, (double Rev, int Bills)>(StringComparer.Ordinal);
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    var key = SqliteDateKey(r, 0);
                    if (key.Length == 0) continue;
                    days[key] = (Convert.ToDouble(r["Rev"]), Convert.ToInt32(r["Bills"]));
                }
            }

            using var qtyCmd = conn.CreateCommand();
            qtyCmd.CommandText = $@"
                SELECT date(b.DateTime) AS D, COALESCE(SUM(bi.Quantity), 0) AS Qty
                FROM Bill_items bi
                INNER JOIN Bills b ON b.Bill_id = bi.Bill_id
                WHERE {SaleWhere("b", paymentMethod, accountId)}
                GROUP BY date(b.DateTime);";
            AddRangeParams(qtyCmd, from, to, paymentMethod, accountId);
            var qty = new Dictionary<string, double>(StringComparer.Ordinal);
            using (var qr = qtyCmd.ExecuteReader())
            {
                while (qr.Read())
                {
                    var key = SqliteDateKey(qr, 0);
                    if (key.Length == 0) continue;
                    qty[key] = Convert.ToDouble(qr[1]);
                }
            }

            var spanDays = Math.Max(1, (to.Date - from.Date).Days);
            var fillEmpty = spanDays <= 45;
            if (fillEmpty)
            {
                for (var d = from.Date; d < to.Date; d = d.AddDays(1))
                {
                    var key = d.ToString("yyyy-MM-dd");
                    days.TryGetValue(key, out var stats);
                    qty.TryGetValue(key, out var q);
                    list.Add((d, stats.Rev, q, stats.Bills));
                }
            }
            else
            {
                foreach (var kv in days)
                {
                    if (!DateTime.TryParse(kv.Key, out var d)) continue;
                    qty.TryGetValue(kv.Key, out var q);
                    list.Add((d, kv.Value.Rev, q, kv.Value.Bills));
                }
                list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            }
            return list;
        }

        public List<MonthlyBucket> GetMonthlyBuckets(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            var map = new Dictionary<string, MonthlyBucket>(StringComparer.Ordinal);
            using var conn = DatabaseHelper.GetConnection();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT strftime('%Y-%m', b.DateTime) AS M,
                           COALESCE(SUM(b.SubTotal - COALESCE(b.DiscountAmount, 0) + COALESCE(b.TaxAmount, 0)), 0) AS Rev,
                           COUNT(*) AS Bills
                    FROM Bills b
                    WHERE {SaleWhere("b", paymentMethod, accountId)}
                    GROUP BY M
                    ORDER BY M;";
                AddRangeParams(cmd, from, to, paymentMethod, accountId);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var key = r.GetString(0);
                    var bucket = EnsureMonth(map, key);
                    bucket.Revenue = Convert.ToDouble(r["Rev"]);
                    bucket.Bills = Convert.ToInt32(r["Bills"]);
                }
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT strftime('%Y-%m', b.DateTime) AS M, COALESCE(SUM(bi.Quantity), 0)
                    FROM Bill_items bi
                    INNER JOIN Bills b ON b.Bill_id = bi.Bill_id
                    WHERE {SaleWhere("b", paymentMethod, accountId)}
                    GROUP BY M;";
                AddRangeParams(cmd, from, to, paymentMethod, accountId);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var bucket = EnsureMonth(map, r.GetString(0));
                    bucket.Quantity = Convert.ToDouble(r[1]);
                }
            }

            var list = new List<MonthlyBucket>(map.Values);
            list.Sort((a, b) => string.CompareOrdinal(a.MonthKey, b.MonthKey));
            return list;
        }

        /// <summary>Item summary grouped by item only — never by runtime price.</summary>
        public List<ItemSalesRow> GetItemSales(DateTime from, DateTime to, string? itemSearch = null, string? paymentMethod = null, int? accountId = null)
        {
            var rows = new List<ItemSalesRow>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            var itemFilter = string.IsNullOrWhiteSpace(itemSearch)
                ? ""
                : " AND (bi.ItemName LIKE @item OR IFNULL(bi.NameUrdu,'') LIKE @item OR IFNULL(i.Item_Name,'') LIKE @item)";
            cmd.CommandText = $@"
                SELECT
                    CASE WHEN COALESCE(bi.ItemInternalId, 0) > 0
                         THEN 'id:' || CAST(bi.ItemInternalId AS TEXT)
                         ELSE 'n:' || LOWER(TRIM(bi.ItemName))
                    END AS ItemKey,
                    MAX(bi.ItemName) AS ItemName,
                    MAX(COALESCE(bi.NameUrdu, i.NameUrdu)) AS NameUrdu,
                    SUM(bi.Quantity) AS Qty,
                    SUM(bi.Quantity * bi.Price) AS Revenue,
                    COUNT(*) AS Lines,
                    COUNT(DISTINCT bi.Bill_id) AS Bills
                FROM Bill_items bi
                INNER JOIN Bills b ON b.Bill_id = bi.Bill_id
                LEFT JOIN Items i ON i.Item_id = bi.ItemInternalId
                WHERE {SaleWhere("b", paymentMethod, accountId)}{itemFilter}
                GROUP BY ItemKey
                ORDER BY Revenue DESC;";
            AddRangeParams(cmd, from, to, paymentMethod, accountId);
            if (!string.IsNullOrWhiteSpace(itemSearch))
                cmd.Parameters.AddWithValue("@item", $"%{itemSearch.Trim()}%");

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                rows.Add(new ItemSalesRow
                {
                    ItemKey = r.GetString(0),
                    ItemName = r.GetString(1),
                    NameUrdu = r.IsDBNull(2) ? null : r.GetString(2),
                    QuantitySold = Convert.ToDouble(r["Qty"]),
                    Revenue = Convert.ToDouble(r["Revenue"]),
                    LineCount = Convert.ToInt32(r["Lines"]),
                    BillCount = Convert.ToInt32(r["Bills"])
                });
            }
            return rows;
        }

        public List<ItemLineDetail> GetItemLineDetails(DateTime from, DateTime to, string itemKey, string? paymentMethod = null, int? accountId = null)
        {
            var rows = new List<ItemLineDetail>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
                SELECT b.Bill_id, b.DateTime, bi.Quantity, bi.Price, (bi.Quantity * bi.Price) AS LineTotal
                FROM Bill_items bi
                INNER JOIN Bills b ON b.Bill_id = bi.Bill_id
                WHERE {SaleWhere("b", paymentMethod, accountId)}
                  AND (
                        (@key LIKE 'id:%' AND 'id:' || CAST(COALESCE(bi.ItemInternalId, 0) AS TEXT) = @key)
                     OR (@key LIKE 'n:%' AND 'n:' || LOWER(TRIM(bi.ItemName)) = @key)
                  )
                ORDER BY b.DateTime, bi.BillItemId;";
            AddRangeParams(cmd, from, to, paymentMethod, accountId);
            cmd.Parameters.AddWithValue("@key", itemKey ?? "");
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                rows.Add(new ItemLineDetail
                {
                    BillId = r.GetString(0),
                    BillDateTime = DateTime.Parse(r.GetString(1)),
                    Quantity = Convert.ToDouble(r["Quantity"]),
                    Price = Convert.ToDouble(r["Price"]),
                    LineTotal = Convert.ToDouble(r["LineTotal"])
                });
            }
            return rows;
        }

        public List<PaymentMethodRow> GetPaymentBreakdown(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            var map = new Dictionary<string, PaymentMethodRow>(StringComparer.OrdinalIgnoreCase);
            void Add(string method, int count, double amount)
            {
                var key = string.IsNullOrWhiteSpace(method) ? "Cash" : method.Trim();
                if (key.Equals("Cash", StringComparison.OrdinalIgnoreCase)) key = "Cash";
                else key = "Online";
                if (!map.TryGetValue(key, out var row))
                {
                    row = new PaymentMethodRow { Method = key };
                    map[key] = row;
                }
                row.TransactionCount += count;
                row.Amount += amount;
            }

            using var conn = DatabaseHelper.GetConnection();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT COALESCE(NULLIF(TRIM(b.PaymentMethod), ''), 'Cash') AS Method,
                           COUNT(*) AS N,
                           COALESCE(SUM(CASE WHEN b.Received > b.TotalAmount THEN b.TotalAmount ELSE b.Received END), 0) AS Amt
                    FROM Bills b
                    WHERE {SaleWhere("b", paymentMethod, accountId)}
                    GROUP BY Method;";
                AddRangeParams(cmd, from, to, paymentMethod, accountId);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    Add(r.GetString(0), Convert.ToInt32(r["N"]), Convert.ToDouble(r["Amt"]));
            }

            if (!accountId.HasValue)
            {
                using var cmd = conn.CreateCommand();
                var payFilter = "";
                if (!string.IsNullOrWhiteSpace(paymentMethod))
                {
                    payFilter = paymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase)
                        ? " AND LOWER(TRIM(COALESCE(PaymentMethod, 'Cash'))) = 'cash'"
                        : " AND LOWER(TRIM(COALESCE(PaymentMethod, 'Cash'))) != 'cash'";
                }
                cmd.CommandText = $@"
                    SELECT COALESCE(NULLIF(TRIM(PaymentMethod), ''), 'Cash') AS Method,
                           COUNT(*) AS N,
                           COALESCE(SUM(Received), 0) AS Amt
                    FROM Bill_Payments
                    WHERE DateTime >= @from AND DateTime < @to{payFilter}
                    GROUP BY Method;";
                cmd.Parameters.AddWithValue("@from", from.ToDbString());
                cmd.Parameters.AddWithValue("@to", to.ToDbString());
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    Add(r.GetString(0), Convert.ToInt32(r["N"]), Convert.ToDouble(r["Amt"]));
            }

            var total = 0d;
            foreach (var row in map.Values) total += row.Amount;
            foreach (var row in map.Values)
                row.Percent = total > 0 ? row.Amount / total * 100 : 0;

            var list = new List<PaymentMethodRow>(map.Values);
            list.Sort((a, b) => b.Amount.CompareTo(a.Amount));
            return list;
        }

        public List<ReceiptLedgerRow> GetReceiptLedger(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            var rows = new List<ReceiptLedgerRow>();
            foreach (var bill in GetSaleBills(from, to, paymentMethod, accountId))
            {
                rows.Add(new ReceiptLedgerRow
                {
                    Kind = "Bill",
                    BillId = bill.BillId,
                    DateTime = bill.BillDateTime,
                    CustomerName = bill.CustomerDisplayName ?? "",
                    Method = bill.PaymentDisplayText,
                    Received = bill.AppliedReceived
                });
            }

            if (!accountId.HasValue)
            {
                foreach (var pay in _creditRepo.GetByDateRange(from, to))
                {
                    var isCash = !CreditService.IsOnlineMethod(pay.PaymentMethod);
                    if (string.Equals(paymentMethod, "Cash", StringComparison.OrdinalIgnoreCase) && !isCash)
                        continue;
                    if (!string.IsNullOrWhiteSpace(paymentMethod)
                        && !string.Equals(paymentMethod, "Cash", StringComparison.OrdinalIgnoreCase)
                        && isCash)
                        continue;

                    var method = isCash
                        ? "Cash"
                        : string.IsNullOrWhiteSpace(pay.PaymentMethod) || pay.PaymentMethod.Equals("Online", StringComparison.OrdinalIgnoreCase)
                            ? "Online"
                            : $"Online ({pay.PaymentMethod.Trim()})";
                    rows.Add(new ReceiptLedgerRow
                    {
                        Kind = "Payment",
                        PaymentId = pay.PaymentId,
                        DateTime = pay.PaidAt,
                        CustomerName = pay.CustomerName ?? "",
                        Method = method,
                        Received = Math.Round(pay.Received, 2)
                    });
                }
            }

            rows.Sort((a, b) => b.DateTime.CompareTo(a.DateTime));
            return rows;
        }

        public List<AccountReceiptRow> GetAccountReceipts(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            var rows = new List<AccountReceiptRow>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
                SELECT b.AccountId,
                       COALESCE(NULLIF(TRIM(a.AccountTitle), ''), NULLIF(TRIM(b.OnlinePaymentMethod), ''), 'Online') AS Title,
                       a.AccountType,
                       COUNT(*) AS N,
                       COALESCE(SUM(CASE WHEN b.Received > b.TotalAmount THEN b.TotalAmount ELSE b.Received END), 0) AS Amt
                FROM Bills b
                LEFT JOIN Accounts a ON a.Id = b.AccountId
                WHERE {SaleWhere("b", paymentMethod, accountId)}
                  AND LOWER(TRIM(COALESCE(b.PaymentMethod, 'Cash'))) != 'cash'
                GROUP BY b.AccountId, Title, a.AccountType
                ORDER BY Amt DESC;";
            AddRangeParams(cmd, from, to, paymentMethod, accountId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                rows.Add(new AccountReceiptRow
                {
                    AccountId = r.IsDBNull(0) ? null : r.GetInt32(0),
                    AccountName = r.IsDBNull(1) ? "Online" : r.GetString(1),
                    AccountType = r.IsDBNull(2) ? null : r.GetString(2),
                    TransactionCount = Convert.ToInt32(r["N"]),
                    AmountReceived = Convert.ToDouble(r["Amt"])
                });
            }
            return rows;
        }

        public List<CustomerSalesRow> GetCustomerSales(DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            var rows = new List<CustomerSalesRow>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
                SELECT COALESCE(b.c_id, '') AS Cid,
                       COALESCE(NULLIF(TRIM(c.c_name), ''), 'Walk-in') AS Name,
                       COUNT(*) AS Bills,
                       COALESCE(SUM(b.SubTotal - COALESCE(b.DiscountAmount, 0) + COALESCE(b.TaxAmount, 0)), 0) AS Purchases,
                       COALESCE(SUM(CASE WHEN b.Received > b.TotalAmount THEN b.TotalAmount ELSE b.Received END), 0) AS Paid,
                       MAX(b.DateTime) AS LastDt
                FROM Bills b
                LEFT JOIN Customers c ON c.c_id = b.c_id
                WHERE {SaleWhere("b", paymentMethod, accountId)}
                GROUP BY Cid, Name
                ORDER BY Purchases DESC;";
            AddRangeParams(cmd, from, to, paymentMethod, accountId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                DateTime? last = null;
                if (!r.IsDBNull(r.GetOrdinal("LastDt")) && DateTime.TryParse(r.GetString(r.GetOrdinal("LastDt")), out var parsed))
                    last = parsed;
                rows.Add(new CustomerSalesRow
                {
                    CustomerId = r.GetString(0),
                    CustomerName = r.GetString(1),
                    BillCount = Convert.ToInt32(r["Bills"]),
                    TotalPurchases = Convert.ToDouble(r["Purchases"]),
                    Payments = Convert.ToDouble(r["Paid"]),
                    LastTransaction = last
                });
            }

            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.CustomerId)) continue;
                using var cred = conn.CreateCommand();
                cred.CommandText = @"
                    SELECT COALESCE(b.Credit, 0)
                    FROM Customers c
                    LEFT JOIN Bills b ON b.Bill_id = c.Last_Bill_id
                    WHERE c.c_id = @id;";
                cred.Parameters.AddWithValue("@id", row.CustomerId);
                row.Outstanding = Convert.ToDouble(cred.ExecuteScalar() ?? 0);
            }
            return rows;
        }

        public double GetOutstandingCreditTotal() =>
            Math.Round(_customerRepo.GetTotalPendingCredit(), 2);

        public List<Bill> GetSalesOnlyByDateRange(DateTime from, DateTime to) => GetSaleBills(from, to);
        public double GetReturnsTotalByDateRange(DateTime from, DateTime to) => 0;
        public int GetReturnsCountByDateRange(DateTime from, DateTime to) => 0;
        public Dictionary<string, double> GetOnlinePaymentBreakdown(DateTime from, DateTime to)
        {
            var dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in GetAccountReceipts(from, to))
                dict[row.AccountName] = row.AmountReceived;
            return dict;
        }

        public List<(DateTime Date, double TotalSales, double TotalReturns, int BillCount)> GetDailySalesSeries(DateTime from, DateTime to)
        {
            var list = new List<(DateTime, double, double, int)>();
            foreach (var d in GetDailySeries(from, to))
                list.Add((d.Date, d.Revenue, 0, d.Bills));
            return list;
        }

        public List<(string Name, double Revenue, int Qty)> GetTopProductsSeries(DateTime from, DateTime to, int topN = 5)
        {
            var list = new List<(string, double, int)>();
            foreach (var row in GetItemSales(from, to))
            {
                if (list.Count >= topN) break;
                list.Add((row.ItemName, row.Revenue, (int)Math.Round(row.QuantitySold)));
            }
            return list;
        }

        public Dictionary<string, double> GetPaymentMethodBreakdownForRange(DateTime from, DateTime to)
        {
            var dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in GetPaymentBreakdown(from, to))
                dict[row.Method] = row.Amount;
            return dict;
        }

        public List<(string CashierName, int BillCount, double Revenue)> GetCashierPerformance(DateTime from, DateTime to)
            => new();

        public List<ReportItem> GetProductWiseReport(DateTime from, DateTime to)
        {
            var list = new List<ReportItem>();
            foreach (var row in GetItemSales(from, to))
            {
                list.Add(new ReportItem
                {
                    ItemId = row.ItemKey,
                    ItemDescription = row.DisplayName,
                    QuantitySold = row.QuantitySold,
                    TotalRevenue = row.Revenue
                });
            }
            return list;
        }

        public string GetDiagnostics() => DatabaseHelper.GetDatabaseDiagnostics();

        private static string SaleWhere(string b, string? paymentMethod = null, int? accountId = null)
        {
            var sql = $"datetime({b}.DateTime) >= datetime(@from) AND datetime({b}.DateTime) < datetime(@to) AND COALESCE({b}.IsOpeningBalance, 0) = 0";
            if (!string.IsNullOrWhiteSpace(paymentMethod))
            {
                sql += paymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase)
                    ? $" AND LOWER(TRIM(COALESCE({b}.PaymentMethod, 'Cash'))) = 'cash'"
                    : $" AND LOWER(TRIM(COALESCE({b}.PaymentMethod, 'Cash'))) != 'cash'";
            }
            if (accountId.HasValue)
                sql += $" AND {b}.AccountId = @acct";
            return sql;
        }

        private static void AddRangeParams(SqliteCommand cmd, DateTime from, DateTime to, string? paymentMethod = null, int? accountId = null)
        {
            cmd.Parameters.AddWithValue("@from", from.ToDbString());
            cmd.Parameters.AddWithValue("@to", to.ToDbString());
            if (accountId.HasValue)
                cmd.Parameters.AddWithValue("@acct", accountId.Value);
        }

        private void ApplyReceivedKpis(ReportKpis kpis, DateTime from, DateTime to, string? paymentMethod, int? accountId)
        {
            var isCashOnly = string.Equals(paymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);
            var isOnlineOnly = !string.IsNullOrWhiteSpace(paymentMethod) && !isCashOnly;

            if (accountId.HasValue)
            {
                kpis.CashReceived = 0;
                kpis.OnlineReceived = Math.Round(SumAppliedReceived(from, to, "Online", accountId), 2);
                kpis.RecoveredCredit = 0;
                return;
            }

            var cash = isOnlineOnly ? 0 : SumAppliedReceived(from, to, "Cash", null)
                + _creditRepo.GetReceivedBetween(from, to, onlineOnly: false);
            var online = isCashOnly ? 0 : SumAppliedReceived(from, to, "Online", null)
                + _creditRepo.GetReceivedBetween(from, to, onlineOnly: true);
            kpis.CashReceived = Math.Round(cash, 2);
            kpis.OnlineReceived = Math.Round(online, 2);
            bool? recoveredFilter = isCashOnly ? false : isOnlineOnly ? true : null;
            kpis.RecoveredCredit = Math.Round(_creditRepo.GetReceivedBetween(from, to, recoveredFilter), 2);
        }

        /// <summary>
        /// Same cap as <see cref="Bill.AppliedReceived"/>: min(Received, کل بنام).
        /// کل بنام is TotalAmount when stored, otherwise سابقہ + تازہ.
        /// </summary>
        private static double SumAppliedReceived(DateTime from, DateTime to, string? paymentMethod, int? accountId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
                SELECT COALESCE(SUM(
                    CASE
                        WHEN COALESCE(b.Received, 0) <= 0 THEN 0
                        WHEN COALESCE(b.TotalAmount, 0) > 0.01 THEN
                            CASE WHEN b.Received > b.TotalAmount THEN b.TotalAmount ELSE b.Received END
                        ELSE
                            CASE
                                WHEN b.Received > (COALESCE(b.SubTotal, 0) - COALESCE(b.DiscountAmount, 0)
                                    + COALESCE(b.TaxAmount, 0) + COALESCE(b.PreviousBalance, 0))
                                THEN (COALESCE(b.SubTotal, 0) - COALESCE(b.DiscountAmount, 0)
                                    + COALESCE(b.TaxAmount, 0) + COALESCE(b.PreviousBalance, 0))
                                ELSE b.Received
                            END
                    END
                ), 0)
                FROM Bills b
                WHERE {SaleWhere("b", paymentMethod, accountId)};";
            AddRangeParams(cmd, from, to, paymentMethod, accountId);
            return Convert.ToDouble(cmd.ExecuteScalar());
        }

        private static Bill MapSaleBill(SqliteDataReader r)
        {
            var bill = new Bill
            {
                BillId = r.GetString(0),
                CustomerId = r.IsDBNull(1) ? null : r.GetString(1),
                BillDateTime = DateTime.Parse(r.GetString(2)),
                TotalAmount = Convert.ToDouble(r["TotalAmount"]),
                PreviousBalance = Convert.ToDouble(r["PreviousBalance"]),
                SubTotal = Convert.ToDouble(r["SubTotal"]),
                Received = Convert.ToDouble(r["Received"]),
                Credit = Convert.ToDouble(r["Credit"]),
                DiscountAmount = Convert.ToDouble(r["DiscountAmount"]),
                TaxAmount = Convert.ToDouble(r["TaxAmount"]),
                PaymentMethod = r.IsDBNull(r.GetOrdinal("PaymentMethod")) ? "Cash" : r.GetString(r.GetOrdinal("PaymentMethod")),
                OnlinePaymentMethod = r.IsDBNull(r.GetOrdinal("OnlinePaymentMethod")) ? null : r.GetString(r.GetOrdinal("OnlinePaymentMethod")),
                AccountId = r.IsDBNull(r.GetOrdinal("AccountId")) ? null : r.GetInt32(r.GetOrdinal("AccountId")),
                IsOpeningBalance = Convert.ToInt32(r["IsOpeningBalance"]) == 1,
                ChangeGiven = Convert.ToDouble(r["ChangeGiven"]),
                CashTendered = Convert.ToDouble(r["CashTendered"])
            };
            if (!r.IsDBNull(r.GetOrdinal("c_name")))
            {
                bill.Customer = new Customer
                {
                    CustomerId = bill.CustomerId ?? "",
                    Name = r.GetString(r.GetOrdinal("c_name")),
                    Phone1 = r.IsDBNull(r.GetOrdinal("phone_1")) ? null : r.GetString(r.GetOrdinal("phone_1")),
                    Phone2 = r.IsDBNull(r.GetOrdinal("phone_2")) ? null : r.GetString(r.GetOrdinal("phone_2"))
                };
            }
            if (!r.IsDBNull(r.GetOrdinal("AccountTitle")))
            {
                bill.Account = new Account
                {
                    Id = bill.AccountId ?? 0,
                    AccountTitle = r.GetString(r.GetOrdinal("AccountTitle")),
                    AccountType = r.IsDBNull(r.GetOrdinal("AccountType")) ? "" : r.GetString(r.GetOrdinal("AccountType")),
                    BankName = r.IsDBNull(r.GetOrdinal("BankName")) ? null : r.GetString(r.GetOrdinal("BankName"))
                };
            }
            return bill;
        }

        private static string SqliteDateKey(SqliteDataReader r, int ordinal)
        {
            if (r.IsDBNull(ordinal)) return "";
            var value = r.GetValue(ordinal);
            if (value is DateTime dt) return dt.ToString("yyyy-MM-dd");
            var text = Convert.ToString(value)?.Trim() ?? "";
            return text.Length >= 10 ? text[..10] : text;
        }

        private static MonthlyBucket EnsureMonth(Dictionary<string, MonthlyBucket> map, string key)
        {
            if (!map.TryGetValue(key, out var bucket))
            {
                var label = key;
                if (DateTime.TryParse(key + "-01", out var dt))
                    label = dt.ToString("MMMM yyyy");
                bucket = new MonthlyBucket { MonthKey = key, MonthLabel = label };
                map[key] = bucket;
            }
            return bucket;
        }
    }
}
