using System;
using System.Collections.Generic;
using System.Linq;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    public class BillService
    {
        private readonly BillRepository _billRepo;
        private readonly CustomerRepository _customerRepo;

        public BillService(BillRepository billRepo, DataCacheService cache, CustomerRepository customerRepo)
        {
            _billRepo = billRepo;
            _customerRepo = customerRepo;
        }

        public Bill CompleteBill(int? userId, string? customerId, List<BillDescription> items, double received)
        {
            return CompleteBill(userId, customerId, items, 0, 0, received, received, null, "Cash", null, null);
        }

        public Bill CompleteBill(
            int? userId,
            string? customerId,
            List<BillDescription> items,
            double discountAmount,
            double taxAmount,
            double cashReceived,
            double paidAmount = -1,
            string? billingAddress = null,
            string paymentMethod = "Cash",
            string? onlinePaymentMethod = null,
            int? accountId = null)
        {
            if (items == null || items.Count == 0)
                throw new InvalidOperationException("Cannot complete bill with no items.");

            foreach (var it in items)
            {
                if (string.IsNullOrWhiteSpace(it.ItemName))
                    throw new InvalidOperationException("Each line item must have a name.");
                if (it.Quantity <= 0 || it.Price < 0)
                    throw new InvalidOperationException("Invalid quantity or price on a line item.");
            }

            if (cashReceived < 0)
                throw new ArgumentException("Received amount cannot be negative.");

            if (paidAmount < 0) paidAmount = cashReceived;

            var applied = Math.Round(paidAmount, 2);
            var change = Math.Max(0, Math.Round(cashReceived - applied, 2));

            var bill = new Bill
            {
                BillDateTime = DateTimeHelper.CaptureTransactionTime(),
                CustomerId = customerId,
                UserId = userId,
                Received = applied,
                CashTendered = cashReceived,
                ChangeGiven = change,
                DiscountAmount = discountAmount,
                TaxAmount = taxAmount,
                BillingAddress = billingAddress,
                PaymentMethod = paymentMethod,
                OnlinePaymentMethod = onlinePaymentMethod,
                AccountId = accountId,
                Items = new System.Collections.ObjectModel.ObservableCollection<BillDescription>(items)
            };

            return _billRepo.SaveBillWithTransaction(bill, items);
        }

        public Bill UpdateBill(
            string billId,
            int? userId,
            List<BillDescription> items,
            double discountAmount,
            double taxAmount,
            double cashReceived,
            double paidAmount = -1,
            string? billingAddress = null,
            string paymentMethod = "Cash",
            string? onlinePaymentMethod = null,
            int? accountId = null)
        {
            if (string.IsNullOrWhiteSpace(billId))
                throw new InvalidOperationException("Cannot update a bill without an id.");
            if (items == null || items.Count == 0)
                throw new InvalidOperationException("Cannot update bill with no items.");

            foreach (var it in items)
            {
                if (string.IsNullOrWhiteSpace(it.ItemName))
                    throw new InvalidOperationException("Each line item must have a name.");
                if (it.Quantity <= 0 || it.Price < 0)
                    throw new InvalidOperationException("Invalid quantity or price on a line item.");
            }

            if (cashReceived < 0)
                throw new ArgumentException("Received amount cannot be negative.");

            if (paidAmount < 0) paidAmount = cashReceived;

            var existing = _billRepo.GetById(billId)
                ?? throw new InvalidOperationException($"Bill {billId} was not found.");

            if (!IsEditableToday(existing))
                throw new InvalidOperationException(
                    "Only this customer's latest bill can be edited.\nصرف تازہ ترین بل ایڈٹ ہو سکتا ہے۔");

            var bill = new Bill
            {
                BillId = existing.BillId,
                BillDateTime = existing.BillDateTime,
                CustomerId = existing.CustomerId,
                UserId = userId ?? existing.UserId,
                PreviousBalance = existing.PreviousBalance,
                Received = Math.Round(paidAmount, 2),
                CashTendered = cashReceived,
                DiscountAmount = discountAmount,
                TaxAmount = taxAmount,
                BillingAddress = billingAddress ?? existing.BillingAddress,
                PaymentMethod = paymentMethod,
                OnlinePaymentMethod = onlinePaymentMethod,
                AccountId = accountId,
                IsOpeningBalance = existing.IsOpeningBalance,
                Items = new System.Collections.ObjectModel.ObservableCollection<BillDescription>(items)
            };

            return _billRepo.UpdateBillWithTransaction(bill, items);
        }

        public List<Bill> GetTodayBills() => _billRepo.GetByDateRange(DateTime.Today, DateTime.Today.AddDays(1));
        public List<Bill> GetBillsByDateRange(DateTime from, DateTime to) => _billRepo.GetByDateRange(from, to);
        public Bill? GetBillById(string billId) => _billRepo.GetById(billId);
        public bool IsEditableToday(Bill? bill)
        {
            if (bill == null || string.IsNullOrWhiteSpace(bill.BillId) || bill.IsOpeningBalance)
                return false;
            if (bill.BillDateTime.Date != DateTime.Today)
                return false;
            if (string.IsNullOrWhiteSpace(bill.CustomerId))
                return false;
            return !_billRepo.HasLaterCustomerLedger(bill.CustomerId, bill.BillId, bill.BillDateTime);
        }
        public string GetNextInvoiceNumber() => _billRepo.GetNextBillIdPreview();
        public double GetTodayTotal() => _billRepo.GetTodayTotal();
        public int GetTodayBillCount() => _billRepo.GetTodayCount();
        public double GetTodayTotalCredit() =>
            Math.Round(_customerRepo.GetTotalPendingCredit(), 2);

        public double GetTodayCashWasuli()
        {
            var from = DateTime.Today;
            var to = from.AddDays(1);
            return Math.Round(
                _billRepo.GetReceivedByDateRange(from, to, onlineOnly: false) +
                new CreditPaymentRepository().GetReceivedBetween(from, to, onlineOnly: false),
                2);
        }

        public double GetTodayOnlinePayments()
        {
            var from = DateTime.Today;
            var to = from.AddDays(1);
            return Math.Round(
                _billRepo.GetReceivedByDateRange(from, to, onlineOnly: true) +
                new CreditPaymentRepository().GetReceivedBetween(from, to, onlineOnly: true),
                2);
        }

        public double GetTodayTotalReceived() => Math.Round(GetTodayCashWasuli() + GetTodayOnlinePayments(), 2);

        public double GetTodayTotalCash() => GetTodayCashWasuli();
        public double GetTodayRecoveredCredit()
        {
            var from = DateTime.Today;
            return new CreditPaymentRepository().GetReceivedBetween(from, from.AddDays(1));
        }
        public double GetTodayReturnsTotal() => 0;
        public double GetTodayCashRefunded() => 0;
        public double GetTodayStoreCredit() => 0;
        public double GetTodayNetSales() => GetTodayTotal();
        public List<Bill> GetSalesOnlyByDateRange(DateTime from, DateTime to) => GetBillsByDateRange(from, to);
        public double GetTodayCashInDrawer() => GetTodayCashWasuli();
        public Dictionary<string, double> GetOnlinePaymentBreakdown(DateTime from, DateTime to) => new();
        public List<Bill> GetBillsByCustomerId(string customerId) => _billRepo.GetByCustomer(customerId);
        public Bill? GetLatestBillByCustomer(string customerId) => _billRepo.GetLatestByCustomer(customerId);
    }
}
