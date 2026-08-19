using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;
using PMC_Wholesale_POS.Services;

namespace PMC_Wholesale_POS.ViewModels
{
    /// <summary>
    /// Manage payment accounts shown in the Billing / Ledger Online dropdown.
    /// </summary>
    public class AccountsViewModel : BaseViewModel
    {
        private readonly AccountService _accountService;

        public ObservableCollection<Account> AllAccounts { get; } = new();
        public ObservableCollection<Account> FilteredAccounts { get; } = new();
        public ObservableCollection<string> AccountTypes { get; } = new()
        {
            "Bank",
            "Easypaisa",
            "JazzCash",
            "Online",
            "Cash"
        };

        private string _searchQuery = string.Empty;
        public string SearchQuery
        {
            get => _searchQuery;
            set
            {
                if (SetProperty(ref _searchQuery, value))
                    ApplyFilter();
            }
        }

        private bool _showInactive;
        public bool ShowInactive
        {
            get => _showInactive;
            set
            {
                if (SetProperty(ref _showInactive, value))
                    LoadAccounts();
            }
        }

        private Account? _selectedAccount;
        public Account? SelectedAccount
        {
            get => _selectedAccount;
            set => SetProperty(ref _selectedAccount, value);
        }

        private bool _isEditDialogOpen;
        public bool IsEditDialogOpen
        {
            get => _isEditDialogOpen;
            set => SetProperty(ref _isEditDialogOpen, value);
        }

        private string _dialogTitle = "➕ Add Account";
        public string DialogTitle
        {
            get => _dialogTitle;
            set => SetProperty(ref _dialogTitle, value);
        }

        private int _editingAccountId;
        private string _editTitle = string.Empty;
        public string EditTitle
        {
            get => _editTitle;
            set => SetProperty(ref _editTitle, value);
        }

        private string _editType = "Bank";
        public string EditType
        {
            get => _editType;
            set => SetProperty(ref _editType, value);
        }

        private string _editBankName = string.Empty;
        public string EditBankName
        {
            get => _editBankName;
            set => SetProperty(ref _editBankName, value);
        }

        private string _editBranchName = string.Empty;
        public string EditBranchName
        {
            get => _editBranchName;
            set => SetProperty(ref _editBranchName, value);
        }

        private string _editAccountNumber = string.Empty;
        public string EditAccountNumber
        {
            get => _editAccountNumber;
            set => SetProperty(ref _editAccountNumber, value);
        }

        private string _editError = string.Empty;
        public string EditError
        {
            get => _editError;
            set => SetProperty(ref _editError, value);
        }

        public int TotalAccounts => AllAccounts.Count;
        public int ActiveAccountsCount => AllAccounts.Count(a => a.IsActive);
        public string StatusMessage { get; private set; } = string.Empty;

        public ICommand RefreshCommand { get; }
        public ICommand AddCommand { get; }
        public ICommand EditCommand { get; }
        public ICommand SaveEditCommand { get; }
        public ICommand CancelEditCommand { get; }
        public ICommand DeactivateCommand { get; }
        public ICommand ReactivateCommand { get; }

        public AccountsViewModel(AccountService accountService)
        {
            _accountService = accountService;
            RefreshCommand = new RelayCommand(_ => LoadAccounts());
            AddCommand = new RelayCommand(_ => OpenAddDialog());
            EditCommand = new RelayCommand(obj => OpenEditDialog(obj as Account));
            SaveEditCommand = new RelayCommand(_ => SaveEdit());
            CancelEditCommand = new RelayCommand(_ => CloseEditDialog());
            DeactivateCommand = new RelayCommand(obj => SetActive(obj as Account, false));
            ReactivateCommand = new RelayCommand(obj => SetActive(obj as Account, true));
            LoadAccounts();
        }

        public void OnActivated() => LoadAccounts();

        public void LoadAccounts()
        {
            try
            {
                var list = _accountService.GetAllAccounts(includeInactive: ShowInactive);
                AllAccounts.Clear();
                foreach (var a in list)
                    AllAccounts.Add(a);

                ApplyFilter();
                OnPropertyChanged(nameof(TotalAccounts));
                OnPropertyChanged(nameof(ActiveAccountsCount));
            }
            catch (Exception ex)
            {
                AppLogger.Error("AccountsViewModel.LoadAccounts failed", ex);
                SetStatus("⚠ Failed to load accounts.");
                ShowPopupError("Failed to load accounts.");
            }
        }

