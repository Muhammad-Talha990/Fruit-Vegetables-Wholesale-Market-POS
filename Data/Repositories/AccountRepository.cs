using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Data.Repositories
{
    /// <summary>
    /// Data access for the Accounts table.
    /// Supports retrieving active payment accounts and basic management.
    /// </summary>
    public class AccountRepository
    {
        public List<Account> GetAllAccounts(bool includeInactive = false)
        {
            var accounts = new List<Account>();
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = includeInactive
                ? "SELECT * FROM Accounts ORDER BY IsActive DESC, AccountTitle ASC;"
                : "SELECT * FROM Accounts WHERE IsActive = 1 ORDER BY AccountTitle ASC;";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                accounts.Add(MapAccount(reader));
            return accounts;
        }

        public List<Account> GetActiveAccounts() => GetAllAccounts(includeInactive: false);

        public List<Account> GetOnlinePaymentAccounts() =>
            GetActiveAccounts()
                .Where(a => a.IsOnlinePaymentAccount)
                .ToList();

        public int Insert(Account account)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Accounts (AccountTitle, AccountType, BankName, BranchName, AccountNumber, IsActive)
                VALUES (@title, @type, @bank, @branch, @number, @active);
                SELECT last_insert_rowid();";
            AddAccountParams(cmd, account);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public void Update(Account account)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE Accounts
                SET AccountTitle = @title,
                    AccountType = @type,
                    BankName = @bank,
                    BranchName = @branch,
                    AccountNumber = @number,
                    IsActive = @active
                WHERE Id = @id;";
            AddAccountParams(cmd, account);
            cmd.Parameters.AddWithValue("@id", account.Id);
            cmd.ExecuteNonQuery();
        }

        public void SetActive(int id, bool isActive)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Accounts SET IsActive = @active WHERE Id = @id;";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@active", isActive ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        private static void AddAccountParams(SqliteCommand cmd, Account account)
        {
            cmd.Parameters.AddWithValue("@title", account.AccountTitle.Trim());
            cmd.Parameters.AddWithValue("@type", account.AccountType.Trim());
            cmd.Parameters.AddWithValue("@bank", string.IsNullOrWhiteSpace(account.BankName) ? DBNull.Value : account.BankName.Trim());
            cmd.Parameters.AddWithValue("@branch", string.IsNullOrWhiteSpace(account.BranchName) ? DBNull.Value : account.BranchName.Trim());
            cmd.Parameters.AddWithValue("@number", string.IsNullOrWhiteSpace(account.AccountNumber) ? DBNull.Value : account.AccountNumber.Trim());
            cmd.Parameters.AddWithValue("@active", account.IsActive ? 1 : 0);
        }

        public Account? GetById(int id)
        {
            using var conn = DatabaseHelper.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM Accounts WHERE Id = @id;";
            cmd.Parameters.AddWithValue("@id", id);

            using var reader = cmd.ExecuteReader();
            if (reader.Read()) return MapAccount(reader);
            return null;
        }

        private Account MapAccount(SqliteDataReader reader)
        {
            return new Account
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                AccountTitle = reader.GetString(reader.GetOrdinal("AccountTitle")),
                AccountType = reader.GetString(reader.GetOrdinal("AccountType")),
                BankName = reader.IsDBNull(reader.GetOrdinal("BankName")) ? null : reader.GetString(reader.GetOrdinal("BankName")),
                BranchName = reader.IsDBNull(reader.GetOrdinal("BranchName")) ? null : reader.GetString(reader.GetOrdinal("BranchName")),
                AccountNumber = reader.IsDBNull(reader.GetOrdinal("AccountNumber")) ? null : reader.GetString(reader.GetOrdinal("AccountNumber")),
                IsActive = reader.GetInt32(reader.GetOrdinal("IsActive")) != 0
            };
        }
    }
}
