using System;
using System.IO;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Helpers;

namespace PMC_Wholesale_POS.Data
{
    /// <summary>
    /// PMC POS — simplified schema (v1).
    ///
    /// Core tables:
    ///   Customers, Items, Bills, Bill_items, Bill_Payments
    ///
    /// Unchanged legacy tables:
    ///   Users, Accounts, BillReturns, BillReturnItems,
    ///   DailyMenuRegistry, DailyMenuSelection_Legacy
    /// </summary>
    public static class DatabaseInitializer
    {
        private const int CurrentSchemaVersion = 2;

        public static void Initialize()
        {
            try
            {
                using var conn = DatabaseHelper.GetConnection();
                Execute(conn, "PRAGMA journal_mode = WAL;");
                Execute(conn, "PRAGMA foreign_keys = ON;");

                EnsureSchema(conn);

                if (GetSchemaVersion(conn) == 0)
                    SetSchemaVersion(conn, CurrentSchemaVersion);

                SeedUsers(conn);
                SeedCategories(conn);
                EnsureStaticCategoriesOnly(conn);
                EnsureItemCatalogColumns(conn);
                CatalogSeed.Seed(conn);
                LinkBundledItemImages(conn);
                EnsureBillItemColumns(conn);
                EnsureBillColumns(conn);
                RemoveDummyCashCounterAccounts(conn);
                EnsurePaymentColumns(conn);
                EnsureCustomerStatusColumn(conn);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Database initialization failed", ex);
                throw;
            }
        }

