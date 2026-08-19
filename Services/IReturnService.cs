using System.Collections.Generic;
using System.Threading.Tasks;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    public interface IReturnService
    {
        Task<Bill?> GetBillForReturn(string billId);
        int GetTotalReturnedQuantity(string originalBillId, string productId);
        Task<bool> ValidateReturnQuantity(string originalBillId, string productId, int requestedQuantity);
        Task<(Bill Original, List<Bill> Returns)> GetBillWithReturnHistory(string billId);
        Task<Bill> CreateReturn(string originalBillId, int? userId, List<BillDescription> items);
        int GetRemainingReturnableQuantity(string billId, string productId, int originalQuantity);
        Task<List<BillReturn>> GetReturnHistory(string billId);
        Task<Bill> ProcessReturn(string originalBillId, int? userId, List<BillDescription> itemsToReturn);
    }
}
