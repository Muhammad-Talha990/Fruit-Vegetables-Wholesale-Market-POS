using System;
using Microsoft.Data.Sqlite;

namespace PMC_Wholesale_POS.Helpers
{
    /// <summary>
    /// Generates prefixed business IDs: C0001, B0001, P0001.
    /// </summary>
    public static class IdGenerator
    {
        public static string NextCustomerId(SqliteConnection conn, SqliteTransaction? txn = null)
            => NextPrefixedId(conn, "Customers", "c_id", "C", txn);

        public static string NextBillId(SqliteConnection conn, SqliteTransaction? txn = null)
            => NextPrefixedId(conn, "Bills", "Bill_id", "B", txn);

        public static string NextPaymentId(SqliteConnection conn, SqliteTransaction? txn = null)
            => NextPrefixedId(conn, "Bill_Payments", "p_id", "P", txn);

        private static string NextPrefixedId(
            SqliteConnection conn,
            string table,
            string column,
            string prefix,
            SqliteTransaction? txn)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = txn;
            cmd.CommandText = $@"
                SELECT {column}
                FROM {table}
                WHERE {column} GLOB '{prefix}[0-9]*'
                ORDER BY CAST(SUBSTR({column}, 2) AS INTEGER) DESC
                LIMIT 1;";

            var last = cmd.ExecuteScalar()?.ToString();
            var nextNum = 1;
            if (!string.IsNullOrEmpty(last) && last.Length > 1 &&
                int.TryParse(last[1..], out var parsed))
            {
                nextNum = parsed + 1;
            }

            return $"{prefix}{nextNum:D4}";
        }
    }
}
