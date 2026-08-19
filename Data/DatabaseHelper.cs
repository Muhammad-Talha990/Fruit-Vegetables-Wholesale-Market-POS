using System;
using System.IO;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Helpers;

namespace PMC_Wholesale_POS.Data
{
    /// <summary>
    /// Centralized database connection helper.
    /// Replaces EF Core's AppDbContext with raw Microsoft.Data.Sqlite.
    /// </summary>
    public static class DatabaseHelper
    {
        private const string AppFolderName = "PMC_Wholesale_POS";
        private const string DbFileName = "PMC_Wholesale_POS.db";

        private static readonly string DbPath;
        private static readonly string ConnectionString;

        static DatabaseHelper()
        {
            // Use LocalAppData for production deployment to ensure write permissions
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appFolder = Path.Combine(appDataPath, AppFolderName);

            if (!Directory.Exists(appFolder))
            {
                Directory.CreateDirectory(appFolder);
            }

            DbPath = Path.Combine(appFolder, DbFileName);
            TryMigrateFromPreviousIdentity(appDataPath, appFolder, DbPath);
            ConnectionString = $"Data Source={DbPath};Cache=Shared;Pooling=True";
        }

        /// <summary>
        /// Returns the absolute path to the database file.
        /// </summary>
        public static string GetDatabasePath() => DbPath;

        /// <summary>
        /// One-time copy from %LOCALAPPDATA%\PMC_POS\PMC_POS.db into the isolated
        /// PMC_Wholesale_POS folder. Never overwrites an existing destination database.
        /// Never deletes the original database.
        /// </summary>
        private static void TryMigrateFromPreviousIdentity(string appDataPath, string newAppFolder, string newDbPath)
        {
            CopyMissingFile(
                Path.Combine(appDataPath, "PMC_POS", "printer_config.txt"),
                Path.Combine(newAppFolder, "printer_config.txt"));
            CopyMissingDirectory(
                Path.Combine(appDataPath, "PMC_POS", "Images"),
                Path.Combine(newAppFolder, "Images"));

            if (File.Exists(newDbPath))
            {
                AppLogger.Info($"Using existing database: {newDbPath}");
                return;
            }

            var oldDbPath = Path.Combine(appDataPath, "PMC_POS", "PMC_POS.db");
            var tempPath = newDbPath + ".migrating";

            // Reuse a leftover copy from a previous interrupted attempt. Do not delete it first.
            if (TryPromoteVerifiedCopy(tempPath, newDbPath, "leftover migrating file"))
                return;

            if (!File.Exists(oldDbPath))
                return;

            try
            {
                BackupSqliteFile(oldDbPath, tempPath);
                if (!TryPromoteVerifiedCopy(tempPath, newDbPath, oldDbPath))
                    throw new InvalidOperationException("Migrated database failed verification.");
                AppLogger.Info($"Migrated database to {newDbPath}. Original left in place: {oldDbPath}");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Safe database identity migration failed. Original database was not deleted.", ex);
                SqliteConnection.ClearAllPools();
                // Keep the leftover .migrating file for the next launch. Never delete the original database.
                throw;
            }
        }

        private static bool TryPromoteVerifiedCopy(string candidatePath, string newDbPath, string sourceLabel)
        {
            if (!File.Exists(candidatePath) || File.Exists(newDbPath))
                return false;

            try
            {
                using (var verify = new SqliteConnection($"Data Source={candidatePath};Mode=ReadOnly;Pooling=False"))
                {
                    verify.Open();
                    using var cmd = verify.CreateCommand();
                    cmd.CommandText = "SELECT COUNT(*) FROM Bills;";
                    var bills = Convert.ToInt32(cmd.ExecuteScalar());
                    AppLogger.Info($"Verified migrated database opens. Bills={bills}. Source={sourceLabel}");
                }

                MoveDatabaseFile(candidatePath, newDbPath);
                TryDeleteLeftoverSidecars(candidatePath);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Warning($"Could not promote candidate database from {sourceLabel}: {ex.Message}");
                return false;
            }
        }

