using System;
using System.Collections.Generic;
using System.Linq;
using PMC_Wholesale_POS.Data.Repositories;
using PMC_Wholesale_POS.Helpers;
using PMC_Wholesale_POS.Models;

namespace PMC_Wholesale_POS.Services
{
    public class ItemService
    {
        private readonly ItemRepository _repo;
        private readonly DataCacheService _cache;

        public ItemService(ItemRepository repo, DataCacheService cache)
        {
            _repo = repo;
            _cache = cache;
        }

        public List<Item> GetAllItems() => _cache.GetAllItems();
        public List<Item> GetActiveItems() => _cache.GetAllItems().FindAll(i => i.IsActive);
        public Item? GetItemById(int id) => _cache.GetItemById(id);
        public Item? GetItemByBarcode(string barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode)) return null;
            return _cache.GetAllItems().Find(i =>
                string.Equals(i.Barcode, barcode, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(i.PosCode, barcode, StringComparison.OrdinalIgnoreCase) ||
                i.ItemId.ToString() == barcode.Trim());
        }
        public List<Item> SearchItems(string searchTerm) => _repo.Search(searchTerm);
        public List<Item> GetItemsByCategory(string category) => GetActiveItems();
        public List<string> GetAllCategories() => new();
        public int GetTotalItemCount() => _cache.GetAllItems().Count;
        public Item? GetItemWithTypes(int id) => GetItemById(id);

        public void AddItem(Item item)
        {
            ValidateItem(item);
            EnsureUniqueActiveName(item.ItemName, null);
            _repo.Add(item);
            _cache.UpdateItemInCache(item);
        }

        public void UpdateItem(Item item, string? originalBarcode = null)
        {
            ValidateItem(item);
            EnsureUniqueActiveName(item.ItemName, item.ItemId);
            _repo.Update(item);
            _cache.UpdateItemInCache(CloneItem(item));
        }

        public void DeleteItem(int id)
        {
            _repo.SoftDeactivate(id);
            if (_cache.GetItemById(id) is Item cached)
            {
                cached.IsActive = false;
                _cache.UpdateItemInCache(cached);
            }
        }

        private static void ValidateItem(Item item)
        {
            if (string.IsNullOrWhiteSpace(item.ItemName))
                throw new ArgumentException("Item name is required.");
        }

        private void EnsureUniqueActiveName(string name, int? excludeItemId)
        {
            var trimmed = name.Trim();
            var clash = _cache.GetAllItems().FirstOrDefault(i =>
                i.IsActive
                && (!excludeItemId.HasValue || i.ItemId != excludeItemId.Value)
                && string.Equals(i.ItemName, trimmed, StringComparison.OrdinalIgnoreCase));

            if (clash != null)
                throw new InvalidOperationException($"An active item named '{clash.ItemName}' already exists.");
        }

        private static Item CloneItem(Item item) => new()
        {
            ItemId = item.ItemId,
            ItemName = item.ItemName,
            NameUrdu = item.NameUrdu,
            CategoryId = item.CategoryId,
            CategoryName = item.CategoryName,
            ImagePath = item.ImagePath,
            IsActive = item.IsActive,
            Barcode = item.Barcode
        };
    }
}
