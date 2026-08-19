using System;
using System.Collections.ObjectModel;

namespace PMC_Wholesale_POS.Models
{
    public class Bill
    {
        public string BillId { get; set; } = string.Empty;
        public string InvoiceNumber => BillId;
        public string InvoiceDisplay => BillId;

        public string? CustomerId { get; set; }
        public Customer? Customer { get; set; }

        /// <summary>Name for lists/receipts. Walk-in only when no registered customer is on the bill.</summary>
        public string CustomerDisplayName
        {
            get
            {
                var name = Customer?.FullName?.Trim();
                if (!string.IsNullOrWhiteSpace(name) &&
                    !name.Equals("Walk-in Customer", StringComparison.OrdinalIgnoreCase))
                    return name;
                return "Walk-in";
            }
        }

        public int? UserId { get; set; }
        public User? User { get; set; }

        public DateTime BillDateTime { get; set; } = DateTime.Now;
        public DateTime CreatedAt { get => BillDateTime; set => BillDateTime = value; }
        public DateTime SaleDate => BillDateTime;

        public double TotalAmount { get; set; }
        public double PreviousBalance { get; set; }
        public double SubTotal { get; set; }
        public double Received { get; set; }
        public double Credit { get; set; }

        public double GrandTotal => Math.Max(0, SubTotal - DiscountAmount + TaxAmount);
        public double NetTotal => GrandTotal;

        /// <summary>سابقہ بنام — previous pending credit.</summary>
        public double SabqaBanam => PreviousBalance;
        /// <summary>تازہ بنام — this bill total (after discount/tax).</summary>
        public double TazaBanam => GrandTotal;
        /// <summary>کل بنام — سابقہ + تازہ.</summary>
        public double CombinedBanam => SabqaBanam + TazaBanam;
        /// <summary>کل بنام for this row (سابقہ + تازہ).</summary>
        public double RowTotalBanam => TotalAmount > 0.01 ? TotalAmount : CombinedBanam;

        /// <summary>Cash handed by customer (may exceed کل بنام).</summary>
        public double CashTendered { get; set; }

        /// <summary>وصولی applied to this bill — excludes change returned on overpayment.</summary>
        public double AppliedReceived => Math.Round(Math.Min(Received, RowTotalBanam), 2);

        /// <summary>وصولی — exact amount entered at billing (not capped to کل بنام).</summary>
        public double Wasuli => CashTendered > 0.01 ? CashTendered : Received;

        /// <summary>
        /// Fill واپسی from stored tender/change, or infer it when وصولی exceeds کل بنام
        /// (covers reprints of older bills).
        /// </summary>
        public void NormalizeCashReturn()
        {
            if (CashTendered < 0.01 && ChangeGiven > 0.01)
                CashTendered = Math.Round(Received + ChangeGiven, 2);
            else if (CashTendered < 0.01 && Received > CombinedBanam + 0.01)
                CashTendered = Received;

            var computed = Math.Max(0, Math.Round(Wasuli - CombinedBanam, 2));
            if (ChangeGiven < 0.01 && computed > 0.01)
                ChangeGiven = computed;
        }

        /// <summary>بقیہ رقم — remaining after وصولی.</summary>
        public double BaqayaRaqam =>
            IsPaymentReceipt ? Math.Max(0, Credit) : Math.Max(0, CombinedBanam - AppliedReceived);

        /// <summary>Remaining credit (same as بقیہ رقم).</summary>
        public double QulBanam => Credit;
        public double RemainingAmount => Credit;
        public double InitialPayment { get => Received; set => Received = value; }
        public double PaidAmount { get => Received; set => Received = value; }
        public double CashReceived { get => CashTendered > 0 ? CashTendered : Received; set => CashTendered = value; }
        public double ChangeGiven { get; set; }

        /// <summary>واپسی — cash returned when وصولی exceeds کل بنام.</summary>
        public double CashReturnAmount
        {
            get
            {
                if (ChangeGiven > 0.01)
                    return Math.Round(ChangeGiven, 2);
                return Math.Max(0, Math.Round(Wasuli - CombinedBanam, 2));
            }
        }

        public bool HasCashReturn => CashReturnAmount > 0.01;