        private static void MoveDatabaseFile(string source, string dest)
        {
            SqliteConnection.ClearAllPools();
            const int attempts = 8;
            for (var i = 0; i < attempts; i++)
            {
                try
                {
                    File.Move(source, dest);
                    return;
                }
                catch (IOException) when (i < attempts - 1)
                {
                    System.Threading.Thread.Sleep(150 * (i + 1));
                    SqliteConnection.ClearAllPools();
                }
            }

            File.Copy(source, dest, overwrite: false);
            try { File.Delete(source); } catch { /* leftover temp is harmless */ }
        }

        private static void TryDeleteLeftoverSidecars(string migratedTempPath)
        {
            foreach (var leftover in new[] { migratedTempPath + "-wal", migratedTempPath + "-shm", migratedTempPath })
            {
                try
                {
                    if (File.Exists(leftover))
                        File.Delete(leftover);
                }
                catch
                {
                    // Ignore — leftover temp sidecars are not the production database.
                }
            }
        }

        private static void BackupSqliteFile(string sourceDb, string destDb)
        {
            using var source = new SqliteConnection($"Data Source={sourceDb};Mode=ReadOnly;Pooling=False");
            source.Open();
            using var dest = new SqliteConnection($"Data Source={destDb};Pooling=False");
            dest.Open();
            source.BackupDatabase(dest);
        }

        private static void CopyMissingFile(string source, string dest)
        {
            try
            {
                if (!File.Exists(source) || File.Exists(dest))
                    return;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(source, dest, overwrite: false);
            }
            catch (Exception ex)
            {
                AppLogger.Warning("Could not copy sidecar file during identity migration: " + ex.Message);
            }
        }

        private static void CopyMissingDirectory(string source, string dest)
        {
            try
            {
                if (!Directory.Exists(source))
                    return;
                foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(source, file);
                    var target = Path.Combine(dest, relative);
                    if (File.Exists(target))
                        continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, overwrite: false);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warning("Could not copy images during identity migration: " + ex.Message);
            }
        }

        /// <summary>
        /// Creates and returns a new open SQLite connection.
        /// Caller is responsible for disposing.
        /// Foreign keys are enabled on every connection.
        /// </summary>
        public static SqliteConnection GetConnection()
        {
            var connection = new SqliteConnection(ConnectionString);
            connection.Open();

            // Enable foreign key enforcement and optimization settings
            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
                PRAGMA foreign_keys = ON;
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = FULL;
            ";
            cmd.ExecuteNonQuery();

            return connection;
        }

        /// <summary>
        /// Creates and returns a new open connection with WAL journal mode
        /// for better concurrent read/write performance.
        /// </summary>
        public static SqliteConnection GetWalConnection()
        {
            var connection = GetConnection();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode = WAL;";
            cmd.ExecuteNonQuery();

            return connection;
        }

        /// <summary>
        /// Performs database maintenance (Vacuum).
        /// Should be called during off-peak times or on application exit.
        /// </summary>
        public static void MaintainDatabase()
        {
            try
            {
                using var conn = GetConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "VACUUM;";
                cmd.ExecuteNonQuery();
                AppLogger.Info("Database maintenance (VACUUM) completed successfully.");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Database maintenance failed", ex);
            }
        }

        /// <summary>
        /// Returns diagnostic information about the current database.
        /// </summary>
        public static string GetDatabaseDiagnostics()
        {
            try
            {
                using var conn = GetConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM Bills;";
                var count = cmd.ExecuteScalar();
                return $"[DB DIAGNOSTIC] Path: {DbPath} | Total Bills: {count}";
            }
            catch (Exception ex)
            {
                return $"[DB DIAGNOSTIC ERROR] Path: {DbPath} | Error: {ex.Message}";
            }
        }
    }
}
