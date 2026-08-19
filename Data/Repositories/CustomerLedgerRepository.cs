using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    /// <summary>Legacy UI stub — CustomerLedger table removed.</summary>
    public class CustomerLedgerRepository
    {
        public List<object> GetByCustomer(string customerId) => new();

        public LedgerIntegritySnapshot GetIntegritySnapshot(string customerId) => new();

        public void RebuildRunningBalances(string customerId) { }

        public List<CustomerLedgerEntry> GetLedgerTimeline(string customerId) => new();

        public void AppendSaleEntry(string customerId, string billId, double amount, string note,
            System.DateTime date, SqliteConnection conn, SqliteTransaction txn) { }

        public void AppendPaymentEntry(string customerId, string billId, int paymentId, double amount,
            string note, System.DateTime date, string type, SqliteConnection conn, SqliteTransaction txn) { }

        public void AppendReturnEntry(string customerId, string billId, int returnId, double amount,
            string note, System.DateTime date, SqliteConnection conn, SqliteTransaction txn) { }
    }

    /// <summary>Legacy UI stub for removed ledger screen.</summary>
    public class CustomerLedgerEntry
    {
        public int LedgerId { get; set; }
        public string CustomerId { get; set; } = string.Empty;
        public System.DateTime EntryDate { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public double Debit { get; set; }
        public double Credit { get; set; }
        public double RunningBalance { get; set; }
        public string? BillId { get; set; }
    }

    public class LedgerIntegritySnapshot
    {
        public double Drift { get; set; }
    }
}
