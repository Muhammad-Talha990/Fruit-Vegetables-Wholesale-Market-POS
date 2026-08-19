using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    public class CustomerRepository
    {
        public void Save(Customer customer)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var txn = conn.BeginTransaction();

            customer.CustomerId = IdGenerator.NextCustomerId(conn, txn);

            using var cmd = conn.CreateCommand();
            cmd.Transaction = txn;
            cmd.CommandText = @"
                INSERT INTO Customers (c_id, c_name, phone_1, phone_2, add_1, add_2, Last_Bill_id, Status, IsActive)
                VALUES (@id, @name, @p1, @p2, @a1, @a2, @last, 'Paid', 1);";
            cmd.Parameters.AddWithValue("@id", customer.CustomerId);
            cmd.Parameters.AddWithValue("@name", customer.Name);
            cmd.Parameters.AddWithValue("@p1", (object?)customer.Phone1 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@p2", (object?)customer.Phone2 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a1", (object?)customer.Address1 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a2", (object?)customer.Address2 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@last", (object?)customer.LastBillId ?? DBNull.Value);
            cmd.ExecuteNonQuery();
            txn.Commit();
        }

        public void Update(Customer customer)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE Customers
                SET c_name = @name, phone_1 = @p1, phone_2 = @p2,
                    add_1 = @a1, add_2 = @a2
                WHERE c_id = @id;";
            cmd.Parameters.AddWithValue("@name", customer.Name);
            cmd.Parameters.AddWithValue("@p1", (object?)customer.Phone1 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@p2", (object?)customer.Phone2 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a1", (object?)customer.Address1 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a2", (object?)customer.Address2 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@id", customer.CustomerId);
            cmd.ExecuteNonQuery();
        }

        public void UpdateLastBillId(string customerId, string lastBillId, double remainingCredit, SqliteConnection conn, SqliteTransaction? txn = null)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = txn;
            cmd.CommandText = "UPDATE Customers SET Last_Bill_id = @last, Status = @status WHERE c_id = @id;";
            cmd.Parameters.AddWithValue("@last", lastBillId);
            cmd.Parameters.AddWithValue("@status", Customer.StatusFromCredit(remainingCredit));
            cmd.Parameters.AddWithValue("@id", customerId);
            cmd.ExecuteNonQuery();
        }

        public bool SoftDelete(string customerId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Customers SET IsActive = 0 WHERE c_id = @id;";
            cmd.Parameters.AddWithValue("@id", customerId);
            return cmd.ExecuteNonQuery() > 0;
        }

        public bool Reactivate(string customerId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Customers SET IsActive = 1 WHERE c_id = @id;";
            cmd.Parameters.AddWithValue("@id", customerId);
            return cmd.ExecuteNonQuery() > 0;
        }

        private const string PendingCreditSql = @"
                   COALESCE(
                       CASE
                           WHEN c.Last_Bill_id GLOB 'B*' THEN (SELECT b.Credit FROM Bills b WHERE b.Bill_id = c.Last_Bill_id)
                           WHEN c.Last_Bill_id GLOB 'P*' THEN (SELECT p.Credit FROM Bill_Payments p WHERE p.p_id = c.Last_Bill_id)
                       END,
                       (SELECT b.Credit FROM Bills b WHERE b.c_id = c.c_id ORDER BY b.DateTime DESC LIMIT 1),
                       (SELECT p.Credit FROM Bill_Payments p WHERE p.c_id = c.c_id ORDER BY p.DateTime DESC LIMIT 1),
                       0
                   )";

        /// <summary>List/search: Paid customers skip the Last_Bill_id credit lookup.</summary>
        private const string CustomerSelectSql = @"
            SELECT c.*,
                   CASE WHEN c.Status = 'Paid' THEN 0 ELSE " + PendingCreditSql + @" END AS PendingCredit
            FROM Customers c";

        /// <summary>Single-customer reads always resolve live credit from Last_Bill_id.</summary>
        private const string CustomerSelectAccurateSql = @"
            SELECT c.*,
                   " + PendingCreditSql + @" AS PendingCredit
            FROM Customers c";

        public List<Customer> GetAll(bool includeInactive = false)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = includeInactive
                ? CustomerSelectSql + " ORDER BY c.c_name;"
                : CustomerSelectSql + " WHERE c.IsActive = 1 ORDER BY c.c_name;";
            return ReadList(cmd);
        }

        /// <summary>Outstanding dues for Credit customers only — Paid rows are skipped.</summary>
        public double GetTotalPendingCredit()
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COALESCE(SUM(" + PendingCreditSql + @"), 0)
                FROM Customers c
                WHERE c.IsActive = 1 AND c.Status = 'Credit';";
            var result = cmd.ExecuteScalar();
            return result is null or DBNull ? 0 : Convert.ToDouble(result);
        }

        public List<Customer> Search(string query)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = CustomerSelectSql + @"
                WHERE c.IsActive = 1
                  AND (c.c_name LIKE @q OR c.phone_1 LIKE @q OR c.phone_2 LIKE @q OR c.c_id LIKE @q)
                ORDER BY c.c_name
                LIMIT 50;";
            cmd.Parameters.AddWithValue("@q", $"%{query}%");
            return ReadList(cmd);
        }

        public Customer? GetById(string customerId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = CustomerSelectAccurateSql + " WHERE c.c_id = @id;";
            cmd.Parameters.AddWithValue("@id", customerId);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }

        public Customer? GetByPhone(string phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return null;
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = CustomerSelectAccurateSql + @"
                WHERE c.IsActive = 1 AND (c.phone_1 = @p OR c.phone_2 = @p)
                LIMIT 1;";
            cmd.Parameters.AddWithValue("@p", phone.Trim());
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }

        /// <summary>
        /// Current credit from Last_Bill_id (Bills or Bill_Payments), else latest bill/payment.
        /// </summary>
        public double GetCurrentCredit(string customerId)
        {
            if (string.IsNullOrWhiteSpace(customerId)) return 0;
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = CustomerSelectAccurateSql + " WHERE c.c_id = @id;";
            cmd.Parameters.AddWithValue("@id", customerId);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return 0;
            var ord = SafeOrdinal(reader, "PendingCredit");
            if (ord < 0 || reader.IsDBNull(ord)) return 0;
            return reader.GetDouble(ord);
        }

        private static List<Customer> ReadList(SqliteCommand cmd)
        {
            var list = new List<Customer>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add(Map(reader));
            return list;
        }

        private static Customer Map(SqliteDataReader r)
        {
            var creditOrd = SafeOrdinal(r, "PendingCredit");
            var createdOrd = SafeOrdinal(r, "CreatedAt");
            var statusOrd = SafeOrdinal(r, "Status");
            DateTime created = DateTime.Now;
            if (createdOrd >= 0 && !r.IsDBNull(createdOrd))
                DateTime.TryParse(r.GetString(createdOrd), out created);

            double pending = creditOrd >= 0 && !r.IsDBNull(creditOrd) ? r.GetDouble(creditOrd) : 0;
            string status = statusOrd >= 0 && !r.IsDBNull(statusOrd)
                ? r.GetString(statusOrd)
                : Customer.StatusFromCredit(pending);
            if (string.IsNullOrWhiteSpace(status))
                status = Customer.StatusFromCredit(pending);

            return new Customer
            {
                CustomerId = r.GetString(r.GetOrdinal("c_id")),
                Name = r.GetString(r.GetOrdinal("c_name")),
                Phone1 = r.IsDBNull(r.GetOrdinal("phone_1")) ? null : r.GetString(r.GetOrdinal("phone_1")),
                Phone2 = r.IsDBNull(r.GetOrdinal("phone_2")) ? null : r.GetString(r.GetOrdinal("phone_2")),
                Address1 = r.IsDBNull(r.GetOrdinal("add_1")) ? null : r.GetString(r.GetOrdinal("add_1")),
                Address2 = r.IsDBNull(r.GetOrdinal("add_2")) ? null : r.GetString(r.GetOrdinal("add_2")),
                LastBillId = r.IsDBNull(r.GetOrdinal("Last_Bill_id")) ? null : r.GetString(r.GetOrdinal("Last_Bill_id")),
                IsActive = r.GetInt32(r.GetOrdinal("IsActive")) == 1,
                CreatedAt = created,
                PendingCredit = pending,
                Status = status
            };
        }

        private static int SafeOrdinal(SqliteDataReader r, string name)
        {
            for (int i = 0; i < r.FieldCount; i++)
                if (string.Equals(r.GetName(i), name, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }
    }
}
