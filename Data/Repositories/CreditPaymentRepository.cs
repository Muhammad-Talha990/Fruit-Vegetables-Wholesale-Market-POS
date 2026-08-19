using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    public class CreditPaymentRepository
    {
        private readonly CustomerRepository _customerRepo = new();

        public CreditPayment RecordPayment(CreditPayment payment)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var txn = conn.BeginTransaction();

            payment.PaymentId = IdGenerator.NextPaymentId(conn, txn);
            payment.PreviousBalance = _customerRepo.GetCurrentCredit(payment.CustomerId);
            payment.Credit = Math.Max(0, payment.PreviousBalance - payment.Received);

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = txn;
                cmd.CommandText = @"
                    INSERT INTO Bill_Payments (p_id, c_id, PreviousBalance, Received, Credit, DateTime, PaymentMethod, Note)
                    VALUES (@pid, @cid, @prev, @recv, @credit, @dt, @method, @note);";
                cmd.Parameters.AddWithValue("@pid", payment.PaymentId);
                cmd.Parameters.AddWithValue("@cid", payment.CustomerId);
                cmd.Parameters.AddWithValue("@prev", payment.PreviousBalance);
                cmd.Parameters.AddWithValue("@recv", payment.Received);
                cmd.Parameters.AddWithValue("@credit", payment.Credit);
                cmd.Parameters.AddWithValue("@dt", payment.PaidAt.ToString("yyyy-MM-dd HH:mm:ss"));
                cmd.Parameters.AddWithValue("@method", string.IsNullOrWhiteSpace(payment.PaymentMethod) ? "Cash" : payment.PaymentMethod);
                cmd.Parameters.AddWithValue("@note", (object?)payment.Note ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            _customerRepo.UpdateLastBillId(payment.CustomerId, payment.PaymentId, payment.Credit, conn, txn);
            txn.Commit();
            return payment;
        }

        public List<CreditPayment> GetByCustomer(string customerId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT * FROM Bill_Payments
                WHERE c_id = @cid
                ORDER BY DateTime DESC;";
            cmd.Parameters.AddWithValue("@cid", customerId);

            var list = new List<CreditPayment>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add(MapPayment(reader));
            return list;
        }

        public List<CreditPayment> GetByDateRange(DateTime from, DateTime to)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT p.*, c.c_name, c.Status AS CustomerStatus
                FROM Bill_Payments p
                LEFT JOIN Customers c ON p.c_id = c.c_id
                WHERE p.DateTime >= @from AND p.DateTime < @to
                ORDER BY p.DateTime DESC;";
            cmd.Parameters.AddWithValue("@from", from.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@to", to.ToString("yyyy-MM-dd HH:mm:ss"));

            var list = new List<CreditPayment>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add(MapPayment(reader));
            return list;
        }

        private static CreditPayment MapPayment(SqliteDataReader reader)
        {
            var methodOrd = HasColumn(reader, "PaymentMethod") ? reader.GetOrdinal("PaymentMethod") : -1;
            var noteOrd = HasColumn(reader, "Note") ? reader.GetOrdinal("Note") : -1;
            var nameOrd = HasColumn(reader, "c_name") ? reader.GetOrdinal("c_name") : -1;
            var statusOrd = HasColumn(reader, "CustomerStatus") ? reader.GetOrdinal("CustomerStatus") : -1;
            var payment = new CreditPayment
            {
                PaymentId = reader.GetString(reader.GetOrdinal("p_id")),
                CustomerId = reader.GetString(reader.GetOrdinal("c_id")),
                PreviousBalance = reader.GetDouble(reader.GetOrdinal("PreviousBalance")),
                Received = reader.GetDouble(reader.GetOrdinal("Received")),
                Credit = reader.GetDouble(reader.GetOrdinal("Credit")),
                PaidAt = DateTime.Parse(reader.GetString(reader.GetOrdinal("DateTime"))),
                PaymentMethod = methodOrd >= 0 && !reader.IsDBNull(methodOrd) ? reader.GetString(methodOrd) : "Cash",
                Note = noteOrd >= 0 && !reader.IsDBNull(noteOrd) ? reader.GetString(noteOrd) : null
            };
            if (nameOrd >= 0 && !reader.IsDBNull(nameOrd))
                payment.CustomerName = reader.GetString(nameOrd);
            if (statusOrd >= 0 && !reader.IsDBNull(statusOrd))
                payment.CustomerStatus = reader.GetString(statusOrd);
            return payment;
        }

        public double GetReceivedBetween(DateTime from, DateTime to)
        {
            return GetReceivedBetween(from, to, onlineOnly: null);
        }

        /// <summary>Sum of Received in date range; cash-only or online-only when filtered.</summary>
        public double GetReceivedBetween(DateTime from, DateTime to, bool? onlineOnly)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            var methodFilter = onlineOnly switch
            {
                true => "LOWER(TRIM(COALESCE(PaymentMethod, 'Cash'))) != 'cash'",
                false => "LOWER(TRIM(COALESCE(PaymentMethod, 'Cash'))) = 'cash'",
                _ => "1=1"
            };
            cmd.CommandText = $@"
                SELECT COALESCE(SUM(Received), 0) FROM Bill_Payments
                WHERE DateTime >= @from AND DateTime < @to
                  AND {methodFilter};";
            cmd.Parameters.AddWithValue("@from", from.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@to", to.ToString("yyyy-MM-dd HH:mm:ss"));
            return Convert.ToDouble(cmd.ExecuteScalar());
        }

        private static bool HasColumn(SqliteDataReader reader, string name)
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (string.Equals(reader.GetName(i), name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
