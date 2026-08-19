using System;

namespace PMC_Wholesale_POS.Models
{
    public class Customer
    {
        public string CustomerId { get; set; } = string.Empty;
        public string CId { get => CustomerId; set => CustomerId = value; }

        public string Name { get; set; } = string.Empty;
        public string FullName { get => Name; set => Name = value; }

        public string? Phone1 { get; set; }
        public string Phone { get => Phone1 ?? string.Empty; set => Phone1 = value; }
        public string PrimaryPhone { get => Phone1 ?? string.Empty; set => Phone1 = value; }

        public string? Phone2 { get; set; }
        public string? SecondaryPhone { get => Phone2; set => Phone2 = value; }

        public string? Address1 { get; set; }
        public string? Address { get => Address1; set => Address1 = value; }
        public string? Address2 { get; set; }
        public string? Address3 { get; set; }

        public string? LastBillId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        /// <summary>Paid when no pending dues; Credit when Last_Bill_id still has a balance.</summary>
        public string Status { get; set; } = "Paid";
        public bool IsCredit =>
            string.Equals(Status, "Credit", StringComparison.OrdinalIgnoreCase) || PendingCredit > 0.01;

        public int BillCount { get; set; }
        public double TotalAmount { get; set; }
        public DateTime? LastVisitDate { get; set; }
        public int SerialNumber { get; set; }
        public double PendingCredit { get; set; }

        public string StatusLabel =>
            !IsActive ? "Inactive" : (IsCredit ? "Credit" : "Paid");
        public string PendingCreditDisplay => PendingCredit > 0.01 ? $"Rs. {PendingCredit:N0}" : "—";
        public string BillCountDisplay => BillCount == 1 ? "1 bill" : $"{BillCount} bills";

        public static string StatusFromCredit(double remainingCredit) =>
            remainingCredit > 0.01 ? "Credit" : "Paid";
    }
}