        private void ApplyFilter()
        {
            var q = SearchQuery.Trim().ToLowerInvariant();
            FilteredAccounts.Clear();
            foreach (var a in AllAccounts)
            {
                if (string.IsNullOrEmpty(q) ||
                    (a.AccountTitle ?? "").ToLowerInvariant().Contains(q) ||
                    (a.AccountType ?? "").ToLowerInvariant().Contains(q) ||
                    (a.BankName ?? "").ToLowerInvariant().Contains(q) ||
                    (a.AccountNumber ?? "").ToLowerInvariant().Contains(q) ||
                    (a.BranchName ?? "").ToLowerInvariant().Contains(q))
                {
                    FilteredAccounts.Add(a);
                }
            }
        }

        private void OpenAddDialog()
        {
            _editingAccountId = 0;
            DialogTitle = "➕ Add Account";
            EditTitle = string.Empty;
            EditType = "Bank";
            EditBankName = string.Empty;
            EditBranchName = string.Empty;
            EditAccountNumber = string.Empty;
            EditError = string.Empty;
            IsEditDialogOpen = true;
        }

        private void OpenEditDialog(Account? account)
        {
            if (account == null) return;
            _editingAccountId = account.Id;
            DialogTitle = "✏ Edit Account";
            EditTitle = account.AccountTitle;
            EditType = string.IsNullOrWhiteSpace(account.AccountType) ? "Bank" : account.AccountType;
            if (!AccountTypes.Contains(EditType))
                AccountTypes.Add(EditType);
            EditBankName = account.BankName ?? string.Empty;
            EditBranchName = account.BranchName ?? string.Empty;
            EditAccountNumber = account.AccountNumber ?? string.Empty;
            EditError = string.Empty;
            IsEditDialogOpen = true;
        }

        private void CloseEditDialog()
        {
            IsEditDialogOpen = false;
            EditError = string.Empty;
        }

        private void SaveEdit()
        {
            try
            {
                var title = EditTitle?.Trim() ?? string.Empty;
                var type = EditType?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(title))
                {
                    EditError = "⚠ Account title is required.";
                    ShowPopupError("Account title is required.");
                    return;
                }
                if (string.IsNullOrWhiteSpace(type))
                {
                    EditError = "⚠ Account type is required.";
                    ShowPopupError("Account type is required.");
                    return;
                }

                var account = new Account
                {
                    Id = _editingAccountId,
                    AccountTitle = title,
                    AccountType = type,
                    BankName = string.IsNullOrWhiteSpace(EditBankName) ? null : EditBankName.Trim(),
                    BranchName = string.IsNullOrWhiteSpace(EditBranchName) ? null : EditBranchName.Trim(),
                    AccountNumber = string.IsNullOrWhiteSpace(EditAccountNumber) ? null : EditAccountNumber.Trim(),
                    IsActive = true
                };

                if (_editingAccountId > 0)
                {
                    var existing = _accountService.GetAccountById(_editingAccountId);
                    if (existing != null)
                        account.IsActive = existing.IsActive;
                }

                _accountService.Save(account);
                CloseEditDialog();
                LoadAccounts();
                AppEvents.NotifyChanged();
                SetStatus(_editingAccountId > 0
                    ? $"✓ Account '{account.AccountTitle}' updated."
                    : $"✓ Account '{account.AccountTitle}' added. It will appear for Online payments.");
                ShowPopupSuccess($"Saved '{account.AccountTitle}'.");
            }
            catch (Exception ex)
            {
                EditError = ex.Message;
                ShowPopupError(ex.Message);
                AppLogger.Error("AccountsViewModel.SaveEdit failed", ex);
            }
        }

        private void SetActive(Account? account, bool isActive)
        {
            if (account == null) return;

            var action = isActive ? "reactivate" : "deactivate";
            var result = MessageBox.Show(
                isActive
                    ? $"Reactivate '{account.AccountTitle}'?\n\nIt will appear again in the Online payment dropdown."
                    : $"Deactivate '{account.AccountTitle}'?\n\nIt will be hidden from the Online payment dropdown. Existing bills are not changed.",
                isActive ? "Reactivate account" : "Deactivate account",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            try
            {
                _accountService.SetActive(account.Id, isActive);
                LoadAccounts();
                AppEvents.NotifyChanged();
                SetStatus($"✓ Account '{account.AccountTitle}' {action}d.");
            }
            catch (Exception ex)
            {
                ShowPopupError(ex.Message);
                AppLogger.Error($"AccountsViewModel.{action} failed", ex);
            }
        }

        private void SetStatus(string message)
        {
            StatusMessage = message;
            OnPropertyChanged(nameof(StatusMessage));
        }
    }
}
