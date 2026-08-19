using System;

namespace PMC_Wholesale_POS.Models
{
    /// <summary>
    /// Return header. Maps to BillReturns table.
    /// </summary>
    public class BillReturn
    {
        public int Id { get; set; }
        public string BillId { get; set; } = string.Empty;
        public string? ReturnBillId { get; set; }
        public double RefundAmount { get; set; }
        public DateTime ReturnedAt { get; set; } = DateTime.Now;
        public string ReturnDate { get => ReturnedAt.ToString("yyyy-MM-dd HH:mm:ss"); set => ReturnedAt = DateTime.TryParse(value, out var d) ? d : DateTime.Now; }
        public string ProductId { get; set; } = string.Empty;
        public int ReturnQuantity { get; set; }
        public double UnitPrice { get; set; }
        public string? ProductDescription { get; set; }
        public double TotalAmount => UnitPrice * ReturnQuantity;
        public double StoreCreditIssued { get; set; }
        public DateTime? StoreCreditRefundedAt { get; set; }
    }
}
