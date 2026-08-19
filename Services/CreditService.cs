using System;
using System.Collections.Generic;
using System.Linq;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    public class CreditService
    {
        private readonly CreditPaymentRepository _creditRepo;
        private readonly BillRepository _billRepo;
        private readonly CustomerRepository _customerRepo;

        public CreditService(
            CreditPaymentRepository creditRepo,
            BillRepository billRepo,
            CustomerRepository customerRepo,
            ItemRepository itemRepo)
        {
            _creditRepo = creditRepo;
            _billRepo = billRepo;
            _customerRepo = customerRepo;
        }

        public Bill? GetBillById(string billId) => _billRepo.GetById(billId);
        public List<Bill> GetLedger(string customerId) => _billRepo.GetByCustomer(customerId);
        public List<Bill> GetPendingBills(string customerId) =>
            _billRepo.GetByCustomer(customerId).FindAll(b => b.Credit > 0.01);

        public (double TotalPurchased, double TotalPaid, double TotalPending) GetPendingSummary(string customerId)
        {
            var ledger = GetLedger(customerId);
            var payments = GetPaymentHistory(customerId);
            var opening = ledger.OrderBy(b => b.BillDateTime).FirstOrDefault()?.PreviousBalance ?? 0;
            return (
                Math.Round(opening + ledger.Sum(b => b.GrandTotal), 2),
                Math.Round(ledger.Sum(b => b.AppliedReceived) + payments.Sum(p => p.Received), 2),
                Math.Round(_customerRepo.GetCurrentCredit(customerId), 2));
        }

        public double GetPendingCredit(string customerId) => _customerRepo.GetCurrentCredit(customerId);

        public static bool IsOnlineMethod(string? paymentMethod) =>
            !string.IsNullOrWhiteSpace(paymentMethod) &&
            !string.Equals(paymentMethod.Trim(), "Cash", StringComparison.OrdinalIgnoreCase);

        public BillPaymentResult RecordPayment(string billId, double cashReceived, string? note = null, string paymentMethod = "Cash")
        {
            var bill = _billRepo.GetById(billId)
                ?? throw new ArgumentException($"Bill {billId} not found.");

            if (string.IsNullOrEmpty(bill.CustomerId))
                throw new InvalidOperationException("Bill has no customer.");

            var pending = _customerRepo.GetCurrentCredit(bill.CustomerId);
            if (pending <= 0.01)
                throw new InvalidOperationException("This customer has no pending credit.");

            var applied = Math.Min(cashReceived, pending);
            var payment = _creditRepo.RecordPayment(new CreditPayment
            {
                CustomerId = bill.CustomerId,
                Received = applied,
                Note = note ?? $"Payment for {billId}",
                PaymentMethod = paymentMethod
            });

            return new BillPaymentResult
            {
                Bill = bill,
                AppliedAmount = payment.Received,
                CashReceived = cashReceived,
                ChangeGiven = Math.Max(0, cashReceived - payment.Received),
                RemainingDue = payment.Credit,
                RemainingAfter = payment.Credit,
                IsFullyPaid = payment.Credit <= 0.01
            };
        }

        public DuesPaymentResult RecordDuesPayment(string customerId, double cashReceived, string? note = null, string paymentMethod = "Cash")
        {
            var pending = _customerRepo.GetCurrentCredit(customerId);
            var applied = Math.Min(cashReceived, pending);
            var payment = _creditRepo.RecordPayment(new CreditPayment
            {
                CustomerId = customerId,
                Received = applied,
                Note = note,
                PaymentMethod = paymentMethod
            });

            return new DuesPaymentResult
            {
                TotalApplied = payment.Received,
                CashReceived = cashReceived,
                ChangeGiven = Math.Max(0, cashReceived - applied),
                RemainingPending = payment.Credit,
                IsFullyCleared = payment.Credit <= 0.01
            };
        }

        public Bill CreateOpeningBalance(string customerId, double amount, string? note = null, int? userId = null)
        {
            var resolvedNote = string.IsNullOrWhiteSpace(note) ? "سابقہ بنام" : note.Trim();
            var bill = new Bill
            {
                CustomerId = customerId,
                Received = 0,
                IsOpeningBalance = true,
                OpeningBalanceNote = resolvedNote,
                Items = new System.Collections.ObjectModel.ObservableCollection<BillDescription>(new[]
                {
                    new BillDescription { ItemName = resolvedNote, Price = amount, Quantity = 1 }
                })
            };
            return _billRepo.SaveBillWithTransaction(bill, bill.Items.ToList());
        }

        public List<CreditPayment> GetPaymentHistory(string customerId) => _creditRepo.GetByCustomer(customerId);
    }

    public class BillPaymentResult
    {
        public Bill Bill { get; set; } = new();
        public double AppliedAmount { get; set; }
        public double CashReceived { get; set; }
        public double ChangeGiven { get; set; }
        public double RemainingDue { get; set; }
        public double RemainingAfter { get; set; }
        public bool IsFullyPaid { get; set; }
    }

    public class DuesPaymentResult
    {
        public double TotalApplied { get; set; }
        public double AppliedAmount { get => TotalApplied; set => TotalApplied = value; }
        public double ChangeGiven { get; set; }
        public double RemainingPending { get; set; }
        public double CashReceived { get; set; }
        public bool IsFullyCleared { get; set; }
        public List<string> AffectedBillIds { get; set; } = new();
        public List<DuesAllocation> Allocations { get; set; } = new();
    }

    public class DuesAllocation
    {
        public string BillId { get; set; } = string.Empty;
        public string InvoiceNumber => BillId;
        public double Applied { get; set; }
        public double AmountPaid { get => Applied; set => Applied = value; }
    }
}