        private static void EnsureSchema(SqliteConnection conn)
        {
            // Users
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Users (
                    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
                    Username     TEXT    NOT NULL UNIQUE,
                    PasswordHash TEXT    NOT NULL,
                    FullName     TEXT    NOT NULL,
                    Role         TEXT    NOT NULL DEFAULT 'Cashier'
                                 CHECK(Role IN ('Admin', 'Cashier')),
                    IsActive     INTEGER NOT NULL DEFAULT 1,
                    CreatedAt    DATETIME DEFAULT CURRENT_TIMESTAMP
                );");

            // Accounts
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Accounts (
                    Id            INTEGER PRIMARY KEY AUTOINCREMENT,
                    AccountTitle  TEXT    NOT NULL,
                    AccountType     TEXT    NOT NULL,
                    BankName        TEXT,
                    BranchName      TEXT,
                    AccountNumber   TEXT,
                    IsActive        INTEGER NOT NULL DEFAULT 1
                );");

            // Customers
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Customers (
                    c_id         TEXT    PRIMARY KEY,
                    c_name       TEXT    NOT NULL,
                    phone_1      TEXT,
                    phone_2      TEXT,
                    add_1        TEXT,
                    add_2        TEXT,
                    Last_Bill_id TEXT,
                    Status       TEXT    NOT NULL DEFAULT 'Paid',
                    IsActive     INTEGER NOT NULL DEFAULT 1,
                    CreatedAt    DATETIME DEFAULT CURRENT_TIMESTAMP
                );");

            // Categories
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Categories (
                    CategoryId   INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name         TEXT    NOT NULL UNIQUE,
                    NameUrdu     TEXT,
                    DisplayOrder INTEGER NOT NULL DEFAULT 0,
                    IsActive     INTEGER NOT NULL DEFAULT 1
                );");

            // Items (catalog — no fixed unit price; Urdu, category, image)
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Items (
                    Item_id    INTEGER PRIMARY KEY AUTOINCREMENT,
                    Item_Name  TEXT    NOT NULL UNIQUE,
                    NameUrdu   TEXT,
                    CategoryId INTEGER,
                    ImagePath  TEXT,
                    IsActive   INTEGER NOT NULL DEFAULT 1,
                    FOREIGN KEY (CategoryId) REFERENCES Categories(CategoryId) ON DELETE SET NULL
                );");

            // Bills
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Bills (
                    Bill_id          TEXT    PRIMARY KEY,
                    c_id             TEXT,
                    DateTime         DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                    TotalAmount      REAL    NOT NULL DEFAULT 0,
                    PreviousBalance  REAL    NOT NULL DEFAULT 0,
                    SubTotal         REAL    NOT NULL DEFAULT 0,
                    Received         REAL    NOT NULL DEFAULT 0,
                    Credit           REAL    NOT NULL DEFAULT 0,
                    FOREIGN KEY (c_id) REFERENCES Customers(c_id) ON DELETE RESTRICT
                );");

            // Bill line items (BillItemId kept for BillReturnItems compatibility)
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Bill_items (
                    BillItemId INTEGER PRIMARY KEY AUTOINCREMENT,
                    Bill_id    TEXT    NOT NULL,
                    ItemName   TEXT    NOT NULL,
                    NameUrdu   TEXT,
                    ItemInternalId INTEGER,
                    Price      REAL    NOT NULL CHECK(Price >= 0),
                    Quantity   REAL    NOT NULL CHECK(Quantity > 0),
                    FOREIGN KEY (Bill_id) REFERENCES Bills(Bill_id) ON DELETE CASCADE
                );");

            // Customer payments (standalone credit recovery — not tied to a single bill)
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS Bill_Payments (
                    p_id             TEXT    PRIMARY KEY,
                    c_id             TEXT    NOT NULL,
                    PreviousBalance  REAL    NOT NULL DEFAULT 0,
                    Received         REAL    NOT NULL DEFAULT 0,
                    Credit           REAL    NOT NULL DEFAULT 0,
                    DateTime         DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (c_id) REFERENCES Customers(c_id) ON DELETE RESTRICT
                );");

            // BillReturns (BillId is TEXT to match Bills.Bill_id)
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS BillReturns (
                    ReturnId             INTEGER PRIMARY KEY AUTOINCREMENT,
                    BillId               TEXT    NOT NULL,
                    UserId               INTEGER,
                    RefundAmount         REAL    NOT NULL,
                    ReturnedAt           DATETIME DEFAULT CURRENT_TIMESTAMP,
                    StoreCreditIssued    REAL    DEFAULT 0,
                    StoreCreditRefundedAt DATETIME,
                    FOREIGN KEY (BillId) REFERENCES Bills(Bill_id) ON DELETE CASCADE,
                    FOREIGN KEY (UserId) REFERENCES Users(Id) ON DELETE SET NULL
                );");

            // BillReturnItems
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS BillReturnItems (
                    ReturnItemId INTEGER PRIMARY KEY AUTOINCREMENT,
                    ReturnId     INTEGER NOT NULL,
                    BillItemId   INTEGER NOT NULL,
                    Quantity     REAL    NOT NULL CHECK(Quantity > 0),
                    UnitPrice    REAL    NOT NULL CHECK(UnitPrice >= 0),
                    FOREIGN KEY (ReturnId) REFERENCES BillReturns(ReturnId) ON DELETE CASCADE,
                    FOREIGN KEY (BillItemId) REFERENCES Bill_items(BillItemId) ON DELETE RESTRICT
                );");

            // Daily menu registry
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS DailyMenuRegistry (
                    BusinessDate TEXT PRIMARY KEY,
                    TableName    TEXT NOT NULL,
                    CreatedAt    TEXT NOT NULL
                );");

            // Legacy daily menu backup table
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS DailyMenuSelection_Legacy (
                    DailySelectionId INTEGER PRIMARY KEY AUTOINCREMENT,
                    BusinessDate     TEXT,
                    ItemId           INTEGER,
                    IsAvailable      INTEGER NOT NULL DEFAULT 1,
                    Note             TEXT
                );");

            // Indexes
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Customers_phone_1    ON Customers(phone_1);");
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Bills_c_id           ON Bills(c_id);");
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Bills_DateTime       ON Bills(DateTime);");
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Bill_items_Bill_id   ON Bill_items(Bill_id);");
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Bill_Payments_c_id   ON Bill_Payments(c_id);");
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Returns_BillId       ON BillReturns(BillId);");
        }

        private static void SeedUsers(SqliteConnection conn)
        {
            using var check = conn.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM Users;";
            if (Convert.ToInt32(check.ExecuteScalar()) > 0)
                return;

            var hash = BCrypt.Net.BCrypt.HashPassword("admin123");
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Users (Username, PasswordHash, FullName, Role)
                VALUES ('admin', @hash, 'Administrator', 'Admin');";
            cmd.Parameters.AddWithValue("@hash", hash);
            cmd.ExecuteNonQuery();
        }

