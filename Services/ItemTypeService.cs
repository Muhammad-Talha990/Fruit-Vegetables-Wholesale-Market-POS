using System.Collections.Generic;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    /// <summary>UI compatibility stub — item types are not in the new schema.</summary>
    public class ItemTypeService
    {
        public List<ItemType> GetActiveByItemId(int itemId) => new();
        public List<ItemType> GetByItemId(int itemId) => new();
        public ItemType? GetById(int typeId) => null;
        public void ReplaceWithNumberedTypes(int itemId, IEnumerable<double> prices, IEnumerable<string?>? notes = null) { }
    }
}
