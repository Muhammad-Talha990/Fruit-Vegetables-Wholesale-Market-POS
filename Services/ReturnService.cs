using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using PMC_Wholesale_POS.Data;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Exceptions;
using PMC_Wholesale_POS.Models;
using PMC_Wholesale_POS.Helpers;

namespace PMC_Wholesale_POS.Services
{
    public class ReturnService : IReturnService
    {
        private readonly BillRepository _billRepo;
        private readonly BillReturnRepository _returnRepo;

        public ReturnService(BillRepository billRepo, BillReturnRepository returnRepo, CreditPaymentRepository creditRepo)
        {
            _billRepo = billRepo;
            _returnRepo = returnRepo;
        }

        public async Task<Bill?> GetBillForReturn(string billId) =>
            await Task.Run(() => _billRepo.GetById(billId));

        public int GetTotalReturnedQuantity(string originalBillId, string productId)
        {
            if (!int.TryParse(productId, out var billItemId)) return 0;
            return (int)_returnRepo.GetTotalReturnedQuantity(originalBillId, billItemId);
        }

        public async Task<bool> ValidateReturnQuantity(string originalBillId, string productId, int requestedQuantity)
        {
            return await Task.Run(() =>
            {
                var bill = _billRepo.GetById(originalBillId);
                if (bill == null) return false;
                var origItem = bill.Items.FirstOrDefault(i => i.BillItemId.ToString() == productId || i.ItemName == productId);
                if (origItem == null) return false;
                var already = _returnRepo.GetTotalReturnedQuantity(originalBillId, origItem.BillItemId);
                return already + requestedQuantity <= origItem.Quantity;
            });
        }

        public async Task<(Bill Original, List<Bill> Returns)> GetBillWithReturnHistory(string billId)
        {
            return await Task.Run(() =>
            {
                var original = _billRepo.GetById(billId);
                if (original == null) throw new BusinessException($"Bill {billId} not found.");
                return (original, new List<Bill>());
            });
        }

        public async Task<Bill> CreateReturn(string originalBillId, int? userId, List<BillDescription> items)
        {
            if (items == null || !items.Any())
                throw new BusinessException("No items selected for return.");

            return await Task.Run(() =>
            {
                var originalBill = _billRepo.GetById(originalBillId)
                    ?? throw new BusinessException($"Original bill {originalBillId} not found.");

                using var conn = DatabaseHelper.GetConnection();
                using var txn = conn.BeginTransaction();
                var txnTime = DateTimeHelper.CaptureTransactionTime();

                try
                {
                    double totalReturnValue = 0;
                    var processedItems = new List<(int BillItemId, double Qty, double Price)>();

                    foreach (var returnItem in items)
                    {
                        var origItem = originalBill.Items.FirstOrDefault(i =>
                            i.BillItemId.ToString() == returnItem.ItemId || i.ItemName == returnItem.ItemName);
                        if (origItem == null)
                            throw new BusinessException($"Item not found on bill {originalBillId}.");

                        var alreadyReturned = _returnRepo.GetTotalReturnedQuantity(originalBillId, origItem.BillItemId);
                        var remaining = origItem.Quantity - alreadyReturned;
                        if (returnItem.Quantity > remaining)
                            throw new BusinessException($"Return quantity exceeds available quantity for {origItem.ItemName}.");

                        if (returnItem.Quantity <= 0) continue;
                        processedItems.Add((origItem.BillItemId, returnItem.Quantity, origItem.Price));
                        totalReturnValue += returnItem.Quantity * origItem.Price;
                    }

                    if (!processedItems.Any())
                        throw new BusinessException("No valid items to return.");

                    int returnId = _returnRepo.InsertReturnHeader(originalBillId, totalReturnValue, conn, txn);
                    foreach (var item in processedItems)
                        _returnRepo.InsertReturnItem(returnId, item.BillItemId, item.Qty, item.Price, conn, txn);

                    txn.Commit();

                    return new Bill
                    {
                        BillId = returnId.ToString(),
                        CustomerId = originalBill.CustomerId,
                        Customer = originalBill.Customer,
                        BillDateTime = txnTime,
                        SubTotal = totalReturnValue,
                        Items = new ObservableCollection<BillDescription>(items)
                    };
                }
                catch (Exception ex)
                {
                    try { txn.Rollback(); } catch { }
                    if (ex is BusinessException) throw;
                    throw new BusinessException($"Return failed: {ex.Message}", ex);
                }
            });
        }

        public int GetRemainingReturnableQuantity(string billId, string productId, int originalQuantity)
        {
            return originalQuantity - GetTotalReturnedQuantity(billId, productId);
        }

        public async Task<List<BillReturn>> GetReturnHistory(string billId) =>
            await Task.Run(() => _returnRepo.GetByOriginalBillId(billId));

        public async Task<Bill> ProcessReturn(string originalBillId, int? userId, List<BillDescription> itemsToReturn) =>
            await CreateReturn(originalBillId, userId, itemsToReturn);
    }
}