        public string PaymentDisplayText
        {
            get
            {
                var method = PaymentMethod ?? "Cash";
                if (method.Equals("Online", StringComparison.OrdinalIgnoreCase))
                {
                    var detail = Account?.DisplayName ?? Account?.AccountTitle ?? OnlinePaymentMethod;
                    return string.IsNullOrWhiteSpace(detail) ? "Online" : $"Online ({detail})";
                }
                return "Cash";
            }
        }

        /// <summary>Address shown on preview/print: bill address, else customer address.</summary>
        public string? ReceiptAddress
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(BillingAddress))
                    return BillingAddress.Trim();
                var addr = Customer?.Address?.Trim();
                return string.IsNullOrWhiteSpace(addr) ? null : addr;
            }
        }

        /// <summary>Set when building a preview so cashier matches the printed bill.</summary>
        public string? CashierDisplayName { get; set; }

        public string ReceiptCashierName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(CashierDisplayName))
                    return CashierDisplayName.Trim();
                if (!string.IsNullOrWhiteSpace(User?.FullName))
                    return User.FullName.Trim();
                return "Cashier";
            }
        }

        public void ApplyReceiptMeta(string? cashierName)
        {
            if (string.IsNullOrWhiteSpace(BillingAddress) && !string.IsNullOrWhiteSpace(Customer?.Address))
                BillingAddress = Customer.Address;
            if (!string.IsNullOrWhiteSpace(cashierName))
                CashierDisplayName = cashierName.Trim();
        }

        public double TaxAmount { get; set; }
        public double DiscountAmount { get; set; }
        public double ReturnedAmount { get; set; }

        public string Status { get; set; } = "Completed";
        public string Type { get; set; } = "Sale";
        public string PaymentMethod { get; set; } = "Cash";
        public string? OnlinePaymentMethod { get; set; }
        public int? AccountId { get; set; }
        public Account? Account { get; set; }
        public string? BillingAddress { get; set; }

        public bool IsOpeningBalance { get; set; }
        public string? OpeningBalanceNote { get; set; }
        public bool IsReturn => Type == "Return";
        public bool IsPaymentReceipt =>
            string.Equals(Type, "Payment", StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrEmpty(BillId) && BillId.StartsWith("P", StringComparison.OrdinalIgnoreCase));
        public bool IsSaleReceipt => !IsReturn && !IsPaymentReceipt;
        public string? ParentBillId { get; set; }
        public string? ReferenceBillId => ParentBillId;
        public Bill? ParentBill { get; set; }
        public double RemainingDueAfterThisReturn { get; set; }

        public bool IsPrinted { get; set; }
        public DateTime? PrintedAt { get; set; }
        public bool IsPendingPrint => !IsPrinted && Status != "Cancelled";

        public string PaymentStatus => Credit <= 0.01 ? "Paid" : "PartialPaid";
        public string PaymentStatusColor => PaymentStatus == "Paid" ? "#22C55E" : "#F59E0B";
        public bool HasPendingCredit => Credit > 0.01;

        /// <summary>Display-only status for reports row coloring. Does not change billing rules.</summary>
        public string ReportBillKind =>
            IsPaymentReceipt ? "Payment" : (Credit > 0.01 ? "Credit" : "Paid");

        public string ReportStatusLabel => ReportBillKind;
        public string ReportStatusBackground =>
            IsPaymentReceipt ? "#DBEAFE" : HasPendingCredit ? "#FFF7ED" : "#ECFDF5";
        public string ReportStatusBorderBrush =>
            IsPaymentReceipt ? "#93C5FD" : HasPendingCredit ? "#FDBA74" : "#86EFAC";
        public string ReportStatusForeground =>
            IsPaymentReceipt ? "#1E3A8A" : HasPendingCredit ? "#C2410C" : "#166534";

        public ObservableCollection<BillDescription> Items { get; set; } = new();
        public ObservableCollection<BillDescription> ReturnedItems { get; set; } = new();
        public ObservableCollection<CreditPayment> PaymentLogs { get; set; } = new();
        public ObservableCollection<ReturnAuditGroup> ReturnLogs { get; set; } = new();
        public ObservableCollection<Bill> ReturnHistory { get; set; } = new();
    }
}
