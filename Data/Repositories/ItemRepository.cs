using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    public class ItemRepository
    {
        public List<Item> GetAll()
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = ItemSelectSql + " ORDER BY i.Item_Name;";
            return ReadList(cmd);
        }

        public List<Item> GetActiveItems()
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = ItemSelectSql + " WHERE i.IsActive = 1 ORDER BY i.Item_Name;";
            return ReadList(cmd);
        }

        public Item? GetById(int itemId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = ItemSelectSql + " WHERE i.Item_id = @id;";
            cmd.Parameters.AddWithValue("@id", itemId);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }

        public Item? GetByName(string itemName)
        {
            if (string.IsNullOrWhiteSpace(itemName)) return null;
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = ItemSelectSql + " WHERE i.Item_Name = @name LIMIT 1;";
            cmd.Parameters.AddWithValue("@name", itemName.Trim());
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Map(reader) : null;
        }

        public List<Item> Search(string query)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = ItemSelectSql + @"
                WHERE i.IsActive = 1
                  AND (i.Item_Name LIKE @q OR IFNULL(i.NameUrdu,'') LIKE @q OR IFNULL(c.Name,'') LIKE @q)
                ORDER BY i.Item_Name LIMIT 50;";
            cmd.Parameters.AddWithValue("@q", $"%{query}%");
            return ReadList(cmd);
        }

        public int Add(Item item)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Items (Item_Name, NameUrdu, CategoryId, ImagePath, IsActive)
                VALUES (@name, @urdu, @cat, @img, 1);
                SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("@name", item.ItemName.Trim());
            cmd.Parameters.AddWithValue("@urdu", (object?)item.NameUrdu ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cat", item.CategoryId.HasValue ? item.CategoryId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@img", (object?)item.ImagePath ?? DBNull.Value);
            item.ItemId = Convert.ToInt32(cmd.ExecuteScalar());
            item.IsActive = true;
            return item.ItemId;
        }

        public void Update(Item item)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE Items
                SET Item_Name = @name,
                    NameUrdu = @urdu,
                    CategoryId = @cat,
                    ImagePath = @img
                WHERE Item_id = @id;";
            cmd.Parameters.AddWithValue("@name", item.ItemName.Trim());
            cmd.Parameters.AddWithValue("@urdu", (object?)item.NameUrdu ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cat", item.CategoryId.HasValue ? item.CategoryId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@img", (object?)item.ImagePath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@id", item.ItemId);
            cmd.ExecuteNonQuery();
        }

        public void SoftDeactivate(int itemId)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Items SET IsActive = 0 WHERE Item_id = @id;";
            cmd.Parameters.AddWithValue("@id", itemId);
            cmd.ExecuteNonQuery();
        }

        private const string ItemSelectSql = @"
            SELECT i.Item_id, i.Item_Name, i.NameUrdu, i.CategoryId, i.ImagePath, i.IsActive,
                   c.Name AS CategoryName
            FROM Items i
            LEFT JOIN Categories c ON c.CategoryId = i.CategoryId";

        private static List<Item> ReadList(SqliteCommand cmd)
        {
            var list = new List<Item>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add(Map(reader));
            return list;
        }

        private static Item Map(SqliteDataReader r)
        {
            var urduOrd = SafeOrdinal(r, "NameUrdu");
            var catOrd = SafeOrdinal(r, "CategoryId");
            var imgOrd = SafeOrdinal(r, "ImagePath");
            var catNameOrd = SafeOrdinal(r, "CategoryName");
            var activeOrd = SafeOrdinal(r, "IsActive");

            return new Item
            {
                ItemId = r.GetInt32(r.GetOrdinal("Item_id")),
                ItemName = r.GetString(r.GetOrdinal("Item_Name")),
                NameUrdu = urduOrd >= 0 && !r.IsDBNull(urduOrd) ? r.GetString(urduOrd) : null,
                CategoryId = catOrd >= 0 && !r.IsDBNull(catOrd) ? r.GetInt32(catOrd) : null,
                CategoryName = catNameOrd >= 0 && !r.IsDBNull(catNameOrd) ? r.GetString(catNameOrd) : null,
                ImagePath = imgOrd >= 0 && !r.IsDBNull(imgOrd) ? r.GetString(imgOrd) : null,
                IsActive = activeOrd < 0 || r.IsDBNull(activeOrd) || r.GetInt32(activeOrd) == 1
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
