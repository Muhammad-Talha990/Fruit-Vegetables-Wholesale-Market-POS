using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    public class BillRepository
    {
        private readonly CustomerRepository _customerRepo = new();

        public Bill SaveBillWithTransaction(Bill bill, List<BillDescription> items)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var txn = conn.BeginTransaction();
            try
            {
                var result = SaveBillInternal(bill, items, conn, txn);
                txn.Commit();
                return result;
            }
            catch (Exception ex)
            {
                txn.Rollback();
                AppLogger.Error("Bill transaction failed — rolled back", ex);
                throw;
            }
        }

        public Bill SaveBillInternal(Bill bill, List<BillDescription> items, SqliteConnection conn, SqliteTransaction txn)
        {
            bill.BillId = IdGenerator.NextBillId(conn, txn);

            // Previous balance from customer's last record
            if (!string.IsNullOrEmpty(bill.CustomerId))
            {
                bill.PreviousBalance = _customerRepo.GetCurrentCredit(bill.CustomerId);
            }

            bill.SubTotal = 0;
            foreach (var item in items)
                bill.SubTotal += item.Price * item.Quantity;

            var tazaBanam = Math.Max(0, bill.SubTotal - bill.DiscountAmount + bill.TaxAmount);
            bill.TotalAmount = bill.PreviousBalance + tazaBanam;
            bill.Received = Math.Round(Math.Min(bill.Received, bill.TotalAmount), 2);
            bill.Credit = Math.Max(0, bill.TotalAmount - bill.Received);

            using (var billCmd = conn.CreateCommand())
            {
                billCmd.Transaction = txn;
                billCmd.CommandText = @"
                    INSERT INTO Bills (Bill_id, c_id, DateTime, TotalAmount, PreviousBalance, SubTotal, Received, Credit,
                        DiscountAmount, TaxAmount, PaymentMethod, OnlinePaymentMethod, ChangeGiven, CashTendered, AccountId, IsOpeningBalance)
                    VALUES (@id, @cid, @dt, @total, @prev, @sub, @recv, @credit, @disc, @tax, @method, @online, @change, @tendered, @acct, @isOpening);";
                billCmd.Parameters.AddWithValue("@id", bill.BillId);
                billCmd.Parameters.AddWithValue("@cid", (object?)bill.CustomerId ?? DBNull.Value);
                billCmd.Parameters.AddWithValue("@dt", bill.BillDateTime.ToString("yyyy-MM-dd HH:mm:ss"));
                billCmd.Parameters.AddWithValue("@total", bill.TotalAmount);
                billCmd.Parameters.AddWithValue("@prev", bill.PreviousBalance);
                billCmd.Parameters.AddWithValue("@sub", bill.SubTotal);
                billCmd.Parameters.AddWithValue("@recv", bill.Received);
                billCmd.Parameters.AddWithValue("@credit", bill.Credit);
                billCmd.Parameters.AddWithValue("@disc", bill.DiscountAmount);
                billCmd.Parameters.AddWithValue("@tax", bill.TaxAmount);
                billCmd.Parameters.AddWithValue("@method", string.IsNullOrWhiteSpace(bill.PaymentMethod) ? "Cash" : bill.PaymentMethod);
                billCmd.Parameters.AddWithValue("@online", (object?)bill.OnlinePaymentMethod ?? DBNull.Value);
                billCmd.Parameters.AddWithValue("@change", bill.ChangeGiven);
                billCmd.Parameters.AddWithValue("@tendered", bill.CashTendered > 0 ? bill.CashTendered : bill.Received);
                billCmd.Parameters.AddWithValue("@acct", bill.AccountId.HasValue ? bill.AccountId.Value : DBNull.Value);
                billCmd.Parameters.AddWithValue("@isOpening", bill.IsOpeningBalance ? 1 : 0);
                billCmd.ExecuteNonQuery();
            }

            foreach (var item in items)
            {
                item.BillId = bill.BillId;
                using var itemCmd = conn.CreateCommand();
                itemCmd.Transaction = txn;
                itemCmd.CommandText = @"
                    INSERT INTO Bill_items (Bill_id, ItemName, NameUrdu, ItemInternalId, Price, Quantity)
                    VALUES (@bid, @name, @urdu, @itemId, @price, @qty);
                    SELECT last_insert_rowid();";
                itemCmd.Parameters.AddWithValue("@bid", item.BillId);
                itemCmd.Parameters.AddWithValue("@name", item.ItemName);
                itemCmd.Parameters.AddWithValue("@urdu", (object?)item.NameUrdu ?? DBNull.Value);
                itemCmd.Parameters.AddWithValue("@itemId", item.ItemInternalId > 0 ? item.ItemInternalId : DBNull.Value);
                itemCmd.Parameters.AddWithValue("@price", item.Price);
                itemCmd.Parameters.AddWithValue("@qty", item.Quantity);
                item.BillItemId = Convert.ToInt32(itemCmd.ExecuteScalar());
            }

            bill.Items = new ObservableCollection<BillDescription>(items);

            if (!string.IsNullOrEmpty(bill.CustomerId))
                _customerRepo.UpdateLastBillId(bill.CustomerId, bill.BillId, bill.Credit, conn, txn);

            AppLogger.Info($"Bill saved: {bill.BillId} | Credit={bill.Credit:N2}");
            return bill;
        }

        /// <summary>
        /// Updates an existing same-day bill in place. PreviousBalance stays frozen;
        /// items, received, totals, and credit are recalculated. Later ledger rows
        /// for the same customer are cascaded so their سابقہ بنام stays consistent.
        /// </summary>
        public Bill UpdateBillWithTransaction(Bill bill, List<BillDescription> items)
        {
            if (string.IsNullOrWhiteSpace(bill.BillId))
                throw new InvalidOperationException("Cannot update a bill without an id.");
            if (items == null || items.Count == 0)
                throw new InvalidOperationException("Cannot update bill with no items.");
            if (bill.BillDateTime.Date != DateTime.Today)
                throw new InvalidOperationException("This bill can only be edited on the same day it was created.");

            using var conn = DatabaseHelper.GetConnection();
            using var txn = conn.BeginTransaction();
            try
            {
                var existing = GetById(bill.BillId);
                if (existing == null)
                    throw new InvalidOperationException($"Bill {bill.BillId} was not found.");
                if (existing.IsOpeningBalance)
                    throw new InvalidOperationException("Previous dues cannot be edited from billing.");
                if (existing.BillDateTime.Date != DateTime.Today)
                    throw new InvalidOperationException("This bill can only be edited on the same day it was created.");

                bill.BillDateTime = existing.BillDateTime;
                bill.PreviousBalance = existing.PreviousBalance;
                bill.IsOpeningBalance = existing.IsOpeningBalance;
                bill.CustomerId = existing.CustomerId ?? bill.CustomerId;

                bill.SubTotal = 0;
                foreach (var item in items)
                    bill.SubTotal += item.Price * item.Quantity;

                var tazaBanam = Math.Max(0, bill.SubTotal - bill.DiscountAmount + bill.TaxAmount);
                bill.TotalAmount = Math.Round(bill.PreviousBalance + tazaBanam, 2);

                var tendered = bill.CashTendered > 0.01 ? bill.CashTendered : bill.Received;
                tendered = Math.Round(Math.Max(0, tendered), 2);
                var applied = Math.Round(Math.Min(tendered, bill.TotalAmount), 2);
                bill.CashTendered = tendered;
                bill.Received = applied;
                bill.ChangeGiven = Math.Max(0, Math.Round(tendered - bill.TotalAmount, 2));
                bill.Credit = Math.Max(0, Math.Round(bill.TotalAmount - applied, 2));

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = txn;
                    upd.CommandText = @"
                        UPDATE Bills
                        SET TotalAmount = @total,
                            PreviousBalance = @prev,
                            SubTotal = @sub,
                            Received = @recv,
                            Credit = @credit,
                            DiscountAmount = @disc,
                            TaxAmount = @tax,
                            PaymentMethod = @method,
                            OnlinePaymentMethod = @online,
                            ChangeGiven = @change,
                            CashTendered = @tendered,
                            AccountId = @acct
                        WHERE Bill_id = @id;";
                    upd.Parameters.AddWithValue("@id", bill.BillId);
                    upd.Parameters.AddWithValue("@total", bill.TotalAmount);
                    upd.Parameters.AddWithValue("@prev", bill.PreviousBalance);
                    upd.Parameters.AddWithValue("@sub", bill.SubTotal);
                    upd.Parameters.AddWithValue("@recv", bill.Received);
                    upd.Parameters.AddWithValue("@credit", bill.Credit);
                    upd.Parameters.AddWithValue("@disc", bill.DiscountAmount);
                    upd.Parameters.AddWithValue("@tax", bill.TaxAmount);
                    upd.Parameters.AddWithValue("@method", string.IsNullOrWhiteSpace(bill.PaymentMethod) ? "Cash" : bill.PaymentMethod);
                    upd.Parameters.AddWithValue("@online", (object?)bill.OnlinePaymentMethod ?? DBNull.Value);
                    upd.Parameters.AddWithValue("@change", bill.ChangeGiven);
                    upd.Parameters.AddWithValue("@tendered", bill.CashTendered);
                    upd.Parameters.AddWithValue("@acct", bill.AccountId.HasValue ? bill.AccountId.Value : DBNull.Value);
                    upd.ExecuteNonQuery();
                }

                using (var del = conn.CreateCommand())
                {
                    del.Transaction = txn;
                    del.CommandText = "DELETE FROM Bill_items WHERE Bill_id = @id;";
                    del.Parameters.AddWithValue("@id", bill.BillId);
                    del.ExecuteNonQuery();
                }

                foreach (var item in items)
                {
                    item.BillId = bill.BillId;
                    using var itemCmd = conn.CreateCommand();
                    itemCmd.Transaction = txn;
                    itemCmd.CommandText = @"
                        INSERT INTO Bill_items (Bill_id, ItemName, NameUrdu, ItemInternalId, Price, Quantity)
                        VALUES (@bid, @name, @urdu, @itemId, @price, @qty);
                        SELECT last_insert_rowid();";
                    itemCmd.Parameters.AddWithValue("@bid", item.BillId);
                    itemCmd.Parameters.AddWithValue("@name", item.ItemName);
                    itemCmd.Parameters.AddWithValue("@urdu", (object?)item.NameUrdu ?? DBNull.Value);
                    itemCmd.Parameters.AddWithValue("@itemId", item.ItemInternalId > 0 ? item.ItemInternalId : DBNull.Value);
                    itemCmd.Parameters.AddWithValue("@price", item.Price);
                    itemCmd.Parameters.AddWithValue("@qty", item.Quantity);
                    item.BillItemId = Convert.ToInt32(itemCmd.ExecuteScalar());
                }

                bill.Items = new ObservableCollection<BillDescription>(items);

                if (!string.IsNullOrEmpty(bill.CustomerId))
                {
                    if (HasLaterCustomerBill(conn, txn, bill.CustomerId, bill.BillId, bill.BillDateTime))
                        throw new InvalidOperationException(
                            "Only this customer's latest bill can be edited. Later bills would need their credit rebuilt.");

                    var lastId = bill.BillId;
                    var lastCredit = RecalcLaterPayments(
                        conn, txn, bill.CustomerId, bill.BillId, bill.BillDateTime, bill.Credit, out lastId);
                    _customerRepo.UpdateLastBillId(bill.CustomerId, lastId, lastCredit, conn, txn);
                }

                txn.Commit();
                AppLogger.Info($"Bill updated: {bill.BillId} | Credit={bill.Credit:N2}");
                return bill;
            }
            catch (Exception ex)
            {
                txn.Rollback();
                AppLogger.Error("Bill update failed — rolled back", ex);
                throw;
            }
        }

        public bool HasLaterCustomerLedger(string customerId, string billId, DateTime billDate)
        {
            using var conn = DatabaseHelper.GetConnection();
            return HasLaterCustomerBill(conn, txn: null, customerId, billId, billDate);
        }

        private static bool HasLaterCustomerBill(
            SqliteConnection conn,
            SqliteTransaction? txn,
            string customerId,
            string billId,
            DateTime billDate)
        {
            if (string.IsNullOrWhiteSpace(customerId) || string.IsNullOrWhiteSpace(billId))
                return false;

            var dt = billDate.ToString("yyyy-MM-dd HH:mm:ss");
            using var cmd = conn.CreateCommand();
            cmd.Transaction = txn;
            cmd.CommandText = @"
                SELECT 1 FROM Bills
                WHERE c_id = @cid
                  AND Bill_id != @id
                  AND (DateTime > @dt OR (DateTime = @dt AND Bill_id > @id))
                LIMIT 1;";
            cmd.Parameters.AddWithValue("@cid", customerId);
            cmd.Parameters.AddWithValue("@id", billId);
            cmd.Parameters.AddWithValue("@dt", dt);
            return cmd.ExecuteScalar() != null;
        }

        /// <summary>
        /// After editing the latest bill, keep later credit payments in sync
        /// (PreviousBalance / remaining credit) without touching later bills.
        /// </summary>
        private static double RecalcLaterPayments(
            SqliteConnection conn,
            SqliteTransaction txn,
            string customerId,
            string billId,
            DateTime billDate,
            double runningCredit,
            out string lastId)
        {
            lastId = billId;
            var dt = billDate.ToString("yyyy-MM-dd HH:mm:ss");

            using var cmd = conn.CreateCommand();
            cmd.Transaction = txn;
            cmd.CommandText = @"
                SELECT p_id, Received
                FROM Bill_Payments
                WHERE c_id = @cid
                  AND (DateTime > @dt OR (DateTime = @dt AND p_id > @id))
                ORDER BY DateTime, p_id;";
            cmd.Parameters.AddWithValue("@cid", customerId);
            cmd.Parameters.AddWithValue("@id", billId);
            cmd.Parameters.AddWithValue("@dt", dt);

            var later = new List<(string Id, double Received)>();
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                    later.Add((reader.GetString(0), reader.GetDouble(1)));
            }

            foreach (var pay in later)
            {
                var credit = Math.Max(0, Math.Round(runningCredit - pay.Received, 2));
                using var upd = conn.CreateCommand();
                upd.Transaction = txn;
                upd.CommandText = @"
                    UPDATE Bill_Payments
                    SET PreviousBalance = @prev, Credit = @credit
                    WHERE p_id = @id;";
                upd.Parameters.AddWithValue("@prev", runningCredit);
                upd.Parameters.AddWithValue("@credit", credit);
                upd.Parameters.AddWithValue("@id", pay.Id);
                upd.ExecuteNonQuery();
                runningCredit = credit;
                lastId = pay.Id;
            }

            return runningCredit;
        }

        private const string BillSelectSql = @"
            SELECT b.*, c.c_name, c.phone_1, c.Status AS CustomerStatus, c.IsActive AS CustomerIsActive
            FROM Bills b
            LEFT JOIN Customers c ON b.c_id = c.c_id";

        public Bill? GetById(string billId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = BillSelectSql + " WHERE b.Bill_id = @id;";
            cmd.Parameters.AddWithValue("@id", billId);

            Bill? bill = null;
            using (var reader = cmd.ExecuteReader())
            {
                if (reader.Read())
                    bill = MapBill(reader);
            }

            if (bill != null)
                LoadLineItems(conn, bill);

            return bill;
        }

        public Bill? GetByInvoiceNumber(string invoiceNum) => GetById(invoiceNum);

        public List<Bill> GetAll()
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = BillSelectSql + " ORDER BY b.DateTime DESC;";
            var list = new List<Bill>();
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                    list.Add(MapBill(reader));
            }
            foreach (var b in list)
                LoadLineItems(conn, b);
            return list;
        }

        public List<Bill> GetByDateRange(DateTime from, DateTime to)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = BillSelectSql + @"
                WHERE b.DateTime >= @from AND b.DateTime < @to
                ORDER BY b.DateTime DESC;";
            cmd.Parameters.AddWithValue("@from", from.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@to", to.ToString("yyyy-MM-dd HH:mm:ss"));
            var list = new List<Bill>();
            using (var reader = cmd.ExecuteReader())
            {
            while (reader.Read())
                    list.Add(MapBill(reader));
            }
            foreach (var b in list)
                LoadLineItems(conn, b);
            return list;
        }

        public List<Bill> GetByCustomer(string customerId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = BillSelectSql + " WHERE b.c_id = @cid ORDER BY b.DateTime DESC;";
            cmd.Parameters.AddWithValue("@cid", customerId);
            var list = new List<Bill>();
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                    list.Add(MapBill(reader));
            }
            foreach (var b in list)
                LoadLineItems(conn, b);
            return list;
        }

        public Bill? GetLatestByCustomer(string customerId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = BillSelectSql + " WHERE b.c_id = @cid ORDER BY b.DateTime DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("@cid", customerId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;
            var bill = MapBill(reader);
            LoadLineItems(conn, bill);
            return bill;
        }

        public string GetNextBillIdPreview()
        {
            using var conn = DatabaseHelper.GetConnection();
            return IdGenerator.NextBillId(conn);
        }

        public void UpdatePrintStatus(string billId, bool isPrinted)
        {
            AppLogger.Info($"Print status for {billId}: {isPrinted}");
        }

        // Legacy UI/report stubs — to be rewired in UI phase
        public List<Bill> GetBillsByCustomerId(string customerId) => GetByCustomer(customerId);
        public List<Bill> GetSalesOnlyByDateRange(DateTime from, DateTime to) => GetByDateRange(from, to);
        public double GetReturnsTotalByDateRange(DateTime from, DateTime to) => 0;
        public int GetReturnsCountByDateRange(DateTime from, DateTime to) => 0;
        public double GetOutstandingCreditTotal() => 0;
        public Dictionary<string, double> GetOnlinePaymentBreakdown(DateTime from, DateTime to) => new();
        public List<(DateTime Date, double TotalSales, double TotalReturns, int BillCount)> GetDailySalesSeries(DateTime from, DateTime to) => new();
        public List<(string Name, double Revenue, int Qty)> GetTopProductsSeries(DateTime from, DateTime to, int topN = 5) => new();
        public Dictionary<string, double> GetPaymentMethodBreakdownForRange(DateTime from, DateTime to) => new();
        public List<(string CashierName, int BillCount, double Revenue)> GetCashierPerformance(DateTime from, DateTime to) => new();
        public void UpdatePrintStatus(string billId, bool isPrinted, DateTime? printedAt) => UpdatePrintStatus(billId, isPrinted);
        public List<Bill> GetToday() => GetByDateRange(DateTime.Today, DateTime.Today.AddDays(1));
        public double GetTodayTotal() => SumTodaySubTotal();
        public int GetTodayCount() => CountTodayBills();
        public double GetTodayTotalRemaining() => GetToday().Sum(b => b.Credit);
        public double GetTodayTotalPaid() => GetToday().Sum(b => b.Received);
        public double GetTodayRecoveredCredit() => 0;
        public double GetTodayReturnsTotal() => 0;
        public double GetTodayCashRefunded() => 0;
        public double GetTodayStoreCredit() => 0;
        public double GetTodayCashInDrawer() => GetReceivedByDateRange(DateTime.Today, DateTime.Today.AddDays(1), onlineOnly: false);
        public double GetTodayOnlinePayments() => GetReceivedByDateRange(DateTime.Today, DateTime.Today.AddDays(1), onlineOnly: true);
        public int GetNextBillId() => 0;
        public Bill? GetLatestBillByCustomerId(string customerId) => GetLatestByCustomer(customerId);
        public List<Bill> GetCreditBillsByCustomer(string customerId) => GetByCustomer(customerId).FindAll(b => b.Credit > 0);
        public List<Bill> GetLedgerByCustomer(string customerId) => GetByCustomer(customerId);
        public List<Bill> GetReturnsByParentId(string billId) => new();
        public (int BillCount, double TotalAmount) GetCustomerStats(string customerId) => (0, 0);
        public void LoadAuditLogs(Bill bill) { }
        public Bill? GetById(int legacyBillId) => GetById(legacyBillId.ToString());
        public void UpdatePrintStatus(int billId, bool isPrinted) => UpdatePrintStatus(billId.ToString(), isPrinted);

        /// <summary>Sum of bill Received for a date range, filtered by cash or online payment method.</summary>
        public double GetReceivedByDateRange(DateTime from, DateTime to, bool? onlineOnly)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            var methodFilter = onlineOnly switch
            {
                true => "LOWER(TRIM(COALESCE(b.PaymentMethod, 'Cash'))) != 'cash'",
                false => "LOWER(TRIM(COALESCE(b.PaymentMethod, 'Cash'))) = 'cash'",
                _ => "1=1"
            };
            cmd.CommandText = $@"
                SELECT COALESCE(SUM(CASE
                    WHEN b.Received > b.TotalAmount THEN b.TotalAmount
                    ELSE b.Received
                END), 0)
                FROM Bills b
                WHERE b.DateTime >= @from AND b.DateTime < @to
                  AND {methodFilter};";
            cmd.Parameters.AddWithValue("@from", from.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@to", to.ToString("yyyy-MM-dd HH:mm:ss"));
            return Convert.ToDouble(cmd.ExecuteScalar());
        }

        private static double SumTodaySubTotal()
        {
            var from = DateTime.Today;
            var to = from.AddDays(1);
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT COALESCE(SUM(SubTotal), 0)
                FROM Bills
                WHERE DateTime >= @from AND DateTime < @to;";
            cmd.Parameters.AddWithValue("@from", from.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@to", to.ToString("yyyy-MM-dd HH:mm:ss"));
            return Convert.ToDouble(cmd.ExecuteScalar());
        }

        /// <summary>
        /// Returns true if the customer already has a previous-dues entry.
        /// Handles both new rows with IsOpeningBalance = 1 and older legacy rows
        /// that were saved before that flag existed.
        /// </summary>
        public bool CustomerHasOpeningBalance(string customerId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT COUNT(*)
                FROM Bills b
                WHERE b.c_id = @cid
                  AND (
                        COALESCE(b.IsOpeningBalance, 0) = 1
                        OR (
                            b.Received <= 0.01
                            AND b.PreviousBalance <= 0.01
                            AND ABS(b.TotalAmount - b.Credit) <= 0.01
                            AND EXISTS (
                                SELECT 1
                                FROM Bill_items bi
                                LEFT JOIN Items i ON (
                                    (bi.ItemInternalId IS NOT NULL AND bi.ItemInternalId = i.Item_id)
                                    OR ((bi.ItemInternalId IS NULL OR bi.ItemInternalId = 0) AND i.Item_Name = bi.ItemName)
                                )
                                WHERE bi.Bill_id = b.Bill_id
                                GROUP BY bi.Bill_id
                                HAVING COUNT(*) = 1
                                   AND MAX(COALESCE(bi.Quantity, 0)) = 1
                                   AND SUM(CASE WHEN COALESCE(bi.ItemInternalId, 0) > 0 THEN 1 ELSE 0 END) = 0
                                   AND SUM(CASE WHEN i.Item_id IS NOT NULL THEN 1 ELSE 0 END) = 0
                            )
                        )
                  );";
            cmd.Parameters.AddWithValue("@cid", customerId);
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        private static int CountTodayBills()
        {
            var from = DateTime.Today;
            var to = from.AddDays(1);
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT COUNT(*)
                FROM Bills
                WHERE DateTime >= @from AND DateTime < @to;";
            cmd.Parameters.AddWithValue("@from", from.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@to", to.ToString("yyyy-MM-dd HH:mm:ss"));
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        private static void LoadLineItems(SqliteConnection conn, Bill bill)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                SELECT bi.BillItemId, bi.Bill_id, bi.ItemName, bi.Price, bi.Quantity,
                       COALESCE(bi.NameUrdu, i.NameUrdu) AS NameUrdu,
                       COALESCE(bi.ItemInternalId, i.Item_id) AS ItemInternalId
                FROM Bill_items bi
                LEFT JOIN Items i ON (
                    (bi.ItemInternalId IS NOT NULL AND bi.ItemInternalId = i.Item_id)
                    OR ((bi.ItemInternalId IS NULL OR bi.ItemInternalId = 0) AND i.Item_Name = bi.ItemName)
                )
                WHERE bi.Bill_id = @id
                ORDER BY bi.BillItemId;";
            cmd.Parameters.AddWithValue("@id", bill.BillId);
                using var reader = cmd.ExecuteReader();
            bill.Items.Clear();
                while (reader.Read())
                {
                var urduOrd = reader.GetOrdinal("NameUrdu");
                var itemIdOrd = reader.GetOrdinal("ItemInternalId");
                bill.Items.Add(new BillDescription
                {
                    BillItemId = reader.GetInt32(reader.GetOrdinal("BillItemId")),
                    BillId = reader.GetString(reader.GetOrdinal("Bill_id")),
                    ItemName = reader.GetString(reader.GetOrdinal("ItemName")),
                    NameUrdu = reader.IsDBNull(urduOrd) ? null : reader.GetString(urduOrd),
                    ItemInternalId = reader.IsDBNull(itemIdOrd) ? 0 : reader.GetInt32(itemIdOrd),
                    Price = reader.GetDouble(reader.GetOrdinal("Price")),
                    Quantity = reader.GetDouble(reader.GetOrdinal("Quantity"))
                });
            }
        }

        private static Bill MapBill(SqliteDataReader r)
        {
            var bill = new Bill
            {
                BillId = r.GetString(r.GetOrdinal("Bill_id")),
                CustomerId = r.IsDBNull(r.GetOrdinal("c_id")) ? null : r.GetString(r.GetOrdinal("c_id")),
                BillDateTime = DateTime.Parse(r.GetString(r.GetOrdinal("DateTime"))),
                TotalAmount = r.GetDouble(r.GetOrdinal("TotalAmount")),
                PreviousBalance = r.GetDouble(r.GetOrdinal("PreviousBalance")),
                SubTotal = r.GetDouble(r.GetOrdinal("SubTotal")),
                Received = r.GetDouble(r.GetOrdinal("Received")),
                Credit = r.GetDouble(r.GetOrdinal("Credit"))
            };

            if (HasColumn(r, "DiscountAmount") && !r.IsDBNull(r.GetOrdinal("DiscountAmount")))
                bill.DiscountAmount = r.GetDouble(r.GetOrdinal("DiscountAmount"));
            if (HasColumn(r, "TaxAmount") && !r.IsDBNull(r.GetOrdinal("TaxAmount")))
                bill.TaxAmount = r.GetDouble(r.GetOrdinal("TaxAmount"));
            if (HasColumn(r, "PaymentMethod") && !r.IsDBNull(r.GetOrdinal("PaymentMethod")))
                bill.PaymentMethod = r.GetString(r.GetOrdinal("PaymentMethod"));
            if (HasColumn(r, "OnlinePaymentMethod") && !r.IsDBNull(r.GetOrdinal("OnlinePaymentMethod")))
                bill.OnlinePaymentMethod = r.GetString(r.GetOrdinal("OnlinePaymentMethod"));
            if (HasColumn(r, "ChangeGiven") && !r.IsDBNull(r.GetOrdinal("ChangeGiven")))
                bill.ChangeGiven = r.GetDouble(r.GetOrdinal("ChangeGiven"));
            if (HasColumn(r, "CashTendered") && !r.IsDBNull(r.GetOrdinal("CashTendered")))
                bill.CashTendered = r.GetDouble(r.GetOrdinal("CashTendered"));
            if (HasColumn(r, "AccountId") && !r.IsDBNull(r.GetOrdinal("AccountId")))
                bill.AccountId = r.GetInt32(r.GetOrdinal("AccountId"));
            if (HasColumn(r, "IsOpeningBalance"))
                bill.IsOpeningBalance = r.GetInt32(r.GetOrdinal("IsOpeningBalance")) == 1;

            if (HasColumn(r, "c_name") && !r.IsDBNull(r.GetOrdinal("c_name")))
            {
                bill.Customer = new Customer
                {
                    CustomerId = bill.CustomerId ?? string.Empty,
                    Name = r.GetString(r.GetOrdinal("c_name")),
                    Phone1 = HasColumn(r, "phone_1") && !r.IsDBNull(r.GetOrdinal("phone_1"))
                        ? r.GetString(r.GetOrdinal("phone_1")) : null,
                    Status = HasColumn(r, "CustomerStatus") && !r.IsDBNull(r.GetOrdinal("CustomerStatus"))
                        ? r.GetString(r.GetOrdinal("CustomerStatus"))
                        : Customer.StatusFromCredit(bill.Credit),
                    IsActive = !HasColumn(r, "CustomerIsActive")
                        || r.IsDBNull(r.GetOrdinal("CustomerIsActive"))
                        || r.GetInt32(r.GetOrdinal("CustomerIsActive")) == 1
                };
            }

            bill.NormalizeCashReturn();
            return bill;
        }

        private static bool HasColumn(SqliteDataReader r, string name)
        {
            for (int i = 0; i < r.FieldCount; i++)
                if (r.GetName(i).Equals(name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }
}
