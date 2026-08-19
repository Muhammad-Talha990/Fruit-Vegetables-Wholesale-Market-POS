using System;

namespace PMC_Wholesale_POS.Models
{
    /// <summary>
    /// Customer payment record. Maps to Bill_Payments table.
    /// </summary>
    public class CreditPayment
    {
        public string PaymentId { get; set; } = string.Empty;

        /// <summary>Backward-compat alias.</summary>
        public string PId { get => PaymentId; set => PaymentId = value; }

        public string CustomerId { get; set; } = string.Empty;

        public double PreviousBalance { get; set; }
        public double Received { get; set; }
        public double Credit { get; set; }

        public DateTime PaidAt { get; set; } = DateTime.Now;

        /// <summary>Backward-compat alias.</summary>
        public double AmountPaid { get => Received; set => Received = value; }

        public string PaymentMethod { get; set; } = "Cash";
        public string TransactionType { get; set; } = "Payment";
        public string? Note { get; set; }
        public string? CustomerName { get; set; }
        public string? CustomerStatus { get; set; }

        public string DisplayNote =>
            !string.IsNullOrWhiteSpace(Note) ? Note : "payment received";
    }
}
