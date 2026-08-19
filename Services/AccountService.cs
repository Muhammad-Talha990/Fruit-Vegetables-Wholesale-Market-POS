using System;
using System.Collections.Generic;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    /// <summary>
    /// Service for managing payment accounts.
    /// Provides accounts for the billing view and reporting.
    /// </summary>
    public class AccountService
    {
        private readonly AccountRepository _accountRepo;

        public AccountService(AccountRepository accountRepo)
        {
            _accountRepo = accountRepo;
        }

        public List<Account> GetActiveAccounts()
        {
            return _accountRepo.GetActiveAccounts();
        }

        public List<Account> GetAllAccounts(bool includeInactive = false)
        {
            return _accountRepo.GetAllAccounts(includeInactive);
        }

        public List<Account> GetOnlinePaymentAccounts()
        {
            return _accountRepo.GetOnlinePaymentAccounts();
        }

        public Account? GetAccountById(int id)
        {
            return _accountRepo.GetById(id);
        }

        public int Save(Account account)
        {
            if (string.IsNullOrWhiteSpace(account.AccountTitle))
                throw new InvalidOperationException("Account title is required.");
            if (string.IsNullOrWhiteSpace(account.AccountType))
                throw new InvalidOperationException("Account type is required.");

            if (account.Id <= 0)
            {
                account.IsActive = true;
                account.Id = _accountRepo.Insert(account);
            }
            else
            {
                _accountRepo.Update(account);
            }

            return account.Id;
        }

        public void SetActive(int id, bool isActive)
        {
            _accountRepo.SetActive(id, isActive);
        }
    }
}