        /// <summary>
        /// One-time removal of seeded dummy "Cash Counter" rows. User-added accounts are kept.
        /// Bills that pointed at those dummy ids have AccountId cleared; bill rows are not deleted.
        /// </summary>
        private static void RemoveDummyCashCounterAccounts(SqliteConnection conn)
        {
            Execute(conn, @"
                CREATE TABLE IF NOT EXISTS AppSettings (
                    Key   TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );");

            using (var check = conn.CreateCommand())
            {
                check.CommandText = "SELECT Value FROM AppSettings WHERE Key = 'RemovedDummyCashCounterAccounts' LIMIT 1;";
                if (string.Equals(check.ExecuteScalar()?.ToString(), "1", StringComparison.Ordinal))
                    return;
            }

            using (var unlink = conn.CreateCommand())
            {
                unlink.CommandText = @"
                    UPDATE Bills SET AccountId = NULL
                    WHERE AccountId IN (
                        SELECT Id FROM Accounts
                        WHERE AccountTitle = 'Cash Counter'
                          AND AccountType = 'Cash'
                          AND IFNULL(TRIM(BankName), '') = ''
                          AND IFNULL(TRIM(AccountNumber), '') = ''
                    );";
                unlink.ExecuteNonQuery();
            }

            int removed;
            using (var del = conn.CreateCommand())
            {
                del.CommandText = @"
                    DELETE FROM Accounts
                    WHERE AccountTitle = 'Cash Counter'
                      AND AccountType = 'Cash'
                      AND IFNULL(TRIM(BankName), '') = ''
                      AND IFNULL(TRIM(AccountNumber), '') = '';";
                removed = del.ExecuteNonQuery();
            }

            using (var flag = conn.CreateCommand())
            {
                flag.CommandText = @"
                    INSERT INTO AppSettings (Key, Value) VALUES ('RemovedDummyCashCounterAccounts', '1')
                    ON CONFLICT(Key) DO UPDATE SET Value = '1';";
                flag.ExecuteNonQuery();
            }

            if (removed > 0)
                AppLogger.Info($"Removed {removed} dummy Cash Counter account(s). User-added accounts were kept.");
        }

        private static void SeedCategories(SqliteConnection conn)
        {
            SeedCategory(conn, "Fruits", "پھل", 1);
            SeedCategory(conn, "Vegetables", "سبزیاں", 2);
        }

        private static void EnsureStaticCategoriesOnly(SqliteConnection conn)
        {
            Execute(conn, @"
                UPDATE Categories SET IsActive = 0
                WHERE Name NOT IN ('Fruits', 'Vegetables');");
            Execute(conn, @"
                UPDATE Categories SET IsActive = 1, DisplayOrder = 1
                WHERE Name = 'Fruits';");
            Execute(conn, @"
                UPDATE Categories SET IsActive = 1, DisplayOrder = 2
                WHERE Name = 'Vegetables';");
        }

        private static void SeedCategory(SqliteConnection conn, string name, string nameUrdu, int displayOrder)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT OR IGNORE INTO Categories (Name, NameUrdu, DisplayOrder, IsActive)
                VALUES (@name, @urdu, @order, 1);";
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@urdu", nameUrdu);
            cmd.Parameters.AddWithValue("@order", displayOrder);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Adds Urdu / category / image / active columns to existing Items tables.</summary>
        private static void EnsureItemCatalogColumns(SqliteConnection conn)
        {
            AddColumnIfMissing(conn, "Items", "NameUrdu", "TEXT");
            AddColumnIfMissing(conn, "Items", "CategoryId", "INTEGER");
            AddColumnIfMissing(conn, "Items", "ImagePath", "TEXT");
            AddColumnIfMissing(conn, "Items", "IsActive", "INTEGER NOT NULL DEFAULT 1");
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Items_Category ON Items(CategoryId);");
        }

        /// <summary>
        /// Fills empty/broken Item.ImagePath from matching files in Assets/Products.
        /// Does not replace a custom photo that still exists on disk.
        /// </summary>
        private static void LinkBundledItemImages(SqliteConnection conn)
        {
            using var select = conn.CreateCommand();
            select.CommandText = "SELECT Item_id, Item_Name, IFNULL(ImagePath,'') FROM Items;";
            using var reader = select.ExecuteReader();
            var updates = new List<(int Id, string Path)>();
            while (reader.Read())
            {
                var id = reader.GetInt32(0);
                var name = reader.GetString(1);
                var current = reader.IsDBNull(2) ? string.Empty : reader.GetString(2).Trim();
                if (!string.IsNullOrWhiteSpace(current) && File.Exists(current))
                    continue;

                var relative = ProductImageLinker.FindRelativePath(name);
                if (string.IsNullOrWhiteSpace(relative))
                    continue;
                if (string.Equals(current, relative, StringComparison.OrdinalIgnoreCase))
                    continue;

                updates.Add((id, relative));
            }
            reader.Close();

            foreach (var (id, path) in updates)
            {
                using var upd = conn.CreateCommand();
                upd.CommandText = "UPDATE Items SET ImagePath = @img WHERE Item_id = @id;";
                upd.Parameters.AddWithValue("@img", path);
                upd.Parameters.AddWithValue("@id", id);
                upd.ExecuteNonQuery();
            }

            if (updates.Count > 0)
                AppLogger.Info($"Linked {updates.Count} item image(s) from Assets/Products.");
        }

        private static void EnsureBillItemColumns(SqliteConnection conn)
        {
            AddColumnIfMissing(conn, "Bill_items", "NameUrdu", "TEXT");
            AddColumnIfMissing(conn, "Bill_items", "ItemInternalId", "INTEGER");
        }

        private static void EnsureBillColumns(SqliteConnection conn)
        {
            AddColumnIfMissing(conn, "Bills", "DiscountAmount", "REAL NOT NULL DEFAULT 0");
            AddColumnIfMissing(conn, "Bills", "TaxAmount", "REAL NOT NULL DEFAULT 0");
            AddColumnIfMissing(conn, "Bills", "PaymentMethod", "TEXT");
            AddColumnIfMissing(conn, "Bills", "OnlinePaymentMethod", "TEXT");
            AddColumnIfMissing(conn, "Bills", "ChangeGiven", "REAL NOT NULL DEFAULT 0");
            AddColumnIfMissing(conn, "Bills", "CashTendered", "REAL NOT NULL DEFAULT 0");
            AddColumnIfMissing(conn, "Bills", "AccountId", "INTEGER");
            AddColumnIfMissing(conn, "Bills", "IsOpeningBalance", "INTEGER NOT NULL DEFAULT 0");
        }

        private static void EnsurePaymentColumns(SqliteConnection conn)
        {
            AddColumnIfMissing(conn, "Bill_Payments", "PaymentMethod", "TEXT");
            AddColumnIfMissing(conn, "Bill_Payments", "Note", "TEXT");
        }

        /// <summary>
        /// Paid / Credit on Customers so lists can filter without joining Last_Bill_id credit.
        /// Backfills from the current Last_Bill_id chain.
        /// </summary>
        private static void EnsureCustomerStatusColumn(SqliteConnection conn)
        {
            bool added = AddColumnIfMissing(conn, "Customers", "Status", "TEXT NOT NULL DEFAULT 'Paid'");
            Execute(conn, "CREATE INDEX IF NOT EXISTS IX_Customers_Status ON Customers(Status);");
            if (!added) return;

            Execute(conn, @"
                UPDATE Customers
                SET Status = CASE
                    WHEN COALESCE(
                        CASE
                            WHEN Last_Bill_id GLOB 'B*' THEN (SELECT b.Credit FROM Bills b WHERE b.Bill_id = Last_Bill_id)
                            WHEN Last_Bill_id GLOB 'P*' THEN (SELECT p.Credit FROM Bill_Payments p WHERE p.p_id = Last_Bill_id)
                        END,
                        (SELECT b.Credit FROM Bills b WHERE b.c_id = Customers.c_id ORDER BY b.DateTime DESC LIMIT 1),
                        (SELECT p.Credit FROM Bill_Payments p WHERE p.c_id = Customers.c_id ORDER BY p.DateTime DESC LIMIT 1),
                        0
                    ) > 0.01 THEN 'Credit'
                    ELSE 'Paid'
                END;");
        }

        private static bool AddColumnIfMissing(SqliteConnection conn, string table, string column, string type)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info({table});";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            reader.Close();
            Execute(conn, $"ALTER TABLE {table} ADD COLUMN {column} {type};");
            return true;
        }

        private static int GetSchemaVersion(SqliteConnection conn)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA user_version;";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        private static void SetSchemaVersion(SqliteConnection conn, int version)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"PRAGMA user_version = {version};";
            cmd.ExecuteNonQuery();
        }

        private static void Execute(SqliteConnection conn, string sql)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
