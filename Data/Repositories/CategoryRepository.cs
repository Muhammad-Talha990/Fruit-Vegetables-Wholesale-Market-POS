using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    public class CategoryRepository
    {
        public List<Category> GetAllActive()
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT CategoryId, Name, NameUrdu, DisplayOrder, IsActive
                FROM Categories
                WHERE IsActive = 1
                ORDER BY DisplayOrder, Name;";
            return ReadList(cmd);
        }

        public int Add(string name, string? nameUrdu = null)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Categories (Name, NameUrdu, DisplayOrder, IsActive)
                VALUES (@name, @urdu, 99, 1);
                SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("@name", name.Trim());
            cmd.Parameters.AddWithValue("@urdu", (object?)nameUrdu ?? System.DBNull.Value);
            return System.Convert.ToInt32(cmd.ExecuteScalar());
        }

        private static List<Category> ReadList(SqliteCommand cmd)
        {
            var list = new List<Category>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new Category
                {
                    CategoryId = reader.GetInt32(0),
                    Name = reader.GetString(1),
                    NameUrdu = reader.IsDBNull(2) ? null : reader.GetString(2),
                    DisplayOrder = reader.IsDBNull(3) ? 0 : reader.GetInt32(3),
                    IsActive = reader.GetInt32(4) == 1
                });
            }
            return list;
        }
    }
}
