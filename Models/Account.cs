using System;

namespace PMC_Wholesale_POS.Models
{
    /// <summary>
    /// Represents a payment account (Bank, Easypaisa, JazzCash) for receiving online payments.
    /// </summary>
    public class Account
    {
        public int Id { get; set; }
        public string AccountTitle { get; set; } = string.Empty;
        
        /// <summary>
        /// Type of account (e.g., Bank, Easypaisa, JazzCash).
        /// </summary>
        public string AccountType { get; set; } = string.Empty;
        
        public string? BankName { get; set; }
        public string? BranchName { get; set; }
        public string? AccountNumber { get; set; }
        public bool IsActive { get; set; } = true;

        public string StatusLabel => IsActive ? "Active" : "Inactive";

        /// <summary>
        /// True for bank / wallet accounts used when Payment Method is Online.
        /// </summary>
        public bool IsOnlinePaymentAccount =>
            !string.Equals(AccountType?.Trim(), "Cash", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// UI label: title, bank (or type), and last 4 of account number when stored.
        /// </summary>
        public string DisplayName
        {
            get
            {
                if (Id <= 0)
                    return string.IsNullOrWhiteSpace(AccountTitle) ? "All accounts" : AccountTitle.Trim();

                var title = (AccountTitle ?? "").Trim();
                var bank = string.IsNullOrWhiteSpace(BankName) ? null : BankName.Trim();
                var type = string.IsNullOrWhiteSpace(AccountType) ? null : AccountType.Trim();
                var number = MaskedAccountNumber;

                var parts = new System.Collections.Generic.List<string>();
                if (title.Length > 0) parts.Add(title);
                if (bank != null) parts.Add(bank);
                else if (type != null && !type.Equals("Cash", StringComparison.OrdinalIgnoreCase))
                    parts.Add(type);
                if (number != null) parts.Add(number);
                return parts.Count > 0 ? string.Join(" · ", parts) : title;
            }
        }

        public string? MaskedAccountNumber
        {
            get
            {
                var n = AccountNumber?.Trim();
                if (string.IsNullOrEmpty(n)) return null;
                return n.Length <= 4 ? n : "••••" + n[^4..];
            }
        }
    }
}
