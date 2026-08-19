using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    public class BillReturnRepository
    {
        public int InsertReturnHeader(string billId, double refundAmount, SqliteConnection conn, SqliteTransaction txn)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = txn;
            cmd.CommandText = @"
                INSERT INTO BillReturns (BillId, RefundAmount, ReturnedAt)
                VALUES (@billId, @amount, @at);
                SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("@billId", billId);
            cmd.Parameters.AddWithValue("@amount", refundAmount);
            cmd.Parameters.AddWithValue("@at", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public void InsertReturnItem(int returnId, int billItemId, double quantity, double unitPrice, SqliteConnection conn, SqliteTransaction txn)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = txn;
            cmd.CommandText = @"
                INSERT INTO BillReturnItems (ReturnId, BillItemId, Quantity, UnitPrice)
                VALUES (@retId, @biId, @qty, @price);";
            cmd.Parameters.AddWithValue("@retId", returnId);
            cmd.Parameters.AddWithValue("@biId", billItemId);
            cmd.Parameters.AddWithValue("@qty", quantity);
            cmd.Parameters.AddWithValue("@price", unitPrice);
            cmd.ExecuteNonQuery();
        }

        public double GetTotalReturnedQuantity(string billId, int billItemId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT COALESCE(SUM(bri.Quantity), 0)
                FROM BillReturnItems bri
                JOIN BillReturns br ON bri.ReturnId = br.ReturnId
                WHERE br.BillId = @billId AND bri.BillItemId = @biId;";
            cmd.Parameters.AddWithValue("@billId", billId);
            cmd.Parameters.AddWithValue("@biId", billItemId);
            return Convert.ToDouble(cmd.ExecuteScalar());
        }

        public List<BillReturn> GetByOriginalBillId(string billId)
        {
            var returns = new List<BillReturn>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT br.ReturnId, br.BillId, br.RefundAmount, br.ReturnedAt,
                       bri.Quantity, bri.UnitPrice, bi.ItemName
                FROM BillReturns br
                JOIN BillReturnItems bri ON br.ReturnId = bri.ReturnId
                JOIN Bill_items bi ON bri.BillItemId = bi.BillItemId
                WHERE br.BillId = @billId
                ORDER BY br.ReturnedAt DESC;";
            cmd.Parameters.AddWithValue("@billId", billId);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                returns.Add(new BillReturn
                {
                    Id = reader.GetInt32(0),
                    BillId = reader.GetString(1),
                    RefundAmount = reader.IsDBNull(2) ? 0 : reader.GetDouble(2),
                    ReturnDate = reader.IsDBNull(3)
                        ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                        : reader.GetString(3),
                    ReturnQuantity = reader.IsDBNull(4) ? 0 : Convert.ToInt32(Math.Round(reader.GetDouble(4))),
                    UnitPrice = reader.IsDBNull(5) ? 0 : reader.GetDouble(5),
                    ProductDescription = reader.IsDBNull(6) ? string.Empty : reader.GetString(6)
                });
            }
            return returns;
        }
    }
}
